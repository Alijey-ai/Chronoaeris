using System.Windows;

namespace RecoverDesk.App;

internal static class Language
{
    public static bool English { get; private set; } = true;
    public static void Select(bool english)
    {
        if(English==english && Application.Current.Resources.Contains("LabelRecovery")) return;
        English=english;
        var culture=System.Globalization.CultureInfo.GetCultureInfo(english?"en-GB":"fr-FR");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture=culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture=culture;
        Application.Current.Resources["UiCulture"]=System.Windows.Markup.XmlLanguage.GetLanguage(culture.Name);
        foreach(var (key,fr,en) in new[]{
            ("Settings","Paramètres","Settings"), ("Recovery","Espace de récupération","Recovery"),
            ("Subtitle","Retrouvez vos documents sauvegardés et fichiers temporaires.","Find backup copies and temporary files."),
            ("Quick","Analyse rapide","Quick scan"), ("Full","Analyse complète","Full scan"),
            ("Folder","Choisir un dossier","Select folder"),("Cancel","Annuler","Cancel"),
            ("Find","Rechercher un document","Find a document"), ("Clear","Effacer","Clear"),
            ("All","Tout sélectionner","Select all"), ("Show","Ouvrir l’emplacement","Show folder"),
            ("Versions","Voir les versions","View versions"),("Recover","Récupérer","Recover"),
            ("Browse","Parcourir…","Browse…"),("Destination","Destination de récupération","Recovery destination"),
            ("Parent","Dossier parent du coffre","Vault parent folder"),("Auto","Activer la protection automatique","Enable automatic protection"),
            ("Start","Lancer CHRONOAERIS au démarrage de Windows","Start CHRONOAERIS with Windows"),
            ("Watched","Dossiers surveillés","Watched folders"),("Add","Ajouter…","Add…"),
            ("Days","Conservation (jours)","Retention (days)"),("Limit","Limite du coffre (Mio)","Vault size (MiB)"),
            ("Exclude","Dossiers à exclure des analyses et de la surveillance","Exclude folders from scans and monitoring"),
            ("Hint0","Paramètres","Settings"),
            ("Hint1","Analyse rapide","Quick scan"),
            ("Hint2","Analyser les dossiers de récupération et les fichiers temporaires (F5).","Scan backup folders and temporary files (F5)."),
            ("Hint3","Analyse complète","Full scan"),
            ("Hint4","Sélectionner les lecteurs ou dossiers à analyser.","Select drives or folders to scan."),
            ("Hint5","Choisir un dossier","Select folder"),
            ("Hint6","Annuler l’opération (Échap).","Cancel operation (Esc)."),
            ("Hint7","Rechercher par nom de document","Search by document name"),
            ("Hint8","Type de fichier","File type"),
            ("Hint9","Période de modification","Modified date range"),
            ("Hint10","État de récupération","Recovery status"),
            ("Hint11","Effacer tous les filtres","Clear all filters"),
            ("Hint12","Effacer les filtres","Clear filters"),
            ("Hint13","Documents détectés","Documents found"),
            ("Hint14","Ouvrir l’emplacement","Show folder"),
            ("Hint15","Voir les versions","View versions"),
            ("Hint16","Récupérer","Recover"),
            ("Hint17","Analyse en cours","Scanning"),
            ("Hint18","Un chemin absolu par ligne.","One absolute path per line."),
            ("AllStatuses","Tous les états","All statuses"),
            ("Recognized","Format reconnu","Recognized format"),
            ("Partial","Vérification partielle","Partially checked"),
            ("Native","Application d’origine","Original application"),
            ("Suspect","Incomplet ou suspect","Incomplete or suspect"),
            ("Save","Enregistrer","Save")})
            Application.Current.Resources["Label"+key]=english?en:fr;
    }
}

internal static class UiText
{
    public static string Pick(string fr,string en)=>Language.English?en:fr;
    public static string Source(string label)
    {
        if(!Language.English) return label switch{
            "Current"=>"Actuel","Existing"=>"Présent","Vault"=>"Coffre","Recycle Bin"=>"Corbeille",_=>label };
        if(label=="Actuel") return "Current";
        if(label=="Présent") return "Existing";
        return label.Replace("Non enregistrés","Unsaved files").Replace("Récupération automatique","AutoRecover")
            .Replace("Emplacement configuré","Configured location").Replace("Enregistrement automatique","Autosave")
            .Replace("Sauvegardes","Backups").Replace("Dessins récents","Recent drawings")
            .Replace("Fichiers temporaires","Temporary files").Replace("Dossier choisi","Selected folder")
            .Replace("Analyse complète","Full scan").Replace("Corbeille","Recycle Bin").Replace("Coffre","Vault");
    }
}
