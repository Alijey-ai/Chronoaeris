using System.IO.Compression;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    // Frozen after the rc.7 schedule replay. Never tune the matcher on these families.
    private static void OfficeHoldout(string root)
    {
        string[] cases=["rename","move","edit","revision","formula","structure","metadata","repack","large","truncated",
            "template","similar","other","shared-start","shared-end","shared-title","different-values","same-formulas","same-author","shared-row"];
        Console.WriteLine("format,family,scenario,expected,predicted,strength,sourceSHA256,targetSHA256");
        foreach(string format in new[]{"docx","xlsx"})
        {
            int tp=0,tn=0,fp=0,fn=0;
            for(int family=1;family<=50;family++)
            {
                string folder=Directory.CreateDirectory(Path.Combine(root,format,family.ToString())).FullName;
                string source=Path.Combine(folder,"register."+format);
                MakePackage(source,format,family,"source");
                var a=FileRow(source);
                var x=FileDna.Read(a,default).Dna;
                foreach(string kind in cases)
                {
                    var sub=Directory.CreateDirectory(Path.Combine(folder,kind)).FullName;
                    string path=Path.Combine(sub,kind=="move"?a.Name:"Revision."+format);
                    if(kind is "rename" or "move") File.Copy(source,path);
                    else MakePackage(path,format,family,kind);
                    var b=FileRow(path);
                    var y=FileDna.Read(b,default).Dna;
                    var link=Relationships.Evaluate(a,b,x,y,true);
                    bool positive=Array.IndexOf(cases,kind)<10;
                    bool match=link.Strength is Affinity.Possible or Affinity.Identical;
                    Check((link.Strength==Affinity.Identical)==(x.Hash==y.Hash));
                    if(positive){if(match)tp++;else fn++;}else if(match)fp++;else tn++;
                    Console.WriteLine($"{format},{family},{kind},{(positive?1:0)},{(match?1:0)},{link.Strength},{x.Hash},{y.Hash}");
                }
            }
            Console.Error.WriteLine(FormattableString.Invariant($"{format} TP={tp} FP={fp} TN={tn} FN={fn} P={(double)tp/(tp+fp):F5} R={(double)tp/(tp+fn):F5} F1={2.0*tp/(2*tp+fp+fn):F5}"));
            Check(tp+fn==500 && tn+fp==500);
        }
    }

    private static void MakePackage(string path,string format,int number,string kind)
    {
        bool word=format=="docx";
        int n=40+number%19;
        using(var archive=ZipFile.Open(path,ZipArchiveMode.Create))
        {
            void Put(string name,string data)
            {
                var entry=archive.CreateEntry(name,kind=="repack"?CompressionLevel.NoCompression:CompressionLevel.Fastest);
                entry.LastWriteTime=new DateTimeOffset(2020,1,1,0,0,0,TimeSpan.Zero);
                using var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false));
                writer.Write(data);
            }
            var xml=new StringBuilder();
            if(kind=="large") xml.Append("<!--").Append(' ',2*1024*1024).Append("-->");
            if(kind=="structure") xml.Append(word?"<w:tbl/>":"<row r='1'/>");
            for(int i=1;i<=n;i++)
            {
                bool same=kind switch {
                    "template" or "similar" or "other" or "shared-title" or "different-values" or "same-formulas" or "same-author"=>false,
                    "shared-start"=>i<=n/4,"shared-end"=>i>n*3/4,"shared-row"=>i==4,_=>true};
                int variant=kind.Aggregate(17,(v,c)=>(v*31+c)%9973);
                int project=same?number:1000+variant*100+number;
                int load=project*37+i*11;
                string status=kind switch {
                    "edit" when i%9==0=>"Inspected",
                    "revision" when i<=n*3/5=>"Signed",
                    "formula" when word && i%4==0=>"Revised",
                    _=>"Awaiting approval"};
                string text=$"Inspection {i} / package {project*201+i} / pressure {load} kPa / {status}";
                if(kind=="similar") text=$"Inspection {i} / package {project+i} / pressure {load} kPa / Awaiting approval";
                if(kind=="shared-title") text=$"Maintenance section {i} zone {load}, package {project} to be reviewed";
                if(kind=="other") text=$"Invoice batch {load} payment reference {i*17} district {project}";
                if(word) xml.Append($"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>");
                else
                {
                    int r=i+1;
                    string formula=kind=="formula" && i%3==0 ? $"B{r}*3" : $"B{r}*2";
                    xml.Append($"<row r='{r}'><c r='A{r}' t='inlineStr'><is><t>{text}</t></is></c><c r='B{r}'><v>{load}</v></c><c r='C{r}'><f>{formula}</f></c></row>");
                }
            }
            if(word)
                Put("word/document.xml",$"<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:body>{xml}</w:body></w:document>");
            else
            {
                Put("xl/workbook.xml","<workbook><sheets><sheet name='Register' id='r1'/></sheets></workbook>");
                Put("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
                Put("xl/worksheets/sheet1.xml",$"<worksheet><sheetData>{xml}</sheetData></worksheet>");
            }
            Put("docProps/core.xml",$"<core><creator>Lab {(kind=="metadata"?0:number)}</creator><title>{(kind=="shared-title"?"source":kind)}</title></core>");
        }
        if(kind=="truncated")
        {
            using var cut=File.OpenWrite(path);
            cut.SetLength(cut.Length-32);
        }
    }
}
