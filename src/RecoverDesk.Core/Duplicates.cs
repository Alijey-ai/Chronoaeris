using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RecoverDesk.Core;

public sealed record DuplicateReport(List<SearchItem[]> Groups, int Skipped, bool Limited)
{
    public long RepeatedBytes => Groups.Sum(g => (g.Length-1) * g[0].Size);
}

public static class Duplicates
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Attributes, C1,C2,A1,A2,M1,M2,Volume,SizeHigh,SizeLow,Links,High,Low;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);

    public static DuplicateReport Find(SearchIndex index, SearchQuery filter, CancellationToken token)
    {
        if (filter.NeedsText) throw new InvalidOperationException("content");
        var sizes = new Dictionary<long,List<SearchItem>>();
        int count = 0, skipped = 0;
        bool complete = index.Visit(filter, item =>
        {
            if (item.Folder || item.Size == 0) return true;
            if (++count > 100000) return false;
            if (!sizes.TryGetValue(item.Size, out var group)) sizes[item.Size] = group = [];
            group.Add(item);
            return true;
        }, token);
        var ids = new HashSet<(uint,uint,uint)>();
        var final = new List<SearchItem[]>();
        byte[] sample = new byte[65536];
        foreach (var list in sizes.Values.Where(v => v.Count > 1))
        {
            var prefixes = Group(list,true);
            foreach (var subset in prefixes.Values.Where(v => v.Count>1))
            foreach (var group in Group(subset,false).Values.Where(v => v.Count>1))
                final.Add(group.ToArray());
        }
        return new(final,skipped,!complete);

        Dictionary<string,List<SearchItem>> Group(List<SearchItem> list, bool partial)
        {
            var hashes = new Dictionary<string,List<SearchItem>>();
            foreach (var item in list)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (!SearchAccess.Readable(item)) { skipped++; continue; }
                    using var file = LocalPaths.OpenStable(item.Path);
                    if (file.Length != item.Size || !GetFileInformationByHandle(file.SafeFileHandle, out var info) ||
                        (info.High == 0 && info.Low == 0)) { skipped++; continue; }
                    if (!partial && !ids.Add((info.Volume,info.High,info.Low))) { skipped++; continue; }
                    string hash;
                    if (partial)
                    {
                        int n = (int)Math.Min(file.Length,sample.Length);
                        file.ReadExactly(sample.AsSpan(0,n));
                        hash = Convert.ToHexString(SHA256.HashData(sample.AsSpan(0,n)));
                    }
                    else hash = Scanner.Hash(file,token);
                    if (!hashes.TryGetValue(hash,out var group)) hashes[hash] = group = [];
                    group.Add(item);
                }
                catch (Exception e) when (LocalPaths.IsIo(e)) { skipped++; }
            }
            return hashes;
        }
    }
}

public static class Investigation
{
    public static bool Active => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SAVETRACE_INVESTIGATION"));
    public static void RequireWritable()
    {
        if (Active) throw new IOException("Investigation en cours · lecture seule / read only");
    }
}
