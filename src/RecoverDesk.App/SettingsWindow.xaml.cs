using System.Windows;
using System.Windows.Controls;
using RecoverDesk.Core;

namespace RecoverDesk.App;

public partial class SettingsWindow : Window
{
    private readonly Settings _initial;

    public SettingsWindow(Settings settings, long usage)
    {
        _initial = settings;
        InitializeComponent();
        DestinationField.Text = settings.Destination;
        VaultField.Text = settings.VaultParent;
        WatchedField.Text = string.Join(Environment.NewLine, settings.WatchFolders);
        ExclusionsField.Text = string.Join(Environment.NewLine, settings.Exclusions);
        RetentionField.Text = settings.RetentionDays.ToString();
        MaximumField.Text = settings.MaximumMiB.ToString();
        bool en=global::RecoverDesk.App.Language.English;
        ProjectField.Content=en?"Smart Shield · include project documents in watched folders":"Smart Shield · inclure les documents des dossiers surveillés";
        ProjectField.ToolTip="DWG, DXF, DOC(X), XLS(X/M), PDF, JPG, PNG, BMP, TXT, CSV, ZIP, 7Z, code…";
        NotifyField.Content=en?"Notify on preservation and possible removal":"Notifier la préservation et les disparitions possibles";
        VerifyVault.Content=en?"Verify vault · SHA-256":"Vérifier le coffre · SHA-256";
        AddFile.Content=en?"Add files…":"Ajouter des fichiers…";
        NotifyField.IsChecked=settings.NotifyChanges;
        ProjectField.IsChecked=settings.ProjectDocuments;
        FilesField.Text=string.Join(Environment.NewLine,settings.WatchFiles);
        Closed+=(_,_)=>_audit?.Cancel();
        ProtectionField.IsChecked = settings.Protection;
        StartupField.IsChecked = settings.StartWithWindows;
        if (global::RecoverDesk.App.Language.English) { Title="CHRONOAERIS settings"; AboutButton.Content="About"; }
        StorageLabel.Text = global::RecoverDesk.App.Language.English ? $"{Display.Size(usage)} of {Display.Size((long)settings.MaximumMiB*1024*1024)} in RecoverDesk-Vault." : $"{Display.Size(usage)} utilisés sur {Display.Size((long)settings.MaximumMiB * 1024 * 1024)}. Les sauvegardes sont conservées dans RecoverDesk-Vault.";
    }

    public Settings? Result { get; private set; }

    private void ShowAbout(object sender, RoutedEventArgs args)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    private void Save(object sender, RoutedEventArgs args)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DestinationField.Text) || string.IsNullOrWhiteSpace(VaultField.Text))
                throw new ArgumentException(UiText.Pick("Renseignez la destination et le dossier du coffre.","Enter the destination and vault folder."));
            if (!int.TryParse(RetentionField.Text, out int days) || !int.TryParse(MaximumField.Text, out int space))
                throw new ArgumentException(UiText.Pick("Renseignez la durée et le quota en nombres entiers.","Enter whole numbers for retention and quota."));
            var proposed = new Settings
            {
                Destination = DestinationField.Text, VaultParent = VaultField.Text,
                ProjectDocuments=ProjectField.IsChecked==true, WatchFiles=Lines(FilesField.Text), NotifyChanges=NotifyField.IsChecked==true,
                WatchFolders = Lines(WatchedField.Text), Exclusions = Lines(ExclusionsField.Text),
                Protection = ProtectionField.IsChecked == true, StartWithWindows = StartupField.IsChecked == true,
                RetentionDays = days, MaximumMiB = space
            }.Validate();
            if (proposed.Protection && proposed.WatchFolders.Length+proposed.WatchFiles.Length == 0)
                throw new ArgumentException(UiText.Pick("Ajoutez au moins un dossier à surveiller pour activer la protection.","Add a watched folder or file to enable protection."));
            if (!LocalPaths.Comparer.Equals(proposed.VaultPath, _initial.VaultPath) &&
                MessageBox.Show(this, UiText.Pick("Les versions du coffre précédent resteront à leur emplacement. Vous pourrez y accéder en sélectionnant de nouveau ce dossier parent.","Previous versions will stay in the old vault. Select its parent folder again to access them."),
                    UiText.Pick("Changer de coffre","Switch vault"), MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            Result = proposed;
            DialogResult = true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            ErrorLabel.Text = error.Message;
        }
    }

    private CancellationTokenSource? _audit;
    private async void CheckVault(object sender,RoutedEventArgs e)
    {
        if(_audit!=null) { _audit.Cancel(); return; }
        using var job=new CancellationTokenSource();
        object label=VerifyVault.Content;
        VerifyVault.Content=global::RecoverDesk.App.Language.English?"Cancel":"Annuler";
        _audit=job;
        try
        {
            var path=Path.Combine(LocalPaths.Normalize(VaultField.Text),Vault.DirectoryName);
            var r=await Task.Run(()=>new Vault(path).Verify(job.Token));
            StorageLabel.Text=global::RecoverDesk.App.Language.English?$"{r.Valid} verified · {r.Invalid} invalid":$"{r.Valid} vérifiées · {r.Invalid} invalides";
        }
        catch(OperationCanceledException) {StorageLabel.Text=UiText.Pick("Annulé","Cancelled");}
        catch(Exception error) {StorageLabel.Text=error.Message;}
        finally { _audit=null; VerifyVault.Content=label; }
    }
    private void PickFile(object sender,RoutedEventArgs e)
    {
        var picker=new Microsoft.Win32.OpenFileDialog{Multiselect=true,CheckFileExists=true};
        if(picker.ShowDialog(this)==true) FilesField.Text=string.Join(Environment.NewLine,
            Lines(FilesField.Text).Concat(picker.FileNames).Distinct(LocalPaths.Comparer));
    }

    private void BrowseDestination(object sender, RoutedEventArgs args) =>
        Choose(DestinationField, UiText.Pick("Destination de récupération","Recovery destination"), false);
    private void BrowseVault(object sender, RoutedEventArgs args) =>
        Choose(VaultField, UiText.Pick("Dossier parent du coffre","Vault parent folder"), false);
    private void BrowseWatched(object sender, RoutedEventArgs args) =>
        Choose(WatchedField, UiText.Pick("Ajouter des dossiers surveillés","Add watched folders"), true);
    private void BrowseExcluded(object sender, RoutedEventArgs args) =>
        Choose(ExclusionsField, UiText.Pick("Ajouter des dossiers à exclure","Exclude folders"), true);

    private void Choose(TextBox field, string title, bool multiple)
    {
        var paths = WorkspaceDialogs.Browse(this, title, multiple ? null : field.Text, multiple);
        if (paths.Length > 0)
            field.Text = multiple
                ? string.Join(Environment.NewLine, Lines(field.Text).Concat(paths).Distinct(LocalPaths.Comparer))
                : paths[0];
    }

    private static string[] Lines(string value) =>
        value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
