using System.Text.Json;
using System.Text.Json.Serialization;

namespace RecoverDesk.Core;

public sealed record Settings
{
    public string Destination { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "RecoverDesk - Fichiers récupérés");
    public string VaultParent { get; init; } = LocalPaths.StateDirectory;
    public string[] WatchFolders { get; init; } = [];
    public string[] WatchFiles { get; init; } = [];
    public bool ProjectDocuments { get; init; }
    public bool NotifyChanges { get; init; }
    public string[] Exclusions { get; init; } = [];
    public bool Protection { get; init; }
    public bool StartWithWindows { get; init; }
    public int RetentionDays { get; init; } = 30;
    public int MaximumMiB { get; init; } = 2048;
    public string VaultPath => Path.Combine(VaultParent, Vault.DirectoryName);

    public Settings Validate()
    {
        string destination = NormalizeAbsolute(Destination);
        string parent = NormalizeAbsolute(VaultParent);
        var watches = ValidatePaths(WatchFolders);
        var files = ValidatePaths(WatchFiles);
        if(files.Any(f=>Path.GetDirectoryName(f)==null || Directory.Exists(f))) throw new ArgumentException("Fichier attendu");
        var exclusions = ValidatePaths(Exclusions);
        var vault = Path.Combine(parent, Vault.DirectoryName);
        if (!LocalPaths.IsLocal(destination) || !LocalPaths.IsLocal(parent))
            throw new ArgumentException("La destination et le coffre doivent se trouver sur un lecteur local.");
        if (LocalPaths.Within(destination, vault))
            throw new ArgumentException("Choisissez une destination en dehors du coffre.");
        if (RetentionDays is < 1 or > 3650 || MaximumMiB is < 16 or > 1_048_576)
            throw new ArgumentException("Saisissez une durée de 1 à 3 650 jours et un quota de 16 à 1 048 576 Mio.");
        if (watches.Concat(files).Any(path => LocalPaths.Within(path, vault) || LocalPaths.Within(path, LocalPaths.StateDirectory)))
            throw new ArgumentException("Retirez le coffre et les dossiers internes des emplacements surveillés.");
        if (Protection && !watches.Concat(files).Any(path => !exclusions.Any(excluded => LocalPaths.Within(path, excluded))))
            throw new ArgumentException("Activez la protection avec au moins un dossier surveillé qui ne figure pas dans les exclusions.");
        return this with { Destination = destination, VaultParent = parent, WatchFolders = watches, WatchFiles = files, Exclusions = exclusions };
    }

    private static string NormalizeAbsolute(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(value.Trim())))
            throw new ArgumentException("Saisissez des chemins absolus sur des lecteurs locaux.");
        return LocalPaths.Normalize(value);
    }

    private static string[] ValidatePaths(string[] paths)
    {
        if (paths is null || paths.Length > 64) throw new ArgumentException("Limite de 64 dossiers par liste.");
        var result = paths.Select(path => NormalizeAbsolute(path)).Distinct(LocalPaths.Comparer).ToArray();
        if (result.Any(path => !LocalPaths.IsLocal(path)))
            throw new ArgumentException("Saisissez des chemins absolus sur des lecteurs locaux.");
        return result;
    }
}

public sealed class SettingsStore(string stateDirectory)
{
    public Settings Load()
    {
        var path = Path.Combine(stateDirectory, "preferences.json");
        if (!File.Exists(path)) return new();
        if (!LocalPaths.SafeExisting(path) || new FileInfo(path).Length > 256 * 1024)
            throw new IOException("Le fichier de préférences est inaccessible.");
        using var stream = LocalPaths.OpenStable(path);
        return (JsonSerializer.Deserialize(stream, CoreJson.Default.Settings) ??
            throw new JsonException("Préférences vides.")).Validate();
    }

    public void Save(Settings settings)
    {
        Investigation.RequireWritable();
        LocalPaths.CreateSafeDirectory(stateDirectory);
        var path = Path.Combine(stateDirectory, "preferences.json");
        if (File.Exists(path) && !LocalPaths.SafeExisting(path))
            throw new IOException("Le fichier de préférences est redirigé.");
        var temporary = Path.Combine(stateDirectory, Guid.NewGuid().ToString("N") + ".settings");
        bool created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(stream, settings.Validate(), CoreJson.Default.Settings);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(VaultRecord))]
internal partial class CoreJson : JsonSerializerContext;
