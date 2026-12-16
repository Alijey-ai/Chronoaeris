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
        VerifyVault.Content=en?"Verify · SHA-256":"Vérifier · SHA-256";
        SecurityLabel.Text="AES-256-GCM  ·  "+Vault.EncryptedName;
        ImportButton.Content=en?"Encrypt legacy copies":"Chiffrer les anciennes copies";
        RecoveryHint.Text=UiText.Pick(
            "Sauvegardez le dossier .v2 complet, clé DPAPI incluse, et le profil Windows. Sans ces clés, aucune restauration. Les originaux v1 restent en clair.",
            "Back up the entire .v2 folder including its DPAPI key and the Windows profile. Lost keys prevent recovery. Legacy originals remain in plaintext.");
        Loaded+=async (_,_)=>await InspectVault();
        VaultField.TextChanged+=(_,_)=>{
            KeyButton.IsEnabled=false;
            KeyLabel.Text=UiText.Pick("Emplacement modifié · vérifiez le coffre","Location changed · check the vault");
            StorageLabel.Text="";
            ImportButton.Visibility=Visibility.Collapsed;
        };
        VaultField.LostKeyboardFocus+=async (_,_)=>await InspectVault();
        AddFile.Content=en?"Add files…":"Ajouter des fichiers…";
        NotifyField.IsChecked=settings.NotifyChanges;
        ProjectField.IsChecked=settings.ProjectDocuments;
        FilesField.Text=string.Join(Environment.NewLine,settings.WatchFiles);
        Closed+=(_,_)=>_audit?.Cancel();
        ProtectionField.IsChecked = settings.Protection;
        StartupField.IsChecked = settings.StartWithWindows;
        if (global::RecoverDesk.App.Language.English) { Title="CHRONOAERIS settings"; AboutButton.Content="About"; }
        StorageLabel.Text = global::RecoverDesk.App.Language.English ? $"{Display.Size(usage)} of {Display.Size((long)settings.MaximumMiB*1024*1024)} in RecoverDesk-Vault.v2." : $"{Display.Size(usage)} utilisés sur {Display.Size((long)settings.MaximumMiB * 1024 * 1024)}. Sauvegardes dans RecoverDesk-Vault.v2.";
    }

    public Settings? Result { get; private set; }

    private void ShowAbout(object sender, RoutedEventArgs args)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    private void Save(object sender, RoutedEventArgs args)
    {
        if (_audit!=null) return;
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
    private Vault SelectedVault()
    {
        if(!Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(VaultField.Text))) throw new ArgumentException(UiText.Pick("Chemin absolu requis","Enter an absolute path"));
        return new Vault(Path.Combine(LocalPaths.Normalize(VaultField.Text),Vault.DirectoryName));
    }

    private async Task InspectVault()
    {
        string parent=VaultField.Text;
        try
        {
            var vault=SelectedVault();
            var status=await Task.Run(vault.Status);
            if(parent!=VaultField.Text || _audit!=null) return;
            string key=status.Generation==0 ? UiText.Pick("Création à la première copie","Created on first save") :
                UiText.Pick("Clé déverrouillée","Key unlocked")+" #"+status.Generation;
            string check=status.LastCheck is {} when ?
                UiText.Pick("Dernier contrôle","Last check")+$" {when.ToLocalTime():g} · {status.Invalid} "+UiText.Pick("invalide(s)","invalid") :
                UiText.Pick("Aucun contrôle enregistré","No recorded check");
            string legacy=!status.Legacy ? UiText.Pick("Aucun coffre v1","No legacy vault") :
                status.Migration==null ? UiText.Pick("v1 en lecture seule · à migrer","Read-only v1 · migration pending") :
                (status.Complete ? UiText.Pick("v1 copiée","v1 copied") : UiText.Pick("Migration à reprendre","Resume migration"))+
                    $" {status.Migration.Value.ToLocalTime():g}";
            KeyLabel.Text=$"DPAPI · {key}\n{check}   /   {legacy}";
            KeyButton.Content=status.Generation==0 ? UiText.Pick("Initialiser","Initialize") : UiText.Pick("Renouveler la clé","Rotate key");
            KeyButton.IsEnabled=!Investigation.Active;
            ImportButton.Visibility=status.Legacy && !Investigation.Active ? Visibility.Visible : Visibility.Collapsed;
        }
        catch(Exception error)
        {
            if(parent!=VaultField.Text) return;
            KeyButton.IsEnabled=false;
            ImportButton.Visibility=Visibility.Collapsed;
            KeyLabel.Text=error.Message;
        }
    }
    private async void CheckVault(object sender,RoutedEventArgs e)
    {
        if(_audit!=null) { _audit.Cancel(); return; }
        using var job=new CancellationTokenSource();
        bool keys=sender==KeyButton, migrate=sender==ImportButton;
        if(keys || migrate)
        {
            string prompt=migrate ? UiText.Pick("Copier les versions v1 en conservant les originaux ? Prévoyez deux copies chiffrées, sauvegarde vérifiée incluse. Les imports restent hors quota et rétention.",
                "Copy v1 and keep all originals? Allow room for two encrypted copies, including a verified backup. Imports are outside retention and quota.") :
                UiText.Pick("Créer une nouvelle clé pour les prochaines copies ? Les clés précédentes restent disponibles. Renouvelez votre sauvegarde.",
                    "Create a key for future copies? Earlier keys remain available. Refresh your backup afterwards.");
            if(MessageBox.Show(this,prompt+"\n"+VaultField.Text,"CHRONOAERIS",MessageBoxButton.OKCancel,
                MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
        }
        VaultField.IsEnabled=VaultBrowse.IsEnabled=KeyButton.IsEnabled=ImportButton.IsEnabled=false;
        VerifyVault.IsEnabled=!keys;
        StorageLabel.Text=UiText.Pick("Traitement en cours…","Working…");
        object label=VerifyVault.Content;
        VerifyVault.Content=global::RecoverDesk.App.Language.English?"Cancel":"Annuler";
        _audit=job;
        try
        {
            var vault=SelectedVault();
            if(keys)
            {
                await Task.Run(vault.InitializeOrRotate);
                StorageLabel.Text=UiText.Pick("Clé protégée · sauvegardez le dossier .v2","Key protected · back up the .v2 folder");
                return;
            }
            if(migrate)
            {
                var progress=new Progress<int>(n=>{if(_audit==job) StorageLabel.Text=$"Migration · {n}";});
                var result=await Task.Run(()=>vault.Migrate(job.Token,progress));
                StorageLabel.Text=$"{result.Verified}/{result.Total} · SHA-256 · migration.txt";
                return;
            }
            var r=await Task.Run(()=>vault.Verify(job.Token,!Investigation.Active));
            StorageLabel.Text=global::RecoverDesk.App.Language.English?$"{r.Valid} verified · {r.Invalid} invalid":$"{r.Valid} {(r.Valid==1?"vérifiée":"vérifiées")} · {r.Invalid} {(r.Invalid==1?"invalide":"invalides")}";
        }
        catch(OperationCanceledException) {StorageLabel.Text=UiText.Pick("Annulé","Cancelled");}
        catch(Exception error) {StorageLabel.Text=error.Message;}
        finally
        {
            _audit=null;
            VerifyVault.Content=label;
            VerifyVault.IsEnabled=VaultField.IsEnabled=VaultBrowse.IsEnabled=ImportButton.IsEnabled=true;
            await InspectVault();
        }
    }
    private void PickFile(object sender,RoutedEventArgs e)
    {
        var picker=new Microsoft.Win32.OpenFileDialog{Multiselect=true,CheckFileExists=true};
        if(picker.ShowDialog(this)==true) FilesField.Text=string.Join(Environment.NewLine,
            Lines(FilesField.Text).Concat(picker.FileNames).Distinct(LocalPaths.Comparer));
    }

    private void BrowseDestination(object sender, RoutedEventArgs args) =>
        Choose(DestinationField, UiText.Pick("Destination de récupération","Recovery destination"), false);
    private async void BrowseVault(object sender, RoutedEventArgs args)
    {
        Choose(VaultField, UiText.Pick("Dossier parent du coffre","Vault parent folder"), false);
        await InspectVault();
    }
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
