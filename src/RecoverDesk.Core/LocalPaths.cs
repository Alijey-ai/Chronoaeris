using System.Security.AccessControl;
using System.Security.Principal;

namespace RecoverDesk.Core;

public static class LocalPaths
{
    private const FileAttributes Unsafe = FileAttributes.ReparsePoint | FileAttributes.Offline |
        (FileAttributes)0x00400000 | (FileAttributes)0x00040000 | FileAttributes.Device;
    public static StringComparer Comparer { get; } = StringComparer.OrdinalIgnoreCase;
    public static string StateDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RecoverDesk");

    public static bool IsLocal(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        var root = Path.GetPathRoot(path);
        return root is { Length: 3 } && root[1] == ':' &&
            new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;
    }

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim())));

    public static bool Within(string path, string parent) =>
        Comparer.Equals(path, parent) ||
        path.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    internal static bool SafeAttributes(FileAttributes attributes) => (attributes & Unsafe) == 0;
    internal static bool IsIo(Exception error) =>
        error is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;

    public static bool SafeExisting(string path)
    {
        if (!IsLocal(path)) return false;
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (!SafeAttributes(File.GetAttributes(current)))
                return false;
        return true;
    }

    public static void CreateSafeDirectory(string path)
    {
        if (!IsLocal(path)) throw new IOException("Choisissez un emplacement sur un lecteur local.");
        string? ancestor = path;
        while (ancestor is not null && !Directory.Exists(ancestor))
            ancestor = Path.GetDirectoryName(ancestor);
        if (ancestor is null || !SafeExisting(ancestor))
            throw new IOException("Le dossier est inaccessible, hors connexion ou redirigé.");
        Directory.CreateDirectory(path);
        if (!SafeExisting(path)) throw new IOException("Le dossier est inaccessible ou redirigé.");
    }

    // Only the newly created file gets a private ACL. Never change an existing profile or parent.
    internal static FileStream PrivateFile(string path)
    {
        Investigation.RequireWritable();
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new FileSecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(identity.User!,FileSystemRights.FullControl,AccessControlType.Allow));
        return new FileInfo(path).Create(FileMode.CreateNew,FileSystemRights.FullControl,FileShare.None,65536,
            FileOptions.None,acl);
    }

    internal static FileStream OpenStable(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.None);
}
