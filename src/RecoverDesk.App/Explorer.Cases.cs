using System.Windows;
using System.Windows.Controls;
using RecoverDesk.Core;

namespace RecoverDesk.App;

internal sealed record EventView(Moment Event,bool English)
{
    public string Date=>Event.Stamp?.ToLocalTime().ToString("dd MMM yyyy",English?System.Globalization.CultureInfo.GetCultureInfo("en-GB"):null)??"—";
    public string Hour=>Event.Stamp?.ToLocalTime().ToString("HH:mm:ss")??"";
    public string Title=>Event.Item.Name;
    public string Subtitle=>Event.Label(English)+"  ·  "+UiText.Source(Event.Item.Source);
    public string State=>Event.Finding.State(English);
    public string Badge=>Event.Finding.Strength(English);
    public string Hint=>Title+"\n"+Subtitle+"\n"+Event.Reliability(English)+"\n"+Event.Item.Path;
}

public partial class Explorer
{
    private bool Shield=>_page=="Protection";
    private bool Projects=>_page=="Projects";
    private bool IsCase=>!Search && !Deep;
    private Finding[] _findings=[];
    private readonly Dictionary<(Evidence?,Evidence),Decision> _choices=[];
    private CancellationTokenSource? _casePreview;
    private bool _limited;
    private EventView? CurrentEvent=>Moments.SelectedItem as EventView;
    private void ConfigureCase(bool keep)
    {
        CaseArea.Visibility=IsCase?Visibility.Visible:Visibility.Collapsed;
        WorkArea.Visibility=IsCase?Visibility.Collapsed:Visibility.Visible;
        PathAction.Visibility=ResetLayout.Visibility=WorkArea.Visibility;
        if(_page!="Projects") Map.Children.Clear();
        if(!IsCase)
        {
            _casePreview?.Cancel();
            _findings=[];
            Moments.ItemsSource=null;
            CaseText.Text=CaseFacts.Text="";
            return;
        }
        Actions.Visibility=Visibility.Collapsed;
        Graph.Visibility=Projects?Visibility.Visible:Visibility.Collapsed;
        if(!keep) GraphPanel.Visibility=Visibility.Collapsed;
        Graph.Content=GraphPanel.Visibility==Visibility.Visible?T("Liste","List"):T("Graphe","Graph");
        ShieldSelection.Visibility=Graph.Visibility;
        ShieldSelection.Content=T("Protéger","Protect");
        ShieldSelection.ToolTip=T("Configurer la protection des fichiers sélectionnés","Set up protection for selected files");
        Compare.Content=T("Comparer","Compare");
        Compare.ToolTip=T("Sélectionnez deux versions avec Ctrl ou utilisez la référence","Select two versions with Ctrl or compare with the reference");
        if(Shield)
        {
            Heading.Text="Smart Shield";
            Choose.Content=T("Configurer","Configure");
            Reference.Visibility=Visibility.Collapsed;
            Accept.Visibility=Reject.Visibility=ResetChoice.Visibility=Visibility.Collapsed;
        }
        else Reference.Visibility=Accept.Visibility=Reject.Visibility=ResetChoice.Visibility=Visibility.Visible;
        if(Projects) Heading.Text=T("Projets","Projects");
        Hint.Text=T("Nom, ~projet, path:dossier, after:2026-01-01…","Name, ~project, path:folder, after:2026-01-01…");
        int filter=keep?EventFilter.SelectedIndex:0;
        EventFilter.ItemsSource=_english?new[]{"All events","Related","Backups","Deleted","Metadata only","Unconfirmed","Ranked copies","Rejected","Creation","Modified","Moved / renamed","Recovered","Replacements?"}:
            new[]{"Tout l’historique","Liens détectés","Sauvegardes","Suppressions","Traces seules","À examiner","Copies classées","Rejetés","Création","Modifications","Dépl. / renommage","Récupérations","Remplacements ?"};
        if(Shield) EventFilter.ItemsSource=_english?new[]{"All versions","Preserved","Changes","Ranked copies"}:
            new[]{"Toutes les versions","Préservation","Modifications","Copies classées"};
        EventFilter.SelectedIndex=Math.Max(0,filter);
        Reference.Content=T("Définir la référence","Set reference");
        ClearPin.ToolTip=T("Retirer la référence","Clear reference");
        Analyze.ToolTip=T("Lire jusqu’à 128 fichiers · 1 Gio au total","Read up to 128 files · 1 GiB total");
        RestoreCase.Content=Projects?T("Restaurer le projet…","Restore project…"):T("Restaurer…","Restore…");
        Accept.Content=T("Confirmer","Confirm");
        Reject.Content=T("Rejeter","Reject");
        ResetChoice.Content=T("Annuler le choix","Clear decision");
        InspectCase.Content=T("Détails","Details");
        NoEvents.Text=T("Sélectionnez un fichier dans Recherche ou ajoutez un dossier d’historique. Les traces importées sont aussi consultables ici.",
            "Choose a file in Search or add a history folder. Imported records are also available here.");
    }

    private async Task LoadCase(bool analyze,CancellationToken token)
    {
        var text=Query.Text;
        string? metadata=Projects && text.StartsWith("meta:",StringComparison.OrdinalIgnoreCase)?SearchQuery.Fold(text[5..].Trim()):null;
        var q=new SearchQuery(metadata==null?text:"",Projects);
        if(q.NeedsText) throw new FormatException(T("Utilisez Recherche pour le contenu","Use Search to read contents"));
        var index=Shield || _coverage==null?null:_index;
        var english=_english;
        var pin=Shield?null:_pin;
        var history=Shield?[]:_history.Concat(_deep).ToArray();
        var versions=DataContext is Workspace w?w.Timeline:[];
        if(Shield) versions=versions.Where(c=>c.InVault).ToArray();
        string current=T("Actuel","Current"),vault=T("Coffre","Vault");
        var progress=new Progress<int>(n=>{if(!token.IsCancellationRequested && _query?.Token==token) Activity.Text=$"File DNA   ·   {n} / 128";});
        if(analyze) BusyState(true,"File DNA…");
        var result=await Task.Run(()=>
        {
            var hits=index?.Find(q,token,2000);
            var past=history.Concat(versions.Select(c=>new Evidence(c.InVault?vault:c.Source,c.Name,c.Origin,c.ModifiedUtc,c.Length,Backup:c)));
            var present=hits?.Items.Where(i=>!i.Folder && (q.Scope=="" || (q.Scope=="versions" && FormatInspector.IsBackupName(i.Name)))).Select(i=>Evidence.Existing(i,current))??[];
            if(hits?.Limited==true && index!=null && pin!=null && text.Length==0)
            {
                var sameSize=index.Find(new("size:="+pin.Length),token,256).Items;
                var stem=Path.GetFileNameWithoutExtension(pin.Name);
                var named=stem.Length==0?[]:index.Find(new("\""+stem+"\""),token,256).Items;
                present=present.Concat(sameSize.Concat(named).Where(i=>!i.Folder).Select(i=>Evidence.Existing(i,current)));
            }
            var all=past.Where(r=>{token.ThrowIfCancellationRequested();return q.MatchesRecord(r);}).Concat(present).Distinct()
                .OrderByDescending(r=>pin!=null && LocalPaths.Comparer.Equals(r.Path,pin.Path))
                .ThenByDescending(r=>pin!=null && Path.GetFileNameWithoutExtension(r.Name).Contains(Path.GetFileNameWithoutExtension(pin.Name),StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(r=>pin!=null && r.Length>0 && pin.Length==r.Length)
                .ThenByDescending(r=>FormatInspector.IsBackupName(r.Name)).ThenByDescending(r=>r.When)
                .Take(5001).ToArray();
            return (data:Chronology.Investigate(all.Take(5000).ToArray(),pin,analyze,english,progress,token),
                limited:all.Length>5000 || hits?.Limited==true);
        },token);
        token.ThrowIfCancellationRequested();
        _findings=result.data;
        if(metadata!=null) _findings=_findings.Where(f=>f.Dna is {} dna && dna.Properties.Any(pair=>SearchQuery.Fold(pair.Key+" "+pair.Value).Contains(metadata))).ToArray();
        _limited=result.limited;
        DisplayCase();
        if(metadata!=null && !analyze) NoEvents.Text=T("Lancez File DNA pour examiner les métadonnées du lot.","Run File DNA to inspect batch metadata.");
        if(analyze) Notify($"File DNA  ·  {_findings.Count(f=>f.Dna!=null)} "+T("lus","read")+
            $"  ·  {_findings.Count(f=>f.Failure!=null)} "+T("échecs","failed")+
            $"  ·  {_findings.Count(f=>f.Available && f.Dna==null)} "+T("non analysés","unchecked"));
    }

    private async void AnalyzeClick(object sender,RoutedEventArgs e)
    {
        if(!IsCase || _work!=null) return;
        _query?.Cancel();
        using var job=new CancellationTokenSource();
        _query=job;
        try { await LoadCase(true,job.Token); }
        catch(OperationCanceledException) { }
        catch(Exception error) { Notify(error.Message); }
        finally { if(_query==job) { _query=null; if(_work==null) BusyState(false); } }
    }
    private void FilterCase(object sender,SelectionChangedEventArgs e)
    {
        if(!_changing && IsCase && IsInitialized) DisplayCase();
    }
    private void DisplayCase()
    {
        var previous=CurrentEvent?.Event;
        int filter=EventFilter.SelectedIndex;
        if(Shield) filter=filter switch{1=>13,2=>9,3=>6,_=>0};
        var rows=_findings.Select(f=>f with {Choice=_choices.GetValueOrDefault((_pin,f.Item))});
        var events=Chronology.Build(rows,default);
        var list=events.Where(m=>filter switch {
            1=>m.Finding.Related,2=>m.Finding.Backup,3=>m.Finding.Deleted,4=>!m.Item.CanCopy,
            5=>m.Finding.Choice==Decision.Open && m.Finding.Link.Strength<Affinity.Identical,
            6=>m.Finding.Available && m.Finding.Choice!=Decision.Rejected,7=>m.Finding.Choice==Decision.Rejected,
            8=>m.Type==EventType.Created,9=>m.Type==EventType.Modified,10=>m.Type is EventType.Renamed or EventType.Moved,
            11=>m.Type==EventType.Recovered,12=>m.Type==EventType.Replacement,13=>m.Type==EventType.Preserved,_=>true});
        if(filter==6) list=list.DistinctBy(m=>m.Item).OrderByDescending(m=>m.Finding.Priority);
        if(Projects) list=list.DistinctBy(m=>m.Item);
        var items=list.Select(m=>new EventView(m,_english)).ToArray();
        TimeSteps.Visibility=!Projects && items.Length>1?Visibility.Visible:Visibility.Collapsed;
        PrevStep.ToolTip=T("Événement précédent","Previous event");
        NextStep.ToolTip=T("Événement suivant","Next event");
        System.Windows.Automation.AutomationProperties.SetName(PrevStep,PrevStep.ToolTip.ToString());
        System.Windows.Automation.AutomationProperties.SetName(NextStep,NextStep.ToolTip.ToString());
        Moments.ItemsSource=items;
        if(items.Length==0 && _findings.Length>0)
            NoEvents.Text=T("Aucune correspondance pour ce filtre. Changez de filtre ou lancez File DNA.","No events match this filter. Try another filter or run File DNA.");
        else if(items.Length==0) NoEvents.Text=T("Aucune trace trouvée. Ajoutez un historique ou modifiez la recherche.","No records found. Add history or change the query.");
        NoEvents.Visibility=items.Length==0?Visibility.Visible:Visibility.Collapsed;
        CaseStatus.Text=$"{items.Length:N0}  ·  "+(_limited?T("Limite atteinte   ·   ","Limited   ·   "):"")+(_pin?.Name??T("Toutes les sources","All sources"));
        if(Shield)
        {
            CaseStatus.Text=$"{items.Length} "+T("événements du coffre","vault events");
            if(items.Length==0) NoEvents.Text=T("Aucune version ici. Ouvrez Configurer pour protéger vos fichiers et régler la rétention.","No versions here. Choose Configure to protect files and set retention.");
        }
        ClearPin.Visibility=Shield || _pin==null?Visibility.Collapsed:Visibility.Visible;
        Moments.SelectedItem=items.FirstOrDefault(v=>v.Event.Item==previous?.Item && v.Event.Type==previous.Type)??items.FirstOrDefault();
        if(Moments.SelectedItem!=null) Moments.ScrollIntoView(Moments.SelectedItem);
        ShowFinding();
        if(GraphPanel.Visibility==Visibility.Visible) DrawGraph();
    }

    private void SetReference(object sender,RoutedEventArgs e)
    {
        if(CurrentEvent is not {} view) return;
        _pin=view.Event.Item;
        EventFilter.SelectedIndex=0;
        RunQuery();
    }
    private void Unpin(object sender,RoutedEventArgs e){ _pin=null; EventFilter.SelectedIndex=0; RunQuery(); }
    private void DecideClick(object sender,RoutedEventArgs e)
    {
        if(CurrentEvent is not {} view || _pin==null || view.Event.Item==_pin) return;
        var key=(_pin,view.Event.Item);
        if(sender==ResetChoice) _choices.Remove(key);
        else _choices[key]=sender==Accept?Decision.Confirmed:Decision.Rejected;
        DisplayCase();
    }
    private void InspectClick(object sender,RoutedEventArgs e)
    {
        CaseInspector.Visibility=CaseInspector.IsVisible?Visibility.Collapsed:Visibility.Visible;
        ShowFinding();
    }
    private void StepEvent(object sender,RoutedEventArgs e)
    {
        int next=Moments.SelectedIndex+(sender==PrevStep?-1:1);
        if(next<0 || next>=Moments.Items.Count || Moments.SelectedItems.Count>1) return;
        Moments.SelectedIndex=next;
        Moments.ScrollIntoView(Moments.Items[next]);
    }

    private void MomentSelected(object sender,SelectionChangedEventArgs e)=>ShowFinding();
    private async void ShowFinding()
    {
        _casePreview?.Cancel();
        var v=CurrentEvent;
        var f=v?.Event.Finding;
        bool one=Moments.SelectedItems.Count==1;
        int index=Moments.SelectedIndex;
        Position.Text=one?$"{index+1} / {Moments.Items.Count}":$"× {Moments.SelectedItems.Count}";
        PrevStep.IsEnabled=one && index>0;
        NextStep.IsEnabled=one && index+1<Moments.Items.Count;
        Reference.IsEnabled=one && f!=null && f.Item!=_pin;
        Accept.IsEnabled=Reject.IsEnabled=Reference.IsEnabled && _pin!=null;
        ResetChoice.IsEnabled=Accept.IsEnabled && f?.Choice!=Decision.Open;
        ShieldSelection.IsEnabled=Projects && !Investigation.Active && v!=null && SelectedPaths().Length>0;
        Compare.IsEnabled=ComparePair()!=null;
        RestoreCase.IsEnabled=Projects?!Investigation.Active && Moments.Items.Count>0:!Investigation.Active && one && f?.Available==true && f.Choice!=Decision.Rejected;
        CaseName.Text=v?.Title??T("Inspection","Inspection");
        CaseBadge.Text=CaseReason.Text=CaseFacts.Text=CaseText.Text="";
        if(v==null || f==null)
        {
            CaseBadge.Text=Shield?T("Surveillance facultative","Optional monitoring"):T("Sources et indices","Sources and evidence");
            CaseReason.Text=Shield?T("La protection conserve les versions après une lecture stable. Vérifiez le coffre dans Paramètres.","Protection saves stable versions. Verify the vault in Settings."):
                T("Une trace seule ne contient pas le document. Ajoutez une sauvegarde ou une image de travail.","A record alone has no document bytes. Add a backup or working image.");
            return;
        }
        if(!CaseInspector.IsVisible) return;
        var item=f.Item;
        CaseBadge.Text=v.Badge+"  ·  "+v.State;
        CaseReason.Text=(f.Link.Reason.Length>0?f.Link.Reason:(_pin==null?T("Définissez une référence pour étudier les liens.","Set a reference to inspect relationships."):
            f.Link.Strength==Affinity.Reference?T("Point de départ de l’analyse","Investigation reference"):T("Aucun lien démontré","No proven link")))+
            (f.Link.Strength==Affinity.Hint?T("\nIndice insuffisant pour conclure.","\nInsufficient evidence."):"");
        if(Shield) CaseReason.Text=T("Version du coffre. Sélectionnez deux fichiers avec Ctrl pour les comparer.","Vault version. Ctrl-select two items to compare.");
        CaseFacts.Text=v.Subtitle+"\n"+v.Event.Reliability(_english)+"\n"+
            (item.PreviousName==null?"":item.PreviousName+" → "+item.Name+"\n")+
            T("Structure","Integrity")+"   ·   "+f.Integrity(_english)+"\n"+
            (f.Available?T("Copie à vérifier","Verify on copy"):T("Restauration indisponible","Restore unavailable"))+
            (item.Length>0?"   ·   "+Display.Size(item.Length):"");
        if(EventFilter.SelectedIndex==6 || (Shield && EventFilter.SelectedIndex==3)) CaseFacts.Text+="\n"+T("Priorité","Priority")+" · "+
            (item.Hash==null?T("hors fragment","non-fragment"):T("extraction limitée","partial extraction"))+
            (f.Related?T(" · lien retenu"," · related"):"")+(item.Backup?.InVault==true?T(" · coffre"," · vault"):"")+
            (item.When==null?T(" · sans date"," · undated"):"");
        if(f.Dna is {} fingerprint && f.Related)
        {
            int others=_findings.Where(x=>x.Available && x.Dna!=null && x.Dna.Hash!=fingerprint.Hash &&
                (x with { Choice=_choices.GetValueOrDefault((_pin,x.Item)) }).Related)
                .Select(x=>x.Dna!.Hash).Distinct().Count();
            CaseFacts.Text+="\n"+T("Autres contenus liés","Other related contents")+" · "+others;
        }
        CaseText.Text=f.Failure??"";
        if(f.Dna==null && f.Available && item.Length<=FileDna.ParseLimit)
        {
            using var preview=new CancellationTokenSource();
            _casePreview=preview;
            try
            {
                var dna=await Task.Run(()=>FileDna.Read(item,preview.Token).Dna);
                if(preview.IsCancellationRequested) return;
                f=f with {Dna=dna};
            }
            catch(Exception error) { if(preview.IsCancellationRequested) return; CaseText.Text=error.Message; }
            finally { if(_casePreview==preview) _casePreview=null; }
        }
        if(f.Dna is {} dnaInfo)
        {
            CaseText.Text=dnaInfo.Signature+"  ·  "+f.Integrity(_english)+(dnaInfo.Limited?T(" · extrait"," · limited"):"")+
                "\n"+string.Join("\n",dnaInfo.Properties.Select(p=>p.Key+"   "+p.Value))+"\n"+dnaInfo.Sample+
                "\n\nSHA-256\n"+dnaInfo.Hash;
        }
        CaseText.Text+="\n\n"+item.Path;
    }
    private async void RestoreClick(object sender,RoutedEventArgs e)
    {
        if(Projects) {await RestoreProject(); return;}
        if(!RestoreCase.IsEnabled || CurrentEvent is not {} v || Investigation.Active) return;
        string? folder=WorkspaceDialogs.Browse(Owner,T("Destination sur disque sain","Destination on a safe disk"),null,false).FirstOrDefault();
        if(folder==null) return;
        await Work(async token=>
        {
            string path=await Task.Run(()=>v.Event.Item.Export(folder,token,v.Event.Finding.Dna?.Hash),token);
            var info=new FileInfo(path);
            var copy=new SearchItem(path,info.Length,info.LastWriteTimeUtc,info.CreationTimeUtc,info.Attributes);
            _history.Add(Evidence.Existing(copy,"CHRONOAERIS") with {RecoveredUtc=DateTime.UtcNow});
            if(IsCase) RunQuery();
            Notify(T("Copie vérifiée","Verified copy")+" · "+info.Name);
        },false);
    }
}
