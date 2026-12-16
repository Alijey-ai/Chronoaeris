using Microsoft.Win32;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using RecoverDesk.Core;

namespace RecoverDesk.App;

internal sealed class WorkspaceDialogs(Window owner) : IWorkspaceDialogs
{
    public string[] SelectFolders(string title, string? initial, bool multiple) =>
        Browse(owner, title, initial, multiple);

    internal static string[] Browse(Window parent, string title, string? initial, bool multiple)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = multiple };
        string? existing = initial;
        while (existing is not null && !Directory.Exists(existing)) existing = Path.GetDirectoryName(existing);
        if (existing is not null) dialog.InitialDirectory = existing;
        return dialog.ShowDialog(parent) == true ? dialog.FolderNames : [];
    }

    public string? SelectDestination(string initial)
    {
        var window = Create(owner, UiText.Pick("Destination des copies","Copy destination"), 595, 205);
        var panel = new DockPanel();
        var footer = Buttons(window, out _, UiText.Pick("Récupérer ici","Recover here"));
        var browse = Button(UiText.Pick("Choisir un autre dossier…","Choose another folder…"));
        browse.Margin = new Thickness(0, 0, 8, 0);
        footer.Children.Insert(0, browse);
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        var label = Paragraph(UiText.Pick("Les copies vérifiées seront enregistrées dans le dossier suivant.","Verified copies will be saved in this folder."));
        DockPanel.SetDock(label, Dock.Top);
        panel.Children.Add(label);
        panel.Children.Add(new TextBlock { Text = initial, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) });
        string chosen = initial;
        browse.Click += (_, _) =>
        {
            var alternative = Browse(window, UiText.Pick("Choisir la destination des copies","Select the destination for copies"), initial, false).FirstOrDefault();
            if (alternative is null) return;
            chosen = alternative;
            window.DialogResult = true;
        };
        window.Content = panel;
        return window.ShowDialog() == true ? chosen : null;
    }

    public string[] SelectScanRoots()
    {
        var window = Create(owner, UiText.Pick("Analyse complète","Full scan"), 510, 445);
        var body = new DockPanel();
        var note = Paragraph(UiText.Pick("Sélectionnez les lecteurs locaux ou ajoutez des dossiers. L’analyse inclut les sous-dossiers accessibles.","Select local drives or add folders. The scan includes accessible subfolders."));
        DockPanel.SetDock(note, Dock.Top);
        body.Children.Add(note);
        var list = new ListBox { SelectionMode = SelectionMode.Multiple, Margin = new(0, 10, 0, 9) };
        AutomationProperties.SetName(list, UiText.Pick("Lecteurs et dossiers à analyser","Drives and folders to scan"));
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            if (drive.IsReady) list.Items.Add(drive.RootDirectory.FullName);
        var buttons = Buttons(window, out var confirm, UiText.Pick("Lancer l’analyse","Start scan"));
        var add = Button(UiText.Pick("Ajouter des dossiers…","Add folders…"));
        add.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(add, Dock.Bottom);
        body.Children.Add(buttons);
        body.Children.Add(add);
        body.Children.Add(list);
        confirm.IsEnabled = false;
        list.SelectionChanged += (_, _) => confirm.IsEnabled = list.SelectedItems.Count > 0;
        add.Click += (_, _) =>
        {
            foreach (var path in Browse(window, UiText.Pick("Ajouter des dossiers à analyser","Add folders to scan"), null, true))
            {
                if (!list.Items.Contains(path)) list.Items.Add(path);
                list.SelectedItems.Add(path);
            }
        };
        window.Content = body;
        return window.ShowDialog() == true ? list.SelectedItems.OfType<string>().ToArray() : [];
    }

    public Settings? EditSettings(Settings current, long usage)
    {
        var window = new SettingsWindow(current, usage) { Owner = owner };
        return window.ShowDialog() == true ? window.Result : null;
    }

    public void SeeVersions(DocumentGroup group, IReadOnlyDictionary<string, int> repeats, Action<Candidate> recover)
    {
        var window = Create(owner, UiText.Pick("Versions du document","Document versions"), 755, 450);
        var layout = new DockPanel();
        var title = new StackPanel { Margin = new(0, 0, 0, 10) };
        title.Children.Add(new TextBlock { Text = group.Latest.Name, FontSize = 19, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = group.Latest.Origin });
        title.Children.Add(Paragraph($"{group.Versions.Count:N0} "+UiText.Pick("version(s) disponible(s). Sélectionnez celle à récupérer.","available version(s). Select one to recover.")));
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);
        var buttons = Buttons(window, out var confirm, UiText.Pick("Récupérer la version","Recover version"), UiText.Pick("Fermer","Close"));
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        var list = new ListBox();
        list.ItemContainerStyle = new(typeof(ListBoxItem));
        list.ItemContainerStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        AutomationProperties.SetName(list, UiText.Pick("Versions du document","Document versions"));
        var template = new DataTemplate();
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 5, 7, 5));
        var top = new FrameworkElementFactory(typeof(TextBlock));
        top.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        top.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        top.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(VersionChoice.Title)));
        var bottom = new FrameworkElementFactory(typeof(TextBlock));
        bottom.SetValue(TextBlock.ForegroundProperty, Display.Brush("Muted"));
        bottom.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        bottom.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0));
        bottom.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(VersionChoice.Detail)));
        row.AppendChild(top);
        row.AppendChild(bottom);
        template.VisualTree = row;
        list.ItemTemplate = template;
        list.ItemsSource = group.Versions.Select((candidate, index) => new VersionChoice(candidate,
            $"{candidate.Name}   ·   {candidate.ModifiedUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss}" + (index == 0 ? UiText.Pick("   ·   Plus récente","   ·   Latest") : ""),
            $"{UiText.Source(candidate.Source)}   ·   {Display.Status(candidate.Format.Status)}   ·   {Display.Size(candidate.Length)}" +
            (candidate.Sha256 is not null && repeats.GetValueOrDefault(candidate.Sha256) > 1 ? UiText.Pick("   ·   Contenu identique à une autre copie","   ·   Same content as another copy") : "")
            + Environment.NewLine + candidate.Origin + Environment.NewLine + candidate.Format.Detail));
        list.SelectionChanged += (_, _) => confirm.IsEnabled = list.SelectedItem is VersionChoice choice && choice.Item.Format.Status != RecoveryStatus.Suspect;
        list.SelectedIndex = 0;
        layout.Children.Add(list);
        window.Content = layout;
        if (window.ShowDialog() == true && list.SelectedItem is VersionChoice selected) recover(selected.Item);
    }

    public bool NativeRecovery(IReadOnlyList<Candidate> items)
    {
        var window = Create(owner, UiText.Pick("Récupérer dans l’application d’origine","Recover in original application"), 615, 440);
        var panel = new DockPanel();
        var buttons = Buttons(window, out _, UiText.Pick("Exporter les sauvegardes brutes","Export raw backups"), UiText.Pick("Continuer","Continue"));
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var info = new StackPanel { Margin = new(0, 0, 9, 0) };
        info.Children.Add(Paragraph(UiText.Pick("Les copies brutes conservent leur extension. Elles peuvent nécessiter le fichier d’origine et leur importation dépend de l’application.","Raw backups retain their extension. Import depends on the application and may require the original file.")));
        foreach (var group in items.GroupBy(item => item.Format.Kind))
        {
            info.Children.Add(new TextBlock { Text = $"{group.First().Name}  ({group.Count():N0})", FontWeight = FontWeights.SemiBold,
                Margin = new(0, 13, 0, 3), TextWrapping = TextWrapping.Wrap });
            info.Children.Add(Paragraph(Display.Instructions(group.Key)));
        }
        panel.Children.Add(new ScrollViewer { Content = info, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        window.Content = panel;
        return window.ShowDialog() == true;
    }

    public (DateTime Start, DateTime End)? SelectDates((DateTime Start, DateTime End)? previous)
    {
        var window = Create(owner, UiText.Pick("Période personnalisée","Custom range"), 395, 258);
        var panel = new DockPanel();
        var buttons = Buttons(window, out var confirm, UiText.Pick("Appliquer","Apply"));
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var fields = new StackPanel();
        var start = new DatePicker { SelectedDate = previous?.Start ?? DateTime.Today.AddDays(-7) };
        var end = new DatePicker { SelectedDate = previous?.End ?? DateTime.Today };
        fields.Children.Add(new Label { Content = UiText.Pick("Du","From"), Target = start });
        fields.Children.Add(start);
        fields.Children.Add(new Label { Content = UiText.Pick("Au","To"), Target = end, Margin = new(0, 5, 0, 0) });
        fields.Children.Add(end);
        var error = new TextBlock { Foreground = Display.Brush("Red"), Margin = new(0, 6, 0, 0) };
        fields.Children.Add(error);
        confirm.Click -= Confirm;
        confirm.Click += (_, _) =>
        {
            if (start.SelectedDate is null || end.SelectedDate is null || start.SelectedDate > end.SelectedDate)
            {
                error.Text = UiText.Pick("Vérifiez l’ordre et le format des dates.","Check the date range and format.");
                return;
            }
            window.DialogResult = true;
        };
        panel.Children.Add(fields);
        window.Content = panel;
        return window.ShowDialog() == true ? (start.SelectedDate!.Value, end.SelectedDate!.Value) : null;
    }

    public void Notify(string title, string message, bool error = false) =>
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, error ? MessageBoxImage.Warning : MessageBoxImage.Information);

    public void Startup(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        if (key is null)
        {
            if (!enabled) return;
            throw new IOException(UiText.Pick("Windows a refusé la modification des applications de démarrage.","Windows denied the startup change."));
        }
        if (!enabled) { key.DeleteValue("RecoverDesk", throwOnMissingValue: false); return; }
        string exe = Environment.ProcessPath ?? throw new IOException(UiText.Pick("L’exécutable CHRONOAERIS est introuvable.","CHRONOAERIS executable not found."));
        if (!Path.GetFileName(exe).Equals("Chronoaeris.exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException(UiText.Pick("Utilisez l’exécutable CHRONOAERIS pour activer le démarrage Windows.","Use the CHRONOAERIS executable to enable startup with Windows."));
        key.SetValue("RecoverDesk", $"\"{exe}\" --tray", RegistryValueKind.String);
    }

    private static Window Create(Window owner, string title, int width, int height)
    {
        var window = new Window
        {
            Owner = owner, Title = title, Width = width, Height = height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        window.Style = (Style)Application.Current.FindResource(typeof(Window));
        window.Padding = new Thickness(19);
        return window;
    }

    internal static TextBlock Paragraph(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Display.Brush("Muted") };

    internal static Button Button(string text, bool primary = false) =>
        new() { Content = text, Style = (Style)Application.Current.FindResource(primary ? "Primary" : typeof(Button)) };

    private static StackPanel Buttons(Window window, out Button confirm, string text, string? cancelText = null)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(0, 11, 0, 0) };
        var cancel = Button(cancelText ?? UiText.Pick("Annuler","Cancel"));
        cancel.IsCancel = true;
        panel.Children.Add(cancel);
        confirm = Button(text, primary: true);
        confirm.IsDefault = true;
        confirm.Margin = new(8, 0, 0, 0);
        confirm.Tag = window;
        confirm.Click += Confirm;
        panel.Children.Add(confirm);
        return panel;
    }

    private static void Confirm(object sender, RoutedEventArgs e) => ((Window)((Button)sender).Tag).DialogResult = true;
    private sealed record VersionChoice(Candidate Item, string Title, string Detail);
}
