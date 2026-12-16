using System.Buffers;
using System.Security.Cryptography;

namespace RecoverDesk.Core;

public sealed class Recovery
{
    public string Copy(Candidate item, string destination, bool raw, CancellationToken cancellation)
    {
        Investigation.RequireWritable();
        if (!item.Format.CanCopy && !(raw && item.Format.Status == RecoveryStatus.Native))
            throw new InvalidOperationException("Utilisez l’application d’origine pour ce fichier.");
        destination = LocalPaths.Normalize(destination);
        if (LocalPaths.Within(destination, LocalPaths.StateDirectory))
            throw new IOException("Choisissez une destination hors du profil CHRONOAERIS / choose a folder outside CHRONOAERIS data.");
        if (item.InVault && LocalPaths.Within(destination, Path.GetDirectoryName(item.SourcePath)!))
            throw new IOException("Choisissez une destination en dehors du coffre.");
        for (string? directory = destination; directory is not null; directory = Path.GetDirectoryName(directory))
            if (Vault.IsFolder(Path.GetFileName(directory)))
                throw new IOException("Choisissez une destination en dehors du coffre.");

        LocalPaths.CreateSafeDirectory(destination);
        var extension = raw ? Path.GetExtension(item.Name) : item.Format.OutputExtension;
        if (extension==null || extension.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            extension.TrimEnd(' ','.')!=extension || extension.Contains('%'))
            throw new IOException("Extension non sûre / unsafe extension");
        var name = Path.GetFileNameWithoutExtension(item.Name);
        string temporary = Path.Combine(destination, ".recoverdesk-" + Guid.NewGuid().ToString("N") + ".part");
        bool created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                VerifiedTransfer.Write(item, output, cancellation);
                VerifiedTransfer.Verify(output, 0, item.Length, item.Sha256, cancellation);
            }
            if (!LocalPaths.SafeExisting(temporary)) throw new IOException("Le dossier de destination a changé.");
            File.SetCreationTimeUtc(temporary, item.CreatedUtc);
            File.SetLastWriteTimeUtc(temporary, item.ModifiedUtc);

            for (int index = 0; index < 10000; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                string suffix = index == 0 ? "" : $" ({index})";
                int maxName = 250 - suffix.Length - (extension?.Length ?? 0);
                if (maxName < 1) throw new IOException("L’extension est trop longue.");
                string stem = name[..Math.Min(name.Length, maxName)].TrimEnd(' ', '.');
                if (stem.Length > 0 && char.IsHighSurrogate(stem[^1])) stem = stem[..^1];
                string target = Path.Combine(destination, (stem.Length == 0 ? "Document" : stem) + suffix + extension);
                if (File.Exists(target) || Directory.Exists(target)) continue;
                try
                {
                    File.Move(temporary, target, overwrite: false);
                    created = false;
                    return target;
                }
                catch (IOException error) when ((error.HResult & 0xFFFF) is 80 or 183 ||
                    File.Exists(target) || Directory.Exists(target)) { }
            }
            throw new IOException("Impossible de créer un nom de fichier disponible dans le dossier choisi.");
        }
        finally
        {
            if (created) Scanner.Try(() => { if (LocalPaths.SafeExisting(temporary)) File.Delete(temporary); return true; }, out _);
        }
    }
}

internal static class VerifiedTransfer
{
    public static void Write(Candidate item, FileStream output, CancellationToken token)
    {
        if (item.Sha256 is null || !LocalPaths.SafeExisting(item.SourcePath))
            throw new IOException("La source doit être vérifiable et disponible sur un lecteur local.");
        if (item.Encrypted)
        {
            using var encrypted = LocalPaths.OpenStable(item.SourcePath);
            using var reader = Vault.OpenEntry(item,encrypted,out var record);
            reader.Restore(encrypted,output,record,token);
            output.Flush(true);
            return;
        }
        if (!item.InVault)
        {
            // A writer already holding the file must finish before we read a copy.
            using var probe = LocalPaths.OpenStable(item.SourcePath);
        }
        using var source = new FileStream(item.SourcePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
        CheckSource(item, source);
        source.Position = item.DataOffset;
        Digest(source, output, item.Length, item.Sha256, token);
        CheckSource(item, source);
        output.Flush(flushToDisk: true);
    }

    public static void Verify(Stream output, long dataOffset, long size, string? expected, CancellationToken token)
    {
        if (output.Length - dataOffset != size) throw new IOException("La taille de la copie a changé.");
        output.Position = dataOffset;
        Digest(output, null, size, expected, token);
    }

    private static void CheckSource(Candidate item, FileStream source)
    {
        if (source.Length - item.DataOffset != item.Length ||
            (!item.InVault && File.GetLastWriteTimeUtc(item.SourcePath) != item.ModifiedUtc))
            throw new IOException("Le fichier source a changé. Relancez l’analyse avant de le copier.");
    }

    private static void Digest(Stream source, Stream? output, long length, string? expected, CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            long remaining = length;
            while (remaining > 0)
            {
                token.ThrowIfCancellationRequested();
                int count = source.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                if (count == 0) throw new EndOfStreamException("Le fichier est devenu incomplet.");
                hash.AppendData(buffer, 0, count);
                output?.Write(buffer, 0, count);
                remaining -= count;
            }
            if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()), expected, StringComparison.Ordinal))
                throw new IOException("L’empreinte de la copie ne correspond plus à celle de la sauvegarde.");
        }
        finally { ArrayPool<byte>.Shared.Return(buffer,clearArray:true); }
    }
}
