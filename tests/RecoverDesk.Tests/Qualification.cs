using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    // Separate domains, random streams, prose and layout. No label is passed to the matcher.
    // Recreating a family never reuses its bytes across the two splits.
    private static void Qualify(string scratch,bool validation)
    {
        int pairs=validation?128:32;
        string catalog=validation?"validation":"development";
        var used=new HashSet<string>();
        var totals=new int[4];
        Console.WriteLine("split,format,TP,FP,TN,FN,precision,recall,F1");
        void Output(string name,int[] counts)
        {
            double tp=counts[0],p=tp/(tp+counts[1]),r=tp/(tp+counts[3]);
            Console.WriteLine(FormattableString.Invariant($"{catalog},{name},{counts[0]},{counts[1]},{counts[2]},{counts[3]},{p:F5},{r:F5},{2*p*r/(p+r):F5}"));
        }
        var target=Directory.CreateDirectory(Path.Combine(scratch,"other")).FullName;
        foreach(string format in new[]{"txt","cs","docx","xlsx","pdf","dxf","bmp","bin"})
        {
            int[] counts=new int[4];
            for(int i=0;i<pairs;i++)
            {
                string origin=Path.Combine(scratch,"Plan."+format);
                int seed=(validation?1900003:2837)+i*113+Array.IndexOf(new[]{"txt","cs","docx","xlsx","pdf","dxf","bmp","bin"},format)*30000;
                byte[] source=Generate(format,seed,0,validation);
                File.WriteAllBytes(origin,source);
                var a=FileRow(origin);
                var x=FileDna.Read(a,default).Dna;
                Check(used.Add(x.Hash),"Duplicate reference");
                foreach(bool positive in new[]{false,true})
                {
                    int variant=i%8;
                    var other=Path.Combine(target,positive?"Auto"+i+".tmp":a.Name);
                    var payload=positive?Generate(format,seed,variant,validation):
                        Generate(format,seed+800000,0,validation);
                    // Hard negatives include the same layout and boilerplate and common source material.
                    if(!positive && variant is 1 or 3 or 5 or 7)
                    {
                        if(format is "bmp" or "bin")
                            source.AsSpan(0,variant==7?8500:5500).CopyTo(payload);
                        else payload=Generate(format,seed+800000,0,validation,seed,variant==7?14:5);
                    }
                    File.WriteAllBytes(other,payload);
                    var b=FileRow(other);
                    var y=FileDna.Read(b,default).Dna;
                    Check(positive || x.Hash!=y.Hash);
                    var decision=Relationships.Evaluate(a,b,x,y);
                    bool predicted=decision.Strength is Affinity.Identical or Affinity.Possible;
                    counts[positive?(predicted?0:3):(predicted?1:2)]++;
                }
            }
            for(int j=0;j<4;j++) totals[j]+=counts[j];
            Output(format,counts);
        }
        Output("GLOBAL",totals);
        Check(totals.Sum()==pairs*16 && used.Count==pairs*8);
    }

    private static byte[] Generate(string kind,int seed,int revision,bool held,int sharedSeed=0,int shared=0)
    {
        if(kind is "bmp" or "bin")
        {
            var bytes=new byte[54+64*56*3];
            new Random(seed).NextBytes(bytes);
            if(kind=="bmp")
            {
                Array.Clear(bytes,0,54);
                bytes[0]=66;bytes[1]=77;BitConverter.GetBytes(bytes.Length).CopyTo(bytes,2);
                bytes[10]=54;bytes[14]=40;bytes[18]=64;bytes[22]=56;bytes[26]=1;bytes[28]=24;
            }
            else bytes[0]=0;
            if(revision>0)
            {
                int len=revision==7?3500:revision*275;
                new Random(seed+revision).NextBytes(bytes.AsSpan(held?3890:1932,len));
            }
            return bytes;
        }
        var rows=Enumerable.Range(0,20).Select(n=>
        {
            var rng=new Random((n<shared?sharedSeed:seed)+n*417);
            string code=(held?"Parcel":"Unit")+rng.Next(100000,999999);
            int amount=rng.Next(100,10000);
            if(n<revision) amount+=revision;
            return kind switch
            {
                "cs"=>held?$"decimal {code} = {amount}m + taxes;":$"var {code} = {amount} * factor;",
                "dxf"=>code+"_"+amount,
                _=>held?$"Survey report / {code} site measurement {amount} approved by field team":
                    $"Drawing register {code} schedule dated for delivery item {amount}"
            };
        }).ToList();
        if(revision==2) rows.RemoveRange(5,2);
        if(revision==3) rows.Add("Amended");
        if(revision==4) rows.Reverse();
        if(revision==5 && kind!="dxf") rows=rows.Select(line=>line.Replace(held?"approved":"schedule","confirmed")).ToList();
        if(kind is "docx" or "xlsx")
        {
            bool word=kind=="docx";
            using var stream=new MemoryStream();
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
            {
                void Part(string name,string value)
                {
                    var entry=zip.CreateEntry(name);
                    entry.LastWriteTime=new DateTimeOffset(2020,1,1,0,0,0,TimeSpan.Zero);
                    using var output=new StreamWriter(entry.Open(),new UTF8Encoding(false));
                    output.Write(value);
                }
                string main=word?"word/document.xml":"xl/workbook.xml";
                string family=word?"wordprocessingml.document":"spreadsheetml.sheet";
                Part("[Content_Types].xml",$"<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Override PartName='/{main}' ContentType='application/vnd.openxmlformats-officedocument.{family}.main+xml'/></Types>");
                Part("_rels/.rels",$"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Target='{main}' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument'/></Relationships>");
                if(word) Part(main,"<document xmlns='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><body>"+string.Concat(rows.Select(r=>"<p><r><t>"+r+"</t></r></p>"))+"</body></document>");
                else
                {
                    Part(main,"<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheets><sheet name='Data' id='id1'/></sheets></workbook>");
                    Part("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='id1' Target='worksheets/sheet1.xml'/></Relationships>");
                    Part("xl/worksheets/sheet1.xml","<worksheet><sheetData>"+string.Concat(rows.Select((r,n)=>$"<row><c r='A{n+1}' t='inlineStr'><is><t>{r}</t></is></c></row>"))+"</sheetData></worksheet>");
                }
            }
            return stream.ToArray();
        }
        string text=kind switch
        {
            "pdf"=>"%PDF-1.7\n<< /Type /Page >>\nstream\nBT "+string.Join(" ",rows.Select(r=>"("+r+") Tj"))+" ET\nendstream\n%%EOF",
            "dxf"=>"0\nSECTION\n2\nENTITIES\n"+string.Concat(rows.Select(r=>"0\nLINE\n8\n"+r+"\n"))+"0\nENDSEC\n0\nEOF",
            _=>string.Join("\n",rows)
        };
        return Encoding.UTF8.GetBytes(text);
    }
}
