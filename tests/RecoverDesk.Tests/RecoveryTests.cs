using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using RecoverDesk.Core;

internal static partial class Program
{
    private static void Grouping(string path)
    {
        var one = Directory.CreateDirectory(Path.Combine(path, "projet1")).FullName;
        var two = Directory.CreateDirectory(Path.Combine(path, "projet2")).FullName;
        var a = WriteDwg(one, "Plan.dwg", 1);
        var b = WriteDwg(one, "Plan.bak", 2);
        var c = WriteDwg(two, "Plan.bak", 2);
        var d = WriteDwg(one, "Plan_1_26996_d94606ea.sv$", 2);
        File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddMinutes(1));
        var items = Scan(path).Candidates;
        Check(items.Single(item => item.Origin == b).Sha256 == items.Single(item => item.Origin == c).Sha256);
        Check(items.Single(item => item.Origin == b).Sha256 == items.Single(item => item.Origin == d).Sha256);
        var grouped = Versions.Group(items);
        Check(grouped.Count == 3);
        Check(grouped.Single(group => group.Versions.Count == 2).Latest.Origin == a);
    }

    private static void RecoverAutoCad(string path)
    {
        var source = WriteDwg(path, "Dessin.sv$", 1);
        DateTime modified = DateTime.UtcNow.AddDays(-7);
        File.SetLastWriteTimeUtc(source, modified);
        var item = Scan(path).Candidates.Single();
        string copy = new Recovery().Copy(item, Path.Combine(path, "sortie"), false, default);
        Check(File.Exists(source) && Path.GetFileName(copy) == "Dessin.dwg" && HashFile(source) == HashFile(copy));
        Check(File.GetLastWriteTimeUtc(copy) == modified && File.GetCreationTimeUtc(copy) == item.CreatedUtc);
    }

    private static async Task ConcurrentRecovery(string path)
    {
        var source = WriteDwg(path, "Plan.bak", 2);
        var original = WriteDwg(path, "Plan.dwg", 1);
        var item = Scan(path).Candidates.Single(value => value.Origin == source);
        var recovered = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Task.Run(() => new Recovery().Copy(item, path, false, default))));
        Check(recovered.Distinct(LocalPaths.Comparer).Count() == 8 && recovered.All(file => HashFile(file) == HashFile(source)));
        Check(HashFile(original) != HashFile(source));
        Check(!Directory.EnumerateFiles(path, "*.part").Any());
    }

    private static void Integrity(string path)
    {
        string source = WriteDwg(path, "Plan.bak", 2);
        var item = Scan(path).Candidates.Single();
        WriteDwg(path, "Plan.bak", 9);
        File.SetLastWriteTimeUtc(source, item.ModifiedUtc);
        Throws<IOException>(() => new Recovery().Copy(item, path, false, default));
        Check(!File.Exists(Path.Combine(path, "Plan.dwg")) && !Directory.EnumerateFiles(path, "*.part").Any());
        item = Scan(path).Candidates.Single();
        var settings = new Settings { VaultParent = path, MaximumMiB = 16 };
        var vault = new Vault(settings.VaultPath);
        vault.Preserve(item, settings, DateTime.UtcNow, default);
        var archived = vault.Snapshot().Candidates.Single();
        FlipBit(archived.SourcePath);
        Throws<IOException>(() => new Recovery().Copy(archived, path, false, default));
        Check(!File.Exists(Path.Combine(path, "Plan.dwg")));
    }

    private static void FlipBit(string path, long? offset=null)
    {
        using var file = File.Open(path,FileMode.Open,FileAccess.ReadWrite);
        file.Position = offset ?? file.Length-1;
        int value = file.ReadByte();
        file.Position--;
        file.WriteByte((byte)(value^1));
    }

    private static void Locked(string path)
    {
        var source = WriteDwg(path, "Locked.sv$", 4);
        var state = Scan(path).Candidates.Single();
        using (var lockFile = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check(Scan(path).Candidates.Single().Format.Status == RecoveryStatus.Suspect);
            Throws<IOException>(() => new Recovery().Copy(state, path, false, default));
        }
        Check(File.Exists(new Recovery().Copy(state, path, false, default)));
    }

    private static void Permissions(string path)
    {
        var restricted = Directory.CreateDirectory(Path.Combine(path, "interdit"));
        var excluded = Directory.CreateDirectory(Path.Combine(path, "exclusion"));
        WriteDwg(path, "visible.dwg", 1);
        WriteDwg(restricted.FullName, "inaccessible.dwg", 2);
        WriteDwg(excluded.FullName, "exclu.dwg", 3);
        var identity = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("SID Windows indisponible.");
        var acl = restricted.GetAccessControl();
        var rule = new FileSystemAccessRule(identity, FileSystemRights.ListDirectory, AccessControlType.Deny);
        acl.AddAccessRule(rule);
        restricted.SetAccessControl(acl);
        try
        {
            var result = new Scanner(new()).Scan([new(path, "Test")], [excluded.FullName], false, null, default);
            Check(result.Candidates.Single().Name == "visible.dwg" && result.Progress.Skipped >= 1);
            var index=new SearchIndex(Path.Combine(path,"index"));
            index.Build([path],[excluded.FullName],null,default);
            Check(index.Find(new("ext:dwg"),default).Items.Single().Name=="visible.dwg");
        }
        finally
        {
            acl.RemoveAccessRuleSpecific(rule);
            restricted.SetAccessControl(acl);
        }
    }

    private static void Junction(string path)
    {
        string link = Path.Combine(path, "boucle");
        var psi = new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{path}\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(psi)!;
        process.WaitForExit();
        Check(process.ExitCode == 0, process.StandardError.ReadToEnd());
        try
        {
            WriteDwg(path, "visible.dwg", 1);
            Check(Scan(path).Candidates.Count == 1);
            var result = new Scanner(new()).Scan([new(link, "Jonction")], [], false, null, default);
            Check(result.Candidates.Count == 0 && result.Progress.Skipped == 1);
        }
        finally { Directory.Delete(link); }
    }

    private static void Cancel(string path)
    {
        for (int i = 0; i < 2500; i++) WriteDwg(path, $"{i}.dwg", 7, bytes: 8192);
        using var cancellation = new CancellationTokenSource();
        var result = new Scanner(new()).Scan([new(path, "Test")], [], false,
            new Immediate<ScanProgress>(_ => cancellation.Cancel()), cancellation.Token);
        Check(result.Cancelled && result.Candidates.Count < 2500 && result.Candidates.Count > 0,
            "L’annulation pendant le parcours doit conserver une liste partielle.");
    }

    private static void Large(string path)
    {
        for (int group = 0; group < 24; group++)
        {
            var sub = Directory.CreateDirectory(Path.Combine(path, group.ToString())).FullName;
            WriteDwg(sub, "trouve.sv$", 1);
            for (int i = 0; i < 499; i++) File.WriteAllText(Path.Combine(sub, i + ".txt"), "hors sujet");
        }
        var timer = Stopwatch.StartNew();
        var result = Scan(path);
        Check(result.Progress.Inspected == 12000 && result.Candidates.Count == 24 && !result.LimitReached);
        Console.WriteLine($"     Mesure analyse : {timer.Elapsed.TotalSeconds:N2} s pour {result.Progress.Inspected:N0} entrées.");
    }

    private sealed class Immediate<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
