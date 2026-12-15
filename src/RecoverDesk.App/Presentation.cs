using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using RecoverDesk.Core;

namespace RecoverDesk.App;

internal abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}

internal sealed class ActionCommand(Action<object?> execute, Predicate<object?>? enabled = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? parameter) => enabled?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
}

internal sealed class FormatTile(DocumentKind kind, string name, string suffix, string icon, string color) : Observable
{
    private int _count;
    private bool _selected;
    public DocumentKind Kind { get; } = kind;
    public string Name { get; } = name;
    public string Suffix => Kind==DocumentKind.Pdf?UiText.Pick(suffix,"PDF and backups"):suffix;
    public Geometry Icon { get; } = (Geometry)Application.Current.FindResource(icon);
    public Brush Foreground => Display.Brush(color);
    public Brush Background => Display.Brush(color + "Wash");
    internal void RefreshTheme() { Changed(nameof(Suffix)); Changed(nameof(AccessibleName)); Changed(nameof(CountText)); Changed(nameof(Foreground)); Changed(nameof(Background)); }
    public string CountText => _count.ToString("N0");
    public string AccessibleName => $"{Name}, {CountText} document(s)" + (_selected ? UiText.Pick(", filtre actif",", filter active") : "");
    public bool Selected { get => _selected; set { if (Set(ref _selected, value)) Changed(nameof(AccessibleName)); } }
    public void SetCount(int count)
    {
        if (_count == count) return;
        _count = count;
        Changed(nameof(CountText));
        Changed(nameof(AccessibleName));
    }
}

internal sealed class ResultRow(DocumentGroup group, Candidate item) : Observable
{
    internal void RefreshTheme() { Changed(nameof(Status)); Changed(nameof(Source)); Changed(nameof(Size)); Changed(nameof(StatusForeground)); Changed(nameof(StatusBackground)); }
    public DocumentGroup Group { get; } = group;
    public Candidate Item { get; } = item;
    public string Name => Item.Name;
    public string Origin => Item.Origin;
    public string Type => Display.Type(Item);
    public string Date => Modified.ToString("dd/MM/yyyy  HH:mm");
    public DateTime Modified => Item.ModifiedUtc.ToLocalTime();
    public long Length => Item.Length;
    public string Size => Display.Size(Length);
    public string Source => UiText.Source(Item.Source);
    public string Status => Display.Status(Item.Format.Status);
    public Brush StatusForeground => Display.Brush(Display.StatusColor(Item.Format.Status));
    public Brush StatusBackground => Display.Brush(Display.StatusColor(Item.Format.Status) + "Wash");
    public string Detail => Item.Format.Detail;
    public int Count => Group.Versions.Count;
}

internal static class Display
{
    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
    public static string Type(Candidate item)
    {
        string origin = Path.GetExtension(item.Name).TrimStart('.').ToUpperInvariant();
        string? restored = item.Format.OutputExtension?.TrimStart('.').ToUpperInvariant();
        if (origin.Length == 0) return restored ?? "—";
        return restored is not null && origin != restored ? $"{origin} → {restored}" : origin;
    }

    public static string Status(RecoveryStatus status) => status switch
    {
        RecoveryStatus.Recognized => UiText.Pick("Format reconnu","Recognized format"),
        RecoveryStatus.Partial => UiText.Pick("Vérification partielle","Partially checked"),
        RecoveryStatus.Native => UiText.Pick("Via l’application d’origine","Use original application"),
        _ => UiText.Pick("Incomplet ou suspect","Incomplete or suspect")
    };

    public static string StatusColor(RecoveryStatus status) => status switch
    {
        RecoveryStatus.Recognized => "Green",
        RecoveryStatus.Partial => "Amber",
        RecoveryStatus.Native => "Blue",
        _ => "Red"
    };

    public static string Size(long bytes) => Language.English ? FormatSize(bytes).Replace("io","iB").Replace(" o"," B") : FormatSize(bytes);
    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes:N0} o",
        < 1024 * 1024 => $"{(double)bytes / 1024:N1} Kio",
        < 1024L * 1024 * 1024 => $"{(double)bytes / (1024 * 1024):N1} Mio",
        _ => $"{(double)bytes / (1024L * 1024 * 1024):N2} Gio"
    };

    public static string Instructions(DocumentKind kind) => Language.English ? kind switch
    {
        DocumentKind.AutoCad => "Open Drawing Recovery Manager (DRAWINGRECOVERY). Use RECOVER on a copy of a damaged DWG.",
        DocumentKind.Word => "Use Document Recovery or File → Info → Manage Document → Recover Unsaved Documents. For ASD, browse for All Files. Save under a new name.",
        DocumentKind.Excel => "Use Document Recovery or File → Info → Manage Workbook → Recover Unsaved Workbooks. Save under a new name and keep macros disabled.",
        DocumentKind.Pdf => "Restart Acrobat or reopen the original PDF. Accept recovery if offered and use Save As. An autosave may require the original PDF.",
        _ => "Check the recovery options in the original application."
    } : kind switch
    {
        DocumentKind.AutoCad => "Dans AutoCAD, ouvrez le Gestionnaire de récupération de dessin (DRAWINGRECOVERY). Pour contrôler une copie DWG endommagée, utilisez RECOVER (RECUPERER).",
        DocumentKind.Word => "Relancez Word et consultez le volet Récupération de document. Vous pouvez aussi utiliser Fichier → Informations → Gérer le document → Récupérer des documents non enregistrés. Pour une copie ASD, utilisez Fichier → Ouvrir → Parcourir et choisissez Tous les fichiers. Enregistrez ensuite sous un nouveau nom.",
        DocumentKind.Excel => "Relancez Excel et consultez le volet Récupération de document. Vous pouvez aussi utiliser Fichier → Informations → Gérer le classeur → Récupérer des classeurs non enregistrés. Enregistrez le résultat sous un nouveau nom. Conservez les macros désactivées.",
        DocumentKind.Pdf => "Relancez Adobe Acrobat ou rouvrez le PDF d’origine. Acceptez la récupération quand Acrobat la propose, puis utilisez Enregistrer sous pour créer une copie. La sauvegarde Acrobat peut contenir uniquement les dernières modifications et dépendre du PDF d’origine.",
        _ => "Consultez les options de récupération de l’application qui a créé le fichier."
    };

    public static bool Matches(string text, string needle) => CultureInfo.GetCultureInfo("fr-FR").CompareInfo
        .IndexOf(text, needle, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
