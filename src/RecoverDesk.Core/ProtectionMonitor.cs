using System.Collections.Concurrent;

namespace RecoverDesk.Core;

public sealed record ProtectionState(int ActiveFolders, long VaultBytes, string? Message, string? Change=null);

public sealed class ProtectionMonitor : IAsyncDisposable
{
    private readonly Settings _settings;
    private readonly Vault _vault;
    private readonly Scanner _scanner;
    private readonly ScanRoot[] _roots;
    private readonly string[] _skip;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, byte> _changes = new(LocalPaths.Comparer);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(LocalPaths.Comparer);
    private readonly Dictionary<string, Pending> _pending = new(LocalPaths.Comparer);
    private readonly Dictionary<string, Stamp> _seen = new(LocalPaths.Comparer);
    private readonly TimeSpan _interval;
    private readonly TimeSpan _quiet;
    private readonly IProgress<ProtectionState>? _report;
    private readonly Task _worker;
    private int _rescan;
    private long _bytes;
    private string? _message;

    public ProtectionMonitor(Settings settings, Vault vault, Scanner scanner, ScanRoot[] discovered,
        IProgress<ProtectionState>? report = null, TimeSpan? interval = null, TimeSpan? quiet = null)
    {
        _settings = settings;
        _vault = vault;
        _scanner = scanner;
        _report = report;
        _interval = interval ?? TimeSpan.FromMinutes(2);
        _quiet = quiet ?? TimeSpan.FromSeconds(4);
        _skip = [.. settings.Exclusions, settings.VaultPath, LocalPaths.StateDirectory];
        _roots = settings.WatchFolders.Concat(settings.WatchFiles.Select(f=>Path.GetDirectoryName(f)!)).Distinct(LocalPaths.Comparer).OrderBy(path => path.Length).Select(path =>
        {
            var known = discovered.FirstOrDefault(value => value.IsRecoveryFolder && LocalPaths.Within(path, value.Path));
            return new ScanRoot(path, known?.Label ?? "Protection automatique",
                known?.RecoveryContext ?? DocumentKind.Unknown, known?.IsRecoveryFolder ?? false, settings.WatchFolders.Any(dir=>LocalPaths.Within(path,dir)));
        }).Where(root => !_skip.Any(path => LocalPaths.Within(root.Path, path))).ToArray();
        _worker = settings.Protection && !Investigation.Active ? Task.Run(Run) : Task.CompletedTask;
    }

    private async Task Run()
    {
        var token = _stop.Token;
        DateTime nextScan = DateTime.MinValue;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var now = DateTime.UtcNow;
                if (Interlocked.Exchange(ref _rescan, 0) != 0 || now >= nextScan)
                {
                    _message = null;
                    UpdateWatchers();
                    try { _bytes = _vault.Maintain(_settings, now, token); }
                    catch (Exception error) when (LocalPaths.IsIo(error)) { _message = "Le coffre est inaccessible ou son quota est dépassé."; }
                    Reconcile(token);
                    nextScan = DateTime.UtcNow + _interval;
                    Report();
                }
                foreach (string path in _changes.Keys)
                {
                    if (_changes.TryRemove(path, out _) && IsAllowed(path))
                    {
                        if(_seen.Remove(path) && !File.Exists(path) && _settings.NotifyChanges)
                            Report("Disparition possible / possibly removed · "+Path.GetFileName(path));
                        Queue(path, DateTime.UtcNow, force: true);
                    }
                }
                now = DateTime.UtcNow;
                foreach (var (path, pending) in _pending.Where(item => item.Value.Due <= now).ToArray())
                {
                    token.ThrowIfCancellationRequested();
                    _pending.Remove(path);
                    Process(path, pending, token);
                }

                DateTime next = _pending.Count == 0 ? nextScan : _pending.Values.Min(item => item.Due);
                if (nextScan < next) next = nextScan;
                TimeSpan wait = next - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await _wake.WaitAsync(wait, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            foreach (var watcher in _watchers.Values) watcher.Dispose();
        }
    }

    private void UpdateWatchers()
    {
        foreach (var root in _roots)
        {
            if (!Scanner.Try(() => LocalPaths.SafeExisting(root.Path), out bool safe) || !safe)
            {
                if (_watchers.Remove(root.Path, out var missing)) missing.Dispose();
                continue;
            }
            if (_watchers.ContainsKey(root.Path)) continue;
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new(root.Path)
                {
                    IncludeSubdirectories = root.Recursive,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                watcher.Changed += (_, args) => Change(args.FullPath);
                watcher.Created += (_, args) => Change(args.FullPath);
                watcher.Renamed += (_, args) => {Change(args.OldFullPath);Change(args.FullPath);};
                watcher.Deleted += (_, args) => Change(args.FullPath);
                watcher.Error += (_, _) => { Interlocked.Exchange(ref _rescan, 1); Signal(); };
                watcher.EnableRaisingEvents = true;
                _watchers.Add(root.Path, watcher);
            }
            catch (Exception error) when (LocalPaths.IsIo(error) || error is ArgumentException)
            {
                watcher?.Dispose();
                _message = "Les notifications d’un dossier sont indisponibles. Les contrôles périodiques continuent.";
            }
        }
    }

    private void Change(string path)
    {
        if (!IsAllowed(path)) return;
        if (_changes.Count < 8192) _changes.TryAdd(path, 0);
        else Interlocked.Exchange(ref _rescan, 1);
        Signal();
    }

    private void Signal()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { }
        catch (ObjectDisposedException) { }
    }

    private bool IsAllowed(string path) =>
        (_settings.WatchFiles.Contains(path,LocalPaths.Comparer) || _settings.WatchFolders.Any(f=>LocalPaths.Within(path,f))) &&
        !_skip.Any(exclusion => LocalPaths.Within(path, exclusion)) &&
        !path.Split(Path.DirectorySeparatorChar).Contains(Vault.DirectoryName, LocalPaths.Comparer);

    private void Reconcile(CancellationToken token)
    {
        foreach (var root in _roots)
        {
            var files=root.Recursive?Scanner.EnumerateFiles(root,_skip,[],()=>{},token):_settings.WatchFiles.Where(f=>LocalPaths.Comparer.Equals(Path.GetDirectoryName(f),root.Path));
            foreach (var file in files)
            {
                if (!IsAllowed(file) || !EligibleName(file, root) || !ReadStamp(file, out var stamp) || _pending.ContainsKey(file)) continue;
                if (_seen.TryGetValue(file, out var previous) && stamp == previous) continue;
                if (_pending.Count >= 50_000)
                {
                    _message = "Le contrôle des sauvegardes reprend au prochain passage.";
                    return;
                }
                _pending.Add(file, new(DateTime.UtcNow + _quiet, stamp, 0));
            }
        }
    }

    private void Queue(string path, DateTime now, bool force)
    {
        var root = FindRoot(path);
        if (root is null || !EligibleName(path, root) || !ReadStamp(path, out var stamp))
        {
            _pending.Remove(path);
            return;
        }
        if (_pending.Count >= 50_000 && !_pending.ContainsKey(path)) return;
        if (force || !_pending.ContainsKey(path)) _pending[path] = new(now + _quiet, stamp, 0);
    }

    private void Process(string path, Pending pending, CancellationToken token)
    {
        var root = FindRoot(path);
        if (root is null || !IsAllowed(path) || !ReadStamp(path, out var current)) return;
        if (current != pending.Stamp)
        {
            _pending[path] = new(DateTime.UtcNow + _quiet, current, 0);
            return;
        }
        try
        {
            if (!LocalPaths.SafeExisting(path)) return;
            using (var probe=LocalPaths.OpenStable(path)) { }
            bool document=ProjectFile(path);
            if(document && current.Length>(long)_settings.MaximumMiB*1048576)
            {
                _message="Quota insuffisant / insufficient quota";
                Report(); return;
            }
            var item = _scanner.Inspect(path, root, hash: true, token, backupsOnly: !document);
            if(document && item!=null) item=item with {IsBackup=true};
            if(document && item==null && current.Length>0)
            {
                using var stable=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                var extension=Path.GetExtension(path).ToLowerInvariant();
                var type=new Classification(DocumentKind.Unknown,RecoveryStatus.Partial,
                    KnownDocument(extension)?extension:extension+".recovered","Copie brute · structure non validée / raw copy");
                item=new(path,path,stable.Length,current.ModifiedUtc,File.GetCreationTimeUtc(path),type,
                    "Smart Shield",Scanner.Hash(stable,token),true);
            }
            if (item?.Format.Status == RecoveryStatus.Suspect ||
                (item is not null && (item.Length != current.Length || item.ModifiedUtc != current.ModifiedUtc)))
            {
                Retry(path, pending);
                return;
            }
            if (item is not null && (item.Format.CanCopy || item.Format.Status == RecoveryStatus.Native))
            {
                var result = _vault.Preserve(item, _settings, DateTime.UtcNow, token);
                if (result == VaultCapture.TooLarge)
                    _message = "Une sauvegarde dépasse la capacité maximale du coffre.";
                else if (result == VaultCapture.Saved)
                    _bytes = _vault.KnownUsage;
                Report(result==VaultCapture.Saved && _settings.NotifyChanges?"Version préservée / saved · "+Path.GetFileName(path):null);
            }
            if (_seen.Count >= 100_000) _seen.Clear();
            _seen[path] = current;
        }
        catch (Exception error) when (LocalPaths.IsIo(error)) { Retry(path, pending); }
    }

    private void Retry(string path, Pending pending)
    {
        if (pending.Attempts < 5)
        {
            _pending[path] = pending with
            {
                Attempts = pending.Attempts + 1,
                Due = DateTime.UtcNow + _quiet * (1 << pending.Attempts)
            };
            return;
        }
        _message = "Une sauvegarde est verrouillée, incomplète ou inaccessible. Le contrôle périodique réessaiera.";
        Report();
    }

    private static bool ReadStamp(string path, out Stamp stamp) => Scanner.Try(() =>
    {
        var info = new FileInfo(path);
        if (!info.Exists || !LocalPaths.SafeAttributes(info.Attributes) || (info.Attributes & FileAttributes.Directory) != 0)
            throw new IOException("Fichier inaccessible.");
        return new Stamp(info.Length, info.LastWriteTimeUtc);
    }, out stamp);

    private ScanRoot? FindRoot(string path) =>
        _roots.LastOrDefault(root => LocalPaths.Within(path, root.Path));

    private static bool KnownDocument(string ext)=>ext is ".txt" or ".md" or ".csv" or ".json" or ".xml" or ".cs" or ".py"
        or ".js" or ".ts" or ".cpp" or ".c" or ".h" or ".java" or ".sql" or ".dxf" or ".dwg" or ".xlsx" or ".xlsm"
        or ".xls" or ".docx" or ".doc" or ".pdf" or ".png" or ".jpeg" or ".jpg" or ".bmp" or ".zip" or ".7z";
    private bool ProjectFile(string path)=>_settings.WatchFiles.Contains(path,LocalPaths.Comparer) ||
        (_settings.ProjectDocuments && KnownDocument(Path.GetExtension(path).ToLowerInvariant()));
    private bool EligibleName(string path, ScanRoot root) =>
        ProjectFile(path) || root.IsRecoveryFolder || FormatInspector.IsBackupName(path) ||
        FormatInspector.ExpectedKind(Path.GetExtension(path)) == DocumentKind.Unknown;

    private void Report(string? change=null) => _report?.Report(new(_watchers.Count, _bytes,
        _message ?? (_watchers.Count < _roots.Length ? "Certains dossiers sont indisponibles." : null),change));

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        await _worker.ConfigureAwait(false);
        _stop.Dispose();
        _wake.Dispose();
    }

    private readonly record struct Stamp(long Length, DateTime ModifiedUtc);
    private sealed record Pending(DateTime Due, Stamp Stamp, int Attempts);
}
