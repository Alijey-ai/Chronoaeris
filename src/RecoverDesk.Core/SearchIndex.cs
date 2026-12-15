using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

public sealed record Coverage(string[] Roots, long Count, int Skipped, string[] Exclusions, DateTime BuiltUtc);
public sealed record Matches(List<SearchItem> Items, int Skipped, bool Limited);

public static class SearchAccess
{
    public static bool Safe(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\")) return false;
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
            if (Path.GetFileName(part).Equals(Vault.DirectoryName, StringComparison.OrdinalIgnoreCase) ||
                !LocalPaths.SafeAttributes(File.GetAttributes(part))) return false;
        return true;
    }

    public static bool Readable(SearchItem file)
    {
        try
        {
            if (!Safe(file.Path)) return false;
            if (file.Folder)
            {
                using var check = Directory.EnumerateFileSystemEntries(file.Path).GetEnumerator();
                check.MoveNext();
                return true;
            }
            using var handle = File.OpenHandle(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return File.GetLastWriteTimeUtc(handle) == file.Modified && RandomAccess.GetLength(handle) == file.Size &&
                File.GetAttributes(file.Path)==file.Attributes;
        }
        catch (Exception e) when (LocalPaths.IsIo(e) || e is ArgumentException) { return false; }
    }
}

// Immutable snapshots. A block stores each parent once and can be skipped with a SIMD byte search.
// Readers keep the old handle through atomic replacement. No SQLite extensions or native dependencies.
public sealed class SearchIndex(string directory)
{
    private const int Block = 512 * 1024;
    private const int Magic = 0x53543032;
    private static readonly char[] InvalidLeaf = Path.GetInvalidFileNameChars();
    private readonly string _file = Path.Combine(directory, "metadata.sti");
    private readonly object _gate = new();
    private long _generation;
    // Page offsets only, never permissions or live results. The immutable file's SHA-256 footer
    // identifies the snapshot even when another index instance has replaced it.
    private readonly record struct PageStart(long Offset, int Parent, int FirstMatch);
    private readonly Queue<(byte[] Digest, byte[] Needle, PageStart[] Pages)> _pages=new();
    private Dictionary<string,SearchItem?> _changes=new(LocalPaths.Comparer);
    private readonly Dictionary<SearchItem,string> _texts=[];
    private int _chars;
    public void ForgetText()
    {
        lock (_gate) { _texts.Clear(); _chars=0; }
    }

    private string? Content(SearchItem row,CancellationToken token)
    {
        long generation;
        lock (_gate)
        {
            generation=_generation;
            if (_texts.TryGetValue(row,out var known)) return known;
        }
        var text=DocumentText.Read(row,token);
        if (text!=null)
        {
            lock (_gate)
            {
                if (generation!=_generation || token.IsCancellationRequested) return null;
                if (_chars+text.Length>4194304 || _texts.Count>=2000) ForgetText();
                _texts[row]=text;
                _chars+=text.Length;
            }
        }
        return text;
    }

    // Small file changes are visible on the next query. Directory moves and overflow rebuild the snapshot.
    public bool ApplyChanges(string[] paths,string[] exclusions)
    {
        Dictionary<string,SearchItem?> delta;
        long generation;
        lock (_gate)
        {
            generation=_generation;
            delta=new(_changes,LocalPaths.Comparer);
        }
        foreach (string path in paths)
        {
            if (exclusions.Any(e=>LocalPaths.Within(path,e)) || LocalPaths.Within(path,LocalPaths.StateDirectory) ||
                path.Contains(@"\$Recycle.Bin\",StringComparison.OrdinalIgnoreCase)) continue;
            if (delta.Count>=4096 || Directory.Exists(path)) return false;
            delta[path]=null;
            try
            {
                var file=new FileInfo(path);
                if (file.Exists && SearchAccess.Safe(path))
                    delta[path]=new(path,file.Length,file.LastWriteTimeUtc,file.CreationTimeUtc,file.Attributes);
            }
            catch(Exception error) when (LocalPaths.IsIo(error)) { }
        }
        lock (_gate)
        {
            if (generation!=_generation) return false;
            _changes=delta;
            ForgetText();
            return true;
        }
    }

    public string FilePath => _file;
    public void Clear()
    {
        Investigation.RequireWritable();
        lock (_gate)
        {
            _generation++;
            _pages.Clear();
            _changes=new(LocalPaths.Comparer);
            ForgetText();
            if (File.Exists(_file) && LocalPaths.SafeExisting(_file)) File.Delete(_file);
        }
    }

    public Coverage Build(string[] selected, string[] exclusions, IProgress<long>? progress, CancellationToken token)
    {
        if (selected.Length is 0 or > 64) throw new ArgumentException("1–64 dossiers");
        var paths = selected.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
            .Distinct(LocalPaths.Comparer).ToArray();
        string[] roots = paths.Where(p => !paths.Any(other => other != p && LocalPaths.Within(p, other))).ToArray();
        var excluded = exclusions.Append(directory).Append(LocalPaths.StateDirectory).ToArray();
        int skipped = 0;
        var samples = new List<string>();
        void Skip(string path) { skipped++; if (samples.Count < 40) samples.Add(path); }
        bool Excluded(string path) => excluded.Any(e => LocalPaths.Within(path, e)) ||
            Path.GetFileName(path).Equals(Vault.DirectoryName, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase);
        IEnumerable<SearchItem> Enumerate()
        {
            var queue = new Stack<string>(roots);
            while (queue.TryPop(out var parent))
            {
                token.ThrowIfCancellationRequested();
                IEnumerator<FileSystemInfo>? entries;
                try
                {
                    if (Excluded(parent) || !SearchAccess.Safe(parent)) { Skip(parent); continue; }
                    entries = new DirectoryInfo(parent).EnumerateFileSystemInfos("*",new EnumerationOptions
                    {
                        AttributesToSkip = 0, IgnoreInaccessible = false, BufferSize = 64 * 1024
                    }).GetEnumerator();
                }
                catch (Exception e) when (LocalPaths.IsIo(e)) { Skip(parent); continue; }
                using (entries)
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    SearchItem row;
                    try
                    {
                        if (!entries.MoveNext()) break;
                        var entry = entries.Current;
                        var path = entry.FullName;
                        if (!LocalPaths.SafeAttributes(entry.Attributes) || Excluded(path)) { Skip(path); continue; }
                        if (entry is DirectoryInfo) queue.Push(path);
                        row = new(path, entry is FileInfo f ? f.Length : 0, entry.LastWriteTimeUtc,
                            entry.CreationTimeUtc, entry.Attributes);
                    }
                    catch (Exception e) when (LocalPaths.IsIo(e)) { Skip(parent); break; }
                    yield return row;
                }
            }
        }
        return Write(Enumerate(), n => new(roots, n, skipped, samples.ToArray(), DateTime.UtcNow), progress, token);
    }

    internal Coverage Write(IEnumerable<SearchItem> items, Func<long,Coverage> describe, IProgress<long>? progress, CancellationToken token)
    {
        Investigation.RequireWritable();
        long generation;
        lock (_gate) generation = ++_generation;
        token.ThrowIfCancellationRequested();
        LocalPaths.CreateSafeDirectory(directory);
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        long count = 0;
        Coverage result;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536))
            using (var writer = new BinaryWriter(stream,Encoding.UTF8,true))
            using (var bytes = new MemoryStream(Block))
            using (var page = new BinaryWriter(bytes))
            {
                writer.Write(Magic);
                string? last = null;
                void FlushPage()
                {
                    if (bytes.Length == 0) return;
                    writer.Write((int)bytes.Length);
                    writer.Write(bytes.GetBuffer(), 0, (int)bytes.Length);
                    bytes.SetLength(0);
                    last = null;
                }
                foreach (var row in items)
                {
                    token.ThrowIfCancellationRequested();
                    if (bytes.Length > Block - 160000) FlushPage();
                    var parent = Path.GetDirectoryName(row.Path)!;
                    if (parent != last)
                    {
                        page.Write((ushort)0);
                        page.Write(parent);
                        last = parent;
                    }
                    var folded = Encoding.UTF8.GetBytes(SearchQuery.Fold(row.Name));
                    var name = Encoding.UTF8.GetBytes(row.Name);
                    page.Write(checked((ushort)folded.Length));
                    page.Write(checked((ushort)name.Length));
                    page.Write((int)row.Attributes);
                    page.Write(row.Size);
                    page.Write(row.Modified.Ticks);
                    page.Write(row.Created.Ticks);
                    page.Write(folded);
                    page.Write(name);
                    if (++count % 4096 == 0) progress?.Report(count);
                }
                FlushPage();
                writer.Write(0);
                long footer = stream.Position;
                result = describe(count);
                writer.Write(result.Count);
                writer.Write(result.Skipped);
                writer.Write(result.BuiltUtc.Ticks);
                foreach (var list in new[] {result.Roots,result.Exclusions})
                {
                    writer.Write(list.Length);
                    foreach (var path in list) writer.Write(path);
                }
                writer.Write(footer);
                stream.Position = 0;
                var digest = SHA256.HashData(stream);
                writer.Write(digest);
                stream.Flush(true);
            }
            // On Windows a closing reader or an antivirus filter can briefly deny replacement.
            // Keep the verified file intact, release the gate between attempts and honour newer builds.
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    lock (_gate)
                    {
                        token.ThrowIfCancellationRequested();
                        if (_generation != generation) throw new OperationCanceledException();
                        File.Move(temp, _file, true);
                        _pages.Clear();
                        _changes=new(LocalPaths.Comparer);
                        ForgetText();
                        return result;
                    }
                }
                catch (Exception error) when (attempt < 6 && error is IOException or UnauthorizedAccessException
                    && (error.HResult & 0xffff) is 5 or 32 or 33)
                {
                    token.WaitHandle.WaitOne(10 << attempt);
                }
            }
        }
        finally { File.Delete(temp); }
    }

    private FileStream Open()
    {
        if (!LocalPaths.SafeExisting(_file)) throw new IOException("Index redirigé");
        return new(_file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.SequentialScan);
    }

    public Coverage? Load()
    {
        if (!File.Exists(_file)) return null;
        using var stream = Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] data = new byte[65536];
        long length = stream.Length - 32;
        if (length < 32) throw new InvalidDataException();
        while (stream.Position < length)
        {
            int n = (int)Math.Min(data.Length, length - stream.Position);
            stream.ReadExactly(data.AsSpan(0,n));
            hash.AppendData(data,0,n);
        }
        using var reader = new BinaryReader(stream);
        if (!hash.GetHashAndReset().SequenceEqual(reader.ReadBytes(32))) throw new InvalidDataException();
        stream.Position = 0;
        if (reader.ReadInt32() != Magic) throw new InvalidDataException();
        stream.Position = length - 8;
        long footer=reader.ReadInt64();
        if(footer<8 || footer>length-36 || length-footer>16*1024*1024) throw new InvalidDataException("Index footer");
        stream.Position=footer;
        long count = reader.ReadInt64();
        int skipped = reader.ReadInt32();
        DateTime date = new(reader.ReadInt64(),DateTimeKind.Utc);
        string[] List()
        {
            int n = reader.ReadInt32();
            if (n is < 0 or > 64) throw new InvalidDataException();
            return Enumerable.Range(0,n).Select(_ => reader.ReadString()).ToArray();
        }
        var roots=List();
        var samples=List();
        if(roots.Length==0 || count<0 || skipped<0 || stream.Position!=length-8 ||
            roots.Any(p=>!Path.IsPathFullyQualified(p) || p.Length>32768 || p.StartsWith(@"\\.\") || p.StartsWith(@"\\?\")))
            throw new InvalidDataException("Index roots");
        return new(roots,count,skipped,samples,date);
    }

    public Matches Find(SearchQuery query, CancellationToken token, int limit = 500, bool content = false, Action<SearchItem[]>? firstPage=null)
    {
        if (query.NeedsText && !content) throw new InvalidOperationException("content");
        List<SearchItem> hits = [];
        int skipped = 0, inspected = 0;
        bool complete = Visit(query, row =>
        {
            if (!SearchAccess.Readable(row)) { skipped++; return true; }
            if (query.NeedsText)
            {
                if (++inspected > 2000) return false;
                string? text = Content(row, token);
                if (text == null) { skipped++; return true; }
                if (!query.ContentMatches(text)) return true;
            }
            hits.Add(row);
            if(hits.Count==40 && limit>40) firstPage?.Invoke(hits.ToArray());
            return hits.Count < limit;
        },token);
        return new(hits,skipped,!complete);
    }

    internal bool Visit(SearchQuery query, Func<SearchItem,bool> accept, CancellationToken token)
    {
        Dictionary<string,SearchItem?> updates;
        FileStream snapshot;
        lock (_gate)
        {
            snapshot=Open();
            updates=_changes;
        }
        using var stream=snapshot;
        foreach (var row in updates.Values)
        {
            token.ThrowIfCancellationRequested();
            if (row!=null && query.NameMatches(SearchQuery.Fold(row.Name)) && query.Accept(row) && !accept(row)) return false;
        }
        using var reader = new BinaryReader(stream);
        if (reader.ReadInt32() != Magic) throw new InvalidDataException();
        byte[]? digest=null;
        PageStart[]? candidates=null;
        List<PageStart>? offsets=null;
        int next=0;
        if(query.Needle.Length>=3 && stream.Length>4*1024*1024)
        {
            digest=new byte[32];
            stream.Position=stream.Length-32;
            stream.ReadExactly(digest);
            stream.Position=sizeof(int);
            lock(_gate)
                foreach(var cached in _pages)
                    if(cached.Digest.AsSpan().SequenceEqual(digest) && query.Needle.AsSpan().IndexOf(cached.Needle)>=0)
                        candidates=cached.Pages;
            if(candidates==null) offsets=[];
        }
        var block = ArrayPool<byte>.Shared.Rent(Block);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                PageStart hint=default;
                if(candidates!=null)
                {
                    if(next==candidates.Length) return true;
                    hint=candidates[next++];
                    stream.Position=hint.Offset;
                }
                long offset=stream.Position;
                int length = reader.ReadInt32();
                if (length == 0)
                {
                    if(offsets!=null && digest!=null)
                        lock(_gate)
                        {
                            if(_pages.Count>=12) _pages.Dequeue();
                            _pages.Enqueue((digest,query.Needle,offsets.ToArray()));
                        }
                    return true;
                }
                if (length is < 0 or > Block) throw new InvalidDataException();
                ReadOnlySpan<byte> remaining = block.AsSpan(0,length);
                stream.ReadExactly(block.AsSpan(0,length));
                if (remaining.IndexOf(query.Needle) < 0) continue;
                using var page = new MemoryStream(block,0,length,false);
                using var input = new BinaryReader(page);
                string parent = "";
                int parentOffset=0;
                bool recorded=false;
                if(candidates!=null)
                {
                    // All earlier rows failed the shorter literal, irrespective of the user's filters.
                    if(hint.Parent<0 || hint.FirstMatch<=hint.Parent || hint.FirstMatch>=length)
                        throw new InvalidDataException("Index offset");
                    page.Position=hint.Parent;
                    parent=input.ReadString();
                    remaining=remaining[hint.FirstMatch..];
                }
                while (!remaining.IsEmpty)
                {
                    token.ThrowIfCancellationRequested();
                    if(remaining.Length<2) throw new InvalidDataException("Index block");
                    int folded = ReadUInt16LittleEndian(remaining);
                    if (folded == 0)
                    {
                        parentOffset = length - remaining.Length + 2;
                        page.Position = parentOffset;
                        parent = input.ReadString();
                        remaining = block.AsSpan((int)page.Position,length-(int)page.Position);
                        continue;
                    }
                    if(remaining.Length<32) throw new InvalidDataException("Index row");
                    int n = ReadUInt16LittleEndian(remaining[2..]);
                    if(n==0 || 32+folded+n>remaining.Length) throw new InvalidDataException("Index length");
                    var record = remaining[..(32+folded+n)];
                    remaining = remaining[record.Length..];
                    var key = record.Slice(32,folded);
                    if (key.IndexOf(query.Needle) < 0) continue;
                    if (!recorded && offsets!=null)
                    {
                        if (offsets.Count==64) offsets=null;
                        else offsets.Add(new PageStart(offset,parentOffset,length-remaining.Length-record.Length));
                        recorded=true;
                    }
                    if (!query.NameMatches(Encoding.UTF8.GetString(key))) continue;
                    var leaf=Encoding.UTF8.GetString(record[(32+folded)..]);
                    if(leaf is "." or ".." || leaf.IndexOfAny(InvalidLeaf)>=0 || !Path.IsPathFullyQualified(parent))
                        throw new InvalidDataException("Index path");
                    var row = new SearchItem(Path.Combine(parent,leaf),
                        ReadInt64LittleEndian(record[8..]),new(ReadInt64LittleEndian(record[16..]),DateTimeKind.Utc),
                        new(ReadInt64LittleEndian(record[24..]),DateTimeKind.Utc),(FileAttributes)ReadInt32LittleEndian(record[4..]));
                    if (!updates.ContainsKey(row.Path) && query.Accept(row) && !accept(row)) return false;
                }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(block, clearArray:true); }
    }
}
