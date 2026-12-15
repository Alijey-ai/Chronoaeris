using System.Diagnostics;
using System.Security.Cryptography;

namespace RecoverDesk.Core;

public sealed class Scanner(FormatInspector inspector)
{
    public const int CandidateLimit = 50_000;

    private static int Workers(string path)
    {
        int cpu=Environment.ProcessorCount;
        var memory=GC.GetGCMemoryInfo();
        if(cpu<4 || memory.TotalAvailableMemoryBytes<4L*1024*1024*1024 ||
           memory.MemoryLoadBytes>=memory.HighMemoryLoadThresholdBytes) return 1;
        try { if(new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed) return 1; }
        catch(Exception e) when(LocalPaths.IsIo(e) || e is ArgumentException) { return 1; }
        return int.TryParse(Environment.GetEnvironmentVariable("SAVETRACE_SCAN_WORKERS"),out int workers)
            ? Math.Clamp(workers,1,Math.Min(cpu/2,4)) : 2;
    }

    public ScanResult Scan(IEnumerable<ScanRoot> roots, IEnumerable<string> exclusions, bool backupsOnly,
        IProgress<ScanProgress>? progress, CancellationToken cancellation, bool full = false,bool broad=false)
    {
        var clock = Stopwatch.StartNew();
        var items = new List<Candidate>();
        int inspected = 0, skipped = 0;
        long lastReport = 0;
        bool limit = false;
        var ignore = exclusions.ToArray();
        var uniqueRoots = roots.DistinctBy(root => root.Path, LocalPaths.Comparer).ToArray();
        if (full)
            uniqueRoots = uniqueRoots.Where(root => !uniqueRoots.Any(other =>
                !LocalPaths.Comparer.Equals(other.Path, root.Path) && other.Recursive &&
                LocalPaths.Within(root.Path, other.Path))).ToArray();
        try
        {
            foreach (var root in uniqueRoots)
            {
                cancellation.ThrowIfCancellationRequested();
                var otherRoots = uniqueRoots.Where(other => !ReferenceEquals(root, other) &&
                    LocalPaths.Within(other.Path, root.Path)).Select(other => other.Path).ToArray();
                var options=new ParallelOptions { MaxDegreeOfParallelism=Workers(root.Path), CancellationToken=cancellation };
                foreach (var batch in EnumerateFiles(root, ignore, otherRoots, () => skipped++, cancellation).Chunk(32))
                {
                    var results=new Candidate?[batch.Length];
                    Parallel.For(0,batch.Length,options,i=>
                    {
                        var candidate=Inspect(batch[i],root,true,cancellation,backupsOnly,()=>Interlocked.Increment(ref skipped));
                        if(broad && candidate?.Format.CanCopy!=true)
                            candidate=InspectExtra(batch[i],root,cancellation)??candidate;
                        results[i]=candidate;
                    });
                    inspected+=batch.Length;
                    foreach(var item in results)
                        if(item!=null && items.Count<CandidateLimit) items.Add(item);
                    if (inspected==batch.Length || clock.ElapsedMilliseconds - lastReport >= 135)
                    {
                        lastReport = clock.ElapsedMilliseconds;
                        progress?.Report(new(inspected, items.Count, skipped, clock.Elapsed));
                    }
                    if (items.Count != CandidateLimit) continue;
                    limit = true;
                    break;
                }
                if (limit) break;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        return new(items, new(inspected, items.Count, skipped, clock.Elapsed), cancellation.IsCancellationRequested, limit);
    }

    private static Candidate? InspectExtra(string path,ScanRoot root,CancellationToken token)
    {
        try
        {
            if(!SearchAccess.Safe(path) || !LocalPaths.IsLocal(path)) return null;
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            long length=input.Length;
            var modified=File.GetLastWriteTimeUtc(input.SafeFileHandle);
            if(length is 0 or >FileDna.HashLimit) return null;
            Span<byte> sample=stackalloc byte[4096];
            sample=sample[..input.ReadAtLeast(sample,sample.Length,false)];
            string? extension=sample.StartsWith(new byte[]{137,80,78,71,13,10,26,10})?".png":
                sample.StartsWith(new byte[]{255,216,255})?".jpg":sample.StartsWith("GIF8"u8)?".gif":
                sample.StartsWith("BM"u8) && length>=54?".bmp":
                sample.StartsWith("PK\x03\x04"u8) && FormatInspector.BoundCentralDirectory(input)?".zip":
                sample.StartsWith(new byte[]{55,122,188,175,39,28}) ? ".7z" : null;
            if(extension==null && !sample.Contains((byte)0))
            {
                string text=new System.Text.UTF8Encoding(false,true).GetString(sample);
                if(text.TrimStart().StartsWith('0') && text.Contains("SECTION") && text.Contains("HEADER")) extension=".dxf";
                else if(text.TrimStart().StartsWith('0') && text.Contains("SECTION") && text.Contains("ENTITIES")) extension=".dxf";
                else if(!text.Any(c=>char.IsControl(c) && !char.IsWhiteSpace(c))) extension=".txt";
            }
            if(extension==null) return null;
            string digest=Hash(input,token);
            if(length!=input.Length || modified!=File.GetLastWriteTimeUtc(input.SafeFileHandle)) return null;
            var format=new Classification(extension==".dxf"?DocumentKind.AutoCad:DocumentKind.Unknown,
                RecoveryStatus.Partial,extension,"Signature ou extrait UTF-8 · contrôle partiel / partial check");
            return new(path,path,length,modified,File.GetCreationTimeUtc(path),format,root.Label,digest,FormatInspector.IsBackupName(path));
        }
        catch(Exception ex) when(LocalPaths.IsIo(ex) || ex is ArgumentException or InvalidDataException) {return null;}
    }

    internal static IEnumerable<string> EnumerateFiles(ScanRoot root, string[] exclusions, string[] otherRoots,
        Action onSkipped, CancellationToken cancellation)
    {
        if (!Try(() => LocalPaths.SafeExisting(root.Path), out bool safe) || !safe)
        {
            onSkipped();
            yield break;
        }
        foreach (var file in Walk(root.Path, 0)) yield return file;

        IEnumerable<string> Walk(string directory, int depth)
        {
            cancellation.ThrowIfCancellationRequested();
            if (depth > 96 || exclusions.Any(path => LocalPaths.Within(directory, path)) ||
                (depth > 0 && otherRoots.Any(path => LocalPaths.Comparer.Equals(directory, path)))) yield break;
            if (!Try(() => Directory.EnumerateFileSystemEntries(directory).GetEnumerator(), out var iterator))
            {
                onSkipped();
                yield break;
            }
            using (iterator)
            {
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!Try(iterator.MoveNext, out bool more))
                    {
                        onSkipped();
                        yield break;
                    }
                    if (!more) yield break;
                    string path = iterator.Current;
                    if (!Try(() => File.GetAttributes(path), out var attributes))
                    {
                        onSkipped();
                        continue;
                    }
                    if (!LocalPaths.SafeAttributes(attributes) ||
                        exclusions.Any(excluded => LocalPaths.Within(path, excluded))) continue;
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        if (!root.Recursive || IsSystemFolder(directory, path) ||
                            Path.GetFileName(path).Equals(Vault.DirectoryName, StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (var item in Walk(path, depth + 1)) yield return item;
                    }
                    else
                    {
                        yield return path;
                    }
                }
            }
        }
    }

    public Candidate? InspectRecycle(Evidence row,CancellationToken token)
    {
        if(row.Source is not ("Recycle Bin" or "Corbeille") || row.Current is not {Folder:false} file ||
            !SearchAccess.Readable(file) || !LocalPaths.IsLocal(file.Path) || !Path.IsPathFullyQualified(row.Path) ||
            row.Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0) return null;
        return Inspect(file.Path,new(Path.GetDirectoryName(file.Path)!,row.Source),true,token,false);
    }

    internal Candidate? Inspect(string file, ScanRoot root, bool hash, CancellationToken token, bool backupsOnly,
        Action? onSkipped = null)
    {
        string name = Path.GetFileName(file);
        if (name.StartsWith("~$", StringComparison.Ordinal) || name.StartsWith(".recoverdesk-", StringComparison.OrdinalIgnoreCase))
            return null;
        string extension = Path.GetExtension(name);
        var expected = FormatInspector.ExpectedKind(extension);
        bool backup = FormatInspector.IsBackupName(name) || root.IsRecoveryFolder || expected == DocumentKind.Unknown;
        if (!backup && backupsOnly) return null;

        FileInfo info = new(file);
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var format = inspector.Inspect(stream, name, root);
            if (format is null) return null;
            if (backup && FormatInspector.IsBackupName(name) && format.Kind == DocumentKind.Unknown &&
                format.Status == RecoveryStatus.Suspect && !root.IsRecoveryFolder) return null;
            long length = stream.Length;
            DateTime modified = info.LastWriteTimeUtc;
            string? digest = hash && format.Status != RecoveryStatus.Suspect ? Hash(stream, token) : null;
            if (length != stream.Length || modified != File.GetLastWriteTimeUtc(file))
            {
                format = FormatInspector.Suspect(format.Kind, "Le fichier est en cours d’écriture. Relancez l’analyse.");
                digest = null;
            }
            return new(file, file, length, modified, info.CreationTimeUtc,
                format, root.Label, digest, backup);
        }
        catch (Exception error) when (LocalPaths.IsIo(error))
        {
            onSkipped?.Invoke();
            if (expected == DocumentKind.Unknown) return null;
            try
            {
                return new(file, file, info.Length, info.LastWriteTimeUtc, info.CreationTimeUtc,
                    FormatInspector.Suspect(expected, "Le fichier est verrouillé ou inaccessible. Relancez l’analyse après sa fermeture."),
                    root.Label, null, backup);
            }
            catch (Exception metadataError) when (LocalPaths.IsIo(metadataError)) { return null; }
        }
    }

    internal static string Hash(Stream stream, CancellationToken cancellation)
    {
        stream.Position = 0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(65536);
        int used=0;
        try
        {
            while(true)
            {
                cancellation.ThrowIfCancellationRequested();
                int n=stream.Read(buffer,0,buffer.Length);
                if(n==0) return Convert.ToHexString(hash.GetHashAndReset());
                used=Math.Max(used,n);
                hash.AppendData(buffer,0,n);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer.AsSpan(0,used));
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    internal static bool Try<T>(Func<T> action, out T result)
    {
        try { result = action(); return true; }
        catch (Exception error) when (LocalPaths.IsIo(error)) { result = default!; return false; }
    }

    private static bool IsSystemFolder(string parent, string path)
    {
        if (!LocalPaths.Comparer.Equals(parent, Path.GetPathRoot(parent))) return false;
        var name = Path.GetFileName(path);
        return new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "System Volume Information",
            "$Recycle.Bin", "Recovery", "PerfLogs", "$WinREAgent" }.Contains(name, LocalPaths.Comparer);
    }
}
