using System.IO.Compression;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    private static void OfficeFragmentChecks(string dir)
    {
        OfficeFragments.Check("123456789"u8,0xcbf43926);
        string path=Path.Combine(dir,"Alpha.docx");
        MakePackage(path,"docx",1,"source");
        byte[] full=File.ReadAllBytes(path);
        var shortZip=full[..^32];
        File.WriteAllBytes(path,shortZip);
        var sample=FileDna.Read(FileRow(path),default);
        Check(sample.Parts.Limited && sample.Parts.Format=="Word" && sample.Parts.Lines.Count>30);
        Check(sample.Dna.Integrity==RecoveryStatus.Partial && HashFile(path)==sample.Dna.Hash);
        foreach(int index in new[]{6,8,14,18,22,26,30})
        {
            byte[] changed=(byte[])shortZip.Clone();
            changed[index]^=1;
            File.WriteAllBytes(path,changed);
            var result=FileDna.Read(FileRow(path),default);
            Check(result.Parts.Lines.Count==0 && result.Dna.Limited);
        }
        Check(OfficeFragments.Inspect(shortZip[..31],default)==null);
        Throws<OperationCanceledException>(()=>OfficeFragments.Inspect(shortZip,new CancellationToken(true)));
        File.WriteAllBytes(path,full);
        Check(FileDna.Read(FileRow(path),default).Parts.Format=="Word");
    }

    // Independent synthetic field notebooks. Hold out entire survey families.
    // Do not tune the matcher on these cases. Recreate them with --office-independent.
    private static void OfficeIndependent(string root)
    {
        string[] positive=["rename","move","edit","cells","formula","structure","layout","tail","tail-edit","damage"];
        string[] negative=["template","similar","same-date","same-title","same-station","same-formulas",
            "shared-intro","shared-end","tail-unrelated","bad-crc"];
        Console.WriteLine("format,family,scenario,expected,predicted,strength,sourceSHA256,targetSHA256");
        foreach(string format in new[]{"docx","xlsx"})
        {
            int tp=0,fp=0,tn=0,fn=0;
            for(int i=1;i<=60;i++)
            {
                string folder=Directory.CreateDirectory(Path.Combine(root,format,i.ToString())).FullName;
                string source=Path.Combine(folder,"Survey."+format);
                Survey(source,format,i,"baseline",true);
                var left=FileRow(source);
                var a=FileDna.Read(left,default).Dna;
                foreach(string scenario in positive.Concat(negative))
                {
                    bool related=positive.Contains(scenario);
                    string dir=scenario=="rename"?folder:Directory.CreateDirectory(Path.Combine(folder,scenario)).FullName;
                    string path=Path.Combine(dir,scenario=="move"?left.Name:"Log."+format);
                    if(scenario is "rename" or "move") File.Copy(source,path);
                    else Survey(path,format,i,scenario,related);
                    var right=FileRow(path);
                    var b=FileDna.Read(right,default).Dna;
                    var result=Relationships.Evaluate(left,right,a,b,true).Strength;
                    bool predicted=result is Affinity.Identical or Affinity.Possible;
                    Check((result==Affinity.Identical)==(a.Hash==b.Hash));
                    if(related){if(predicted) tp++;else fn++;}
                    else {if(predicted) fp++;else tn++;}
                    Console.WriteLine($"{format},{i},{scenario},{(related?1:0)},{(predicted?1:0)},{result},{a.Hash},{b.Hash}");
                }
            }
            Console.Error.WriteLine(FormattableString.Invariant($"{format} TP={tp} FP={fp} TN={tn} FN={fn} P={(double)tp/(tp+fp):F5} R={(double)tp/(tp+fn):F5} F1={2.0*tp/(2*tp+fp+fn):F5}"));
            Check(tp+fn==600 && tn+fp==600 && fp==0);
        }
    }

    private static void Survey(string path,string format,int family,string mode,bool related)
    {
        bool word=format=="docx";
        int site=related?family:family+500+Array.IndexOf(new[]{"template","similar","same-date","same-title",
            "same-station","same-formulas","shared-intro","shared-end","tail-unrelated","bad-crc"},mode)*100;
        bool damage=mode is "damage" or "bad-crc";
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))
        {
            void Write(string name,string data)
            {
                var entry=zip.CreateEntry(name,damage || family%3==0?CompressionLevel.NoCompression:CompressionLevel.Optimal);
                entry.LastWriteTime=new DateTimeOffset(2022,5,1,0,0,0,TimeSpan.Zero);
                using var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false));
                writer.Write(data);
            }
            var body=new StringBuilder();
            int count=24+family%23;
            if(mode=="layout") body.Append(word?"<sectPr/>":"<sheetFormatPr/>");
            if(mode=="structure") body.Append(word?"<tbl/>":"<row r='1'/>");
            for(int j=1;j<=count;j++)
            {
                int key=(mode=="shared-intro" && j<=3)||(mode=="shared-end" && j>count-3)?family:site;
                int value=key*719+j*61;
                bool change=j%5==0;
                int reading=value%5000+(change && mode=="cells"?71:0);
                string flag=change && mode is "edit" or "tail-edit"?"amended":"checked";
                string station=mode=="same-station"?"Ridge"+family:"Ridge"+key;
                string formula=change && mode=="formula"?"*9":"*7";
                string line=$"Station {station} · sample TX{value} · altitude {reading} m · {flag}";
                if(word) body.Append($"<p><r><t>{line} conversion {formula}</t></r></p>");
                else body.Append($"<row r='{j}'><c r='A{j}' t='inlineStr'><is><t>{line}</t></is></c><c r='B{j}'><v>{reading}</v></c><c r='C{j}'><f>B{j}{formula}</f></c></row>");
            }
            if(word) Write("word/document.xml",$"<document><body>{body}</body></document>");
            else
            {
                Write("xl/worksheets/data.xml",$"<worksheet><sheetData>{body}</sheetData></worksheet>");
                Write("xl/workbook.xml","<workbook><sheets><sheet name='Stations' id='survey'/></sheets></workbook>");
                Write("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='survey' Target='worksheets/data.xml'/></Relationships>");
            }
            Write("docProps/core.xml",$"<core><title>Survey {(mode=="same-title"?family:site)}</title><created>2022-05-01</created><revision>{mode}</revision></core>");
        }
        if(mode.StartsWith("tail",StringComparison.Ordinal) || damage)
        {
            var data=File.ReadAllBytes(path);
            if(damage) data[data.AsSpan().IndexOf("Station "u8)]^=1;
            int remove=mode=="tail"?1+family%21:34+family%24;
            File.WriteAllBytes(path,damage && family%2==0?data:data[..^remove]);
        }
    }
}
