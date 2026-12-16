using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RecoverDesk.Core;

namespace RecoverDesk.App;

internal interface IWorkspaceDialogs
{
    string[] SelectFolders(string title, string? initial, bool multiple);
    string[] SelectScanRoots();
    string? SelectDestination(string initial);
    Settings? EditSettings(Settings current, long usage);
    void SeeVersions(DocumentGroup group, IReadOnlyDictionary<string, int> repeats, Action<Candidate> recover);
    bool NativeRecovery(IReadOnlyList<Candidate> items);
    (DateTime Start, DateTime End)? SelectDates((DateTime Start, DateTime End)? previous);
    void Notify(string title, string message, bool error = false);
    void Startup(bool enabled);
}

internal sealed class Workspace(IWorkspaceDialogs dialogs, SettingsStore store, Settings settings) : Observable
{
    private readonly Discovery _discovery = new();
    private readonly Scanner _scanner = new(new());
    private readonly Recovery _recovery = new();
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    private Vault _vault = new(settings.VaultPath);
    private Settings _settings = settings;
    private ProtectionMonitor? _monitor;
    private ProtectionState? _protectionState;
    private long _usage;
    private CancellationTokenSource? _operation;
    private Task? _active;
    private Task? _refreshTask;
    private bool _exiting;
    private IReadOnlyList<Candidate> _live = [];
    private IReadOnlyList<Candidate> _saved = [];
    private IReadOnlyList<DocumentGroup> _groups = [];
    private IReadOnlyDictionary<string, int> _repeats = new Dictionary<string, int>();
    private IReadOnlyList<ResultRow> _rows = [];
    private ResultRow[] _selected = [];
    private DocumentKind? _format;
    private string _search = "";
    private string _type = UiText.Pick("Tous les types","All types");
    private string _date = UiText.Pick("Toutes les dates","All dates");
    private (DateTime Start, DateTime End)? _dates;
    private int _status;
    private bool _scanning, _scanned;
    private (string Fr,string En) _progress=("Prêt pour une analyse","Ready to scan");
    private string _duration = "—";

    public FormatTile[] Formats { get; } =
    [
        new(DocumentKind.AutoCad, "AutoCAD", "DWG, BAK, SV$", "IconCad", "Amber"),
        new(DocumentKind.Excel, "Excel", "XLS, XLSX, XLSM", "IconExcel", "Green"),
        new(DocumentKind.Pdf, "PDF", "PDF et sauvegardes", "IconPdf", "Red"),
        new(DocumentKind.Word, "Word", "DOC, DOCX, ASD, WBK", "IconWord", "Blue")
    ];

    public IReadOnlyList<string> Types { get; private set; } = [UiText.Pick("Tous les types","All types")];
    private static string[] Dates() => Language.English
        ? ["All dates","Today","Last 7 days","Last 30 days","Custom range…"]
        : ["Toutes les dates","Aujourd’hui","7 derniers jours","30 derniers jours","Période personnalisée…"];
    private static readonly RecoveryStatus?[] StatusValues =
        [null,RecoveryStatus.Recognized,RecoveryStatus.Partial,RecoveryStatus.Native,RecoveryStatus.Suspect];
    public string[] DateOptions { get; private set; } = Dates();
    private bool _switching;
    internal void RefreshLanguage()
    {
        int date=Math.Max(0,Array.IndexOf(DateOptions,_date));
        bool all=_type==Types[0];
        _switching=true;
        try
        {
            DateOptions=Dates();
            Types=[UiText.Pick("Tous les types","All types"),.. Types.Skip(1)];
            _date=DateOptions[date];
            if(all) _type=Types[0];
            foreach(var property in new[]{nameof(DateOptions),nameof(Types),
                nameof(DateFilter),nameof(StatusFilter),nameof(TypeFilter),nameof(FilesText),nameof(RecoverableText),
                nameof(SelectionText),nameof(ProgressText)}) Changed(property);
        }
        finally { _switching=false; }
        UpdateEmpty();
        RefreshTheme();
    }
    public string Search { get => _search; set { if (Set(ref _search, value)) Filter(); } }
    public string TypeFilter { get => _type; set { if (!_switching && value is not null && Set(ref _type, value)) Filter(); } }
    public string DateFilter
    {
        get => _date;
        set
        {
            if (_switching || value is null) return;
            if (value == DateOptions[4])
            {
                var range = dialogs.SelectDates(_dates);
                if (range is null)
                {
                    if (_date == value) Filter();
                    else Dispatcher.CurrentDispatcher.BeginInvoke(() => Changed(nameof(DateFilter)));
                    return;
                }
                _dates = range;
            }
            if (Set(ref _date, value) || value == DateOptions[4]) Filter();
        }
    }
    public int StatusFilter
    {
        get => _status;
        set { if(value>=0 && value<StatusValues.Length && Set(ref _status,value)) Filter(); }
    }

    public IReadOnlyList<ResultRow> Rows { get => _rows; private set { if (Set(ref _rows, value)) UpdateEmpty(); } }
    public bool HasRows => Rows.Count > 0;
    public bool ShowEmpty => !HasRows;
    public string EmptyTitle => IsScanning ? UiText.Pick("Recherche en cours","Scanning") : _groups.Count > 0 ? UiText.Pick("Aucun résultat pour ces filtres","No matching results")
        : _scanned ? UiText.Pick("Aucun document détecté","No documents found") : UiText.Pick("Aucun document à afficher","No documents to display");
    public string EmptyDetail => IsScanning ? UiText.Pick("La liste s’affichera à la fin de l’analyse. Les résultats trouvés seront conservés si vous l’annulez.","Results appear when the scan ends. Cancelling keeps the items found so far.")
        : _groups.Count > 0 ? UiText.Pick("Modifiez les filtres ou effacez la recherche pour retrouver vos résultats.","Adjust the filters or clear the search to show results.")
        : _scanned ? UiText.Pick("Essayez un autre dossier ou vérifiez l’emplacement de récupération configuré dans votre application.","Try another folder or check your application's recovery location.")
        : UiText.Pick("Lancez une analyse rapide des dossiers de récupération ou choisissez un dossier à examiner.","Start a quick scan of backup locations or select a folder to scan.");
    public bool IsScanning { get => _scanning; private set { if (Set(ref _scanning, value)) UpdateEmpty(); } }
    public bool EnabledProtection => _settings.Protection && !Investigation.Active;
    public string FilesText => Language.English ? $"{_live.Count+_saved.Count:N0} file{(_live.Count+_saved.Count==1?"":"s")} found" : $"{_live.Count + _saved.Count:N0} fichier{(_live.Count + _saved.Count == 1 ? "" : "s")} détecté{(_live.Count + _saved.Count == 1 ? "" : "s")}";
    private int _recoverable;
    public string RecoverableText => Language.English ? $"{_recoverable:N0} recoverable" : $"{_recoverable:N0} récupérable{(_recoverable>1?"s":"")}";
    public string SelectionText => _selected.Length == 0 ? "" : Language.English ? $"{_selected.Length:N0} selected" : $"{_selected.Length:N0} sélectionné{(_selected.Length > 1 ? "s" : "")}";
    public string ProgressText => UiText.Pick(_progress.Fr,_progress.En);
    private void Report(string fr,string en) => Set(ref _progress,(fr,en),nameof(ProgressText));
    public string DurationText { get => _duration; private set => Set(ref _duration, value); }
    public string ProtectionLabel => Investigation.Active ? UiText.Pick("Lecture seule","Read only") : !_settings.Protection ? UiText.Pick("Protection désactivée","Protection off") : _protectionState is null ? UiText.Pick("Activation de la protection…","Starting protection…")
        : _protectionState.ActiveFolders == 0 ? UiText.Pick("Protection en attente","Protection pending") : _protectionState.Message is not null ? UiText.Pick("Protection à vérifier","Check protection") : UiText.Pick("Protection active","Protection on");
    public string ProtectionDetail => _protectionState?.Message ?? (UiText.Pick("Espace utilisé par le coffre","Vault usage")+" · "+Display.Size(_usage));
    public Brush ProtectionForeground => Display.Brush(!_settings.Protection ? "Muted" : _protectionState is { ActiveFolders: > 0, Message: null } ? "Green" : "Amber");
    public Brush ProtectionBackground => Display.Brush(!_settings.Protection ? "Wash" : _protectionState is { ActiveFolders: > 0, Message: null } ? "GreenWash" : "AmberWash");

    public ICommand QuickCommand => field ??= new ActionCommand(_ => Launch(() => Scan(null, false)), _ => Idle);
    public ICommand FullCommand => field ??= new ActionCommand(_ =>
    {
        var paths = dialogs.SelectScanRoots();
        if (paths.Length > 0) Launch(() => Scan(paths, true));
    }, _ => Idle);
    public ICommand FolderCommand => field ??= new ActionCommand(_ =>
    {
        var paths = dialogs.SelectFolders(UiText.Pick("Choisir un dossier à analyser","Select a folder to scan"), null, false);
        if (paths.Length > 0) Launch(() => Scan(paths, false));
    }, _ => Idle);
    public ICommand CancelCommand => field ??= new ActionCommand(_ => _operation?.Cancel(), _ => _operation is { IsCancellationRequested: false });
    public void SelectFormat(DocumentKind kind, bool selected)
    {
        if ((!selected && _format != kind) || (selected && _format == kind)) return;
        _format = selected ? kind : null;
        foreach (var tile in Formats) tile.Selected = tile.Kind == _format;
        Filter();
    }
    public ICommand ResetCommand => field ??= new ActionCommand(_ =>
    {
        _format = null;
        _search = "";
        _date = DateOptions[0];
        _type = Types[0];
        _status = 0;
        foreach (var tile in Formats) tile.Selected = false;
        foreach (var property in new[] { nameof(Search), nameof(DateFilter), nameof(TypeFilter), nameof(StatusFilter) }) Changed(property);
        Filter();
    });
    public ICommand SettingsCommand => field ??= new ActionCommand(_ => Launch(()=>Edit()), _ => Idle && !Investigation.Active);
    public ICommand LocationCommand => field ??= new ActionCommand(_ => ShowLocation(), _ => _selected.Length == 1);
    public ICommand VersionsCommand => field ??= new ActionCommand(_ =>
    {
        Candidate? selection = null;
        dialogs.SeeVersions(_selected[0].Group, _repeats, item => selection = item);
        if (selection is not null && !Investigation.Active) Launch(() => Recover([selection]));
    }, _ => Idle && _selected.Length == 1);
    public ICommand RecoverCommand => field ??= new ActionCommand(_ =>
    {
        var items = _selected.Select(row => row.Item).ToArray();
        Launch(() => Recover(items));
    }, _ => Idle && !Investigation.Active && _selected.Any(row => row.Item.Format.Status != RecoveryStatus.Suspect));
    private bool Idle => !_exiting && _active is not { IsCompleted: false };

    public void Select(IEnumerable<ResultRow> selected)
    {
        _selected = selected.ToArray();
        Changed(nameof(SelectionText));
        CommandManager.InvalidateRequerySuggested();
    }

    internal Settings Profile => _settings;
    internal Candidate[] Timeline => [.. _live, .. _saved];

    public void Initialize()
    {
        _refresh.Tick += async (_, _) =>
        {
            _refresh.Stop();
            if (_exiting || _refreshTask is { IsCompleted: false }) return;
            _refreshTask = RefreshVault();
            await _refreshTask;
        };
        Launch(async () =>
        {
            await RefreshVault();
            await StartMonitor();
        });
    }

    private void Launch(Func<Task> action)
    {
        if (!Idle) return;
        _active = Run(action);
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task Run(Func<Task> action)
    {
        await Task.Yield();
        try { await action(); }
        catch (OperationCanceledException) { Report("Opération annulée","Operation cancelled"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
        {
            if (!_exiting) dialogs.Notify(UiText.Pick("Opération interrompue","Operation interrupted"), error.Message, error: true);
        }
        finally
        {
            _operation?.Dispose();
            _operation = null;
            IsScanning = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task Scan(string[]? paths, bool full)
    {
        using var cancellation = new CancellationTokenSource();
        _operation = cancellation;
        var token = cancellation.Token;
        IsScanning = true;
        Report("Préparation de l’analyse…","Preparing scan…");
        DurationText = Duration(TimeSpan.Zero);
        var progress = new Progress<ScanProgress>(item =>
        {
            if (!IsScanning || _operation != cancellation) return;
            Report($"{item.Inspected:N0} examinés · {item.Found:N0} détectés",$"{item.Inspected:N0} checked · {item.Found:N0} found");
            DurationText = Duration(item.Elapsed);
        });
        string[] exclusions = [.. _settings.Exclusions, _settings.VaultPath, LocalPaths.StateDirectory];
        var outcome = await Task.Run(() =>
        {
            var known = _discovery.QuickRoots();
            ScanRoot[] roots = paths is null ? known : paths.Select(path =>
            {
                var match = known.FirstOrDefault(root => root.IsRecoveryFolder && LocalPaths.Within(path, root.Path));
                return new ScanRoot(path, match?.Label ?? (full ? "Analyse complète" : "Dossier choisi"),
                    match?.RecoveryContext ?? DocumentKind.Unknown, match?.IsRecoveryFolder ?? false);
            }).ToArray();
            var scan=_scanner.Scan(roots, exclusions, backupsOnly:false,progress,token,full:paths is not null);
            if(paths!=null || scan.Cancelled || scan.LimitReached || Investigation.Active) return scan;
            var merged=scan.Candidates.ToList();
            foreach(var e in Evidence.Recycle([Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)],Language.English,token))
            {
                if(e.Current is not {Folder:false} current || exclusions.Any(x=>LocalPaths.Within(e.Path,x))) continue;
                if(_scanner.InspectRecycle(e,token) is not {} file) continue;
                if(file.Format.CanCopy) merged.Add(file with { Origin=e.Path,IsBackup=true });
                if(merged.Count>=Scanner.CandidateLimit) break;
            }
            return scan with {Candidates=merged,LimitReached=merged.Count>=Scanner.CandidateLimit};
        });
        _scanned = true;
        _live = outcome.Candidates;
        if (!outcome.Cancelled) await RefreshVault(rebuild: false);
        await Rebuild();
        string summary = outcome.Cancelled ? "Analyse annulée" : outcome.LimitReached ? "Limite de 50 000 fichiers atteinte" : "Analyse terminée";
        string enSummary=outcome.Cancelled?"Scan cancelled":outcome.LimitReached?"50,000 file limit reached":"Scan complete";
        Report($"{summary} · {outcome.Progress.Inspected:N0} examinés" +
            (outcome.Progress.Skipped > 0 ? $" · {outcome.Progress.Skipped:N0} accès ignorés" : ""),
            $"{enSummary} · {outcome.Progress.Inspected:N0} checked"+(outcome.Progress.Skipped>0?$" · {outcome.Progress.Skipped:N0} skipped":""));
        DurationText = Duration(outcome.Progress.Elapsed);
    }

    internal Task UpdateVault()=>RefreshVault();
    internal event Action? VaultUpdated;
    private int _snapshotRequest;
    private async Task RefreshVault(bool rebuild = true)
    {
        var vault = _vault;
        try
        {
            int request=++_snapshotRequest;
            var previous=_saved;
            var (snapshot,changed)=await Task.Run(() =>
            {
                var next=vault.Snapshot();
                return (next,!previous.SequenceEqual(next.Candidates));
            });
            if (vault != _vault || _exiting || request!=_snapshotRequest) return;
            _saved = snapshot.Candidates;
            _usage = snapshot.Bytes;
            ProtectionChanged();
            if (rebuild && changed) await Rebuild();
            if(changed) VaultUpdated?.Invoke();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Report("Coffre indisponible. Vérifiez son emplacement dans les paramètres.","Vault unavailable. Check its location in Settings.");
        }
    }

    private int _buildVersion;
    private async Task Rebuild()
    {
        int version = ++_buildVersion;
        var live = _live;
        var saved = _saved;
        var result = await Task.Run(() =>
        {
            var all = live.Concat(saved).ToArray();
            var groups = Versions.Group(all);
            var repeats = all.Where(item => item.Sha256 is not null).GroupBy(item => item.Sha256!)
                .ToDictionary(group => group.Key, group => group.Count());
            var extensions = all.Select(item => Path.GetExtension(item.Name).TrimStart('.').ToUpperInvariant())
                .Where(extension => extension.Length is > 0 and <= 9).Distinct().Order().ToArray();
            var counts = groups.GroupBy(group => group.Latest.Format.Kind).ToDictionary(group => group.Key, group => group.Count());
            return (groups, repeats, extensions, counts, recoverable: all.Count(item => item.Format.CanCopy));
        });
        if (version != _buildVersion || _exiting) return;
        _groups = result.groups;
        _repeats = result.repeats;
        Types = [UiText.Pick("Tous les types","All types"), .. result.extensions];
        if (!Types.Contains(_type)) _type = Types[0];
        Changed(nameof(Types));
        Changed(nameof(TypeFilter));
        foreach (var tile in Formats)
            tile.SetCount(result.counts.GetValueOrDefault(tile.Kind));
        Changed(nameof(FilesText));
        _recoverable=result.recoverable;
        Changed(nameof(RecoverableText));
        Filter();
    }

    private void Filter()
    {
        var today = DateTime.Today;
        (DateTime Start, DateTime End)? range = _date == DateOptions[4] ? _dates :
            _date == DateOptions[0] ? null :
            (today.AddDays(_date == DateOptions[1] ? 0 : _date == DateOptions[2] ? -6 : -29), today);
        string needle = Search.Trim();
        var rows = new List<ResultRow>(_groups.Count);
        foreach (var group in _groups)
        {
            var item = group.Versions.FirstOrDefault(item =>
                (_format is null || item.Format.Kind == _format) &&
                (needle.Length == 0 || Display.Matches(item.Name, needle)) &&
                (_type == Types[0] || Path.GetExtension(item.Name).Equals("." + _type, StringComparison.OrdinalIgnoreCase)) &&
                (StatusValues[_status] is null || item.Format.Status == StatusValues[_status]) &&
                (range is null || (item.ModifiedUtc.ToLocalTime().Date >= range.Value.Start &&
                    item.ModifiedUtc.ToLocalTime().Date <= range.Value.End)));
            if (item is not null) rows.Add(new(group, item));
        }
        Rows = rows;
    }

    private async Task Recover(Candidate[] selected)
    {
        var incomplete = selected.Where(item => item.Format.Status == RecoveryStatus.Partial && !item.Format.CanCopy)
            .DistinctBy(item => item.Format.Kind).ToArray();
        if (incomplete.Length > 0)
            dialogs.Notify(UiText.Pick("Vérification partielle","Partial verification"), string.Join(Environment.NewLine + Environment.NewLine,
                incomplete.Select(item => item.Format.Detail + " " + Display.Instructions(item.Format.Kind))));
        var native = selected.Where(item => item.Format.Status == RecoveryStatus.Native).ToArray();
        bool export = native.Length > 0 && dialogs.NativeRecovery(native);
        var items = selected.Where(item => item.Format.CanCopy || (export && item.Format.Status == RecoveryStatus.Native)).ToArray();
        if (items.Length == 0) return;
        var folder = dialogs.SelectDestination(_settings.Destination);
        if (folder is null) return;
        using var cancellation = new CancellationTokenSource();
        _operation = cancellation;
        CommandManager.InvalidateRequerySuggested();
        Report("Vérification et écriture des copies… (Échap pour annuler)","Writing and verifying copies… (Esc to cancel)");
        var outcome = await Task.Run(() =>
        {
            int completed = 0, failed = 0;
            var errors = new List<string>();
            foreach (var item in items)
            {
                if (cancellation.IsCancellationRequested) break;
                try { _recovery.Copy(item, folder, !item.Format.CanCopy, cancellation.Token); completed++; }
                catch (OperationCanceledException) { break; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                    ArgumentException or System.Security.SecurityException)
                {
                    failed++;
                    if (errors.Count < 6) errors.Add($"{item.Name} — {error.Message}");
                }
            }
            return (completed, failed, errors);
        });
        Report($"{outcome.completed:N0} copie(s) vérifiée(s)" +
            (outcome.failed > 0 ? $" · {outcome.failed:N0} échec(s)" : "") +
            (cancellation.IsCancellationRequested ? " · Opération annulée" : ""),
            $"{outcome.completed:N0} verified"+(outcome.failed>0?$" · {outcome.failed:N0} failed":"")+(cancellation.IsCancellationRequested?" · Cancelled":""));
        if (!_exiting)
            dialogs.Notify(UiText.Pick("Résultat de la récupération","Recovery results"), ProgressText + Environment.NewLine + folder +
                (outcome.errors.Count == 0 ? "" : Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, outcome.errors)),
                error: outcome.failed > 0);
    }

    internal void ProtectFiles(string[] files)
    {
        if(Investigation.Active || files.Length==0 || !Idle) return;
        var draft=_settings with {WatchFiles=_settings.WatchFiles.Concat(files).Distinct(LocalPaths.Comparer).ToArray(),Protection=true};
        Launch(()=>Edit(draft));
    }

    private async Task Edit(Settings? proposed=null)
    {
        var updated = dialogs.EditSettings(proposed??_settings, _usage);
        if (updated is null) return;
        if (!LocalPaths.Comparer.Equals(updated.VaultPath, _settings.VaultPath))
            await Task.Run(() => new Vault(updated.VaultPath).Snapshot());
        bool startupChanged = updated.StartWithWindows != _settings.StartWithWindows;
        if (startupChanged) dialogs.Startup(updated.StartWithWindows);
        try { await Task.Run(() => store.Save(updated)); }
        catch
        {
            if (startupChanged) dialogs.Startup(_settings.StartWithWindows);
            throw;
        }
        if (_monitor is not null)
        {
            await _monitor.DisposeAsync();
            _monitor = null;
        }
        bool vaultChanged = !LocalPaths.Comparer.Equals(updated.VaultPath, _settings.VaultPath);
        _settings = updated;
        if (vaultChanged)
        {
            _vault = new(updated.VaultPath);
            _saved = [];
            _usage = 0;
            await Rebuild();
        }
        await RefreshVault();
        await StartMonitor();
        VaultUpdated?.Invoke();
    }

    private async Task StartMonitor()
    {
        _protectionState = null;
        ProtectionChanged();
        if (Investigation.Active || !_settings.Protection || _exiting) return;
        var roots = await Task.Run(_discovery.QuickRoots);
        if (_exiting) return;
        var report = new Progress<ProtectionState>(state =>
        {
            if (_exiting || !_settings.Protection) return;
            if(state.Change is {} notice && Application.Current.MainWindow is MainWindow main) main.Browser.Notify(notice);
            _protectionState = state;
            bool changed = _usage != state.VaultBytes;
            _usage = state.VaultBytes;
            ProtectionChanged();
            if (changed) _refresh.Start();
        });
        _monitor = new(_settings, _vault, _scanner, roots, report);
    }

    public async Task Stop()
    {
        _exiting = true;
        _operation?.Cancel();
        _refresh.Stop();
        if (_active is not null) await _active;
        if (_monitor is not null) await _monitor.DisposeAsync();
        if (_refreshTask is not null) await _refreshTask;
    }

    private void ShowLocation()
    {
        var item = _selected[0].Item;
        try
        {
            string? parent = Path.GetDirectoryName(item.SourcePath);
            if (parent is null || !Directory.Exists(parent) || !LocalPaths.SafeExisting(parent))
                throw new IOException(UiText.Pick("Le dossier source est inaccessible.","Source folder is unavailable."));
            var explorer = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            { UseShellExecute = false };
            explorer.ArgumentList.Add(parent);
            Process.Start(explorer)?.Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            dialogs.Notify(UiText.Pick("Emplacement indisponible","Location unavailable"), error.Message, error: true);
        }
    }

    internal void RefreshTheme()
    {
        ProtectionChanged();
        foreach (var tile in Formats) tile.RefreshTheme();
        foreach (var row in Rows) row.RefreshTheme();
    }

    private void ProtectionChanged()
    {
        foreach (string property in new[] { nameof(ProtectionLabel), nameof(ProtectionDetail), nameof(ProtectionForeground),
            nameof(ProtectionBackground), nameof(EnabledProtection) }) Changed(property);
    }

    private void UpdateEmpty()
    {
        foreach (var property in new[] { nameof(HasRows), nameof(ShowEmpty), nameof(EmptyTitle), nameof(EmptyDetail) }) Changed(property);
    }

    private static string Duration(TimeSpan time) => time.TotalMinutes < 1
        ? time.TotalSeconds.ToString("N1", CultureInfo.CurrentCulture) + " s" : time.ToString(@"m\:ss");
}
