using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RecoverDesk.Core;

internal sealed record VaultRecord(string Id, string Origin, long Length, DateTime ModifiedUtc, DateTime CreatedUtc,
    DateTime SavedUtc, Classification Format, string Hash, bool Imported = false);
public sealed record VaultSnapshot(IReadOnlyList<Candidate> Candidates, long Bytes);
public enum VaultCapture { Saved, Duplicate, TooLarge }
public sealed record VaultStatus(int Generation, bool Legacy, DateTime? LastCheck, int Invalid,
    DateTime? Migration, bool Complete);
public sealed record MigrationResult(int Total, int Verified, int Copied);

public sealed class Vault(string path)
{
    public const string DirectoryName = "RecoverDesk-Vault";
    public const string EncryptedName = DirectoryName + ".v2";
    public string EncryptedPath { get; } = path + ".v2";
    public const string BackupName = DirectoryName + ".pre-migration";
    public string BackupPath => Path.Combine(Path.GetDirectoryName(path)!,BackupName);
    public static bool IsFolder(string name) => LocalPaths.Comparer.Equals(name, DirectoryName) ||
        LocalPaths.Comparer.Equals(name, EncryptedName) || LocalPaths.Comparer.Equals(name, BackupName);
    public static bool ContainsVault(string path) => path.Split('\\','/').Any(IsFolder);
    private const int MaxRecords = 50_000;
    private const string Marker = ".recoverdesk-vault-v1";
    private const string ItemSuffix = ".rdvault";
    private const string Audit = "integrity.txt", Report = "migration.txt";
    // Settings and Smart Shield can have different Vault instances in one desktop session.
    private static readonly object Gate = new();
    private Dictionary<string, Stored>? _known;
    private static long _revision;
    private long _seen;
    private string? _ringId;
    private bool _unreadable;
    private void RequireHealthyRing()
    {
        if (_unreadable) throw new IOException("Manifestes illisibles. Vérifiez le coffre et ses clés. / Unreadable records. Check vault and key backup.");
    }

    internal long KnownUsage { get { lock (Gate) return _known?.Values.Sum(item => item.Bytes) ?? 0; } }
    private VaultKeys? Keys(bool create)
    {
        if (!LocalPaths.IsLocal(path) || !LocalPaths.Comparer.Equals(Path.GetFileName(path),DirectoryName) ||
            ContainsVault(Path.GetDirectoryName(path)!)) throw new IOException("Vault path / chemin du coffre");
        return VaultKeys.Open(EncryptedPath,create);
    }

    public VaultSnapshot Snapshot(CancellationToken token = default)
    {
        lock (Gate)
        {
            using var keys = Keys(false);
            Refresh(keys,token);
            var all = new Dictionary<string,Stored>(_known!);
            foreach (var old in Legacy(token,false)) all.TryAdd(old.Record.Id,old);
            return new(all.Values.Select(item => item.AsCandidate()).ToArray(), KnownUsage);
        }
    }

    public VaultStatus Status()
    {
        lock (Gate)
        {
            using var keys = Keys(false);
            var check = Last(Audit);
            var migration = Last(Report);
            return new(keys?.Generation ?? 0,Directory.Exists(path),check.When,check.Bad,migration.When,migration.Bad == 0);
        }
    }

    private (DateTime? When,int Bad) Last(string name)
    {
        var file = Path.Combine(EncryptedPath,name);
        if (!File.Exists(file) || !LocalPaths.SafeExisting(file)) return (null,-1);
        using var input = LocalPaths.OpenStable(file);
        if (input.Length > 512) return (null,-1);
        using var reader = new StreamReader(input);
        var parts = reader.ReadToEnd().Split(' ');
        if (parts.Length != 6 || parts[0] != "CHRV2" || !DateTime.TryParseExact(parts[1],"O",null,
            System.Globalization.DateTimeStyles.RoundtripKind,out var time) || !int.TryParse(parts[5],out int bad))
            throw new IOException("Invalid vault report");
        return (time,bad);
    }

    // Aggregate local history for the UI only. Never use this report as proof of integrity.
    private void Log(string name, int verified, int bad)
    {
        _ = Last(name);
        VaultKeys.Atomic(EncryptedPath,name,Encoding.UTF8.GetBytes(
            $"CHRV2 {DateTime.UtcNow:O} verified {verified} incomplete {bad}"),true);
    }

    public void InitializeOrRotate()
    {
        Investigation.RequireWritable();
        lock (Gate)
        {
            using var current = Keys(false);
            if (current == null) { using var first = Keys(true); return; }
            foreach (string file in Items(EncryptedPath, default))
            {
                using var input = SafeInput(file);
                using var cipher = VaultCipher.Open(input,current,Path.GetFileNameWithoutExtension(file),out var record);
                cipher.Restore(input,Stream.Null,record,default);
            }
            current.Rotate(EncryptedPath);
        }
    }

    public (int Valid,int Invalid) Verify(CancellationToken token, bool saveResult = false)
    {
        lock (Gate)
        {
            using var keys = Keys(false);
            int good=0,bad=0;
            if (keys != null)
            {
                foreach (var file in Items(EncryptedPath,token))
                {
                    try
                    {
                        using var input = SafeInput(file);
                        using var cipher = VaultCipher.Open(input,keys,Path.GetFileNameWithoutExtension(file),out var record);
                        cipher.Restore(input,Stream.Null,record,token);
                        good++;
                    }
                    catch (Exception e) when (LocalPaths.IsIo(e)) { bad++; }
                }
            }
            foreach (var entry in Legacy(token,true,()=>bad++))
            {
                try
                {
                    using var input = SafeInput(entry.Path);
                    VerifiedTransfer.Verify(input,entry.DataOffset,entry.Record.Length,entry.Record.Hash,token);
                    good++;
                }
                catch (Exception e) when (LocalPaths.IsIo(e)) { bad++; }
            }
            if (saveResult && keys != null) Log(Audit,good,bad);
            return (good,bad);
        }
    }

    // A separate envelope and key ring. Neither the first attempt nor a retry
    // may commit an import until every source has a verified recovery copy.
    private void BackupLegacy(Stored[] entries, VaultKeys live, CancellationToken token)
    {
        if (entries.Length == 0) return;
        using var backup = VaultKeys.Open(BackupPath,true)!;
        if (CryptographicOperations.FixedTimeEquals(live.Get(1),backup.Get(1)))
            throw new IOException("Independent key required / clé indépendante requise");
        foreach (var old in entries)
        {
            token.ThrowIfCancellationRequested();
            using var source = SafeInput(old.Path);
            var record = old.Record with { Imported = true };
            VerifiedTransfer.Verify(source,old.DataOffset,record.Length,record.Hash,token);
            string target = Path.Combine(BackupPath,record.Id+ItemSuffix);
            if (!File.Exists(target))
            {
                source.Position = old.DataOffset;
                Store(source,record,backup,long.MaxValue,token,BackupPath);
            }
            Check(target,record,backup,token);
        }
    }

    // No destructive switch. Existing IDs are the restart journal, rechecked on every run.
    public MigrationResult Migrate(CancellationToken token, IProgress<int>? progress = null)
    {
        Investigation.RequireWritable();
        lock (Gate)
        {
            token.ThrowIfCancellationRequested();
            using var keys = Keys(true)!;
            int verified = 0, copied = 0, total = 0;
            bool complete = false;
            try
            {
                var source = Legacy(token,true).ToArray();
                total = source.Length;
                Refresh(keys,token);
                RequireHealthyRing();
                BackupLegacy(source,keys,token);
                if (_known!.Keys.Union(source.Select(e=>e.Record.Id)).Count() > MaxRecords)
                    throw new IOException("Vault entry limit");
                foreach (Stored entry in source)
                {
                    token.ThrowIfCancellationRequested();
                    using var input = SafeInput(entry.Path);
                    var record = entry.Record with { Imported = true };
                    VerifiedTransfer.Verify(input,entry.DataOffset,record.Length,record.Hash,token);
                    var target = FileName(record.Id);
                    if (!File.Exists(target))
                    {
                        input.Position = entry.DataOffset;
                        Store(input,record,keys,long.MaxValue,token);
                        copied++;
                    }
                    Check(target,record,keys,token);
                    verified++;
                    progress?.Report(verified);
                }
                complete = true;
                return new(total,verified,copied);
            }
            finally { Log(Report,verified,complete ? 0 : Math.Max(1,total-verified)); }
        }
    }

    public long Maintain(Settings settings, DateTime now, CancellationToken token = default)
    {
        Investigation.RequireWritable();
        lock (Gate)
        {
            using var keys = Keys(false);
            if (keys == null) return 0;
            Refresh(keys,token);
            RequireHealthyRing();
            Trim(settings,now,token,keys);
            return KnownUsage;
        }
    }

    public VaultCapture Preserve(Candidate item, Settings settings, DateTime now, CancellationToken token)
    {
        Investigation.RequireWritable();
        if (item.InVault || !item.IsBackup || !(item.Format.CanCopy || item.Format.Status == RecoveryStatus.Native) ||
            item.Sha256 is null || ContainsVault(item.SourcePath)) throw new InvalidOperationException("Invalid backup");
        lock (Gate)
        {
            token.ThrowIfCancellationRequested();
            using var keys = Keys(true)!;
            if (_known == null || _revision != _seen || keys.Identity != _ringId) Refresh(keys,token);
            RequireHealthyRing();
            if (_known!.Count >= MaxRecords && _known.Values.All(v=>v.Record.Imported))
                throw new IOException("Vault entry limit");
            foreach (var stored in _known!.Values.Where(s=>LocalPaths.Comparer.Equals(s.Record.Origin,item.Origin)
                && s.Record.Hash==item.Sha256))
            {
                try
                {
                    Check(stored.Path,stored.Record,keys,token);
                    return VaultCapture.Duplicate;
                }
                catch(Exception e) when(LocalPaths.IsIo(e)) { /* Preserve a fresh copy. */ }
            }
            var record = new VaultRecord(Guid.NewGuid().ToString("N"),item.Origin,item.Length,
                item.ModifiedUtc,item.CreatedUtc,now,item.Format,item.Sha256);
            using var input = SafeInput(item.SourcePath);
            if (input.Length != item.Length || File.GetLastWriteTimeUtc(input.SafeFileHandle) != item.ModifiedUtc)
                throw new IOException("Source changed / source modifiée");
            if (!Store(input,record,keys,Limit(settings),token)) return VaultCapture.TooLarge;
            Trim(settings,now,CancellationToken.None,keys,record.Id);
            return VaultCapture.Saved;
        }
    }

    private string FileName(string id) => Path.Combine(EncryptedPath,id+ItemSuffix);
    private static FileStream SafeInput(string file)
    {
        if (!LocalPaths.SafeExisting(file)) throw new IOException("Unsafe path");
        return LocalPaths.OpenStable(file);
    }

    private bool Store(Stream input, VaultRecord record, VaultKeys keys, long limit, CancellationToken token, string? backup = null)
    {
        var metadata = JsonSerializer.SerializeToUtf8Bytes(record,CoreJson.Default.VaultRecord);
        var stage = Path.Combine(backup ?? EncryptedPath,Guid.NewGuid().ToString("N")+".rdstage");
        bool created = false;
        try
        {
            long bytes = VaultCipher.StoredLength(record.Length,metadata.Length);
            if (bytes > limit) return false;
            using (var output = LocalPaths.PrivateFile(stage))
            {
                created = true;
                VaultCipher.Write(input,output,keys,metadata,record,token);
            }
            Check(stage,record,keys,token);
            token.ThrowIfCancellationRequested();
            var target = Path.Combine(backup ?? EncryptedPath,record.Id+ItemSuffix);
            File.Move(stage,target,false);
            created = false;
            if (backup!=null) return true;
            _known![record.Id] = new(record,target,VaultCipher.Header+metadata.Length+VaultCipher.Tag,bytes);
            _seen = ++_revision;
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(metadata);
            if (created) Scanner.Try(()=>{if (LocalPaths.SafeExisting(stage)) File.Delete(stage); return true;},out _);
        }
    }

    private static void Check(string file, VaultRecord expected, VaultKeys keys, CancellationToken token)
    {
        using var input = SafeInput(file);
        using var cipher = VaultCipher.Open(input,keys,expected.Id,out var record);
        if (record != expected) throw new IOException("Manifest mismatch / manifeste différent");
        cipher.Restore(input,Stream.Null,record,token);
    }

    internal static VaultCipher OpenEntry(Candidate item, FileStream input, out VaultRecord record)
    {
        string folder = Path.GetDirectoryName(item.SourcePath)!;
        using var keys = VaultKeys.Open(folder,false) ?? throw new IOException("Key missing / clé absente");
        var cipher = VaultCipher.Open(input,keys,Path.GetFileNameWithoutExtension(item.SourcePath),out record);
        if (new Stored(record,item.SourcePath,input.Position,input.Length).AsCandidate() != item)
        {
            cipher.Dispose();
            throw new IOException("Vault entry changed / version modifiée");
        }
        return cipher;
    }

    private static IEnumerable<string> Items(string folder, CancellationToken token)
    {
        int count = 0;
        foreach (var file in Directory.EnumerateFiles(folder,"*"+ItemSuffix))
        {
            token.ThrowIfCancellationRequested();
            if (++count > MaxRecords+256) throw new IOException("Vault entry limit");
            yield return file;
        }
    }

    private void Refresh(VaultKeys? keys, CancellationToken token)
    {
        var records = new Dictionary<string,Stored>(StringComparer.OrdinalIgnoreCase);
        bool unreadable = false;
        if (keys != null)
            foreach (var file in Items(EncryptedPath,token))
            {
                if (TryRead(file,keys) is {} item) records.Add(item.Record.Id,item);
                else unreadable = true;
            }
        _unreadable = unreadable && Directory.EnumerateFiles(EncryptedPath,"*"+ItemSuffix).Any(file => !records.ContainsKey(Path.GetFileNameWithoutExtension(file)) && IsEnvelope(file));
        _ringId = keys?.Identity;
        if (_unreadable && records.Count==0)
            throw new IOException("Aucune clé valide ou coffre altéré / No readable entries. Check keys and integrity.");
        _known = records;
        _seen = _revision;
    }

    private static bool IsEnvelope(string path)
    {
        using var input = SafeInput(path);
        Span<byte> header = stackalloc byte[8];
        return input.Length >= 8 && input.Read(header) == 8 && header.SequenceEqual("CHRVLT02"u8);
    }

    private static Stored? TryRead(string file, VaultKeys keys)
    {
        string id = Path.GetFileNameWithoutExtension(file);
        if (!Guid.TryParseExact(id,"N",out _)) return null;
        try
        {
            using var input = SafeInput(file);
            using var cipher = VaultCipher.Open(input,keys,id,out var record);
            return new(record,file,input.Position,input.Length);
        }
        catch (Exception error) when (LocalPaths.IsIo(error)) { return null; }
    }

    // Strictly read-only v1 compatibility. No v1 writer, stage cleanup or retention.
    private IEnumerable<Stored> Legacy(CancellationToken token, bool strict, Action? invalid = null)
    {
        if (!Directory.Exists(path)) yield break;
        if (!LocalPaths.SafeExisting(path)) throw new IOException("Unsafe legacy vault");
        if (!Directory.EnumerateFileSystemEntries(path).Any()) yield break;
        using var marker = SafeInput(Path.Combine(path,Marker));
        if (marker.Length != 32) throw new IOException("Invalid legacy vault");
        var key = new byte[32];
        marker.ReadExactly(key);
        try
        {
            foreach (var file in Items(path,token))
            {
                if (ReadLegacy(file,key) is {} item) yield return item;
                else if (invalid != null) invalid();
                else if (strict) throw new IOException("Invalid legacy manifest / manifeste historique invalide");
            }
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static Stored? ReadLegacy(string file, byte[] key)
    {
        string id = Path.GetFileNameWithoutExtension(file);
        if (!Guid.TryParseExact(id,"N",out _)) return null;
        try
        {
            using var input = SafeInput(file);
            Span<byte> header = stackalloc byte[36];
            input.ReadExactly(header);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length is < 1 or > 131072 || input.Length <= 36+length) return null;
            byte[] data = new byte[length];
            input.ReadExactly(data);
            if (!CryptographicOperations.FixedTimeEquals(header[4..],HMACSHA256.HashData(key,data))) return null;
            var record = JsonSerializer.Deserialize(data,CoreJson.Default.VaultRecord);
            if (record == null || record.Id != id || record.Length != input.Length-input.Position ||
                record.Hash is not {Length:64} || record.Format == null || string.IsNullOrEmpty(record.Origin) ||
                !Path.IsPathFullyQualified(record.Origin) || record.SavedUtc.Kind != DateTimeKind.Utc) return null;
            return new(record,file,input.Position,input.Length);
        }
        catch (Exception e) when (LocalPaths.IsIo(e) || e is JsonException) { return null; }
    }

    private void Trim(Settings settings, DateTime now, CancellationToken token, VaultKeys keys, string? keepId = null)
    {
        var records = _known!;
        // Pin imports even when the owner takes the v1 folder offline.
        var eligible = records.Values.Where(v=> !v.Record.Imported)
            .OrderBy(v=>v.Record.SavedUtc).ToArray();
        long size = eligible.Sum(item=>item.Bytes);
        int count = records.Count;
        var cutoff = now.AddDays(-settings.RetentionDays);
        foreach (var item in eligible)
        {
            token.ThrowIfCancellationRequested();
            if (item.Record.Id == keepId) continue;
            if (item.Record.SavedUtc >= cutoff && size <= Limit(settings) && count <= MaxRecords) break;
            if (TryRead(item.Path,keys) is not {} current || current.Record != item.Record) continue;
            File.Delete(item.Path);
            _seen = ++_revision;
            records.Remove(item.Record.Id);
            size -= item.Bytes;
            count--;
        }
        if (size > Limit(settings) || count > MaxRecords) throw new IOException("Vault quota / quota du coffre");
    }

    private static long Limit(Settings settings) => (long)settings.MaximumMiB * 1024 * 1024;
    private sealed record Stored(VaultRecord Record, string Path, long DataOffset, long Bytes)
    {
        public Candidate AsCandidate() => new(Record.Origin,Path,Record.Length,Record.ModifiedUtc,Record.CreatedUtc,
            Record.Format,"Coffre local",Record.Hash,true,DataOffset,Record.SavedUtc);
    }
}
