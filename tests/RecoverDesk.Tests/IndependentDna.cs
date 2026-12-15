using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    // A separate generator for the frozen release matcher. Labels follow construction lineage.
    // No source fixtures, vocabulary, seeds or transformations from Qualification.cs.
    private static void IndependentDna(string folder)
    {
        string[] formats = ["txt","cs","csv","docx","xlsx","pdf","dxf","bmp","dwg","bin"];
        string[] changes = ["rename","edit","reorder","insert","rewrite"];
        string[] controls = ["unrelated","template","shared"];
        const int families = 120;
        using var corpus = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var unique = new HashSet<string>();
        Console.WriteLine("format,family,scenario,actual,predicted,affinity,sha256");
        foreach (var format in formats)
        {
            for (int i = 0; i < families; i++)
            {
                string id = $"{format}-{i:D3}";
                string change = changes[i % changes.Length];
                string control = controls[i % controls.Length];
                byte[] source = LabPayload(format,id,"original");
                byte[] child = change=="rename" ? source : LabPayload(format,id,change);
                byte[] independent = LabPayload(format,"other-"+id,control,id);
                var reference = Read(source,"reference");
                Check(unique.Add(reference.Dna.Hash));
                Score(independent,control,false);
                Score(child,change,true);

                (Evidence Row, Fingerprint Dna) Read(byte[] bytes,string basename)
                {
                    corpus.AppendData(SHA256.HashData(bytes));
                    string path=Path.Combine(folder,basename+"."+format);
                    File.WriteAllBytes(path,bytes);
                    var row=FileRow(path);
                    return (row,FileDna.Read(row,default).Dna);
                }

                void Score(byte[] bytes,string scenario,bool related)
                {
                    var candidate=Read(bytes,"candidate");
                    Check((candidate.Dna.Hash==reference.Dna.Hash)==(scenario=="rename"));
                    var decision=Relationships.Evaluate(reference.Row,candidate.Row,reference.Dna,candidate.Dna);
                    bool linked=decision.Strength is Affinity.Identical or Affinity.Possible;
                    Console.WriteLine($"{format},{i},{scenario},{(related?1:0)},{(linked?1:0)},{decision.Strength},{candidate.Dna.Hash}");
                }
            }
        }
        Check(unique.Count==formats.Length*families);
        Console.Error.WriteLine("Corpus SHA-256 "+Convert.ToHexString(corpus.GetHashAndReset()));
    }

    private static byte[] LabPayload(string format,string family,string scenario,string? shared=null)
    {
        static byte[] Block(string value) => SHA256.HashData(Encoding.UTF8.GetBytes("Harbour-2026/"+value));
        if(format is "bmp" or "bin" or "dwg")
        {
            // Raw test buffers. DWG carries only a signature, never a proprietary drawing.
            byte[] payload=new byte[54+96*96*3];
            for(int n=0;n<864;n++)
            {
                string key=scenario switch
                {
                    "edit" when n is >=290 and <320 => family+"-repair",
                    "rewrite" when n%3==0 => family+"-replace",
                    "shared" when n<370 => shared!,
                    "template" when n<64 => "house",
                    _=>family
                };
                Block($"{key}/{n}").CopyTo(payload,54+32*n);
            }
            if(scenario=="insert") Array.Copy(payload,54,payload,57,payload.Length-57);
            if(scenario=="reorder") Array.Reverse(payload,54+7*1024,3*1024);
            if(format=="dwg") "AC1032"u8.CopyTo(payload);
            if(format=="bmp")
            {
                using var writer=new BinaryWriter(new MemoryStream(payload));
                writer.Write("BM"u8);
                writer.Write(payload.Length);
                writer.Write(0);
                writer.Write(54);
                writer.Write(40);
                writer.Write(96);
                writer.Write(96);
                writer.Write((short)1);
                writer.Write((short)24);
            }
            return payload;
        }

        string[] nouns=["mooring","tide","basin","lantern","wharf","rope","boarding","ferry","wake","deck","berth","crane"];
        string[] verbs=["inspect","replace","secure","transport","seal","measure","label","release"];
        var lines=new List<string>();
        for(int n=0;n<32;n++)
        {
            string key=scenario switch
            {
                "edit" when n%8==0 => family+"-amend",
                "rewrite" when n%2==0 => family+"-new",
                "shared" when n<14 => shared!,
                "template" when n<5 => "notice",
                _=>family
            };
            var bytes=Block($"{key}/port/{n}");
            string noun=nouns[bytes[0]%nouns.Length];
            string action=verbs[bytes[1]%verbs.Length];
            int amount=BitConverter.ToUInt16(bytes,2);
            lines.Add(format switch
            {
                "cs"=>$"int {action}_{noun}_{n} = {amount};",
                "csv"=>$"{n},{noun},{action},{amount}",
                "dxf"=>$"0\nLINE\n8\n{noun}_{action}_{amount}\n10\n{n}\n20\n1\n11\n{n+1}\n21\n2",
                _=>$"{action} {noun} at pier {amount} during {n} shift"
            });
        }
        if(scenario=="reorder") lines.Reverse(9,12);
        if(scenario=="insert") lines.Insert(4,lines[21]);
        if(format is "docx" or "xlsx")
        {
            // Minimal, deterministic reader parts, not native Office interoperability fixtures.
            using var output=new MemoryStream();
            using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                void Part(string name,string body)
                {
                    var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
                    entry.LastWriteTime=new DateTimeOffset(2020,1,1,0,0,0,TimeSpan.Zero);
                    using var stream=entry.Open();
                    stream.Write(Encoding.UTF8.GetBytes(body));
                }
                if(format=="docx")
                    Part("word/document.xml","<document><body>"+string.Concat(lines.Select(l=>$"<p><r><t>{l}</t></r></p>"))+"</body></document>");
                else
                {
                    Part("xl/workbook.xml","<workbook><sheets><sheet name='Harbour' id='r1'/></sheets></workbook>");
                    Part("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Target='worksheets/harbour.xml'/></Relationships>");
                    Part("xl/worksheets/harbour.xml","<worksheet><sheetData>"+string.Concat(lines.Select((l,i)=>
                        $"<row><c r='B{i+1}' t='inlineStr'><is><t>{l}</t></is></c></row>"))+"</sheetData></worksheet>");
                }
            }
            return output.ToArray();
        }
        string body=format switch
        {
            "pdf"=>"%PDF-1.4\nstream\nBT\n"+string.Join('\n',lines.Select(l=>$"({l}) Tj"))+"\nET\nendstream\n%%EOF",
            "dxf"=>"0\nSECTION\n2\nENTITIES\n"+string.Join('\n',lines)+"\n0\nENDSEC\n0\nEOF",
            _=>string.Join('\n',lines)
        };
        return Encoding.UTF8.GetBytes(body);
    }
}
