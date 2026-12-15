using System.Diagnostics;
using RecoverDesk.Core;

internal static partial class Program
{
    private static async Task Monitor(string path)
    {
        string watch = Directory.CreateDirectory(Path.Combine(path, "surveille")).FullName;
        var settings = new Settings { VaultParent = watch, WatchFolders = [watch], Protection = true, MaximumMiB = 16 };
        var vault = new Vault(settings.VaultPath);
        string source = WriteDwg(watch, "historique.sv$", 10);
        WriteDwg(watch, "document-ordinaire.dwg", 7);
        await using var service = new ProtectionMonitor(settings, vault, new Scanner(new()), [],
            interval: TimeSpan.FromMilliseconds(700), quiet: TimeSpan.FromMilliseconds(130));
        using (var writer = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            await Task.Delay(430);
            Check(vault.Snapshot().Candidates.Count == 0);
        }
        await WaitUntil(() => vault.Snapshot().Candidates.Count == 1);
        WriteDwg(watch, Path.GetFileName(source), 20);
        await WaitUntil(() => vault.Snapshot().Candidates.Count == 2);
        WriteDwg(watch, Path.GetFileName(source), 20);
        await Task.Delay(1000);
        var snapshot = vault.Snapshot();
        Check(snapshot.Candidates.Count == 2 && snapshot.Bytes > 0);
        Check(Versions.Group(snapshot.Candidates).Single().Versions.Count == 2);
        Check(new Vault(settings.VaultPath).Snapshot().Candidates.Count == 2);
    }

    private static async Task MonitorDisabled(string path)
    {
        WriteDwg(path, "sans-surveillance.bak", 1);
        var settings = new Settings { VaultParent = path, WatchFolders = [path] };
        await using var service = new ProtectionMonitor(settings, new(settings.VaultPath), new Scanner(new()), [],
            interval: TimeSpan.FromMilliseconds(100), quiet: TimeSpan.FromMilliseconds(50));
        await Task.Delay(450);
        Check(!Directory.Exists(settings.VaultPath));
    }

    private static void Retention(string path)
    {
        var settings = new Settings { VaultParent = path, RetentionDays = 1, MaximumMiB = 16 };
        var vault = new Vault(settings.VaultPath);
        var origin = WriteDwg(path, "sauvegarde.bak", 7, 10 * 1024 * 1024);
        var now = DateTime.UtcNow;
        vault.Preserve(Scan(path).Candidates.Single(), settings, now.AddDays(-2), default);
        var intruder = Path.Combine(settings.VaultPath, Guid.NewGuid().ToString("N") + ".rdvault");
        var tempIntruder = Path.Combine(settings.VaultPath, Guid.NewGuid().ToString("N") + ".rdstage");
        File.WriteAllText(intruder, "Données tierces");
        File.WriteAllText(tempIntruder, "Autre fichier tiers");
        File.SetLastWriteTimeUtc(tempIntruder, now.AddDays(-7));
        vault.Maintain(settings, now);
        Check(File.Exists(origin) && File.Exists(intruder) && File.Exists(tempIntruder) && vault.Snapshot().Candidates.Count == 0);
        var a = Scan(path).Candidates.Single();
        Check(vault.Preserve(a, settings, now, default) == VaultCapture.Saved);
        Check(vault.Preserve(a, settings, now, default) == VaultCapture.Duplicate);
        using(var damaged=File.OpenWrite(vault.Snapshot().Candidates.Single().SourcePath)){damaged.Position=damaged.Length-1; damaged.WriteByte(81);}
        Check(vault.Preserve(a,settings,now,default)==VaultCapture.Saved);
        // Existing foreign .rdvault file is flagged, never deleted.
        Check(vault.Verify(default)==(1,1) && File.ReadAllText(intruder)=="Données tierces");
        WriteDwg(path, "sauvegarde.bak", 9, 10 * 1024 * 1024);
        var b = Scan(path).Candidates.Single();
        Check(vault.Preserve(b, settings, now.AddSeconds(1), default) == VaultCapture.Saved);
        var snapshot = vault.Snapshot();
        Check(snapshot.Candidates.Single().Sha256 == b.Sha256 && snapshot.Bytes <= 16L * 1024 * 1024);
        Check(File.Exists(origin) && File.ReadAllText(intruder) == "Données tierces" && File.Exists(tempIntruder));
        WriteDwg(path, "sauvegarde.bak", 10, 17 * 1024 * 1024);
        Check(vault.Preserve(Scan(path).Candidates.Single(), settings, now, default) == VaultCapture.TooLarge);
        Check(vault.Snapshot().Candidates.Single().Sha256 == b.Sha256);
    }

    private static void Preferences(string path)
    {
        var store = new SettingsStore(path);
        Check(!store.Load().Protection && !store.Load().StartWithWindows);
        var settings = new Settings { Destination = Path.Combine(path, "destination"), VaultParent = path,
            WatchFolders = [Path.Combine(path, "surveillance")], Exclusions = [Path.Combine(path, "ignoré")],
            Protection = true, RetentionDays = 42, MaximumMiB = 99 };
        store.Save(settings);
        var loaded = store.Load();
        Check(loaded.Protection && loaded.RetentionDays == 42 && loaded.MaximumMiB == 99);
        Check(loaded.WatchFolders.SequenceEqual(settings.WatchFolders) && loaded.Exclusions.SequenceEqual(settings.Exclusions));
        Throws<ArgumentException>(() => (loaded with { WatchFolders = [loaded.VaultPath] }).Validate());
        Throws<ArgumentException>(() => (loaded with { Destination = loaded.VaultPath }).Validate());
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = Stopwatch.StartNew();
        while (!condition() && deadline.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(80);
        Check(condition(), "Le coffre n’a pas reçu la version attendue dans les 10 secondes.");
    }
}
