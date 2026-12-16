using Microsoft.Win32;
using RecoverDesk.Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RecoverDesk.App;

public partial class Explorer : UserControl
{
    private readonly DispatcherTimer _timer=new() { Interval=TimeSpan.FromSeconds(3) };
    private readonly List<Evidence> _history=[];
    private readonly List<Evidence> _deep=[];
    private readonly SemaphoreSlim _queries=new(1);
    private SearchIndex? _index;
    private Coverage? _coverage;
    private IndexWatch? _watch;
    private long _reconcileAt;
    private CancellationTokenSource? _work, _query, _preview;
    private string _page="Search";
    private Evidence? _pin;
    private bool _english, _changing, _stopped, _checking;
    private static readonly string[] Kinds=["","document","cad","image","video","audio","archive","program","folder","other"];
    private Window Owner => Window.GetWindow(this);
    private Workspace Model => (Workspace)DataContext;
    private bool Search => _page=="Search";
    private bool Deep => _page=="Deep";
    private string T(string fr,string en)=>_english?en:fr;

    public Explorer()
    {
        InitializeComponent();
        _timer.Tick+=Tick;
        Loaded += (_, _) => RefreshEmptyState();
        DataContextChanged+=(_,e)=>{
            if(e.OldValue is Workspace old) old.VaultUpdated-=VaultChanged;
            if(e.NewValue is Workspace next) next.VaultUpdated+=VaultChanged;
        };
    }

    private void VaultChanged(){if(!_stopped && Shield){Describe();RunQuery();}}
    private bool _indexing, _loadingIndex, _reliefShown;
    private string? _indexError, _queryError;

    private void ResizeEmptyEmblem(object sender, SizeChangedEventArgs e)
    {
        EmptyEmblem.Width = Math.Clamp((e.NewSize.Height - 118) * 1.18, 74, 184);
        EmptyEmblem.Height = Math.Ceiling(EmptyEmblem.Width * 486 / 571);
    }

    private void RefreshEmptyState()
    {
        bool empty = Table.Items.Count == 0;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        bool noIndex = _coverage is null && !_historicalSearch;
        string? error = _queryError ?? (!_historicalSearch ? _indexError : null);
        bool initial = Search && noIndex && error is null && !_indexing && !_loadingIndex &&
            string.IsNullOrWhiteSpace(Query.Text) && string.IsNullOrWhiteSpace(Extension.Text) &&
            Kind.SelectedIndex <= 0 && Size.SelectedIndex <= 0 && Date.SelectedIndex <= 0 &&
            Hidden.IsChecked != true && Fuzzy.IsChecked != true && RegexMode.IsChecked != true && TextMode.IsChecked != true;
        bool relief = empty && initial && !SystemParameters.HighContrast;
        EmptyEmblem.Visibility = relief ? Visibility.Visible : Visibility.Collapsed;

        if (relief && !_reliefShown && IsLoaded)
        {
            _reliefShown = true;
            if (Owner is MainWindow { ReducedMotion: false })
                EmptyEmblem.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(
                    .70, 1, TimeSpan.FromMilliseconds(170)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        }

        (EmptyTitle.Text, EmptyDetail.Text) = (Search, _indexing, _loadingIndex, error, initial, noIndex, Deep) switch
        {
            (true, true, _, _, _, _, _) => (T("Indexation en cours", "Indexing in progress"),
                T("Les fichiers restent en place. Les résultats apparaîtront dès que l’index sera prêt.",
                  "Files remain in place. Results will appear when the index is ready.")),
            (true, _, true, _, _, _, _) => (T("Ouverture de l’index", "Opening your index"),
                T("Recherche d’un index local existant.", "Checking for an existing local index.")),
            (true, _, _, { } message, _, _, _) => (T("Recherche indisponible", "Search unavailable"), message),
            (true, _, _, _, true, _, _) => (T("Votre espace de recherche", "Your search space"),
                T("Choisissez des dossiers pour créer votre premier index. Les fichiers restent en place.",
                  "Select folders to create your first index. Files remain in place.")),
            (true, _, _, _, _, true, _) => (T("Aucun dossier indexé", "No indexed folders"),
                T("Choisissez les dossiers à inclure dans la recherche.", "Select folders to include in the search.")),
            (_, _, _, _, _, _, true) => (T("Aucun fragment ou journal affiché", "No fragments or records displayed"),
                T("Sélectionnez une copie de travail sur un disque sain.", "Select a working copy on a safe disk.")),
            _ => (T("Aucun résultat", "No results"), T("Essayez un autre terme ou modifiez les filtres.",
                "Try another term or change the filters."))
        };
    }

    public async void Start(string storage)
    {
        if (Investigation.Active) { ((MainWindow)Owner).Navigate("Deep"); return; }
        _index=new(storage);
        _loadingIndex = true;
        RefreshEmptyState();
        try
        {
            var snapshot=await Task.Run(_index.Load);
            _indexError = null;
            _loadingIndex = false;
            if (_stopped || snapshot==null || _coverage!=null || _work!=null) return;
            _coverage=snapshot;
            Describe();
            RunQuery();
            // Watch the authorized roots immediately. Reconcile offline changes after startup.
            Info.Text+=T(" · instantané, F5 pour actualiser"," · snapshot, F5 to refresh");
            var next=await Task.Run(()=>new IndexWatch(snapshot.Roots,storage));
            if(_stopped || !ReferenceEquals(snapshot,_coverage) || _watch!=null) { next.Dispose(); return; }
            _watch=next;
            _reconcileAt=Environment.TickCount64+60_000;
            _timer.Start();
        }
        catch(Exception e)
        {
            if (_stopped) return;
            _indexError = T("Index illisible. Resélectionnez les dossiers.", "Unreadable index. Select folders again.");
            Status.Text = _indexError + " " + e.Message;
        }
        finally
        {
            _loadingIndex = false;
            if (!_stopped) RefreshEmptyState();
        }
    }

    internal void Change(string page,bool english,bool keep=false)
    {
        var previous=(Kind.SelectedIndex,Size.SelectedIndex,Date.SelectedIndex);
        _changing=true;
        _index?.ForgetText();
        _english=english;
        _page=page;
        _preview?.Cancel();
        Heading.Text=Search?T("Recherche","Search"):Deep?T("Scan avancé","Deep scan"):"Time Machine";
        Choose.Content=Search?T("Choisir les dossiers","Select folders"):Deep?T("Fragments","Carve"):T("Ajouter un historique","Add history");
        DeepFolder.Content=T("Dossiers","Folders");
        DeepFolder.ToolTip=T("Recherche par signature · dossiers, caches, copies locales, historique","Signature scan · folders, caches, local copies, history");
        Partition.Content=T("Partition","Volume");
        Partition.ToolTip=T("Image de partition · NTFS, FAT32, exFAT","Partition image · NTFS, FAT32, exFAT");
        Mft.Visibility=Partition.Visibility=DeepFolder.Visibility=Deep?Visibility.Visible:Visibility.Collapsed;
        if (Deep) Refresh.Content=T("Journal USN","USN journal");
        else Refresh.Content=new System.Windows.Shapes.Path {Data=(System.Windows.Media.Geometry)FindResource("IconRefresh"),Style=(Style)FindResource("Icon")};
        Refresh.Width=Deep?double.NaN:36;
        Refresh.Padding=new Thickness(Deep?12:0,0,Deep?12:0,0);
        Refresh.ToolTip=Deep?T("Charger un export USN","Load USN export"):T("Actualiser","Refresh");
        System.Windows.Automation.AutomationProperties.SetName(Refresh,Refresh.ToolTip.ToString());
        UpdatePath();
        More.ToolTip=T("Options de la vue","View options");
        ClearQuery.ToolTip=T("Effacer la recherche","Clear search");
        Reset.Content=T("Réinitialiser","Reset");
        ResetLayout.Header=T("Rétablir les colonnes et l’aperçu","Reset columns and preview width");
        PreviewTitle.Text=T("Aperçu","Preview");
        PreviewToggle.ToolTip="Alt + P";
        Clear.Header=Search?T("Effacer l’index","Clear index"):T("Effacer la vue","Clear view");
        CancelButton.Content=T("Annuler","Cancel");
        Filters.Visibility=Search ? Visibility.Visible : Visibility.Collapsed;
        Choose.IsEnabled=_work==null && (!Search || !Investigation.Active);
        Refresh.IsEnabled=!Search || _coverage!=null;
        Clear.IsEnabled=_work==null && (!Search || !Investigation.Active);
        CoverageButton.Visibility=Filters.Visibility;
        CoverageButton.Content=T("Couverture","Coverage");
        PreviewToggle.Content=T("Aperçu","Preview");
        Hint.Text=Search?T("Nom, chemin, *.dwg, ext:pdf, size:>100MB…","Name, path, *.dwg, ext:pdf, size:>100MB…"):
            T("Filtrer par nom, chemin ou origine","Filter by name, path or source");
        Hidden.Content=T("Masqués","Hidden");
        Fuzzy.Content=T("Approché","Fuzzy");
        TextMode.Content=T("Contenu","Content");
        Twins.Content=T("Doublons","Duplicates");
        Extension.ToolTip=T("Extension, ex. pdf","Extension, e.g. pdf");
        Kind.ItemsSource=_english?new[]{"All types","Documents","CAD","Images","Videos","Audio","Archives","Programs","Folders","Other"}:
            new[]{"Tous types","Documents","CAO","Images","Vidéos","Audio","Archives","Programmes","Dossiers","Autres"};
        Size.ItemsSource=new[]{T("Taille","Size"),"< 1 MB","> 1 MB","> 100 MB","> 1 GB"};
        Date.ItemsSource=new[]{T("Date","Date"),T("Aujourd’hui","Today"),T("7 jours","7 days"),T("30 jours","30 days")};
        if(keep) (Kind.SelectedIndex,Size.SelectedIndex,Date.SelectedIndex)=previous;
        else
        {
            Kind.SelectedIndex=Size.SelectedIndex=Date.SelectedIndex=0;
            Query.Text=Extension.Text="";
            Fuzzy.IsChecked=Hidden.IsChecked=RegexMode.IsChecked=TextMode.IsChecked=false;
            Advanced.Visibility=Visibility.Collapsed;
        }
        var headers=_english?new[]{"Name","Source","Date","Size","Path"}:new[]{"Nom","Origine","Date","Taille","Chemin"};
        for(int i=0;i<headers.Length;i++) Table.Columns[i].Header=headers[i];
        Open.Content=T("Ouvrir","Open");
        Location.Content=T("Afficher le dossier","Show folder");
        CopyPath.Content=T("Copier le chemin","Copy path");
        Copy.Content=Search?T("Copier vers…","Copy to…"):T("Récupérer…","Recover…");
        History.Content="Time Machine";
        ConfigureCase(keep);
        History.Visibility=IsCase?Visibility.Collapsed:Visibility.Visible;
        Clear.IsEnabled=!Shield && Clear.IsEnabled;
        Describe();
        _changing=false;
        if(keep && IsCase && _query==null && _findings.Length>0)
        {
            // Reuse the same evidence and decisions. Switching language must not read files again.
            if(!Shield && _pin is {} pin && _findings.FirstOrDefault(f=>f.Item==pin) is {} reference)
                _findings=_findings.Select(f=>f.Item==pin ? f : f with {
                    Link=Relationships.Evaluate(pin,f.Item,reference.Dna,f.Dna,english)
                }).ToArray();
            DisplayCase();
        }
        else RunQuery();
    }

    private void Describe()
    {
        Info.Text=Search ? _coverage is {} c ?
            $"{c.Count:N0} "+(c.Count==1?T("entrée","entry"):T("entrées","entries"))+$"    ·    {c.Roots.Length} "+(c.Roots.Length==1?T("racine","root"):T("racines","roots"))+
            $"    ·    {c.Skipped:N0} "+T("exclusions","skipped")+$"    ·    {c.BuiltUtc.ToLocalTime():g}" :
            T("Index local  ·  Aucun dossier sélectionné","Local index  ·  No folders selected") :
            Deep?T("Dossiers ou images en lecture seule","Read-only folder or image analysis") :
            Projects?T("Filtrez par nom, dossier ou date. Vérifiez les liens avant de restaurer.","Filter by name, folder or date. Review links before restoring."):
            T("Index, coffre et traces  ·  Importez File History ou un cliché monté.","Index, vault and records  ·  Add File History or a mounted snapshot.");
        if(Shield && DataContext is Workspace model)
        {
            var settings=model.Profile;
            Info.Text=(model.EnabledProtection?T("Actif","On"):T("Inactif","Off"))+"   ·   "+
                settings.WatchFiles.Length+T(" fichiers"," files")+"   ·   "+settings.WatchFolders.Length+
                T(" dossiers"," folders")+"   ·   "+settings.RetentionDays+T(" jours"," days")+"   ·   "+settings.MaximumMiB+" MiB";
        }
        StateDot.Fill=(System.Windows.Media.Brush)FindResource((Search && _coverage==null || Shield && DataContext is Workspace shield && !shield.EnabledProtection)?"Muted":"Accent");
        if (Investigation.Active) Info.Text=T("INVESTIGATION · Écritures désactivées","INVESTIGATION · Writes disabled");
    }

    internal Action? QueryRendered;
    private void ShowRows(IEnumerable<Evidence> items,string status="")
    {
        var rows=items.ToArray();
        var layout=ColumnLayout.Read(Table);
        Table.ItemsSource=rows;
        ColumnLayout.ApplySort(Table,layout);
        RefreshEmptyState();
        Twins.IsEnabled=_coverage!=null && _work==null;
        Refresh.IsEnabled=_work==null && (!Search || _coverage!=null);
        Status.Text=$"{rows.Length:N0} "+(rows.Length==1?T("résultat","result"):T("résultats","results"))+status;
        UpdateSelection();
        QueryRendered?.Invoke();
    }

    private string? _interpreted;
    private bool _historicalSearch;
    private void EditInterpretation(object sender,RoutedEventArgs e)
    {
        if(_interpreted==null) return;
        Query.Text=_interpreted;
        Query.Focus();
        Query.SelectAll();
    }

    private SearchQuery Parse()
    {
        string extra=Extension.Text.Trim() is {Length:>0} ext?" ext:"+ext:"";
        if (Hidden.IsChecked==true) extra+=" hidden:true";
        if (Kind.SelectedIndex>0) extra+=" type:"+Kinds[Kind.SelectedIndex];
        if (Size.SelectedIndex>0) extra+=" size:"+Size.SelectedItem.ToString()!.Replace(" ","");
        if (Date.SelectedIndex>0) extra+=" after:"+DateTime.Today.AddDays(new[]{0,0,-6,-29}[Date.SelectedIndex]).ToString("yyyy-MM-dd");
        _interpreted=Query.Text.Length==0 || RegexMode.IsChecked==true || TextMode.IsChecked==true?null:NaturalSearch.Interpret(Query.Text,DateTime.Today);
        Interpreted.Visibility=_interpreted==null?Visibility.Collapsed:Visibility.Visible;
        Interpreted.Content=T("Modifier les filtres","Edit filters")+"   ·   "+_interpreted;
        string query=_interpreted??Query.Text;
        if (TextMode.IsChecked==true && query.Length>0 && !query.Contains("content:",StringComparison.OrdinalIgnoreCase))
            query="content:\""+query+"\"";
        if (RegexMode.IsChecked==true && TextMode.IsChecked==true) throw new FormatException(T("Choisissez Regex ou Contenu","Choose Regex or Content"));
        if (RegexMode.IsChecked==true) query="re:\""+query+"\"";
        return new(query+extra,Fuzzy.IsChecked==true);
    }

    private void Changed(object sender,RoutedEventArgs e)
    {
        if (!IsInitialized || _changing) return;
        if (ReferenceEquals(sender,TextMode) && TextMode.IsChecked==true) RegexMode.IsChecked=false;
        if (ReferenceEquals(sender,RegexMode) && RegexMode.IsChecked==true) TextMode.IsChecked=false;
        if (TextMode.IsChecked!=true) _index?.ForgetText();
        RunQuery(true);
    }

    private async void RunQuery(bool delay=false)
    {
        _query?.Cancel();
        using var cts=new CancellationTokenSource();
        _query=cts;
        var token=cts.Token;
        _queryError = null;
        UpdateFilters();
        Hint.Visibility=Query.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
        try
        {
            if (delay) await Task.Delay(50,token);
            if (Deep) { ShowFiltered(_deep); return; }
            if (!Search) { await LoadCase(false,token); return; }
            var query=Parse();
            _historicalSearch=query.Scope!="";
            if(_historicalSearch)
            {
                if(query.NeedsText) throw new FormatException(T("Contenu indisponible sur les traces","Content unavailable on records"));
                var roots=_coverage?.Roots??[Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
                var saved=Model.Timeline;
                var history=_history.Concat(_deep).ToArray();
                var currentIndex=_coverage==null?null:_index;
                bool en=_english,system=((MainWindow)Owner).UsesSystemProfile;
                var found=await Task.Run(()=>
                {
                    var recycle=system && query.Scope=="deleted"?Evidence.Recycle(roots,en,token):[];
                    var backups=query.Scope=="versions" && currentIndex!=null?
                        currentIndex.Find(query,token,2000).Items.Where(i=>!i.Folder).Select(i=>Evidence.Existing(i,en?"Current":"Actuel")):[];
                    return history.Concat(recycle).Concat(saved.Select(c=>new Evidence(c.InVault?"Smart Shield":c.Source,
                        c.Name,c.Origin,c.ModifiedUtc,c.Length,Backup:c))).Concat(backups).Where(query.MatchesRecord)
                        .Distinct().OrderByDescending(e=>e.When).Take(500).ToArray();
                },token);
                token.ThrowIfCancellationRequested();
                ShowRows(found,T(" · sources disponibles, max. 500"," · available sources, max. 500"));
                Twins.IsEnabled=false;
                return;
            }
            if (_index==null || _coverage==null) { ShowRows([]); return; }
            bool content=TextMode.IsChecked==true;
            if (query.NeedsText && !content)
            {
                ShowRows([],T(" · Cochez Contenu pour autoriser la lecture"," · Enable Content to allow file reads"));
                return;
            }
            await _queries.WaitAsync(token);
            var timer=Stopwatch.StartNew();
            Matches matches;
            try
            {
                if(query.NeedsText && _work==null) BusyState(true,T("Lecture du contenu…","Reading content…"));
                void FirstPage(SearchItem[] page)
                {
                    if(timer.ElapsedMilliseconds<75 || token.IsCancellationRequested) return;
                    Dispatcher.InvokeAsync(()=>
                    {
                        if(_query!=cts || token.IsCancellationRequested || _stopped) return;
                        ShowRows(page.Select(i=>Evidence.Existing(i,i.Folder?T("Dossier","Folder"):T("Présent","Existing"))),
                            T(" · recherche en cours…"," · searching…"));
                    });
                }
                matches=await Task.Run(()=>_index.Find(query,token,500,content,FirstPage),token);
            }
            finally { _queries.Release(); }
            token.ThrowIfCancellationRequested();
            string status=$"    ·    {timer.ElapsedMilliseconds} ms";
            if (matches.Limited) status+=T(" · limite atteinte, affinez"," · limit reached, refine");
            if (matches.Skipped>0) status+=" · "+matches.Skipped+T(" ignorés"," skipped");
            ShowRows(matches.Items.Select(i=>Evidence.Existing(i,i.Folder?T("Dossier","Folder"):T("Présent","Existing"))),status);
        }
        catch(OperationCanceledException) { }
        catch(Exception e)
        {
            if (IsCase) { _findings=[]; DisplayCase(); Notify(e.Message); }
            else
            {
                if (Search) _queryError = e.Message;
                ShowRows([], " · " + e.Message);
            }
        }
        finally { if (_query==cts) { _query=null; if (_work==null) BusyState(false); } }
    }

    private void ShowFiltered(IEnumerable<Evidence> items)
    {
        string text=SearchQuery.Fold(Query.Text);
        ShowRows(items.Where(r=>text.Length==0 || SearchQuery.Fold(r.Name+" "+r.Path+" "+r.Source).Contains(text))
            .OrderByDescending(i=>i.When).Take(5000));
    }

    private void ShowTimeline()=>RunQuery();

    private async Task Work(Func<CancellationToken,Task> action,bool announce=true)
    {
        if (_work!=null || _stopped) return;
        using var cts=new CancellationTokenSource();
        _work=cts;
        BusyState(true,T("Traitement en cours…","Working…"));
        Mft.IsEnabled=DeepFolder.IsEnabled=Partition.IsEnabled=Choose.IsEnabled=Twins.IsEnabled=Refresh.IsEnabled=Clear.IsEnabled=false;
        try { await action(cts.Token); cts.Token.ThrowIfCancellationRequested(); if(announce) Notify(T("Opération terminée","Operation complete")); }
        catch(OperationCanceledException) { Notify(T("Opération annulée","Cancelled")); }
        catch(Exception e)
        {
            if (_indexing) _indexError = T("Impossible de créer l’index. Vérifiez les dossiers sélectionnés.",
                "The index could not be built. Check the selected folders.");
            Status.Text=e.Message;
            Notify(e.Message);
        }
        finally
        {
            _work=null;
            BusyState(false);
            Choose.IsEnabled=!Search || !Investigation.Active;
            Clear.IsEnabled=!Shield && Choose.IsEnabled;
            Mft.IsEnabled=DeepFolder.IsEnabled=Partition.IsEnabled=true;
            Twins.IsEnabled=_coverage!=null;
            Refresh.IsEnabled=!Search || _coverage!=null;
        }
    }

    internal async Task Reindex(string[] roots, bool announce = false)
    {
        if (_index is null || _work is not null || _stopped || Investigation.Active) return;
        _indexing = true;
        RefreshEmptyState();
        try { await Work(token => BuildIndex(roots, token), announce); }
        finally
        {
            _indexing = false;
            if (!_stopped) RefreshEmptyState();
        }
    }

    private async Task BuildIndex(string[] roots, CancellationToken token)
    {
        if (_index is null) return;
        var excluded=Model.Profile.Exclusions.Append(Model.Profile.VaultPath).ToArray();
        string label=T("Indexation… ","Indexing… ");
        Activity.Text=label;
        var progress=new Progress<long>(n=>{ if (_work?.Token==token) Activity.Text=label+n.ToString("N0"); });
        var next=await Task.Run(()=>new IndexWatch(roots,Path.GetDirectoryName(_index.FilePath)!),token);
        try
        {
            _coverage=await Task.Run(()=>_index.Build(roots,excluded,progress,token),token);
            token.ThrowIfCancellationRequested();
        }
        catch { next.Dispose(); throw; }
        _watch?.Dispose();
        _watch=next;
        _indexError = null;
        _reconcileAt=0;
        _timer.Start();
        Describe();
        RunQuery();
    }

    private async void Tick(object? sender, EventArgs e)
    {
        if (_work!=null || _checking || _stopped || _watch==null || _coverage==null || !Search || !IsVisible) return;
        _checking=true;
        try
        {
            var current=_watch;
            if(Owner.WindowState==WindowState.Minimized) return;
            bool periodic=_reconcileAt!=0 ? Environment.TickCount64>=_reconcileAt :
                (DateTime.UtcNow-_coverage.BuiltUtc).TotalSeconds > (current.Active<_coverage.Roots.Length ? 60:900);
            if(!periodic && !current.CheckDue) return;
            bool changed=current.CheckDue && await Task.Run(current.NeedsRefresh);
            if (_watch!=current || _coverage==null || _stopped || _work!=null) return;
            if (changed && !periodic && _index!=null && current.Drain() is {} paths)
            {
                var excluded=Model.Profile.Exclusions.Append(Model.Profile.VaultPath).ToArray();
                bool patched=await Task.Run(()=>_index.ApplyChanges(paths,excluded));
                if (_watch!=current || _coverage==null || _stopped || _work!=null) return;
                if (patched)
                {
                    Describe();
                    Info.Text+=T(" · instantané + modifications"," · snapshot + updates");
                    RunQuery();
                    return;
                }
            }
            if (changed || periodic) await Reindex(_coverage.Roots);
        }
        catch(Exception error) { Status.Text=error.Message; }
        finally { _checking=false; }
    }

    private async void ChooseClick(object sender,RoutedEventArgs e)
    {
        if(Shield) { ((MainWindow)Owner).Navigate("Settings");return; }
        if (Deep) { await ScanImage(false); return; }
        string[] paths=WorkspaceDialogs.Browse(Owner,Choose.Content.ToString()!,null,true);
        if (paths.Length==0) return;
        if (Search) { _choices.Clear(); _pin=null; _history.Clear(); await Reindex(paths,true); }
        else await Work(async token=>
        {
            var rows=await Task.Run(()=>ReadHistory(paths,token),token);
            _history.AddRange(rows.Take(Math.Max(0,20000-_history.Count)));
            if (!Search && !Deep) ShowTimeline();
        });
    }

    private static List<Evidence> ReadHistory(string[] roots,CancellationToken token)
    {
        List<Evidence> result=[];
        var dirs=new Stack<string>(roots);
        while (dirs.TryPop(out var path) && result.Count<10000)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!SearchAccess.Safe(path)) continue;
                foreach(var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (result.Count==10000) break;
                    if (!SearchAccess.Safe(entry.FullName)) continue;
                    if (entry is DirectoryInfo && dirs.Count<10000) dirs.Push(entry.FullName);
                    else if (entry is FileInfo f)
                    {
                        var item=new SearchItem(f.FullName,f.Length,f.LastWriteTimeUtc,f.CreationTimeUtc,f.Attributes);
                        if (SearchAccess.Readable(item)) result.Add(Evidence.Existing(item,"History / VSS"));
                    }
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
        }
        return result;
    }

    private async void MftClick(object sender,RoutedEventArgs e)=>await ScanImage(false,true);

    private async void PartitionClick(object sender,RoutedEventArgs e)=>await ScanImage(false,false,true);
    private async void DeepFolderClick(object sender,RoutedEventArgs e)
    {
        var paths=WorkspaceDialogs.Browse(Owner,T("Dossiers à examiner","Folders to scan"),null,true);
        if(paths.Length!=0) await ScanFolders(paths);
    }
    internal Task ScanFolders(string[] paths)=>Work(async token=>
    {
        var excluded=Model.Profile.Exclusions.Append(Model.Profile.VaultPath).Append(LocalPaths.StateDirectory).ToArray();
        var label=T("Signatures","Signatures");
        var updates=new Progress<ScanProgress>(p=>{if(_work?.Token==token) Activity.Text=$"{label}   ·   {p.Inspected:N0}   /   {p.Found:N0}";});
        var result=await Task.Run(()=>new Scanner(new()).Scan(paths.Select(p=>new ScanRoot(p,label)),excluded,false,updates,token,true,true),token);
        token.ThrowIfCancellationRequested();
        if(_deep.Count+result.Candidates.Count>50000) throw new IOException(T("Effacez la vue avant de poursuivre.","Clear view to continue."));
        _deep.AddRange(result.Candidates.Select(c=>new Evidence(Display.Type(c),c.Name,c.Origin,c.ModifiedUtc,c.Length,Backup:c)));
        if(Deep) ShowFiltered(_deep);
        Notify($"{result.Progress.Found:N0} "+T("résultats","results")+$" · {result.Progress.Skipped:N0} "+T("ignorés","skipped")+(result.LimitReached?" · max":""));
    },false);

    private async Task ScanImage(bool journal,bool mft=false,bool volume=false)
    {
        var picker=new OpenFileDialog { Title=mft?"NTFS · $MFT":journal?"USN · $J":"Image · RAW", CheckFileExists=true };
        if (picker.ShowDialog(Owner)!=true) return;
        var path=picker.FileName;
        await Work(async token=>
        {
            Activity.Text=T("Analyse en lecture seule…","Read-only scan…");
            var progress=new Progress<long>(n=>{ if (_work?.Token==token) Activity.Text=Display.Size(n); });
            var rows=await Task.Run(()=>volume?VolumeImage.Scan(path,progress,token):mft?OfflineMft.Deleted(path,token):journal?Evidence.Journal(path,token):Evidence.Carve(path,progress,token),token);
            if(rows.Count+_deep.Count>50000) throw new IOException(T("Limite de 50 000 traces. Effacez la vue avant de poursuivre.","50,000 record limit. Clear the view first."));
            _deep.AddRange(rows);
            if (Deep) ShowFiltered(_deep);
        });
    }

    private async void RefreshClick(object sender,RoutedEventArgs e)
    {
        if(Shield) {await Model.UpdateVault(); Describe(); RunQuery(); return;}
        if (Deep) await ScanImage(true);
        else if (Search && _coverage!=null) await Reindex(_coverage.Roots,true);
        else if (!Search) await RefreshTimeline();
    }

    internal Task RefreshTimeline(bool includeSystem=true)=>Work(async token=>
    {
        var roots=_coverage?.Roots??[Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
        var english=_english;
        var rows=await Task.Run(()=>
        {
            var list=includeSystem?Evidence.Recycle(roots,english,token):new List<Evidence>();
            string[] history=roots.Where(LocalPaths.IsLocal).Select(root=>
                Path.GetFileName(root).Equals("FileHistory",StringComparison.OrdinalIgnoreCase) ?
                root:Path.Combine(root,"FileHistory")).Where(Directory.Exists).ToArray();
            if (history.Length!=0) list.AddRange(ReadHistory(history,token)
                .Select(r=>r with {Source="File History"}));
            return list;
        },token);
        _history.RemoveAll(r=>r.Source!="History / VSS" && r.RecoveredUtc==null);
        _history.AddRange(rows);
        if (!Search && !Deep) ShowTimeline();
    });

    private async void ClearClick(object sender,RoutedEventArgs e)
    {
        if (_work!=null) return;
        try
        {
            _query?.Cancel();
            if (Search)
            {
                await Work(async token=>
                {
                    await Task.Run(()=>_index?.Clear(),token);
                    if(_stopped) return;
                    _timer.Stop();
                    _watch?.Dispose(); _watch=null;
                    _coverage=null;
                    _indexError=null;
                    _choices.Clear();
                    _pin=null;
                    _history.Clear();
                    Change(_page,_english);
                },false);
                return;
            }
            else if (Deep) _deep.Clear();
            else { _history.Clear(); _pin=null; _choices.Clear(); }
            Change(_page,_english);
        }
        catch(Exception error) { Status.Text=error.Message; }
    }

    private async void TwinsClick(object sender,RoutedEventArgs e)
    {
        if (_index==null || _coverage==null) return;
        await Work(async token=>
        {
            _query?.Cancel();
            var q=Parse();
            if(q.Scope!="") return;
            Activity.Text=T("Comparaison SHA-256…","Comparing SHA-256…");
            var result=await Task.Run(()=>Duplicates.Find(_index,q,token),token);
            if (Search) ShowRows(result.Groups.SelectMany((g,i)=>g.Select(f=>Evidence.Existing(f,"#"+(i+1)))),
                $" · {result.Groups.Count} "+T("groupes","groups")+" · "+Display.Size(result.RepeatedBytes)+
                T(" répétés"," repeated")+" · "+result.Skipped+T(" ignorés"," skipped")+(result.Limited?" · max 100 000":""));
        });
    }

    private void CoverageClick(object sender,RoutedEventArgs e)
    {
        if (_coverage==null) { MessageBox.Show(Owner,Info.Text,"CHRONOAERIS"); return; }
        var c=_coverage;
        MessageBox.Show(Owner,Info.Text+"\n"+string.Join("\n",c.Roots.Take(12))+"\n"+
            T("Surveillance active","Active watches")+$" · {_watch?.Active??0}/{c.Roots.Length}\n"+
            T("Exclusions (extrait)","Exclusions (sample)")+"\n"+string.Join("\n",c.Exclusions.Take(10))+
            "\n"+T("Liens, données hors ligne, coffre et accès refusés sont ignorés.","Links, offline items, vaults and denied locations are skipped."),"CHRONOAERIS");
    }

    private void Selected(object sender,SelectionChangedEventArgs args)=>UpdateSelection();
    private void PreviewClick(object sender,RoutedEventArgs args)=>TogglePreview();

    private async void UpdateSelection()
    {
        _preview?.Cancel();
        var row=Table.SelectedItem as Evidence;
        bool one=Table.SelectedItems.Count==1;
        CopyPath.IsEnabled=one;
        Open.IsEnabled=Location.IsEnabled=one && Search && !_historicalSearch && row?.Current!=null && !Investigation.Active;
        History.IsEnabled=one;
        Copy.IsEnabled=!Investigation.Active && Table.SelectedItems.OfType<Evidence>().Any(r=>r.CanExport);
        ShowMetadata(row,one);
        if (!one || !PreviewVisible || row==null) return;
        if(row.Current is not {Folder:false} file)
        {
            if(!row.CanCopy || row.Length>FileDna.ParseLimit) return;
            using var work=new CancellationTokenSource();
            _preview=work;
            try
            {
                var snapshot=await Task.Run(()=>FileDna.Read(row,work.Token));
                if(work.IsCancellationRequested) return;
                Details.Text=snapshot.Dna.Signature+"\n"+snapshot.Dna.Sample;
                Details.Visibility=Visibility.Visible;
            }
            catch(Exception ex) {if(!work.IsCancellationRequested) {Details.Text=ex.Message; Details.Visibility=Visibility.Visible;}}
            finally {if(_preview==work) _preview=null;}
            return;
        }
        using var cts=new CancellationTokenSource();
        _preview=cts;
        try
        {
            var preview=await Task.Run(()=>
            {
                if (!SearchAccess.Readable(file)) return "";
                using var input=File.OpenRead(file.Path);
                var kind=new FormatInspector().Inspect(input,file.Name,new(Path.GetDirectoryName(file.Path)!,""))?.Kind;
                string? text=DocumentText.Read(file,cts.Token);
                return (kind?.ToString()??file.Extension.ToUpperInvariant())+(text==null?"":"\n\n"+text[..Math.Min(4000,text.Length)]);
            });
            if (!cts.IsCancellationRequested && preview.Length>0) { Details.Text=preview; Details.Visibility=Visibility.Visible; }
        }
        catch(Exception) { if (!cts.IsCancellationRequested) { Details.Text=T("Aperçu indisponible","Preview unavailable"); Details.Visibility=Visibility.Visible; } }
        finally { if (_preview==cts) _preview=null; }
    }

    private void OpenClick(object sender,RoutedEventArgs e)=>Launch(false);
    private void LocationClick(object sender,RoutedEventArgs e)=>Launch(true);
    private void Launch(bool folder)
    {
        try
        {
            if (Investigation.Active || !Search || _historicalSearch || Table.SelectedItem is not Evidence { Current:{} item } || !SearchAccess.Readable(item)) return;
            var path=folder?Path.GetDirectoryName(item.Path)!:item.Path;
            if (!folder && !item.Folder && MessageBox.Show(Owner,T("Ouvrir uniquement si vous faites confiance à ce fichier.","Open only if you trust this file.")+
                "\n"+path,"CHRONOAERIS",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }
        catch(Exception error) { Status.Text=error.Message; }
    }

    private void CopyPathClick(object sender,RoutedEventArgs e)
    {
        try { if (Table.SelectedItem is Evidence row) { Clipboard.SetText(row.Path); Notify(T("Chemin copié","Path copied")); } }
        catch(Exception error) { Status.Text=error.Message; }
    }

    private async void CopyClick(object sender,RoutedEventArgs e)
    {
        if (_work!=null || Investigation.Active) return;
        var rows=Table.SelectedItems.OfType<Evidence>().Where(r=>r.CanExport).ToArray();
        string? folder=WorkspaceDialogs.Browse(Owner,T("Destination sur disque sain","Destination on a safe disk"),null,false).FirstOrDefault();
        if (folder==null) return;
        await Work(async token=>
        {
            var result=await Task.Run(()=>
            {
                int copied=0;
                string failure="";
                foreach (var row in rows)
                {
                    token.ThrowIfCancellationRequested();
                    try { row.Export(folder,token); copied++; }
                    catch(Exception error) when(error is not OperationCanceledException) { failure=error.Message; }
                }
                return $"{copied}/{rows.Length} · SHA-256  "+failure;
            },token);
            Status.Text=result;
            Notify(result);
        },false);
    }

    private void HistoryClick(object sender,RoutedEventArgs e)
    {
        if (Table.SelectedItem is not Evidence row) return;
        _pin=Deep||_historicalSearch?row:row with {Source=T("Actuel","Current")};
        ((MainWindow)Owner).Navigate("Versions");
        if(row.Current?.Folder==true) { _pin=null; Query.Text="path:\""+row.Path+"\""; }
    }

    internal void Cancel()
    {
        if (_work==null && _query!=null) Notify(T("Recherche annulée","Search cancelled"));
        _work?.Cancel();
        _query?.Cancel();
        _preview?.Cancel();
        _casePreview?.Cancel();
    }

    private void CancelClick(object sender,RoutedEventArgs e)=>Cancel();
    internal void Stop()
    {
        _stopped=true;
        if(DataContext is Workspace workspace) workspace.VaultUpdated-=VaultChanged;
        _hide.Stop();
        _casePreview?.Cancel();
        Cancel();
        _timer.Stop();
        _index?.ForgetText();
        _watch?.Dispose();
    }
}
