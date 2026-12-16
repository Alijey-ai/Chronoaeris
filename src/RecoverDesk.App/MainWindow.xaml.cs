using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using RecoverDesk.Core;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace RecoverDesk.App;

public partial class MainWindow : Window
{
    internal const int ActivateMessage = 0x8000 + 314;

    private readonly string? _profile;
    private readonly System.Windows.Threading.DispatcherTimer _saveDelay=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private bool _english, _dark, _compact, _global;
    private MotionPreference _motion;
    private string _page = "Search";
    private string T(string fr,string en)=>_english?en:fr;
    internal bool UsesSystemProfile=>_profile==LocalPaths.StateDirectory;
    internal bool Compact => _compact;
    internal bool ReducedMotion => SystemParameters.HighContrast || _motion==MotionPreference.Reduced ||
        (_motion==MotionPreference.Windows && !SystemParameters.ClientAreaAnimation);

    private readonly ColumnLayout[]? _recoveryLayout;
    private DataGrid Results = null!;
    private TextBox SearchBox = null!;
    internal ComboBox RecoveryStatusFilter = null!;

    public MainWindow(string? profile=null) : this(profile,LayoutPreferences.Load(profile)) { }
    internal MainWindow(string? profile, LayoutPreferences layout)
    {
        _profile=profile;
        _recoveryLayout=layout.Recovery;
        _english=layout.English;
        _dark=layout.Dark;
        _compact=layout.Compact;
        _motion=layout.Motion;
        global::RecoverDesk.App.Language.Select(_english);
        InitializeComponent();
        SourceInitialized += (_, _) =>
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(HandleActivation);
        InputBindings.Add(new KeyBinding(new ActionCommand(_ => FocusSearch()),Key.F,ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new ActionCommand(_ => ToggleSidebar(this,new())),Key.B,ModifierKeys.Control));
        PreviewKeyDown += (_,e) =>
        {
            if (e.Key==Key.Escape) { Browser.Cancel(); (DataContext as Workspace)?.CancelCommand.Execute(null); }
            if (e.Key==Key.F5 && Browser.IsVisible && Browser.Refresh.IsEnabled && Browser.Page!="Deep")
                Browser.Refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (e.Key==Key.F5 && RecoveryPage.IsVisible && DataContext is Workspace w && w.QuickCommand.CanExecute(null))
                w.QuickCommand.Execute(null);
            if (Browser.IsVisible && e.Key==Key.System && e.SystemKey==Key.P && Keyboard.Modifiers==ModifierKeys.Alt)
            { Browser.TogglePreview(); e.Handled=true; }
        };
        DataContextChanged+=(_,e)=>{if(e.NewValue is Workspace w) w.RefreshLanguage();};
        ApplyTheme();
        SizeChanged+=(_,e)=>{if(e.HeightChanged) Logo.Height=Math.Clamp(e.NewSize.Height-536,74,144);};
        Rail.Width=_compact?56:220;
        Navigate("Search");
        Browser.Restore(layout);
        Observe(Browser.Table);
        _saveDelay.Tick+=async (_,_)=>await SaveLayoutAsync();
        Deactivated+=async (_,_)=>{ if(_saveDelay.IsEnabled) await SaveLayoutAsync(); };
        Closed += (_,_) => { if(_saveDelay.IsEnabled) SaveLayout(); else _pendingSave.GetAwaiter().GetResult(); Browser.Stop(); };
    }

    private void EnsureRecovery()
    {
        if(Results!=null) return;
        var pane=(Grid)((DataTemplate)RecoveryPage.Resources["RecoveryView"]).LoadContent();
        Results=(DataGrid)pane.FindName("Results");
        SearchBox=(TextBox)pane.FindName("SearchBox");
        RecoveryStatusFilter=(ComboBox)pane.FindName("RecoveryStatusFilter");
        foreach(var name in new[]{"Results","SearchBox","RecoveryStatusFilter","SelectAllButton"})
            RegisterName(name,pane.FindName(name));
        RecoveryPage.Children.Add(pane);
        ColumnLayout.Restore(Results,_recoveryLayout);
        Observe(Results);
        TranslateColumns();
    }

    private void Observe(DataGrid table)
    {
        table.ColumnReordered+=(_,_)=>Remember();
        table.Sorting+=(_,_)=>Remember();
        table.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,
            new System.Windows.Controls.Primitives.DragCompletedEventHandler((_,_)=>Remember()),true);
    }

    internal void Remember()
    {
        _saveDelay.Stop();
        _saveDelay.Start();
    }

    private Task<bool> _pendingSave=Task.FromResult(true);
    private Task<bool> QueueLayout()
    {
        _saveDelay.Stop();
        var state=new LayoutPreferences(_compact,_dark,_english,Browser.PreviewVisible,Browser.PreferredWidth,
            ColumnLayout.Read(Browser.Table),Results==null?_recoveryLayout:ColumnLayout.Read(Results),_motion,Browser.ShowPath);
        return _pendingSave=_pendingSave.ContinueWith(_=>state.Save(_profile),TaskScheduler.Default);
    }
    internal void SaveLayout() => ReportLayout(QueueLayout().GetAwaiter().GetResult());
    private async Task SaveLayoutAsync() => ReportLayout(await QueueLayout());
    private void ReportLayout(bool saved)
    {
        if (!saved && IsLoaded)
            Browser.Notify(T("Disposition non enregistrée","Layout could not be saved"));
    }

    internal void StartSearch() => Browser.Start(Path.Combine(LocalPaths.StateDirectory,"SaveTraceIndex"));
    private void FocusSearch()
    {
        var input=_page=="Recovery"?SearchBox:Browser.Query;
        input.Focus();
        input.SelectAll();
    }

    internal void Navigate(string page)
    {
        if (page=="Settings")
        {
            if (DataContext is Workspace w && w.SettingsCommand.CanExecute(null)) w.SettingsCommand.Execute(null);
            return;
        }
        if(page=="Recovery") EnsureRecovery();
        bool changed=page!=_page;
        bool resume=_page=="Recovery" && page==Browser.Page;
        _page=page;
        RecoveryPage.Visibility=page=="Recovery"?Visibility.Visible:Visibility.Collapsed;
        Browser.Visibility=page=="Recovery"?Visibility.Collapsed:Visibility.Visible;
        UpdateRail();
        if (page!="Recovery" && !resume) Browser.Change(page,_english);
        if(changed) Interaction.Reveal(page=="Recovery"?RecoveryPage:Browser);
        if (page is "Versions" or "Projects") _=Browser.RefreshTimeline(_profile==LocalPaths.StateDirectory);
    }

    private void ToggleSidebar(object sender,RoutedEventArgs e)
    {
        _compact=!_compact;
        double start=Rail.ActualWidth, target=_compact?56:220;
        Rail.BeginAnimation(WidthProperty,null);
        Rail.Width=target;
        UpdateRail();
        if (!ReducedMotion && start>0)
            Rail.BeginAnimation(WidthProperty,new System.Windows.Media.Animation.DoubleAnimation(start,target,
                TimeSpan.FromMilliseconds(175)) {
                EasingFunction=new System.Windows.Media.Animation.CubicEase { EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut },
                FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop
            });
        Remember();
    }

    private void UpdateRail()
    {
        var text=_compact?Visibility.Collapsed:Visibility.Visible;
        Logo.Visibility=NavTitle.Visibility=text;
        CompactLogo.Visibility=_compact?Visibility.Visible:Visibility.Collapsed;
        NavTitle.Text=T("ESPACE DE TRAVAIL","WORKSPACE");
        RailToggle.ToolTip=(_compact?T("Développer","Expand"):T("Réduire","Collapse"))+"  ·  Ctrl+B";
        System.Windows.Automation.AutomationProperties.SetName(RailToggle,RailToggle.ToolTip.ToString());
        void Option(Button button,TextBlock label,string title,bool active=false)
        {
            label.Text=title;
            label.Visibility=text;
            button.ToolTip=title;
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            button.Foreground=BrushOf(active?"#63E0C6":"#C3D2E4");
        }
        Option(LanguageButton,LanguageText,T("English  ·  EN","Français  ·  FR"));
        LanguageButton.ToolTip=T("Switch to English","Passer en français");
        Option(ThemeButton,ThemeText,_dark?T("Thème clair","Light mode"):T("Thème sombre","Dark mode"));
        ThemeIcon.Data=(Geometry)FindResource(_dark?"IconSun":"IconMoon");
        Option(MotionButton,MotionText,_motion==MotionPreference.Windows?T("Animations · Auto","Motion · Auto"):
            ReducedMotion?T("Animations réduites","Reduced motion"):T("Animations actives","Motion enabled"),_motion!=MotionPreference.Windows);
        Option(HotkeyButton,HotkeyText,"Ctrl+Alt+F  ·  "+(_global?T("Activé","On"):T("Inactif","Off")),_global);
        int index=0;
        foreach(var (id,fr,en,icon) in new[]{
            ("Search","Recherche","Search","Search"),("Recovery","Récupération","Recovery","Recover"),
            ("Deep","Scan avancé","Deep scan","Scan"),("Versions","Time Machine","Time Machine","Clock"),
            ("Projects","Projets","Projects","Graph"),("Protection","Smart Shield","Smart Shield","Shield"),("Settings","Paramètres","Settings","Settings")})
        {
            string title=T(fr,en);
            bool selected=id==_page;
            var ink=BrushOf(selected?"#45F0D7":"#D1E2F0");
            if(index==Navigation.Children.Count)
            {
                var panel=new StackPanel { Orientation=Orientation.Horizontal };
                panel.Children.Add(new System.Windows.Shapes.Path { Style=(Style)FindResource("Icon"),
                    Data=(Geometry)FindResource("Icon"+icon), Width=18, Height=18, StrokeThickness=1.65 });
                panel.Children.Add(new TextBlock { Margin=new Thickness(13,0,0,0),
                    FontSize=14,VerticalAlignment=VerticalAlignment.Center });
                var item=new Button { Style=(Style)FindResource("RailAction"), Content=panel,
                    MinHeight=36, Margin=new Thickness(0,1,0,1), BorderBrush=BrushOf("#39E2C9") };
                item.Click+=(_,_)=>{ if (_page!=id) Navigate(id); };
                Navigation.Children.Add(item);
            }
            var button=(Button)Navigation.Children[index++];
            var children=((StackPanel)button.Content).Children;
            ((System.Windows.Shapes.Path)children[0]).Stroke=ink;
            var label=(TextBlock)children[1];
            label.Text=title;
            label.Foreground=ink;
            label.Visibility=text;
            button.ToolTip=title;
            button.IsEnabled=(id!="Protection" && id!="Settings") || !Investigation.Active;
            button.Background=selected?BrushOf("#0B404E"):Brushes.Transparent;
            button.BorderThickness=new Thickness(selected?3:0,0,0,0);
            button.Padding=new Thickness(selected?8:11,5,11,5);
            System.Windows.Automation.AutomationProperties.SetName(button,title);
        }
    }

    private static readonly Dictionary<string,SolidColorBrush> Palette=new();
    private static SolidColorBrush BrushOf(string value)
    {
        if(Palette.TryGetValue(value,out var brush)) return brush;
        brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return Palette[value]=brush;
    }
    private void ApplyLanguage()
    {
        global::RecoverDesk.App.Language.Select(_english);
        if(DataContext is Workspace workspace) workspace.RefreshLanguage();
        if(Results!=null) TranslateColumns();
    }

    private void TranslateColumns()
    {
        Results.Columns[2].Header=T("Modification","Modified");
        Results.Columns[3].Header=T("Taille","Size");
        Results.Columns[5].Header=T("État de récupération","Recovery status");
    }

    private void SwitchLanguage(object sender,RoutedEventArgs e)
    {
        _english=!_english;
        ApplyLanguage();
        UpdateRail();
        Browser.Change(Browser.Page,_english,true);
        Remember();
    }

    private void ToggleMotion(object sender,RoutedEventArgs e)
    {
        _motion=_motion switch {
            MotionPreference.Windows=>MotionPreference.Animated,
            MotionPreference.Animated=>MotionPreference.Reduced,
            _=>MotionPreference.Windows
        };
        Browser.Notify(_motion switch {
            MotionPreference.Windows=>T("Animations selon Windows","Use Windows motion preference"),
            _ when ReducedMotion=>T("Animations réduites","Reduced motion"),
            _=>T("Animations activées","Animations enabled")
        });
        UpdateRail();
        Remember();
    }

    private void SwitchTheme(object sender,RoutedEventArgs e)
    {
        _dark=!_dark;
        ApplyTheme();
        UpdateRail();
        Remember();
    }

    private void ApplyTheme()
    {
        foreach (var (id,dark,light) in new[]{
            ("RailSurface","#01051B","#01051B"),("Orbit","#60A5FA","#3574BA"),
            ("Canvas","#06182B","#F7FAFC"),("Line","#2B4059","#DCE4EE"),("Ink","#EEF6FD","#14243B"),
            ("Surface","#0D263D","#FFFFFF"),("Wash","#17384E","#EFF4F9"),("Muted","#B2CBDE","#576B83"),
            ("Blue","#A3CCFF","#285793"),("BlueWash","#203F60","#E7F2FF"),
            ("Green","#80E2CC","#176451"),("GreenWash","#174840","#E8F6EF"),
            ("Amber","#FFDA8B","#775510"),("AmberWash","#50412A","#FFF4DC"),
            ("Red","#FFABAD","#98494B"),("RedWash","#502D3E","#FBEFEF"),
            ("SelectedRow","#0C474F","#DCF6F0"),("Pale","#1C4147","#E2F7F2"),("Quiet","#091F33","#F7F9FC"),
            ("Rule","#21354D","#EDF1F6"),("Accent","#40E7CE","#006F66")})
            Application.Current.Resources[id]=BrushOf(_dark?dark:light);
        var relief = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(
            new Uri(_dark ? "pack://application:,,,/Chronoaeris;component/Assets/SearchReliefDark.png"
                          : "pack://application:,,,/Chronoaeris;component/Assets/SearchReliefLight.png")))
        {
            Stretch = Stretch.Uniform
        };
        if (relief.CanFreeze) relief.Freeze();
        Application.Current.Resources["SearchEmptyRelief"] = relief;
        if (DataContext is Workspace w) w.RefreshTheme();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window,int id);
    private void ToggleGlobal(object sender,RoutedEventArgs e)
    {
        var handle=new WindowInteropHelper(this).Handle;
        if (_global) _global=!UnregisterHotKey(handle,34);
        else if (!RegisterHotKey(handle,34,0x4003,70))
        {
            MessageBox.Show(this,_english?"Shortcut unavailable":"Raccourci indisponible","CHRONOAERIS");
        }
        else _global=true;
        UpdateRail();
    }

    private void ResultsSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (DataContext is Workspace workspace) workspace.Select(Results.SelectedItems.OfType<ResultRow>());
    }

    private void FormatChecked(object sender, RoutedEventArgs args) => ChangeFormat(sender, true);
    private void FormatUnchecked(object sender, RoutedEventArgs args) => ChangeFormat(sender, false);

    private void ChangeFormat(object sender, bool selected)
    {
        if (DataContext is Workspace workspace && sender is FrameworkElement { DataContext: FormatTile tile })
            workspace.SelectFormat(tile.Kind, selected);
    }

    private void SelectVisible(object sender, RoutedEventArgs args)
    {
        Results.Focus();
        Results.SelectAll();
    }

    private IntPtr HandleActivation(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message==0x312 && wParam==34)
        {
            Dispatcher.BeginInvoke(()=>{ ((App)Application.Current).ShowWindow(); Navigate("Search"); FocusSearch(); });
            handled=true;
        }
        if (message != ActivateMessage) return IntPtr.Zero;
        Dispatcher.BeginInvoke(() => ((App)Application.Current).ShowWindow());
        handled = true;
        return IntPtr.Zero;
    }
}
