using Microsoft.Win32;

namespace RecoverDesk.Core;

public sealed class Discovery
{
    public ScanRoot[] QuickRoots()
    {
        var roots = new List<ScanRoot>();
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Add(Path.Combine(local, "Microsoft", "Office", "UnsavedFiles"), "Office · Non enregistrés");
        Add(Path.Combine(roaming, "Microsoft", "Word"), "Word · Récupération automatique", DocumentKind.Word);
        Add(Path.Combine(roaming, "Microsoft", "Excel"), "Excel · Récupération automatique", DocumentKind.Excel);

        Try(() =>
        {
            using var office = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Office");
            using var policy = Registry.CurrentUser.OpenSubKey(@"Software\Policies\Microsoft\Office");
            using var computerPolicy = Registry.LocalMachine.OpenSubKey(@"Software\Policies\Microsoft\Office");
            foreach (var baseKey in new[] { office, policy, computerPolicy })
            {
                if (baseKey is null) continue;
                foreach (var version in baseKey.GetSubKeyNames().Where(name => Version.TryParse(name, out _)))
                foreach (var (app, kind) in new[] { ("Word", DocumentKind.Word), ("Excel", DocumentKind.Excel) })
                {
                    using var options = baseKey.OpenSubKey($@"{version}\{app}\Options");
                    using var recovery = baseKey.OpenSubKey($@"{version}\{app}\Resiliency");
                    foreach (var key in new[] { options, recovery })
                    foreach (var value in new[] { "AutoRecoverPath", "AutoRecover File Location", "AutoRecoveryPath", "AUTORECOVER-PATH", "AUTORECOVER-PATH-WORD" })
                        Add(key?.GetValue(value) as string, app + " · Emplacement configuré", kind);
                }
            }
        });

        Try(() =>
        {
            using var cad = Registry.CurrentUser.OpenSubKey(@"Software\Autodesk\AutoCAD");
            if (cad is null) return;
            foreach (var version in cad.GetSubKeyNames())
            {
                using var release = cad.OpenSubKey(version);
                if (release is null) continue;
                foreach (var sku in release.GetSubKeyNames())
                {
                    using var profiles = release.OpenSubKey($@"{sku}\Profiles");
                    if (profiles is null) continue;
                    foreach (var profile in profiles.GetSubKeyNames())
                    {
                        using var editor = profiles.OpenSubKey($@"{profile}\Editor Configuration");
                        using var general = profiles.OpenSubKey($@"{profile}\General Configuration");
                        Add(editor?.GetValue("SaveFilePath") as string, "AutoCAD · Enregistrement automatique", DocumentKind.AutoCad);
                        foreach (var key in new[] { editor, general })
                            foreach (var name in new[] { "MoveBak", "BackupDirectory", "BackupFilePath" })
                                Add(key?.GetValue(name) as string, "AutoCAD · Sauvegardes", DocumentKind.AutoCad);
                    }
                    using var recent = release.OpenSubKey($@"{sku}\Recent File List");
                    foreach (var name in recent?.GetValueNames().Take(20) ?? [])
                    {
                        if (recent?.GetValue(name) is string file &&
                            Path.IsPathFullyQualified(file) && Path.GetExtension(file).Equals(".dwg", StringComparison.OrdinalIgnoreCase))
                            Add(Path.GetDirectoryName(file), "AutoCAD · Dessins récents", recursive: false);
                    }
                }
            }
        });

        foreach (var app in new[] { "Acrobat", "Acrobat Reader" })
        foreach (var adobeParent in new[] { roaming, local })
        {
            Try(() =>
            {
                var path = Path.Combine(adobeParent, "Adobe", app);
                if (!Directory.Exists(path) || !LocalPaths.SafeExisting(path)) return;
                foreach (var version in Directory.EnumerateDirectories(path).Take(32))
                    Add(Path.Combine(version, "AutoSave"), "Acrobat · Enregistrement automatique", DocumentKind.Pdf);
            });
        }
        Add(Path.GetTempPath(), "Fichiers temporaires");
        Add(Environment.GetEnvironmentVariable("TEMP"), "Fichiers temporaires");
        Add(Environment.GetEnvironmentVariable("TMP"), "Fichiers temporaires");
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), "Windows · Fichiers temporaires");
        return roots.OrderByDescending(root => root.Path.Length).ToArray();

        void Add(string? value, string label, DocumentKind context = DocumentKind.Unknown, bool recursive = true)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            Try(() =>
            {
                string expanded = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
                if (!Path.IsPathFullyQualified(expanded)) return;
                string path = LocalPaths.Normalize(expanded);
                if (!LocalPaths.IsLocal(path) || !Directory.Exists(path) || !LocalPaths.SafeExisting(path)) return;
                if (roots.Any(root => LocalPaths.Comparer.Equals(root.Path, path)))
                {
                    // A shared Temp is not evidence of an application-specific recovery file.
                    if (label.Contains("temporaires", StringComparison.Ordinal))
                        roots.RemoveAll(root => LocalPaths.Comparer.Equals(root.Path, path));
                    else
                        return;
                }
                bool recovery = !label.Contains("temporaires", StringComparison.Ordinal) && recursive;
                roots.Add(new(path, label, context, recovery, recursive));
            });
        }
    }

    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception error) when (LocalPaths.IsIo(error) || error is ArgumentException) { }
    }
}
