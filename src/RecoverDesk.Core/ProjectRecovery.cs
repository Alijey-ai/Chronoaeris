using System.Text;

namespace RecoverDesk.Core;

public sealed record ProjectNode(Finding File,string Folder,string Parent);
public sealed record ProjectCopy(string Directory,string Report,int Copied,int Missing,IReadOnlyList<string> Files);

public static class ProjectRecovery
{
    public static ProjectNode[] Associate(IEnumerable<Finding> items,CancellationToken token)
    {
        List<ProjectNode> result=[];
        var versions=new Dictionary<string,string>(LocalPaths.Comparer);
        foreach(var f in items.OrderByDescending(f=>f.Priority))
        {
            token.ThrowIfCancellationRequested();
            var e=f.Item;
            string directory=f.Trace || e.Hash!=null?"":Path.GetDirectoryName(e.Path)??"";
            string parent="";
            if(f.Choice!=Decision.Rejected && f.Dna is {} dna && e.Length>0)
            {
                if(!versions.TryAdd(dna.Hash,e.Name)) parent=versions[dna.Hash];
            }
            result.Add(new(f,directory,parent));
        }
        return result.ToArray();
    }

    public static ProjectCopy Restore(IEnumerable<Finding> files,string parent,bool english,CancellationToken token)
    {
        var rows=files.DistinctBy(f=>f.Item).Take(5002).ToArray();
        if(rows.Length is 0 or >5001) throw new ArgumentException("1–5001");
        Destinations.Validate(parent,rows.Where(f=>f.Available && f.Choice!=Decision.Rejected).Select(f=>f.Item));
        token.ThrowIfCancellationRequested();
        string root=Path.Combine(parent,"CHRONOAERIS-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(root)) throw new IOException("Destination");
        LocalPaths.CreateSafeDirectory(root);
        var paths=new List<string>();
        string report=Path.Combine(root,"CHRONOAERIS.txt");
        using var stream=new FileStream(report,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        using var log=new StreamWriter(stream,Encoding.UTF8){AutoFlush=true};
        string T(string fr,string en)=>english?en:fr;
        log.WriteLine("CHRONOAERIS · UTC "+DateTime.UtcNow.ToString("O"));
        int missing=0;
        foreach(var row in rows)
        {
            if(token.IsCancellationRequested) { log.WriteLine(T("Interrompu","Interrupted")); token.ThrowIfCancellationRequested(); }
            var e=row.Item;
            static string Clean(string text) => text.Replace('\n',' ').Replace('\r',' ').Replace('|','/');
            log.WriteLine("\n"+Clean(e.Name)+" | "+Clean(e.Source)+" | "+row.Strength(english)+" | "+Clean(row.Link.Reason));
            foreach(var moment in Chronology.Build([row],token))
                log.WriteLine($"  {moment.Label(english)} | {moment.Stamp?.ToUniversalTime().ToString("O") ?? "—"} | {moment.Reliability(english)}");
            log.WriteLine($"  {row.Choice} | {e.Length} B | {Clean(e.Path)}");
            if(row.Choice==Decision.Rejected) {log.WriteLine(T("Exclu","Excluded"));continue;}
            if(!row.Available) { missing++; log.WriteLine(row.Failure??row.State(english));continue; }
            try
            {
                string directory=Path.Combine(root,"_traces");
                // Only use a current local path or an authenticated vault origin. Never follow a deleted record's path.
                if(!row.Trace && !row.Deleted && e.Hash==null && LocalPaths.IsLocal(e.Path))
                {
                    string known=Path.GetDirectoryName(e.Path)!;
                    string relative=Path.GetRelativePath(Path.GetPathRoot(known)!,known);
                    directory=Path.GetFullPath(Path.Combine(root,known[..1],relative));
                    if(!LocalPaths.Within(directory,root) || directory!=LocalPaths.Normalize(directory) ||
                        Vault.ContainsVault(directory)) throw new IOException("Destination");
                }
                LocalPaths.CreateSafeDirectory(directory);
                if(e.Current!=null && File.Exists(Path.Combine(directory,Path.GetFileName(e.Name))))
                {
                    directory=Path.Combine(directory,"_versions",Guid.NewGuid().ToString("N"));
                    LocalPaths.CreateSafeDirectory(directory);
                }
                string copy=e.Export(directory,token,row.Dna?.Hash);
                paths.Add(copy);
                using var read=LocalPaths.OpenStable(copy);
                log.WriteLine("SHA-256 "+Scanner.Hash(read,token)+"  "+Path.GetRelativePath(root,copy));
            }
            catch(OperationCanceledException) {log.WriteLine(T("Interrompu","Interrupted"));throw;}
            catch(Exception error) when(LocalPaths.IsIo(error) || error is ArgumentException or InvalidOperationException)
            { missing++; log.WriteLine(T("Échec · ","Failed · ")+error.Message); }
        }
        log.WriteLine($"\n{paths.Count} "+T("copies","copies")+$" · {missing} "+T("manquants ou en échec","missing or failed"));
        return new(root,report,paths.Count,missing,paths);
    }
}
