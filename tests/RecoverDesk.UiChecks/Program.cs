using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RecoverDesk.App;
using RecoverDesk.Core;

namespace RecoverDesk.UiChecks;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2) throw new ArgumentException("Indiquez un dossier pour les captures. Ajoutez --idle-monitor pour la mesure avec protection.");
        string evidence = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(evidence);
        string scratch = Path.Combine(Path.GetTempPath(), "RecoverDesk-UI-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        if (args.Contains("--stress") && Environment.GetEnvironmentVariable("SAVETRACE_RENDER")!="hardware")
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Chronoaeris;component/Theme.xaml", UriKind.Relative) });
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        app.Startup += async (_, _) =>
        {
            int code = 0;
            try { await Verify(evidence, scratch, args.Length == 2 && args[1] == "--idle-monitor"); }
            catch (Exception error) { Console.Error.WriteLine(error); code = 1; }
            finally
            {
                if (LocalPaths.Within(scratch, Path.GetFullPath(Path.GetTempPath())) &&
                    Path.GetFileName(scratch).StartsWith("RecoverDesk-UI-", StringComparison.Ordinal))
                    for(int retry=0; ;retry++)
                    {
                        try { Directory.Delete(scratch,recursive:true); break; }
                        catch (DirectoryNotFoundException) { break; }
                        catch (IOException) when (retry<6) { await Task.Delay(50 << retry); }
                    }
                app.Shutdown(code);
            }
        };
        return app.Run();
    }

    // A hosted Windows desktop can cap the normal tracking size below the
    // requested viewport. Pin only the test window's lower bound for each
    // measurement, including the return to the application's minimum size.
    private static void SizeTestWindow(MainWindow window, double width, double height)
    {
        window.MinWidth = width;
        window.MinHeight = height;
        window.Width = width;
        window.Height = height;
        Console.WriteLine($"WPF target {width} x {height}, desktop {SystemParameters.PrimaryScreenWidth} x {SystemParameters.PrimaryScreenHeight}");
    }

    private static async Task Verify(string evidence, string scratch, bool measureMonitoring)
    {
        if (Environment.GetEnvironmentVariable("CHRONOAERIS_RESTORED_LAYOUT") is { } restored)
        {
            string json = File.ReadAllText(Path.Combine(restored, "layout-v2.json"));
            var layout = LayoutPreferences.Load(restored);
            Assert(System.Text.Json.JsonSerializer.Serialize(layout) == json, "Restored layout could not be read exactly");
            Assert(layout.Save(scratch) && File.ReadAllText(Path.Combine(scratch, "layout-v2.json")) == json,
                "Layout round trip");
            File.Delete(Path.Combine(scratch, "layout-v2.json"));
            Console.WriteLine("PASS Restored layout: load and byte-exact round trip");
        }
        string fixture = Directory.CreateDirectory(Path.Combine(scratch, "fixtures")).FullName;
        var profile = new Settings { VaultParent = scratch, Destination = Path.Combine(scratch, "recuperation") };
        var dialogs = new TestDialogs(fixture, profile.Destination);
        var workspace = new Workspace(dialogs, new SettingsStore(scratch), profile);
        var main = new MainWindow(scratch) { DataContext = workspace };
        SizeTestWindow(main, 1100, 720);
        main.Show();
        workspace.Initialize();
        await Wait(() => workspace.FolderCommand.CanExecute(null));
        await Wait(()=>main.Browser.Heading.Text=="Search" && main.ThemeText.Text=="Dark mode");
        Assert(workspace.Types[0]=="All types" && workspace.ProgressText=="Ready to scan","English default");
        Assert(main.Browser.EmptyEmblem.IsVisible && main.Browser.EmptyTitle.Text == "Your search space",
            "Initial Search workspace");
        Assert(main.Browser.EmptyDetail.Text == "Select folders to create your first index. Files remain in place.",
            "Initial Search hint");
        await Render(main, evidence, "english-light", [96, 120, 144, 192]);
        Assert(main.Title == "CHRONOAERIS" && main.Icon != null && main.Logo.Source != null, "Product identity");
        var about = new AboutWindow { Owner = main };
        about.Show();
        await Render(about, evidence, "about", [96]);
        Assert(about.Title.Contains("CHRONOAERIS") && about.VersionLabel.Text.Contains("Ali Jamil"), "About");
        about.Close();
        SizeTestWindow(main, 1450, 870);
        await Render(main, evidence, "search-light-wide", [96]);
        SizeTestWindow(main, 1100, 720);
        main.Browser.Query.Text = "unindexed";
        await Wait(() => main.Browser.EmptyTitle.Text == "No indexed folders" && !main.Browser.EmptyEmblem.IsVisible);
        main.Browser.Query.Clear();
        await Wait(() => main.Browser.EmptyEmblem.IsVisible);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Light mode");
        main.SaveLayout();
        var initial=LayoutPreferences.Load(scratch);
        Assert(initial.Dark && initial.English,"English dark preferences");
        await Render(main, evidence, "english-dark", [96, 120, 144, 192]);
        SizeTestWindow(main, 1000, 620);
        await Render(main, evidence, "search-dark-compact", [96]);
        Assert(main.Browser.EmptyEmblem.IsVisible && main.Browser.EmptyEmblem.ActualWidth <= 184,
            "Compact Search artwork");
        SizeTestWindow(main, 1100, 720);
        Click(main.ThemeButton);
        Click(main.LanguageButton);
        await Wait(()=>main.Browser.Heading.Text=="Recherche" && main.ThemeText.Text=="Thème sombre");
        Assert(workspace.Types[0]=="Tous les types","Français");
        await Render(main, evidence, "accueil");
        Assert(main.Browser.IsVisible, "Démarrage de la recherche");
        var demo=Directory.CreateDirectory(Path.Combine(scratch,"demo")).FullName;
        File.WriteAllText(Path.Combine(demo,"Façade principale.txt"),"Atelier Horizon\nLot 04 · Façade principale\n\nFacture 421\nParement en pierre claire\nSurface relevée : 86 m²\n\nContrôle des menuiseries et des joints avant réception.");
        WriteDemo(demo);
        var storage=Path.Combine(scratch,"index");
        new SearchIndex(storage).Build([demo],[],null,default);
        main.Browser.Start(storage);
        await Wait(()=>main.Browser.Table.Items.Count==12 && main.Browser.Refresh.IsEnabled);
        Assert(!main.Browser.EmptyEmblem.IsVisible && !main.Browser.Empty.IsVisible,
            "Populated Search has no empty overlay");
        var refresh = main.Browser.Reindex([demo]);
        Assert(!main.Browser.EmptyEmblem.IsVisible && main.Browser.Activity.Text.Contains("Indexation"),
            "Indexing uses the progress indicator and keeps the emblem hidden");
        await refresh;
        main.Browser.Query.Text = "introuvable-vérification";
        await Wait(() => main.Browser.Empty.IsVisible && main.Browser.EmptyTitle.Text == "Aucun résultat");
        Assert(!main.Browser.EmptyEmblem.IsVisible, "No-match view has no emblem");
        await Render(main, evidence, "search-no-results", [96]);
        main.Browser.Query.Text = "size:>invalide";
        await Wait(() => main.Browser.EmptyTitle.Text == "Recherche indisponible");
        Assert(!main.Browser.EmptyEmblem.IsVisible, "Error view has no emblem");
        main.Browser.Query.Clear();
        await Wait(() => main.Browser.Table.Items.Count == 12);
        Assert(main.Browser.Table.Columns[4].Visibility==Visibility.Visible,"Chemin initial");
        main.Browser.PathAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert(main.Browser.Table.Columns[4].Visibility==Visibility.Collapsed,"Masquage du chemin");
        main.Browser.Query.Text="façade";
        await Wait(()=>main.Browser.Table.Items.Count==1 && main.Browser.Query.Text=="façade");
        await Task.Delay(175);
        await Render(main,evidence,"universelle",[96,144,192]);
        var input=main.Browser.Query;
        var host=(ScrollViewer)input.Template.FindName("PART_ContentHost",input);
        Assert(host.ViewportHeight>=input.GetRectFromCharacterIndex(0).Height-0.5,"Recherche universelle tronquée");
        Assert(main.RecoveryPage.Children.Count==0,"Deferred recovery");
        if(Environment.GetCommandLineArgs().Contains("--stress")) await Stress(main,evidence,scratch,demo);
        await VerifyInteractions(main,evidence,scratch);
        Click(main.ThemeButton);
        Click(main.LanguageButton);
        await Wait(()=>main.Browser.Heading.Text=="Search");
        await Render(main,evidence,"dark",[96]);
        Click(main.LanguageButton);
        Click(main.ThemeButton);
        await Wait(()=>main.Browser.Heading.Text=="Recherche");
        await VerifyCases(main,evidence,demo);
        main.Navigate("Deep");
        Assert(main.Browser.Heading.Text=="Scan avancé","Scan avancé");
        var deep=Directory.CreateDirectory(Path.Combine(scratch,"signature")).FullName;
        File.WriteAllText(Path.Combine(deep,"Plan.out"),"0\nSECTION\n2\nENTITIES\n0\nLINE\n8\nWall\n0\nENDSEC");
        await main.Browser.ScanFolders([deep]);
        Assert(main.Browser.Table.Items.OfType<Evidence>().Single().Backup?.Format.OutputExtension==".dxf","DXF");
        await Wait(()=>!main.Browser.Notice.IsVisible);
        await Render(main,evidence,"deep",[96]);
        main.Navigate("Protection");
        await Wait(()=>main.Browser.Heading.Text=="Smart Shield" && main.Browser.CaseArea.IsVisible);
        await Render(main,evidence,"shield",[96]);
        main.Navigate("Deep");
        Click(main.RailToggle);
        await Wait(()=>!main.Compact && main.Rail.ActualWidth==220);
        main.Navigate("Recovery");
        await Render(main,evidence,"recuperation");
        Assert(main.ActualWidth == 1100 && main.ActualHeight == 720, "Dimensions de la fenêtre inattendues.");
        Console.WriteLine($"Fenêtre réelle {main.ActualWidth} × {main.ActualHeight} unités WPF. DPI de la session {VisualTreeHelper.GetDpi(main).PixelsPerInchX}.");

        var dwg = new byte[200];
        "AC1032"u8.CopyTo(dwg);
        dwg[31] = 1;
        File.WriteAllBytes(Path.Combine(fixture, "Plan stationnement.bak"), dwg);
        dwg[31] = 2;
        File.WriteAllBytes(Path.Combine(fixture, "Plan stationnement.dwg"), dwg);
        File.SetLastWriteTimeUtc(Path.Combine(fixture, "Plan stationnement.bak"), DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(Path.Combine(fixture, "Compte-rendu réunion.asd"), "Sauvegarde native de test.");
        File.WriteAllText(Path.Combine(fixture, "Budget menuiserie.xlsx"), "Fichier interrompu pour le test.");
        File.WriteAllText(Path.Combine(fixture, "Bordereau.tmp"),
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\nxref\n0 2\n0000000000 65535 f \n0000000009 00000 n \ntrailer\n<< /Size 2 /Root 1 0 R >>\nstartxref\n45\n%%EOF\n"
                .Replace("\n45\n", "\n" + "%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\n".Length + "\n"));
        var folder = Descendants<Button>(main).Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Choisir un dossier");
        Click(folder);
        await Wait(() => workspace.FolderCommand.CanExecute(null) && workspace.Rows.Count == 4);
        var grid = (DataGrid)main.FindName("Results");
        Assert(grid.Columns.Count == 7, "Sept colonnes sont requises.");
        await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        Console.WriteLine($"Grille {grid.ActualWidth:F1} / {string.Join(", ",grid.Columns.Select(c=>c.ActualWidth))}");
        Assert(grid.Columns.Sum(column => column.ActualWidth) <= grid.ActualWidth + 2, "Débordement horizontal des colonnes.");
        grid.SelectedItem = workspace.Rows.First(row => row.Count == 2);
        await Render(main, evidence, "resultats");
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème clair");
        await Render(main,evidence,"recuperation-sombre",[96]);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème sombre");
        Assert(workspace.VersionsCommand.CanExecute(null), "Action de versions indisponible.");
        workspace.VersionsCommand.Execute(null);
        Assert(dialogs.SeenVersions == 2, "Les deux versions ne sont pas disponibles.");
        var search = (TextBox)main.FindName("SearchBox");
        search.Focus();
        search.SetCurrentValue(TextBox.TextProperty, "Façade, Égypte");
        await Render(main, evidence, "recherche", [96, 144, 192]);
        var textHost = (ScrollViewer)search.Template.FindName("PART_ContentHost", search);
        Rect firstCharacter = search.GetRectFromCharacterIndex(0);
        double expectedLeft = search.BorderThickness.Left + search.Padding.Left;
        Assert(!firstCharacter.IsEmpty && Math.Abs(firstCharacter.Left - expectedLeft) <= 2 &&
            textHost.ViewportHeight >= firstCharacter.Height - 0.5,
            $"Le texte de recherche doit rester visible. Position {firstCharacter.Left:F1}, " +
            $"hauteur de ligne {firstCharacter.Height:F1}, zone visible {textHost.ViewportHeight:F1}.");
        search.SetCurrentValue(TextBox.TextProperty, "reunion");
        await Wait(() => workspace.Rows.Count == 1 && workspace.Rows[0].Name.EndsWith(".asd"));
        search.SetCurrentValue(TextBox.TextProperty, "");
        await Wait(() => workspace.Rows.Count == 4);
        var cad = Descendants<ToggleButton>(main).Single(button => button.DataContext is FormatTile { Kind: DocumentKind.AutoCad });
        ((IToggleProvider)new ToggleButtonAutomationPeer(cad).GetPattern(PatternInterface.Toggle)).Toggle();
        await Wait(() => workspace.Rows.Count == 1 && cad.IsChecked == true);
        Click((Button)main.FindName("SelectAllButton"));
        await Wait(() => grid.SelectedItems.Count == 1);
        var restore = Descendants<Button>(main).Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Récupérer");
        await Wait(()=>restore.IsEnabled);
        Click(restore);
        await Wait(() => File.Exists(Path.Combine(profile.Destination, "Plan stationnement.dwg")) && dialogs.LastMessage is not null);
        Assert(dialogs.LastMessage!.Contains("1 copie(s) vérifiée(s)"), "La réussite n’a pas été affichée.");
        workspace.ResetCommand.Execute(null);
        await Wait(() => workspace.Rows.Count == 4);
        workspace.TypeFilter = "BAK";
        Assert(workspace.Rows.Single().Name.EndsWith(".bak") && workspace.Rows.Single().Count == 2,
            "Le filtre de type doit afficher une version BAK avec accès à tout le groupe.");
        workspace.ResetCommand.Execute(null);
        workspace.TypeFilter="BAK";
        workspace.DateFilter=workspace.DateOptions[3];
        Click(main.LanguageButton);
        await Wait(()=>workspace.Types[0]=="All types" && workspace.DateFilter=="Last 30 days");
        Assert(workspace.TypeFilter=="BAK" && workspace.Rows.Count==1,"Recovery filters retained");
        workspace.ResetCommand.Execute(null);
        await Wait(()=>workspace.Rows.Count==4);
        await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        var statuses=main.RecoveryStatusFilter;
        Console.WriteLine($"Recovery filter {statuses.Items.Count} {statuses.SelectedIndex} {statuses.SelectedItem} {statuses.SelectionBoxItem} {string.Join("/",Descendants<TextBlock>(statuses).Select(t=>t.Text))}");
        await Wait(()=>Descendants<TextBlock>(statuses).Any(t=>t.Text=="All statuses"));
        await Render(main,evidence,"recovery-en",[96]);
        statuses.SetCurrentValue(ComboBox.SelectedIndexProperty,2);
        await Wait(()=>workspace.Rows.Count==1 && workspace.Rows[0].Item.Format.Status==RecoveryStatus.Partial);
        Click(main.LanguageButton);
        await Wait(()=>workspace.Types[0]=="Tous les types" && statuses.SelectedIndex==2);
        workspace.ResetCommand.Execute(null);
        await Wait(()=>Descendants<TextBlock>(main.RecoveryStatusFilter).Any(t=>t.Text=="Tous les états"));
        main.SaveLayout();
        Assert(!LayoutPreferences.Load(scratch).English && !LayoutPreferences.Load(scratch).Dark,"French light preferences");
        Console.WriteLine("EN/FR, light/dark, filters and persisted preferences OK");
        var settings = new SettingsWindow(profile, 0) { Owner = main };
        settings.Show();
        await Render(settings, evidence, "parametres", [144]);
        settings.Close();
        if (measureMonitoring) await MeasureMonitoring(evidence, profile, fixture);
        await workspace.Stop();
        main.Close();
        Console.WriteLine("UI OK : analyse, recherche sans accents, filtres, sélection, versions, récupération et dimensions. Captures à 96 et 144 PPP.");
    }

    private static void WriteDemo(string folder)
    {
        string[] names=["Atelier Horizon.dwg","Budget prévisionnel.xlsx","Contrat de mission.docx",
            "Coupe longitudinale.dxf","Dossier technique.pdf","Élévation nord.dwg","Notice de calcul.pdf",
            "Planning du chantier.xlsx","Relevé géomètre.csv","Vue intérieure.jpg","Zone piétonne.dwg"];
        for(int i=0;i<names.Length;i++)
        {
            string path=Path.Combine(folder,names[i]);
            File.WriteAllBytes(path,new byte[1024*(13+7*i)]);
            File.SetLastWriteTime(path,new DateTime(2026,10,21,14,30,0).AddHours(-7*i));
        }
    }

    private static async Task VerifyCases(MainWindow main,string evidence,string demo)
    {
        var files=main.Browser;
        files.Query.Text="Retrouve mes fichiers Excel";
        await Wait(()=>files.Interpreted.IsVisible && files.Table.Items.Count==2);
        await Render(main,evidence,"naturelle",[96]);
        Click(files.Interpreted);
        await Wait(()=>files.Query.Text=="ext:xlsx,xlsm,xls" && !files.Interpreted.IsVisible);
        files.Query.Clear();
        await Wait(()=>files.Table.Items.Count==12);
        var original=Path.Combine(demo,"Façade principale.txt");
        var copy=Path.Combine(demo,"Horizon · révision 02.txt");
        File.WriteAllText(copy,File.ReadAllText(original).Replace("86 m²","92 m²")+"\nVisa du bureau de contrôle");
        File.Copy(original,Path.Combine(demo,"A4276.tmp"));
        await files.Reindex([demo]);
        await Wait(()=>files.Table.Items.Count==14);
        files.Table.SelectedItem=files.Table.Items.OfType<Evidence>().Single(r=>r.Name.Contains("Façade"));
        Click(files.History);
        await Wait(()=>files.Moments.Items.Count==29 && !files.BusyBar.IsVisible);
        Click(files.Analyze);
        await Wait(()=>files.Moments.Items.OfType<EventView>().Any(v=>v.Event.Finding.Link.Strength==Affinity.Identical));
        files.EventFilter.SelectedIndex=1;
        Assert(files.Moments.Items.Count==7,"Filtre des liens DNA");
        files.Moments.SelectedIndex=0;
        Click(files.NextStep);
        await Wait(()=>files.Moments.SelectedIndex==1);
        Click(files.PrevStep);
        await Wait(()=>files.Moments.SelectedIndex==0 && !files.PrevStep.IsEnabled);
        files.Moments.SelectedItem=files.Moments.Items.OfType<EventView>().First(v=>v.Event.Item.Path==copy);
        await Wait(()=>files.CaseText.Text.Contains("92 m²") && files.Notice.Visibility==Visibility.Collapsed);
        Click(main.RailToggle);
        await Wait(()=>!main.Compact && main.Rail.ActualWidth==220);
        await Render(main,evidence,"time-machine",[96,144]);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème clair");
        await Render(main,evidence,"orbite",[96,144]);
        Click(main.ThemeButton);
        Click(main.RailToggle);
        await Wait(()=>main.Compact && main.Rail.ActualWidth==56);
        Click(files.Reject);
        await Wait(()=>files.Moments.Items.Count==5);
        files.EventFilter.SelectedIndex=7;
        Click(files.Accept);
        await Wait(()=>files.Moments.Items.Count==0);
        files.EventFilter.SelectedIndex=1;
        Assert(files.Moments.Items.Count==7,"Correction du lien");
        var newView=files.Moments.Items.OfType<EventView>().First(v=>v.Event.Item.Path==copy);
        files.Moments.SelectedItem=newView;
        Click(files.Compare);
        await Wait(()=>Application.Current.Windows.OfType<CompareWindow>().Any());
        var dialog=Application.Current.Windows.OfType<CompareWindow>().Single();
        Assert(dialog.Differences.Items.OfType<Difference>().Any(r=>r.Right.Contains("92 m²")),"Comparaison du texte");
        await Render(dialog,evidence,"smart-compare",[96]);
        dialog.Close();
        await Wait(()=>!files.BusyBar.IsVisible);
        main.Navigate("Projects");
        await Wait(()=>files.Moments.Items.Count==14 && !files.BusyBar.IsVisible);
        Click(main.ThemeButton);
        Click(files.Analyze);
        await Wait(()=>files.Moments.Items.OfType<EventView>().Any(v=>v.Event.Finding.Link.Strength==Affinity.Identical));
        files.EventFilter.SelectedIndex=1;
        Click(files.Graph);
        await Wait(()=>files.GraphPanel.IsVisible && files.Map.Children.Count>5 && !files.Notice.IsVisible);
        await Render(main,evidence,"projets",[96,144]);
        Click(files.Map.Children.OfType<Button>().Last());
        await Wait(()=>!files.GraphPanel.IsVisible);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème sombre");
        Click(main.LanguageButton);
        await Wait(()=>files.Heading.Text=="Projects" && files.EventFilter.SelectedIndex==1);
        Assert(files.Moments.Items.Count==3 && files.Moments.Items.OfType<EventView>().Any(v=>v.Event.Finding.Choice==Decision.Confirmed),"DNA preserved across language changes");
        files.EventFilter.SelectedIndex=0;
        await Wait(()=>files.Moments.Items.Count>=14);
        Assert(files.ShieldSelection.Content.ToString()=="Protect","Protection EN");
        Click(main.LanguageButton);
        await Wait(()=>files.Heading.Text=="Projets");
        var parent=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(demo)!,"Security")).FullName;
        var config=new Settings{VaultParent=parent,Destination=@"C:\Demo\Restore"};
        var vault=new Vault(config.VaultPath);
        var sample=Path.Combine(parent,"Vault-example.bak");
        var payload=new byte[512];
        "AC1032"u8.CopyTo(payload);
        payload[100]=7;
        File.WriteAllBytes(sample,payload);
        var backup=new Scanner(new()).Scan([new(parent,"Vault",Recursive:false)],[],false,null,default)
            .Candidates.Single(c=>c.Origin==sample);
        vault.Preserve(backup,config,DateTime.UtcNow,default);
        var testSettings=new SettingsWindow(config with {VaultParent=Path.Combine("%TEMP%",Path.GetFileName(Path.GetDirectoryName(parent)!),Path.GetFileName(parent))},
            vault.Snapshot().Bytes){Owner=main};
        testSettings.Show();
        await Wait(()=>testSettings.KeyLabel.Text.Contains("DPAPI"));
        Click(testSettings.VerifyVault);
        await Wait(()=>testSettings.StorageLabel.Text.Contains("1 vérifiée · 0 invalides"));
        await Wait(()=>testSettings.KeyLabel.Text.Contains("Dernier contrôle"));
        await Render(testSettings,evidence,"vault-verified",[96]);
        testSettings.Close();
        Console.WriteLine("File DNA, Time Machine, comparaison, vérification du coffre et graphe OK");
    }

    private static async Task VerifyInteractions(MainWindow main,string evidence,string scratch)
    {
        var files=main.Browser;
        var table=files.Table;
        Assert(main.Rail.ActualWidth==220,"Barre initiale");
        Click(main.MotionButton);
        await Wait(()=>!main.ReducedMotion || SystemParameters.HighContrast);
        Click(main.RailToggle);
        await Wait(()=>main.Compact);
        if (!main.ReducedMotion)
        {
            Assert(main.Rail.HasAnimatedProperties,"L’animation doit être active");
            Console.WriteLine("Animation de largeur démarrée.");
        }
        await Wait(()=>main.Rail.ActualWidth==56);
        Assert(main.Navigation.Children.OfType<Button>().All(b=>b.ToolTip!=null),"Infobulles");
        table.SelectedIndex=0;
        Click(files.PreviewToggle);
        await Wait(()=>files.Details.Text.Contains("Facture 421"));
        files.PopulateMenu();
        Assert(table.ContextMenu.Items.Count>=5 && table.ContextMenu.Items.OfType<MenuItem>().First().IsEnabled,"Menu fichier");
        files.Query.Clear();
        await Wait(()=>table.Items.Count==12);
        Click(files.Extra);
        await Wait(()=>files.Advanced.IsVisible);
        files.Extension.Text="dwg";
        await Wait(()=>table.Items.Count==3);
        Click(files.Reset);
        await Wait(()=>table.Items.Count==12);
        Click(files.Extra);
        await Wait(()=>!files.Advanced.IsVisible);
        var header=Descendants<DataGridColumnHeader>(table).First(h=>h.Column==table.Columns[0]);
        Assert(table.Columns[0].CanUserSort,"Colonne Nom non triable");
        typeof(DataGridColumnHeader).GetMethod("OnClick",System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)!.Invoke(header,null);
        await Wait(()=>table.Columns[0].SortDirection!=null);
        var current=table.Items.OfType<Evidence>().Single(r=>r.Name.Contains("Façade"));
        table.SelectedItem=current;
        await Wait(()=>files.Details.Text.Contains("Facture 421"));
        files.PreviewColumn.Width=new GridLength(318);
        files.Divider.RaiseEvent(new DragCompletedEventArgs(30,0,false){RoutedEvent=Thumb.DragCompletedEvent});
        await Wait(()=>files.PreferredWidth==318);
        await Wait(()=>files.Notice.Visibility==Visibility.Collapsed);
        await Render(main,evidence,"apercu",[96,144,192]);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème clair");
        await Render(main,evidence,"apercu-sombre",[96]);
        Click(main.ThemeButton);
        await Wait(()=>main.ThemeText.Text=="Thème sombre");
        SizeTestWindow(main, 1360, 824);
        await Wait(()=>main.ActualWidth==1360 && main.ActualHeight==824);
        await Render(main,evidence,"inspection-locale",[96]);
        SizeTestWindow(main, 1000, 620);
        await Wait(()=>main.ActualWidth==1000 && main.ActualHeight==620);
        await Render(main,evidence,"petite",[96]);
        SizeTestWindow(main, 1100, 720);
        await Wait(()=>main.ActualWidth==1100);
        table.Columns[1].Width=new DataGridLength(111);
        main.SaveLayout();
        var saved=LayoutPreferences.Load(scratch);
        Assert(saved.Compact && !saved.ShowPath && saved.Preview && saved.PreviewWidth==318 && saved.Files![1].Value==111,"Disposition sauvegardée");
        var reopened=new MainWindow(scratch){DataContext=main.DataContext};
        reopened.Show();
        await Wait(()=>reopened.IsLoaded);
        Assert(reopened.Compact && reopened.Browser.PreviewVisible && reopened.Browser.Table.Columns[1].Width.Value==111,"Disposition restaurée");
        reopened.Close();
        Click(files.PreviewToggle);
        Click(main.MotionButton);
        await Wait(()=>main.ReducedMotion);
        Click(main.RailToggle);
        await Wait(()=>!main.Compact && main.Rail.ActualWidth==220);
        Assert(main.Rail.ReadLocalValue(FrameworkElement.WidthProperty).Equals(220d),"Mode réduit");
        await Task.Delay(3100);
        await Render(main,evidence,"liste",[96,144]);
        var scope=Directory.CreateDirectory(Path.Combine(scratch,"changes")).FullName;
        var task=files.Reindex([scope],true);
        Assert(files.BusyBar.IsVisible && files.CancelButton.IsVisible,"Progression visible");
        files.Cancel();
        await task;
        Assert(!files.BusyBar.IsVisible && files.Message.Text.Contains("annulée"),"Annulation visible");
        Assert(table.Items.Count==12,"Instantané conservé");
        await Wait(()=>files.Notice.Visibility==Visibility.Collapsed);
        Click(main.RailToggle);
        await Wait(()=>main.Compact && main.Rail.ActualWidth==56);
        Console.WriteLine("UI Premium OK : largeur, filtres, aperçu, tri, menus, persistance, mouvement réduit.");
    }

    private static async Task Stress(MainWindow main,string evidence,string scratch,string demo)
    {
        var view=main.Browser;
        using var process=Process.GetCurrentProcess();
        var clock=Stopwatch.StartNew();
        List<double> gaps=[];
        double previous=0;
        void Frame(object? sender,EventArgs args)
        {
            double now=clock.Elapsed.TotalMilliseconds;
            if(previous!=0) gaps.Add(now-previous);
            previous=now;
        }
        Click(main.MotionButton);
        await Wait(()=>!main.ReducedMotion || SystemParameters.HighContrast);
        for(int i=0;i<12;i++)
        {
            previous=0;
            CompositionTarget.Rendering+=Frame;
            try
            {
                Click(main.RailToggle);
                await Task.Delay(180);
            }
            finally { CompositionTarget.Rendering-=Frame; }
            await Wait(()=>main.Rail.ActualWidth==(main.Compact?56:220));
        }
        Click(main.MotionButton);
        Click(main.MotionButton);
        await Wait(()=>main.MotionText.Text.Contains("Auto"));
        if(gaps.Count>0)
        {
            gaps.Sort();
            Console.WriteLine($"RAIL intervals={gaps.Count} avg_fps={1000/gaps.Average():F1} median_ms={gaps[gaps.Count/2]:F2} p95_ms={gaps[(int)(gaps.Count*.95)]:F2} max_ms={gaps.Last():F2}");
        }
        else Console.WriteLine("RAIL no samples");
        var large=Directory.CreateDirectory(Path.Combine(scratch,"long-preview")).FullName;
        await Task.Run(()=>
        {
            using var output=File.Create(Path.Combine(large,"long.txt"));
            output.Write("Synthetic large document"u8);
            output.SetLength(8*1024*1024);
        });
        view.Query.Clear();
        await view.Reindex([large]);
        await Wait(()=>view.Table.Items.Count==1 && view.Table.Items[0] is Evidence { Name: "long.txt" });
        view.Table.SelectedIndex=0;
        Click(view.PreviewToggle);
        await Wait(()=>view.Details.Text.Contains("Synthetic large document"));
        Assert(view.Details.Text.Length<4050,"Bounded preview");
        Click(view.PreviewToggle);
        await view.Reindex([demo]);
        await Wait(()=>view.Table.Items.Count==12);
        int cycles=Environment.GetEnvironmentVariable("SAVETRACE_EXTENDED_TEST") switch { "long"=>1800, "1"=>600, _=>40 };
        for(int i=0;i<cycles;i++)
        {
            SizeTestWindow(main, 1000+(i%4)*70, 620+(i%4)*44);
            Click(main.ThemeButton);
            main.Navigate(i%2==0?"Deep":"Recovery");
            await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            Assert(main.Navigation.ActualHeight+1>=main.Navigation.Children.Cast<Button>().Sum(b=>b.ActualHeight),"Navigation clipped");
            main.Navigate("Search");
            bool applied=false;
            view.QueryRendered=()=>applied=view.Query.Text=="façade";
            for(int j=0;j<10;j++) view.Query.Text=$"obsolete-{i}-{j}";
            view.Query.Text="façade";
            await Wait(()=>applied && view.Table.Items.Count==1 && view.Table.Items[0] is Evidence row && row.Name.StartsWith("Façade"));
            await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            view.QueryRendered=null;
            if(i%10==9)
            {
                process.Refresh();
                Console.WriteLine($"STRESS n={i+1} ws={process.WorkingSet64} private={process.PrivateMemorySize64} peak={process.PeakWorkingSet64} managed={GC.GetTotalMemory(false)} gen2={GC.CollectionCount(2)}");
            }
        }
        SizeTestWindow(main, 1100, 720);
        await Wait(()=>main.ActualWidth==1100);
        Console.WriteLine($"STRESS completed_ms={clock.ElapsedMilliseconds}");
    }

    private static async Task MeasureMonitoring(string evidence, Settings profile, string fixture)
    {
        var settings = profile with { Protection = true, WatchFolders = [fixture] };
        var vault = new Vault(settings.VaultPath);
        await using var monitor = new ProtectionMonitor(settings, vault, new Scanner(new()), []);
        await Wait(() => vault.Snapshot().Candidates.Count == 3);
        await Task.Delay(1200);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var before = process.TotalProcessorTime;
        var timer = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(125));
        process.Refresh();
        double ms = (process.TotalProcessorTime - before).TotalMilliseconds;
        string result = $"Protection active : {ms:F2} ms CPU sur {timer.Elapsed.TotalSeconds:F2} s, " +
            $"working set {process.WorkingSet64} octets, mémoire privée {process.PrivateMemorySize64} octets.";
        File.WriteAllText(Path.Combine(evidence, "mesure-protection.txt"), result);
        Console.WriteLine(result);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject element) where T : DependencyObject
    {
        if (element is T match) yield return match;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(element, index))) yield return child;
    }

    private static void Click(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();

    private static async Task Render(Window window, string folder, string name, int[]? scales = null)
    {
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var element = (FrameworkElement)window.Content;
        foreach (int dpi in scales ?? [96, 144])
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi / 96),
                (int)Math.Ceiling(element.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
                drawing.DrawRectangle(new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(element.RenderSize),Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top}, null, new Rect(new Size(element.ActualWidth, element.ActualHeight)));
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(folder, $"{name}-{dpi}.png"));
            png.Save(output);
        }
    }

    private static async Task Wait(Func<bool> test)
    {
        var timer = Stopwatch.StartNew();
        while (!test() && timer.Elapsed < TimeSpan.FromSeconds(12)) await Task.Delay(55);
        Assert(test(), "Le contrôle attendu n’a pas atteint son état final.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class TestDialogs(string fixtures, string destination) : IWorkspaceDialogs
    {
        public int SeenVersions { get; private set; }
        public string? LastMessage { get; private set; }
        public string[] SelectFolders(string title, string? initial, bool multiple) => [fixtures];
        public string[] SelectScanRoots() => [fixtures];
        public string? SelectDestination(string initial) => destination;
        public Settings? EditSettings(Settings current, long usage) => null;
        public void SeeVersions(DocumentGroup group, IReadOnlyDictionary<string, int> repeats, Action<Candidate> recover) =>
            SeenVersions = group.Versions.Count;
        public bool NativeRecovery(IReadOnlyList<Candidate> items) => false;
        public (DateTime Start, DateTime End)? SelectDates((DateTime Start, DateTime End)? previous) => null;
        public void Notify(string title, string message, bool error = false)
        {
            if (error) throw new InvalidOperationException(message);
            LastMessage = message;
        }
        public void Startup(bool enabled) { }
    }
}
