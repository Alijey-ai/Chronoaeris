using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    // Independent laboratory batch. Freeze with --freeze-audit before changing the matcher.
    // Labels and all byte sequences are generated before classification. No path-derived labels.
    private static void AuditBatch(string root,bool score)
    {
        string[] kinds=["txt","cs","csv","docx","xlsx","pdf","dxf","bmp","dwg","bin"];
        string[] mutations=["rename","move","restructure","revise","metadata","damage","insertion"];
        string[] negatives=["unrelated","commonStart","commonEnd","commonRows","sameLayout"];
        string destination=Directory.CreateDirectory(Path.Combine(root,"branch")).FullName;
        using var corpus=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var seen=new HashSet<string>();
        Console.WriteLine("format,family,scenario,actual,predicted,affinity,sha256");
        foreach(string ext in kinds)
        for(int family=0;family<126;family++)
        {
            string mode=mutations[family%mutations.Length],control=negatives[family%negatives.Length];
            byte[] original=Render(ext,family,"original"),other=Render(ext,family,control);
            byte[] derivative=mode is "move" or "rename" ? original : Render(ext,family,mode);
            string filename="reading."+ext;
            string target=mode=="move"?filename:"sample."+ext;
            string from=Path.Combine(root,filename),to=Path.Combine(mode=="rename"?root:destination,target);
            var hashes=new[]{original,other,derivative}.Select(b=>SHA256.HashData(b)).ToArray();
            foreach(var h in hashes) corpus.AppendData(h);
            Check(seen.Add(Convert.ToHexString(hashes[0])));
            Check(!original.SequenceEqual(other) && original.SequenceEqual(derivative)==(mode is "move" or "rename"));
            if(!score) continue;
            File.WriteAllBytes(from,original);
            var a=FileRow(from);
            var x=FileDna.Read(a,default).Dna;
            foreach(bool positive in new[]{false,true})
            {
                File.WriteAllBytes(to,positive?derivative:other);
                if(mode=="metadata") File.SetLastWriteTimeUtc(to,new DateTime(2001,2,1,0,0,0,DateTimeKind.Utc));
                var b=FileRow(to);
                var y=FileDna.Read(b,default).Dna;
                var relation=Relationships.Evaluate(a,b,x,y);
                Check((relation.Strength==Affinity.Identical)==(x.Hash==y.Hash));
                bool match=relation.Strength is Affinity.Possible or Affinity.Identical;
                Console.WriteLine($"{ext},{family},{(positive?mode:control)},{(positive?1:0)},{(match?1:0)},{relation.Strength},{y.Hash}");
            }
        }
        Console.Error.WriteLine("Corpus SHA-256 "+Convert.ToHexString(corpus.GetHashAndReset()));
    }

    private static byte[] Render(string ext,int family,string mutation)
    {
        bool control=mutation is "unrelated" or "commonStart" or "commonEnd" or "commonRows" or "sameLayout";
        int n=37+family%13;
        bool Replace(int i)=>mutation switch
        {
            "commonStart"=>i>=n*0.46,
            "commonEnd"=>i<n*0.54,
            "commonRows"=>i%3!=1,
            "revise"=>(i*17+family)%10<4,
            "damage"=>i>n/3 && i<n/2,
            _=>control
        };
        byte[] Bytes(int i,bool changed)=>SHA512.HashData(Encoding.UTF8.GetBytes($"Quartz/{ext}/{family}/{i}/{changed}"));
        if(ext is "bin" or "dwg" or "bmp")
        {
            var raw=new byte[54+128*80*3];
            for(int j=0;j<480;j++)
            {
                int index=mutation=="restructure" && j>=150 && j<255?404-j:j;
                int row=j*n/480;
                var chunk=Bytes(index,Replace(row));
                if(mutation=="damage" && Replace(row)) Array.Clear(chunk);
                chunk.CopyTo(raw,54+64*j);
            }
            if(mutation=="insertion") Array.Copy(raw,1057,raw,1098,raw.Length-1098);
            if(ext=="bmp")
            {
                using var w=new BinaryWriter(new MemoryStream(raw));
                w.Write("BM"u8); w.Write(raw.Length);w.Write(0);w.Write(54);w.Write(40);
                w.Write(128);w.Write(80);w.Write((short)1);w.Write((short)24);
            }
            if(ext=="dwg") "AC1027"u8.CopyTo(raw);
            if(mutation!="metadata") Bytes(500,false).AsSpan(0,4).CopyTo(raw.AsSpan(38));
            return raw;
        }
        string[] colors=["amber","slate","coral","indigo","sable","river","elm","hazel","jade","pearl"];
        var rows=new List<string>();
        for(int j=0;j<n;j++)
        {
            byte[] b=Bytes(j,Replace(j));
            int m=BitConverter.ToUInt16(b,2),v=BitConverter.ToUInt16(b,8);
            string code=colors[b[0]%10]+"_"+colors[b[1]%10];
            string text=ext switch
            {
                "cs"=>$"decimal {code}_{j} = {m}.{v}m;",
                "csv"=>$"{code};{m};{j};{v}",
                "dxf"=>$"0\nPOINT\n8\n{code}_{m}_{v}\n10\n{j}\n20\n{m}",
                _=>$"Sample {code} yields {m} units under pressure {v}."
            };
            if(mutation=="damage" && Replace(j)) text=ext=="dxf"?"0\nPOINT\n8\nlost":"????";
            rows.Add(text);
        }
        if(mutation=="restructure") rows=rows.Skip(n/3).Concat(rows.Take(n/3)).ToList();
        if(mutation=="insertion") rows.InsertRange(3,rows.TakeLast(6).ToArray());
        bool stamp=mutation!="metadata";
        if(ext is "docx" or "xlsx")
        {
            using var output=new MemoryStream();
            using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                void Part(string name,string xml)
                {
                    var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
                    entry.LastWriteTime=new DateTimeOffset(2023,4,1,0,0,0,TimeSpan.Zero);
                    using var stream=entry.Open();
                    stream.Write(Encoding.UTF8.GetBytes(xml));
                }
                if(stamp) Part("docProps/core.xml","<properties><creator>Laboratory</creator></properties>");
                if(ext=="docx") Part("word/document.xml","<document><body>"+string.Concat(rows.Select(r=>$"<p><r><t>{r}</t></r></p>"))+"</body></document>");
                else
                {
                    Part("xl/workbook.xml","<workbook><sheets><sheet name='Lab' id='lab'/></sheets></workbook>");
                    Part("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='lab' Target='worksheets/results.xml'/></Relationships>");
                    Part("xl/worksheets/results.xml","<worksheet><sheetData>"+string.Concat(rows.Select((r,i)=>$"<row><c r='D{i+3}' t='inlineStr'><is><t>{r}</t></is></c></row>"))+"</sheetData></worksheet>");
                }
            }
            return output.ToArray();
        }
        return Encoding.UTF8.GetBytes(ext switch
        {
            "pdf"=>"%PDF-1.5\n"+(stamp?"% Lab edition\n":"")+"stream\nBT\n"+string.Join("\n",rows.Select(s=>$"({s}) Tj"))+"\nET\nendstream\n%%EOF",
            "dxf"=>"0\nSECTION\n2\nENTITIES\n"+(stamp?"999\nLab\n":"")+string.Join('\n',rows)+"\n0\nENDSEC\n0\nEOF",
            _=>(stamp?"// Laboratory\n":"")+string.Join("\r\n",rows)
        });
    }
}
