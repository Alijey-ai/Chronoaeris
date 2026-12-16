namespace RecoverDesk.Core;

public enum EventType { Created, Modified, Backup, Preserved, Deleted, Moved, Renamed, Record, Fragment, Recovered, Replacement }
public enum Decision { Open, Confirmed, Rejected }
public sealed record Finding(Evidence Item, Fingerprint? Dna, Relationship Link, string? Failure=null,Decision Choice=Decision.Open)
{
    public bool Available=>Item.CanExport && Failure==null;
    public bool Trace=>Item.Source.StartsWith("USN") || Item.Source.StartsWith("MFT") || Item.Source.Contains("FAT ·") || Item.Source.StartsWith("FAT32");
    public bool Backup=>Item.Backup?.IsBackup==true || FormatInspector.IsBackupName(Item.Name) ||
        Item.Source is "History / VSS" or "File History";
    public bool Deleted=>Item.Source.Contains("DELETE") || Item.Source is "Corbeille" or "Recycle Bin";
    public bool Related=>Choice==Decision.Confirmed || (Choice!=Decision.Rejected && Link.Strength>=Affinity.Possible);
    // Lexicographic priority, never a success probability. A fragment is never a complete validated document.
    public int Priority=>Choice==Decision.Rejected?-1:
        (Available?128:0)+(Item.Hash==null?64:0)+
        ((Dna?.Integrity??Item.Backup?.Format.Status) switch {RecoveryStatus.Recognized=>32,RecoveryStatus.Partial=>16,RecoveryStatus.Suspect=>0,_=>8})+
        (Related?4:0)+(Item.Backup?.InVault==true?2:0)+(Item.When!=null?1:0);
    public string Integrity(bool en)=>(Dna?.Integrity??Item.Backup?.Format.Status) switch
    {
        RecoveryStatus.Recognized=>en?"Recognized":"Reconnue",
        RecoveryStatus.Partial=>en?"Partial":"Partielle",
        RecoveryStatus.Suspect=>en?"Suspect":"Suspecte",
        RecoveryStatus.Native=>en?"Native app":"Logiciel d’origine",
        _=>en?"Unchecked":"Non validée"
    };
    public string State(bool en)=>Failure!=null?(en?"Read failed":"Lecture impossible"):
        !Item.CanCopy?(Item.Backup!=null?(en?"Copy blocked":"Copie bloquée"):(en?"Metadata only":"Trace seule")):
        Item.Source.StartsWith("Fragment")?"Fragment":Item.Runs!=null?$"{Item.Runs.Length} "+(en?"runs":"segments"):
        Item.Source.Contains("FAT") && Item.Hash!=null?(en?"Free clusters":"Blocs libres"):Item.Hash!=null?(en?"Resident bytes":"Données résidentes"):
        Dna!=null?(en?"Bytes verified":"Octets lus"):(en?"To verify":"À vérifier");
    public string Strength(bool en)=>Choice==Decision.Rejected?(en?"Rejected":"Rejeté"):Choice==Decision.Confirmed?(en?"Confirmed by you":"Votre choix"):
        Link.Strength switch {Affinity.Reference=>en?"Reference":"Référence",Affinity.Identical=>en?"Identical":"Identique",
            Affinity.Possible=>en?"Possible link":"Lien possible",Affinity.Hint=>en?"Clue only":"Indice seul",_=>en?"Unproven":"Non établi"};
}

public sealed record Moment(Finding Finding,EventType Type,DateTime? Stamp,bool Inferred=false)
{
    public Evidence Item=>Finding.Item;
    public string Label(bool en)=>(en?new[]{"Creation","Modified","Backup","Preserved","Deleted","Moved","Renamed","Record","Fragment","Recovered","Replacement?"}:
        new[]{"Création","Modification","Sauvegarde","Préservation","Suppression","Déplacement","Renommage","Trace","Fragment","Récupération","Remplacement ?"})[(int)Type];
    public string Reliability(bool en)
    {
        if(Stamp==null) return en?"Date unavailable":"Date inconnue";
        if(Type==EventType.Deleted && Item.Source.StartsWith("MFT")) return en?"Last change, deletion time unknown":"Dernière modification, suppression non datée";
        if(Inferred) return en?"Inferred · modification time":"Hypothèse · date de modification";
        if(Type is EventType.Preserved or EventType.Recovered) return en?"Recorded by CHRONOAERIS":"Consignée par CHRONOAERIS";
        if(Finding.Trace || Finding.Deleted) return en?"Recorded timestamp":"Horodatage enregistré";
        return en?"Filesystem timestamp · mutable":"Date du système de fichiers · modifiable";
    }
}

public static class Chronology
{
    public static Moment[] Build(IEnumerable<Finding> rows,CancellationToken token)
    {
        List<Moment> result=[];
        var last=new Dictionary<string,(string Hash,DateTime Time)>(LocalPaths.Comparer);
        foreach(var finding in rows.OrderBy(f=>f.Item.When))
        {
            token.ThrowIfCancellationRequested();
            var e=finding.Item;
            void Add(EventType kind,DateTime? date,bool inferred=false)=>result.Add(new(finding,kind,date,inferred));
            if(e.RecoveredUtc!=null) Add(EventType.Recovered,e.RecoveredUtc);
            else if(finding.Deleted) Add(EventType.Deleted,e.When);
            else if(e.Source.StartsWith("Fragment")) Add(EventType.Fragment,null);
            else if(finding.Trace) Add(e.Source.Split(' ').Last() switch {
                "RENAME"=>EventType.Renamed,"MOVE"=>EventType.Moved,"WRITE"=>EventType.Modified,
                "CREATE"=>EventType.Created,_=>EventType.Record},e.When);
            else
            {
                if(e.Current is {} file) Add(EventType.Created,file.Created);
                Add(EventType.Modified,e.When);
                if(e.Backup?.SavedUtc is {} saved) Add(EventType.Preserved,saved);
                else if(finding.Backup) Add(EventType.Backup,e.When,true);
                if((finding.Dna?.Hash??e.Backup?.Sha256) is {} hash)
                {
                    if(e.When is {} date)
                    {
                        if(last.TryGetValue(e.Path,out var other) && other.Time<date && other.Hash!=hash)
                            Add(EventType.Replacement,date,true);
                        last[e.Path]=(hash,date);
                    }
                }
            }
        }
        return result.OrderByDescending(m=>m.Stamp).ToArray();
    }

    public static Finding[] Investigate(Evidence[] source,Evidence? reference,bool analyze,
        bool english,IProgress<int>? progress,CancellationToken token)
    {
        var rows=new List<Finding>();
        Fingerprint? anchor=null;
        int inspected=0;
        long budget=1024L*1024*1024;
        var items=reference==null?source:source.Prepend(reference).Distinct();
        foreach(var file in items)
        {
            token.ThrowIfCancellationRequested();
            Fingerprint? dna=null;
            string? error=null;
            if(analyze && file.CanCopy && inspected<128 && file.Length<=budget && file.Length<=FileDna.HashLimit)
            {
                progress?.Report(++inspected);
                budget-=file.Length;
                try { dna=FileDna.Read(file,token).Dna; }
                catch(Exception e) when(LocalPaths.IsIo(e) || e is ArgumentException) {error=e.Message;}
            }
            if(file==reference) anchor=dna;
            var link=file==reference?new Relationship(Affinity.Reference,""):reference==null?new(Affinity.None,""):
                Relationships.Evaluate(reference,file,anchor,dna,english);
            rows.Add(new(file,dna,link,error));
        }
        return rows.ToArray();
    }
}
