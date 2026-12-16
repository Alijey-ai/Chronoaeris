using System.Diagnostics;
using System.IO.Compression;
using RecoverDesk.Core;

internal static partial class Program
{
    private static void ProjectTests(string dir)
    {
        var root=Path.Combine(dir,"Atelier");
        Directory.CreateDirectory(root);
        var north=FileRow(WriteDwg(Directory.CreateDirectory(Path.Combine(root,"Nord")).FullName,"Plan.dwg",5));
        var south=FileRow(WriteDwg(Directory.CreateDirectory(Path.Combine(root,"Sud")).FullName,"Plan.dwg",6));
        var missing=new Evidence("USN · DELETE","Note.pdf","log @ 42",DateTime.UtcNow,0);
        var rows=Chronology.Investigate([north,south,missing],north,true,true,null,default);
        var copy=ProjectRecovery.Restore(rows,dir,false,default);
        Check(copy.Copied==2 && copy.Missing==1 && File.Exists(copy.Report));
        Check(copy.Files.Select(HashFile).SequenceEqual(new[]{HashFile(north.Path),HashFile(south.Path)}));
        Check(copy.Files.Any(p=>p.Contains(@"Nord\Plan.dwg")) && copy.Files.Any(p=>p.Contains(@"Sud\Plan.dwg")));
        Check(File.ReadAllText(copy.Report).Contains("Note.pdf") && File.ReadAllText(copy.Report).Contains("USN"));
        var complete=ProjectRecovery.Restore(rows[..2],dir,true,default);
        Check(complete.Copied==2 && complete.Missing==0);
        var history=new[]{"CREATE","WRITE","MOVE","RENAME","DELETE"};
        var types=new[]{EventType.Created,EventType.Modified,EventType.Moved,EventType.Renamed,EventType.Deleted};
        var trace=history.Select((eventName,i)=>new Finding(missing with {Source="USN · "+eventName,
            When=DateTime.UnixEpoch.AddMinutes(i)},null,new(Affinity.None,""))).ToArray();
        var moments=Chronology.Build(trace,default);
        Check(moments.Length==5 && moments.All(m=>!m.Item.CanCopy && !m.Inferred && m.Reliability(true).Length>0));
        for(int i=0;i<types.Length;i++) Check(moments.Any(m=>m.Type==types[i] && m.Stamp==DateTime.UnixEpoch.AddMinutes(i)));
        Check(Chronology.Build([rows[0] with {Item=north with {RecoveredUtc=DateTime.UnixEpoch}}],default)
            .Single().Type==EventType.Recovered);
        var vault=Directory.CreateDirectory(Path.Combine(dir,Vault.DirectoryName)).FullName;
        Throws<IOException>(()=>ProjectRecovery.Restore(rows,vault,false,default));
        var older=ProjectRecovery.Restore([rows[0],rows[1] with {Choice=Decision.Rejected}],dir,true,default);
        Check(older.Directory!=copy.Directory && older.Copied==1);
        var bad=rows[0] with {Dna=rows[1].Dna};
        Check(ProjectRecovery.Restore([bad],dir,true,default).Missing==1);
        using var stop=new CancellationTokenSource();stop.Cancel();
        Throws<OperationCanceledException>(()=>ProjectRecovery.Restore(rows,dir,true,stop.Token));
    }

    private static void CompareTests(string dir)
    {
        Evidence Package(bool word,int version)
        {
            string path=Path.Combine(dir,$"Horizon{version}."+(word?"docx":"xlsx"));
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))
            {
                if(word) Add(zip,"word/document.xml",$"<document><p><t>Intro</t></p><p><t>Lot {version}</t></p>"+(version==1?"":"<p><t>Conclusion</t></p>")+"</document>");
                else
                {
                    Add(zip,"xl/workbook.xml","<workbook><sheets><sheet name='Budget' id='s1'/><sheet name='Annexe"+version+"' id='s2'/></sheets></workbook>");
                    Add(zip,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='s1' Target='worksheets/sheet1.xml'/><Relationship Id='s2' Target='worksheets/sheet2.xml'/></Relationships>");
                    Add(zip,"xl/worksheets/sheet1.xml",$"<worksheet><c r='B3'><f>A1+{version}</f><v>{30+version}</v></c></worksheet>");
                    Add(zip,"xl/worksheets/sheet2.xml","<worksheet/>");
                }
            }
            return FileRow(path);
        }
        var w1=Package(true,1);
        var w2=Package(true,2);
        var word=SmartCompare.Compare(w1,w2,false,default);
        Check(word.Rows.Any(r=>r.Left=="Lot 1" && r.Right=="Lot 2") && word.Rows.Any(r=>r.Left=="—" && r.Right=="Conclusion"));
        var x1=Package(false,1);
        var x2=Package(false,2);
        var x=SmartCompare.Compare(x1,x2,true,default);
        Check(x.Rows.Any(r=>r.Label=="Budget!B3" && r.Right=="32") && x.Rows.Any(r=>r.Label.Contains("fx") && r.Right=="A1+2"));
        Check(x.Rows.Count(r=>r.Label.StartsWith("▦"))==2);
        string renamed=Path.Combine(dir,"q47.tmp");
        File.Copy(x1.Path,renamed);
        Check(Chronology.Investigate([FileRow(renamed)],x1,true,true,null,default).Last().Link.Strength==Affinity.Identical);
        Evidence Text(string name,string content)
        {
            string path=Path.Combine(dir,name);
            File.WriteAllText(path,content);return FileRow(path);
        }
        var diff=SmartCompare.Compare(Text("a.cs","A\nB\nC\nE"),Text("b.cs","A\nD\nB\nC"),false,default);
        Check(diff.Rows.Any(r=>r.Label.StartsWith('+')) && diff.Rows.Any(r=>r.Label.StartsWith('−')));
        var pdf=Text("test.pdf","%PDF-1.4\n<< /Type /Page >>\nstream\nBT (avant) Tj ET\nendstream");
        Check(FileDna.Read(pdf,default).Parts.Lines.Single()=="avant");
        Evidence Page(string name,string body)=>Text(name,"%PDF-1.4\n1 0 obj\n<< /Type /Page /Contents 2 0 R >>\nendobj\n2 0 obj\n<< /Length 21 >>\nstream\nBT ("+body+") Tj ET\nendstream\nendobj");
        Check(SmartCompare.Compare(Page("one.pdf","before"),Page("two.pdf","after"),true,default)
            .Rows.Any(r=>r.Label.Contains("/Page 1 0 R") && r.Changed));
        var dxf=Text("test.dxf","0\nSECTION\n2\nENTITIES\n0\nLINE\n8\nMur\n0\nENDSEC");
        Check(FileDna.Read(dxf,default).Parts.Fields.Values.Contains("Mur") && FileDna.Read(dxf,default).Parts.Metadata["DXF · LINE"]=="1");
        Evidence Bmp(byte marker)
        {
            byte[] b=new byte[58];
            b[0]=66;b[1]=77;b[10]=54;b[14]=40;b[18]=1;b[22]=1;b[26]=1;b[28]=24;b[55]=marker;
            string path=Path.Combine(dir,marker+".bmp");File.WriteAllBytes(path,b);return FileRow(path);
        }
        Check(SmartCompare.Compare(Bmp(1),Bmp(2),true,default).Rows.Any(r=>r.Label=="Pixels Δ" && r.Right=="1"));
    }

    private static async Task ShieldTests(string dir)
    {
        string source=Path.Combine(dir,"Delta.txt");
        File.WriteAllText(source,"Phase 1");
        File.WriteAllText(Path.Combine(dir,"Ignore.txt"),"ignore");
        var config=new Settings{WatchFiles=[source],VaultParent=dir,Protection=true}.Validate();
        var vault=new Vault(config.VaultPath);
        await using(var service=new ProtectionMonitor(config,vault,new Scanner(new()),[],interval:TimeSpan.FromMilliseconds(500),quiet:TimeSpan.FromMilliseconds(90)))
        {
            await WaitUntil(()=>vault.Snapshot().Candidates.Count==1);
            File.WriteAllText(source,"Phase 2 révisée");
            await WaitUntil(()=>vault.Snapshot().Candidates.Count==2);
        }
        Check(vault.Verify(default)==(2,0));
        var version=vault.Snapshot().Candidates.OrderBy(c=>c.SavedUtc).First();
        Check(File.ReadAllText(new Recovery().Copy(version,dir,false,default))=="Phase 1");
        FlipBit(version.SourcePath,version.DataOffset);
        Check(vault.Verify(default)==(1,1));
        Check(File.ReadAllText(source)=="Phase 2 révisée");
    }

    private static void Metrics(string dir)
    {
        var files=Enumerable.Range(0,100).Select(i=>{
            string path=Path.Combine(dir,$"note-{i}.txt");
            File.WriteAllText(path,string.Join('\n',Enumerable.Range(0,200).Select(n=>$"Dossier Horizon {n} révision {i}")));
            return FileRow(path);
        }).ToArray();
        void Time(string title,Action action)
        {
            action();
            List<double> values=[];
            for(int i=0;i<7;i++) {var clock=Stopwatch.StartNew();action();values.Add(clock.Elapsed.TotalMilliseconds);}
            Console.WriteLine($"BENCH {title} · median={values.Order().ElementAt(3):F2} ms · max={values.Max():F2} ms");
        }
        Time("DNA 100",()=>{foreach(var e in files) FileDna.Read(e,default);});
        var set=Chronology.Investigate(files,files[0],true,true,null,default);
        var many=Enumerable.Range(0,5000).Select(i=>set[i%100] with {Item=files[i%100] with {Path=Path.Combine(dir,$"D{i/20}",$"v{i}.txt")}}).ToArray();
        Time("Timeline 5000",()=>Check(Chronology.Build(many,default).Length==10000));
        Time("Project 5000",()=>Check(ProjectRecovery.Associate(many,default).Length==5000));
        Time("Compare 200 lines",()=>Check(SmartCompare.Compare(files[0],files[1],false,default).BytesDifferent>0));
    }
}
