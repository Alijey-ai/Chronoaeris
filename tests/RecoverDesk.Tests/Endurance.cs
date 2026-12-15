using System.Diagnostics;
using RecoverDesk.Core;

internal static partial class Program
{
    private static void InterruptedIndex(string unused)
    {
        var start=new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute=false,
            RedirectStandardOutput=true,
            CreateNoWindow=true
        };
        if(Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.ArgumentList.Add("--interrupt-index");
        using var child=Process.Start(start)!;
        Check(child.WaitForExit(30000) && child.ExitCode==73);
        string folder=child.StandardOutput.ReadLine()!;
        string expected=child.StandardOutput.ReadLine()!;
        try
        {
            var index=new SearchIndex(Path.Combine(folder,"index"));
            Check(HashFile(index.FilePath)==expected && index.Load()?.Count==1);
            Check(index.Find(new("fixture"),default).Items.Count==1);
        }
        finally { DeleteScratch(folder); }
    }

    private static void ScanEndurance(string folder)
    {
        for(int n=0;n<512;n++) WriteDwg(folder,$"Fixture{n}.dwg",(byte)(1+n%200),bytes:32768);
        WriteDwg(folder,"Blank.dwg",0,bytes:32768);
        var scanner=new Scanner(new());
        var clock=Stopwatch.StartNew();
        var seen=new Dictionary<string,string>();
        int count=0;
        do
        {
            var result=scanner.Scan([new(folder,"Synthetic")],[],false,null,default);
            Check(!result.Cancelled && result.Candidates.Count==513);
            foreach(var row in result.Candidates)
            {
                if (row.Name=="Blank.dwg")
                {
                    Check(row.Sha256==null && row.Format.Status==RecoveryStatus.Suspect);
                    continue;
                }
                Check(row.Sha256!=null);
                if(count==0) seen.Add(row.Name,HashFile(row.SourcePath));
                Check(seen[row.Name]==row.Sha256);
            }
            count++;
        } while(clock.Elapsed<TimeSpan.FromSeconds(90));
        Console.WriteLine($"SCAN {count} passes, {count*512} hashes, {clock.ElapsedMilliseconds} ms");
    }
}
