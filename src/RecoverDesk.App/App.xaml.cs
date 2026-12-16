using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using RecoverDesk.Core;

namespace RecoverDesk.App;

public partial class App : Application
{
    private Mutex? _instance;
    private MainWindow? _window;
    private Workspace? _workspace;
    private System.Windows.Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _trayIcon;
    private bool _quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        long entry=StartupProbe.Now;
        base.OnStartup(e);
        // Limit the graphics driver's resident buffers on high-DPI, integrated GPUs.
        if(Environment.GetEnvironmentVariable("SAVETRACE_RENDER")!="hardware")
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        if (e.Args.Contains("--forensic")) Environment.SetEnvironmentVariable("SAVETRACE_INVESTIGATION","1");

        // A read-only, isolated startup measurement never activates or closes a user session.
        bool profile=e.Args is ["--profile-startup"];
        bool trayProbe=e.Args is ["--measure-tray"] or ["--measure-tray","--tray"];
        bool measuring=profile || trayProbe || e.Args is ["--measure-startup"];
        const string trayProbeTitle="CHRONOAERIS · Tray test";
        string id = Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(LocalPaths.StateDirectory.ToUpperInvariant())));
        if(trayProbe) id+="-TrayTest";
        else if(measuring) id+="-Measure-"+Environment.ProcessId;
        _instance = new Mutex(true, @"Local\RecoverDesk-" + id, out bool first);
        if (!first)
        {
            if (!e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase))
            {
                var previous = FindWindow(null, trayProbe ? trayProbeTitle : "CHRONOAERIS");
                if (previous != IntPtr.Zero)
                    PostMessage(previous, global::RecoverDesk.App.MainWindow.ActivateMessage, IntPtr.Zero, IntPtr.Zero);
            }
            Shutdown();
            return;
        }

        var state=measuring?Path.Combine(Path.GetTempPath(),"CHRONOAERIS-Measure-"+Guid.NewGuid().ToString("N")):LocalPaths.StateDirectory;
        bool showSplash = (!measuring || profile) && !Investigation.Active && !e.Args.Contains("--tray",StringComparer.OrdinalIgnoreCase);
        var splash = showSplash ? new SplashScreen(typeof(App).Assembly,"assets/splash.png") : null;
        splash?.Show(false);
        var layout=LayoutPreferences.Load(measuring?null:state);
        global::RecoverDesk.App.Language.Select(layout.English);
        var store = new SettingsStore(state);
        Settings settings;
        string? loadError = null;
        try { settings = measuring?new Settings{VaultParent=state}:store.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            System.Text.Json.JsonException or System.Security.SecurityException)
        {
            settings = new();
            loadError = UiText.Pick("Les préférences n’ont pas pu être lues. Les valeurs par défaut ont été chargées et la protection est désactivée.","Settings could not be read. Defaults were loaded and protection is off.");
        }

        long settingsReady=StartupProbe.Now;
        var window = new MainWindow(measuring?null:state,layout);
        if(splash!=null) window.ContentRendered+=CloseSplash;
        void CloseSplash(object? sender, EventArgs args)
        {
            window.ContentRendered-=CloseSplash;
            splash?.Close(TimeSpan.Zero);
        }
        long windowReady=StartupProbe.Now;
        if(profile) StartupProbe.Observe(window,entry,settingsReady,windowReady);
        else if(measuring){window.Title=trayProbe ? trayProbeTitle : "CHRONOAERIS · Measure";window.ContentRendered+=(_,_)=>window.IsHitTestVisible=false;}
        var dialogs = new WorkspaceDialogs(window);
        var workspace = new Workspace(dialogs, store, settings);
        _window = window;
        _workspace = workspace;
        MainWindow = window;
        window.DataContext = workspace;
        window.Closing += OnClosing;
        window.StateChanged += (_, _) =>
        {
            if (window.WindowState == WindowState.Minimized && workspace.EnabledProtection) HideWindow();
        };
        if (e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase) && loadError is null)
        {
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            if (!HideWindow()) window.Show();
        }
        else
        {
            window.Show();
        }
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            workspace.Initialize();
            if(measuring) window.Browser.Start(Path.Combine(state,"SaveTraceIndex"));
            else window.StartSearch();
            if (loadError is not null) dialogs.Notify(UiText.Pick("Préférences indisponibles","Settings unavailable"), loadError, error: true);
        });
    }

    private bool HideWindow()
    {
        if (_window is null) return false;
        try
        {
            CreateTray();
            _window.Hide();
            return true;
        }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private void CreateTray()
    {
        if (_tray is not null) { _tray.Visible = true; return; }
        using var embedded = GetResourceStream(new Uri("pack://application:,,,/Assets/Chronoaeris.ico")).Stream;
        _trayIcon = new System.Drawing.Icon(embedded);
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Ouvrir CHRONOAERIS", null, (_, _) => Dispatcher.BeginInvoke(ShowWindow));
        menu.Items.Add("Quitter", null, (_, _) => Dispatcher.BeginInvoke(Quit));
        menu.Opening+=(_,_)=>{
            menu.Items[0].Text=UiText.Pick("Ouvrir CHRONOAERIS","Open CHRONOAERIS");
            menu.Items[1].Text=UiText.Pick("Quitter","Quit");
        };
        _tray = new() { Icon = _trayIcon, Text = "CHRONOAERIS", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowWindow);
    }

    internal void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        if (_tray is not null) _tray.Visible = false;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_quitting) return;
        e.Cancel = true;
        if (_workspace?.EnabledProtection != true || !HideWindow()) Quit();
    }

    private async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        try { if (_workspace is not null) await _workspace.Stop(); }
        finally { Shutdown(); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.ContextMenuStrip?.Dispose();
            _tray.Dispose();
        }
        _trayIcon?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
