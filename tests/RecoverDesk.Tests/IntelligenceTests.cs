using RecoverDesk.Core;
using System.Diagnostics;

internal static partial class Program
{
    private static void NaturalTests(string folder)
    {
        string? Decode(string input)=>NaturalSearch.Interpret(input,new DateTime(2026,12,15));
        Check(Decode("Find AutoCAD drawings modified yesterday.")=="ext:dwg,dxf date:2026-12-14");
        Check(Decode("Retrouve mes fichiers Excel de la semaine dernière.")=="ext:xlsx,xlsm,xls after:2026-12-07 before:2026-12-13");
        Check(Decode("Retrouve mes plans AutoCAD modifiés hier.")=="ext:dwg,dxf date:2026-12-14");
        Check(Decode("Find deleted PDF files from last month.")=="scope:deleted ext:pdf after:2026-11-01 before:2026-11-30");
        Check(Decode("Show hidden files larger than 100 MB.")=="hidden:true size:>100mb");
        Check(Decode("Find Excel files modified last week.")=="ext:xlsx,xlsm,xls after:2026-12-07 before:2026-12-13");
        Check(new SearchQuery("extensionless:true system:true").Accept(new("NOTICE",1,DateTime.UtcNow,DateTime.UtcNow,FileAttributes.System)));
        var query=Decode("Show deleted PDF files from November.");
        Check(query=="scope:deleted ext:pdf after:2026-11-01 before:2026-11-30");
        var trace=new Evidence("USN · DELETE","perdu.pdf",Path.Combine(folder,"export"),new DateTime(2026,11,8),0);
        var parsed=new SearchQuery(query!);
        Check(parsed.MatchesRecord(trace) && !parsed.MatchesRecord(trace with {When=null}) && !parsed.MatchesRecord(trace with {Source="MFT · DELETE"}));
        Check(Decode("Find hidden documents larger than 50 MB.")=="type:document hidden:true size:>50mb");
        Check(Decode("Retrouve les anciennes versions de mon projet.")=="scope:versions");
        Check(Decode("Horizon.xlsx")==null && Decode("ext:pdf")==null && Decode("Find hidden.pdf")==null);
    }

    private static Evidence FileRow(string path)
    {
        var info=new FileInfo(path);
        return Evidence.Existing(new(info.FullName,info.Length,info.LastWriteTimeUtc,info.CreationTimeUtc,info.Attributes),"Local");
    }

    private static void DnaTests(string dir)
    {
        var a=WriteDwg(dir,"Horizon.dwg",3);
        var backup=Path.Combine(dir,"A3426.sv$");
        File.Copy(a,backup);
        var original=FileRow(a);
        var snapshot=FileDna.Read(original,default);
        Check(snapshot.Dna.Signature=="DWG" && snapshot.Dna.Properties["DWG"]=="AC1032");
        var other=Directory.CreateDirectory(Path.Combine(dir,"other")).FullName;
        var b=FileRow(WriteDwg(other,"Horizon.dwg",4));
        var rows=Chronology.Investigate([b,FileRow(backup)],original,true,false,null,default);
        Check(rows[1].Link.Strength==Affinity.Hint && !rows[1].Related);
        Check(rows[2].Link.Strength==Affinity.Identical);
        Check(!(rows[2] with {Choice=Decision.Rejected}).Related);
        WriteDwg(dir,"Horizon.dwg",99,1024);
        File.SetLastWriteTimeUtc(a,original.When!.Value.AddSeconds(5));
        Throws<IOException>(()=>FileDna.Read(original,default));
        var changed=FileRow(a);
        var later=Chronology.Investigate([changed],null,true,false,null,default).Single();
        Check(Chronology.Build([rows[0],later],default).Any(m=>m.Type==EventType.Replacement && m.Inferred));
        Check(later.Dna!.Hash!=snapshot.Dna.Hash);
        var tie=later with {Item=later.Item with {When=original.When}};
        Check(!Chronology.Build([rows[0],tie],default).Any(m=>m.Type==EventType.Replacement));
        Check(Chronology.Build([rows[2]],default).Any(m=>m.Type==EventType.Backup && m.Inferred));
        var trace=new Evidence("MFT · DELETE","missing.docx","mft",DateTime.UtcNow,0);
        var missing=Chronology.Investigate([trace],null,true,false,null,default).Single();
        Check(!missing.Available && missing.Priority<later.Priority);
        Check(Chronology.Build([missing],default).Single().Reliability(false).Contains("non datée"));
        Throws<IOException>(()=>trace.Export(dir,default));
        using var locked=File.Open(a,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        Check(Chronology.Investigate([changed],null,true,false,null,default).Single().Failure!=null);
    }

    private static void LandmarkTests(string dir)
    {
        var data=new byte[23711];
        new Random(305).NextBytes(data);
        data[0]=0;
        string file=Path.Combine(dir,"source.bin");
        File.WriteAllBytes(file,data);
        var a=FileRow(file);
        var x=FileDna.Read(a,default).Dna;
        void Expect(byte[] candidate,Affinity affinity)
        {
            var other=Path.Combine(dir,"copy.bin");
            File.WriteAllBytes(other,candidate);
            var b=FileRow(other);
            var y=FileDna.Read(b,default).Dna;
            Check(Relationships.Evaluate(a,b,x,y).Strength==affinity);
            Check(Relationships.Evaluate(b,a,y,x).Strength==affinity);
        }
        Expect(data,Affinity.Identical);
        Expect([..data[..500],1,2,3,4,5,..data[500..]],Affinity.Possible);
        var prefix=data.ToArray();
        new Random(413).NextBytes(prefix.AsSpan(17000));
        Expect(prefix,Affinity.None);
        Expect(new byte[data.Length],Affinity.None);
        using var source=new CancellationTokenSource();
        source.Cancel();
        Throws<OperationCanceledException>(()=>FileDna.Read(a,source.Token));
    }

    private static void Labelled(string dir)
    {
        int tp=0,fp=0,tn=0,fn=0;
        var clock=Stopwatch.StartNew();
        for(int i=0;i<20;i++)
        {
            string body=string.Join(" ",Enumerable.Range(0,25).Select(n=>$"lot{i}section{n}"));
            var reference=Path.Combine(dir,$"lot{i}.txt");
            File.WriteAllText(reference,body);
            var a=FileRow(reference);
            var x=FileDna.Read(a,default).Dna;
            foreach(var (content,related) in new[]{(body,true),(body+" nouvelle révision",true),
                (body.Replace("section","indice"),true),($"autre projet sans rapport {i}",false),
                (body.Replace($"lot{i}",$"lot{i+1}"),false)})
            {
                string path=Path.Combine(dir,"mystery.tmp");
                File.WriteAllText(path,content);
                var b=FileRow(path);
                var y=FileDna.Read(b,default).Dna;
                bool match=Relationships.Evaluate(a,b,x,y).Strength>=Affinity.Possible;
                if(related && match) tp++;
                if(related && !match) fn++;
                if(!related && match) fp++;
                if(!related && !match) tn++;
            }
        }
        Console.WriteLine($"LABELS TP={tp} TN={tn} FP={fp} FN={fn} · 120 lectures + écritures {clock.Elapsed.TotalMilliseconds:F2} ms");
        Check(fp==0 && tp>=40 && tn==40);
    }
}
