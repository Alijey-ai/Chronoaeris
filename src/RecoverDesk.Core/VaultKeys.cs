using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace RecoverDesk.Core;

// Key generations are append-only inside a single DPAPI envelope. A replaced ring
// can always decrypt previous generations. Never regenerate a missing ring over data.
internal sealed class VaultKeys : IDisposable
{
    internal const string Name = ".chronoaeris-v2.dpapi";
    private static ReadOnlySpan<byte> Context => "CHRONOAERIS/v2/keys"u8;
    private readonly byte[] _keys;
    public int Generation => _keys.Length / 32;
    public string Identity { get; }
    private VaultKeys(byte[] keys, string identity = "") { _keys = keys; Identity = identity; }
    public void Dispose() => CryptographicOperations.ZeroMemory(_keys);
    internal ReadOnlySpan<byte> Get(int generation)
    {
        if (generation < 1 || generation > Generation) throw Unavailable();
        return _keys.AsSpan((generation-1)*32, 32);
    }

    private static IOException Unavailable() =>
        new("Clé DPAPI indisponible. Restaurez le coffre complet avec le profil Windows original. / Missing or invalid key. Restore the complete vault with the original Windows profile.");

    public static VaultKeys? Open(string folder, bool create)
    {
        if (!Directory.Exists(folder))
        {
            if (!create) return null;
            Investigation.RequireWritable();
            LocalPaths.CreateSafeDirectory(folder);
        }
        if (!LocalPaths.SafeExisting(folder)) throw new IOException("Vault path / chemin du coffre");
        string file = Path.Combine(folder, Name);
        if (!File.Exists(file))
        {
            // An interrupted very first write can leave only uncommitted stages.
            if (Directory.EnumerateFileSystemEntries(folder).Any(p =>
                Path.GetExtension(p) != ".rdstage" || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(p),"N",out _) ||
                !LocalPaths.SafeExisting(p) || Directory.Exists(p))) throw Unavailable();
            if (!create) return null;
            Investigation.RequireWritable();
            using var identity = WindowsIdentity.GetCurrent();
            var rules = new DirectorySecurity();
            rules.SetAccessRuleProtection(true, false);
            rules.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(folder).SetAccessControl(rules);
            using var empty = new VaultKeys([]);
            empty.Rotate(folder);
        }
        if (!LocalPaths.SafeExisting(file)) throw Unavailable();
        using var input = LocalPaths.OpenStable(file);
        if (input.Length is < 32 or > 65536) throw Unavailable();
        byte[] envelope = new byte[input.Length];
        input.ReadExactly(envelope);
        try
        {
            byte[] keys = ProtectedData.Unprotect(envelope, Context.ToArray(), DataProtectionScope.CurrentUser);
            if (keys.Length is >= 32 and <= 32768 && keys.Length % 32 == 0) return new(keys,Convert.ToHexString(SHA256.HashData(envelope)));
            CryptographicOperations.ZeroMemory(keys);
        }
        catch (CryptographicException) { throw Unavailable(); }
        throw Unavailable();
    }

    public void Rotate(string folder)
    {
        Investigation.RequireWritable();
        if (Generation >= 1024) throw new IOException("Key limit / limite de clés");
        byte[] next = new byte[_keys.Length+32];
        try
        {
            _keys.CopyTo(next, 0);
            RandomNumberGenerator.Fill(next.AsSpan(_keys.Length));
            var wrapped = ProtectedData.Protect(next, Context.ToArray(), DataProtectionScope.CurrentUser);
            byte[] check = ProtectedData.Unprotect(wrapped, Context.ToArray(), DataProtectionScope.CurrentUser);
            try { if (!CryptographicOperations.FixedTimeEquals(next, check)) throw Unavailable(); }
            finally { CryptographicOperations.ZeroMemory(check); }
            Atomic(folder, Name, wrapped, Generation != 0);
        }
        finally { CryptographicOperations.ZeroMemory(next); }
    }

    internal static void Atomic(string folder, string name, byte[] bytes, bool replace)
    {
        Investigation.RequireWritable();
        var stage = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".rdstage");
        var target = Path.Combine(folder, name);
        bool owned = false;
        try
        {
            using (var output = LocalPaths.PrivateFile(stage))
            {
                owned = true;
                output.Write(bytes);
                output.Flush(true);
            }
            if (!LocalPaths.SafeExisting(stage) || (File.Exists(target) && !LocalPaths.SafeExisting(target)))
                throw new IOException("Unsafe vault path");
            File.Move(stage, target, replace);
            owned = false;
        }
        finally { if (owned) Scanner.Try(() => { if (LocalPaths.SafeExisting(stage)) File.Delete(stage); return true; }, out _); }
    }
}
