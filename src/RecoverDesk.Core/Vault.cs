using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RecoverDesk.Core;

internal sealed record VaultRecord(string Id, string Origin, long Length, DateTime ModifiedUtc, DateTime CreatedUtc,
    DateTime SavedUtc, Classification Format, string Hash);
public sealed record VaultSnapshot(IReadOnlyList<Candidate> Candidates, long Bytes);
public enum VaultCapture { Saved, Duplicate, TooLarge }

public sealed class Vault(string path)
{
    public const string DirectoryName = "RecoverDesk-Vault";
    private const int MaxHeader = 128 * 1024;
    private const int MaxRecords = 50_000;
    private const string Marker = ".recoverdesk-vault-v1";
    private const string ItemSuffix = ".rdvault";
    private const string StageSuffix = ".rdstage";
    private readonly object _gate = new();
    private byte[]? _key;
    private Dictionary<string, Stored>? _known;

    internal long KnownUsage { get { lock (_gate) return _known?.Values.Sum(item => item.Bytes) ?? 0; } }

    public VaultSnapshot Snapshot(CancellationToken token = default)
    {
        lock (_gate)
        {
            if (!Open(create: false)) return new([], 0);
            Refresh(token);
            return new(_known!.Values.Select(item => item.AsCandidate()).ToArray(),
                _known.Values.Sum(item => item.Bytes));
        }
    }

    public (int Valid,int Invalid) Verify(CancellationToken token)
    {
        lock(_gate)
        {
            if(!Open(false)) return (0,0);
            int good=0,bad=0;
            foreach(string file in Directory.EnumerateFiles(path,"*"+ItemSuffix))
            {
                token.ThrowIfCancellationRequested();
                if(good+bad>MaxRecords+256) throw new IOException("Limite du coffre");
                if(TryRead(file) is not {} entry) {bad++;continue;}
                try
                {
                    using var input=LocalPaths.OpenStable(file);
                    VerifiedTransfer.Verify(input,entry.DataOffset,entry.Record.Length,entry.Record.Hash,token);
                    good++;
                }
                catch(Exception e) when(LocalPaths.IsIo(e)) {bad++;}
            }
            return (good,bad);
        }
    }

    public long Maintain(Settings settings, DateTime now, CancellationToken token = default)
    {
        Investigation.RequireWritable();
        lock (_gate)
        {
            if (!Open(create: false)) return 0;
            Refresh(token);
            foreach (var file in Directory.EnumerateFiles(path, "*" + StageSuffix))
            {
                token.ThrowIfCancellationRequested();
                var name = Path.GetFileNameWithoutExtension(file);
                if (ValidStage(name) && LocalPaths.SafeExisting(file) &&
                    File.GetLastWriteTimeUtc(file) < now.AddHours(-24))
                    File.Delete(file);
            }
            Trim(settings, now, token);
            return _known!.Values.Sum(item => item.Bytes);
        }
    }

    public VaultCapture Preserve(Candidate item, Settings settings, DateTime now, CancellationToken token)
    {
        Investigation.RequireWritable();
        if (item.InVault || !item.IsBackup || !(item.Format.CanCopy || item.Format.Status == RecoveryStatus.Native) ||
            item.Sha256 is null) throw new InvalidOperationException("Cette sauvegarde ne peut pas être préservée.");
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            Open(create: true);
            if (_known is null) Refresh(token);
            foreach(var stored in _known!.Values.Where(s=>LocalPaths.Comparer.Equals(s.Record.Origin,item.Origin)
                && s.Record.Hash==item.Sha256))
            {
                token.ThrowIfCancellationRequested();
                if(TryRead(stored.Path) is not {} existing || existing.Record!=stored.Record) continue;
                try
                {
                    using var payload=LocalPaths.OpenStable(existing.Path);
                    VerifiedTransfer.Verify(payload,existing.DataOffset,item.Length,item.Sha256,token);
                    return VaultCapture.Duplicate;
                }
                catch(Exception e) when(LocalPaths.IsIo(e)) { /* Preserve a new copy if the old payload is damaged. */ }
            }

            var record = new VaultRecord(Guid.NewGuid().ToString("N"), item.Origin, item.Length,
                item.ModifiedUtc, item.CreatedUtc, now, item.Format, item.Sha256);
            byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(record, CoreJson.Default.VaultRecord);
            long dataOffset = 36 + metadata.Length;
            long bytes = dataOffset + item.Length;
            if (metadata.Length > MaxHeader || bytes > Limit(settings)) return VaultCapture.TooLarge;
            var staging = Path.Combine(path, record.Id + "-" + StageTag(record.Id) + StageSuffix);
            var finished = Path.Combine(path, record.Id + ItemSuffix);
            bool created = false;
            try
            {
                using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    created = true;
                    Span<byte> length = stackalloc byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(length, metadata.Length);
                    output.Write(length);
                    output.Write(HMACSHA256.HashData(_key!, metadata));
                    output.Write(metadata);
                    VerifiedTransfer.Write(item, output, token);
                    VerifiedTransfer.Verify(output, dataOffset, item.Length, item.Sha256, token);
                }
                if (!LocalPaths.SafeExisting(staging)) throw new IOException("Le dossier du coffre a changé.");
                token.ThrowIfCancellationRequested();
                // The new version is verified before replacing selected historical entries.
                File.Move(staging, finished, overwrite: false);
                created = false;
                _known.Add(record.Id, new(record, finished, dataOffset));
                try { Trim(settings, now, CancellationToken.None, keepId: record.Id); }
                catch (Exception error) when (LocalPaths.IsIo(error))
                {
                    if (TryRead(finished) is { } current && current.Record == record)
                    {
                        File.Delete(finished);
                        _known.Remove(record.Id);
                    }
                    throw;
                }
                return VaultCapture.Saved;
            }
            finally
            {
                if (created) Scanner.Try(() => { if (LocalPaths.SafeExisting(staging)) File.Delete(staging); return true; }, out _);
            }
        }
    }

    private bool Open(bool create)
    {
        if (!Directory.Exists(path))
        {
            if (!create) return false;
            LocalPaths.CreateSafeDirectory(path);
        }
        if (!LocalPaths.SafeExisting(path)) throw new IOException("Le coffre est inaccessible ou redirigé.");
        var marker = Path.Combine(path, Marker);
        if (!File.Exists(marker))
        {
            if (!create && !Directory.EnumerateFileSystemEntries(path).Any()) return false;
            if (Directory.EnumerateFileSystemEntries(path).Any())
                throw new IOException("Le dossier du coffre contient déjà des fichiers et ne peut pas être utilisé.");
            byte[] key = RandomNumberGenerator.GetBytes(32);
            using var output = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(key);
            output.Flush(flushToDisk: true);
            _key = key;
            return true;
        }
        if (!LocalPaths.SafeExisting(marker)) throw new IOException("L’identifiant du coffre est redirigé.");
        using var stream = LocalPaths.OpenStable(marker);
        if (stream.Length != 32) throw new IOException("L’identifiant du coffre est invalide.");
        byte[] current = new byte[32];
        stream.ReadExactly(current);
        if (_key is not null && !CryptographicOperations.FixedTimeEquals(current, _key)) _known = null;
        _key = current;
        return true;
    }

    private void Refresh(CancellationToken token)
    {
        var records = new Dictionary<string, Stored>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(path, "*" + ItemSuffix))
        {
            token.ThrowIfCancellationRequested();
            if (TryRead(file) is { } item) records.TryAdd(item.Record.Id, item);
            if (records.Count > MaxRecords + 256) throw new IOException("Le coffre contient trop de versions pour être indexé.");
        }
        _known = records;
    }

    private Stored? TryRead(string file)
    {
        string id = Path.GetFileNameWithoutExtension(file);
        if (!Guid.TryParseExact(id, "N", out _) || !Scanner.Try(() => LocalPaths.SafeExisting(file), out bool safe) || !safe)
            return null;
        try
        {
            using var input = LocalPaths.OpenStable(file);
            Span<byte> fixedHeader = stackalloc byte[36];
            input.ReadExactly(fixedHeader);
            int length = BinaryPrimitives.ReadInt32LittleEndian(fixedHeader);
            if (length is < 1 or > MaxHeader || input.Length <= 36 + length) return null;
            byte[] data = new byte[length];
            input.ReadExactly(data);
            if (!CryptographicOperations.FixedTimeEquals(fixedHeader[4..], HMACSHA256.HashData(_key!, data))) return null;
            var record = JsonSerializer.Deserialize(data, CoreJson.Default.VaultRecord);
            if (record is null || record.Id != id || record.Length != input.Length - input.Position ||
                record.Hash is not { Length: 64 } || record.Format is null ||
                !Path.IsPathFullyQualified(record.Origin) || record.SavedUtc.Kind != DateTimeKind.Utc)
                return null;
            return new(record, file, input.Position);
        }
        catch (Exception error) when (LocalPaths.IsIo(error) || error is JsonException) { return null; }
    }

    private void Trim(Settings settings, DateTime now, CancellationToken token, string? keepId = null)
    {
        var records = _known!;
        long size = records.Values.Sum(item => item.Bytes);
        var cutoff = now.AddDays(-settings.RetentionDays);
        foreach (var item in records.Values.OrderBy(item => item.Record.SavedUtc).ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (item.Record.Id == keepId) continue;
            if (item.Record.SavedUtc >= cutoff && size <= Limit(settings) && records.Count <= MaxRecords) break;
            if (TryRead(item.Path) is not { } current || current.Record != item.Record) continue;
            File.Delete(item.Path);
            records.Remove(item.Record.Id);
            size -= item.Bytes;
        }
        if (size > Limit(settings) || records.Count > MaxRecords)
            throw new IOException("Le quota du coffre est dépassé et certaines versions sont inaccessibles.");
    }

    private string StageTag(string id) =>
        Convert.ToHexString(HMACSHA256.HashData(_key!, Encoding.ASCII.GetBytes(id)).AsSpan(0, 16));

    private bool ValidStage(string name) =>
        name.Length == 65 && name[32] == '-' && Guid.TryParseExact(name[..32], "N", out _) &&
        string.Equals(name[33..], StageTag(name[..32]), StringComparison.Ordinal);

    private static long Limit(Settings settings) => (long)settings.MaximumMiB * 1024 * 1024;
    private sealed record Stored(VaultRecord Record, string Path, long DataOffset)
    {
        public long Bytes => DataOffset + Record.Length;
        public Candidate AsCandidate() => new(Record.Origin, Path, Record.Length, Record.ModifiedUtc, Record.CreatedUtc,
            Record.Format, "Coffre local", Record.Hash, true, DataOffset, Record.SavedUtc);
    }
}
