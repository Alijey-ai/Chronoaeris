using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

// Closed set of passive readers. No Office automation, external relationships, embedded code or drawing renderer.
internal static class FormatReaders
{
    public static DocumentParts Analyze(byte[] data,CancellationToken token)
    {
        var b=data.AsSpan();
        if (b.StartsWith("PK\x03\x04"u8)) return Office(data,token);
        if (b.StartsWith("%PDF-"u8)) return Pdf(data,token);
        if (b.StartsWith("AC10"u8) && b.Length>=6)
        {
            var drawing=new DocumentParts("DWG");
            drawing.Metadata["DWG"]=Encoding.ASCII.GetString(b[..6]);
            return drawing;
        }
        if (b.Length>=30 && b.StartsWith("BM"u8)) return Image("BMP",ReadInt32LittleEndian(b[18..]),ReadInt32LittleEndian(b[22..]),b[28]);
        if (b.Length>=26 && b[0]==137 && b[1..].StartsWith("PNG\r\n\x1a\n"u8))
            return Image("PNG",ReadInt32BigEndian(b[16..]),ReadInt32BigEndian(b[20..]),b[24]);
        if (b.Length>=10 && b.StartsWith("GIF8"u8)) return Image("GIF",ReadUInt16LittleEndian(b[6..]),ReadUInt16LittleEndian(b[8..]),0);
        if(b.StartsWith(new byte[]{255,216,255}))
        {
            for(int i=2;i+9<b.Length && b[i]==255;)
            {
                int len=ReadUInt16BigEndian(b[(i+2)..]);
                if(len<2 || i+len+2>b.Length) break;
                if(b[i+1] is 192 or 193 or 194 && len>=8)
                    return Image("JPEG",ReadUInt16BigEndian(b[(i+7)..]),ReadUInt16BigEndian(b[(i+5)..]),b[i+4]);
                i+=2+len;
            }
            return new("JPEG"){Limited=true};
        }
        if (b.Contains((byte)0) && !(b.StartsWith(new byte[]{255,254})||b.StartsWith(new byte[]{254,255}))) return new("Binary");
        try
        {
            using var reader=new StreamReader(new MemoryStream(data),new UTF8Encoding(false,true),true);
            var buffer=new char[Math.Min(data.Length,262145)];
            int n=reader.ReadBlock(buffer,0,buffer.Length);
            string text=new(buffer,0,n);
            if (text.Any(c=>char.IsControl(c) && !char.IsWhiteSpace(c))) return new("Binary");
            using var lines=new StringReader(text);
            bool dxf=text.TrimStart().StartsWith('0') && text.Contains("SECTION") && text.Contains("ENTITIES");
            var result=new DocumentParts(dxf?"DXF":"Text"){Limited=n==262145};
            string section="";
            var entities=new Dictionary<string,int>();
            int ordinal=0;
            while(lines.ReadLine() is {} line)
            {
                token.ThrowIfCancellationRequested();
                if(!dxf) result.Add(line);
                else if(lines.ReadLine() is {} value)
                {
                    string code=line.Trim();
                    value=value.Trim();
                    if(code=="2" && value is "ENTITIES" or "TABLES" or "BLOCKS") section=value;
                    if(code=="0" && value=="ENDSEC") section="";
                    if(section=="ENTITIES" && code=="0" && value.Length is >0 and <=48 && entities.Count<128)
                        entities[value]=entities.GetValueOrDefault(value)+1;
                    if(section!="" && code is "0" or "8" or "2")
                        result.Add(value,$"{section} · {++ordinal} · {(code=="8"?"Layer":code=="2"?"Name":"Entity")}");
                }
            }
            foreach(var pair in entities) result.Metadata["DXF · "+pair.Key]=pair.Value.ToString();
            return result;
        }
        catch(DecoderFallbackException) { return new("Binary"); }
    }

    private static DocumentParts Image(string type,int w,int h,int bits)
    {
        var image=new DocumentParts(type);
        image.Metadata["px"]=$"{w} × {h}";
        if(bits!=0) image.Metadata["bits"]=bits.ToString();
        return image;
    }

    private static DocumentParts Office(byte[] data,CancellationToken token)
    {
        using var input=new MemoryStream(data,false);
        bool complete=FormatInspector.BoundCentralDirectory(input);
        var fragments=complete ? null : OfficeFragments.Inspect(data,token);
        if(!complete && fragments==null) return new("ZIP"){Limited=true};
        input.Position=0;
        using var zip=complete ? new ZipArchive(input,ZipArchiveMode.Read) : null;
        if(zip!=null && (zip.Entries.Count>1024 ||
            zip.Entries.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zip.Entries.Count))
            throw new InvalidDataException();
        int remaining=4194304, nodes=100000;
        XDocument? Part(string name)
        {
            token.ThrowIfCancellationRequested();
            byte[]? bytes;
            if(zip!=null)
            {
                if(zip.GetEntry(name) is not {} entry) return null;
                using var section=entry.Open();
                bytes=OfficeFragments.Read(section,entry.Length,entry.Crc32,ref remaining);
            }
            else bytes=fragments!.Part(data,name,ref remaining);
            if(bytes==null) return null;
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304 };
            using var body=new MemoryStream(bytes);
            using(var check=XmlReader.Create(body,settings))
                while(check.Read())
                {
                    token.ThrowIfCancellationRequested();
                    if(check.Depth>48 || (nodes-=1+check.AttributeCount)<0) throw new InvalidDataException();
                }
            body.Position=0;
            using var xml=XmlReader.Create(body,settings);
            return XDocument.Load(xml);
        }
        static IEnumerable<XElement> Elements(XContainer x,string key)=>x.Descendants().Where(d=>d.Name.LocalName==key);
        static string Text(XContainer x)=>string.Concat(Elements(x,"t").Select(t=>
            t.HasElements ? throw new InvalidDataException() : t.Value));
        static string Attr(XElement x,string key)=>x.Attributes().FirstOrDefault(a=>a.Name.LocalName==key)?.Value??"";
        var word=Part("word/document.xml");
        var excel=Part("xl/workbook.xml");
        var parts=new DocumentParts(word!=null?"Word":excel!=null?"Excel":"ZIP");
        if(word==null && excel==null) return parts;
        if(fragments!=null)
        {
            parts.Limited=true;
            parts.Metadata["ZIP"]="Incomplete directory / Répertoire incomplet";
        }
        if(Part("docProps/core.xml")?.Root is {} core)
            foreach(var field in core.Elements().Where(x=>x.Name.LocalName is "creator" or "title" or "created" or "modified" or "revision"))
                if(field.Value.Length is >0 and <=200) parts.Metadata[field.Name.LocalName]=field.Value;
        if(word!=null)
        {
            int para=0;
            foreach(var p in Elements(word,"p"))
            {
                if(p.Ancestors().Any(a=>a.Name.LocalName=="p")) continue;
                parts.Add(Text(p));
                para++;
                if(para<=128 && Elements(p,"pStyle").FirstOrDefault() is {} style)
                    parts.Metadata.TryAdd("¶ "+para+" · style",Attr(style,"val")[..Math.Min(80,Attr(style,"val").Length)]);
            }
            foreach(string kind in new[]{"p","tbl","sectPr","drawing"}) parts.Add(Elements(word,kind).Count().ToString(),"Word · "+kind);
        }
        else if(excel!=null)
        {
            var links=Part("xl/_rels/workbook.xml.rels");
            var targets=links==null?new Dictionary<string,string>():Elements(links,"Relationship")
                .Where(r=>Attr(r,"TargetMode")!="External").ToDictionary(r=>Attr(r,"Id"),r=>Attr(r,"Target"));
            string[] shared=Part("xl/sharedStrings.xml") is {} strings ? Elements(strings,"si").Select(Text).ToArray():[];
            int tab=0;
            foreach(var sheet in Elements(excel,"sheet"))
            {
                string name=Attr(sheet,"name");
                if(name.Length is 0 or >64) throw new InvalidDataException();
                parts.Add(name,"▦ "+name);
                if (++tab<=128) parts.Metadata["↕ "+tab]=name;
                if(!targets.TryGetValue(Attr(sheet,"id"),out var path) || path.Length>200) {parts.Limited=true; continue;}
                path=path.StartsWith('/')?path[1..]:"xl/"+path;
                if(!path.StartsWith("xl/worksheets/",StringComparison.Ordinal) || path.Contains("..") || Part(path) is not {} cells)
                {parts.Limited=true; continue;}
                foreach(var cell in Elements(cells,"c"))
                {
                    if(cell.Ancestors().Any(a=>a.Name.LocalName=="c")) throw new InvalidDataException();
                    string key=name+"!"+Attr(cell,"r");
                    string value=Elements(cell,"v").FirstOrDefault()?.Value??Text(cell);
                    if(Attr(cell,"t")=="s")
                    {
                        if(!int.TryParse(value,out int id) || id<0 || id>=shared.Length) throw new InvalidDataException();
                        value=shared[id];
                    }
                    parts.Add(value,key);
                    if(Elements(cell,"f").FirstOrDefault() is {} f) parts.Add(f.Value,key+" · fx");
                }
            }
        }
        return parts;
    }

    private static DocumentParts Pdf(byte[] data,CancellationToken token)
    {
        var result=new DocumentParts("PDF"){Limited=true};
        string raw=Encoding.Latin1.GetString(data);
        var time=TimeSpan.FromMilliseconds(120);
        int count=Regex.Matches(raw,@"/Type\s*/Page\b",RegexOptions.None,time).Count;
        if(count>0) result.Metadata["/Page · visible"]=count.ToString();
        // Map only unambiguous, direct /Contents references. Object numbers are
        // evidence labels, never an invented page order or a PDF renderer.
        var pages=new Dictionary<string,string>();
        if(count is >0 and <=128 && raw.Length<=1048576)
        {
            foreach(Match obj in Regex.Matches(raw,@"(?m)^\s*(\d+) 0 obj\s*<<(.*?)>>\s*endobj",
                RegexOptions.Singleline|RegexOptions.NonBacktracking,time))
            {
                var bodyText=obj.Groups[2].Value;
                if(bodyText.Length>4096 || bodyText.Contains("endobj") || bodyText.Contains("stream") ||
                    !Regex.IsMatch(bodyText,@"/Type\s*/Page\b")) continue;
                var link=Regex.Match(bodyText,@"/Contents\s+(\d+) 0 R\b");
                if(link.Success && !pages.TryAdd(link.Groups[1].Value,obj.Groups[1].Value))
                    pages[link.Groups[1].Value]="";
            }
        }
        int start=0,budget=2097152;
        for(int i=0;i<80 && budget>0;i++)
        {
            token.ThrowIfCancellationRequested();
            int marker=raw.IndexOf("stream",start,StringComparison.Ordinal);
            if(marker<0) break;
            string header=raw[Math.Max(start,marker-512)..marker];
            int begin=marker+6;
            if(begin<data.Length && data[begin]==13) begin++;
            if(begin<data.Length && data[begin]==10) begin++;
            int end=raw.IndexOf("endstream",begin,StringComparison.Ordinal);
            if(end<0) break;
            start=end+9;
            if(header.Contains("/Image")) continue;
            using var segment=new MemoryStream(data,begin,end-begin,false);
            using Stream body=header.Contains("/FlateDecode")?new ZLibStream(segment,CompressionMode.Decompress):segment;
            byte[] buffer=new byte[Math.Min(header.Contains("/FlateDecode") ? 262144 : Math.Min(262144,end-begin),budget)];
            int size=body.ReadAtLeast(buffer,buffer.Length,false);
            budget-=size;
            string text=Encoding.Latin1.GetString(buffer,0,size);
            if(!text.Contains("BT")) continue;
            var streamObject=Regex.Match(header,@"(\d+) 0 obj\s*<<[^<>]{0,400}>>\s*$",RegexOptions.None,time);
            string? page=streamObject.Success ? pages.GetValueOrDefault(streamObject.Groups[1].Value) : null;
            int line=0;
            foreach(Match m in Regex.Matches(text,@"\(([^()]{1,4096})\)\s*Tj",RegexOptions.None,time))
            {
                string value=m.Groups[1].Value;
                result.Add(value);
                if(!string.IsNullOrEmpty(page) && result.Metadata.Count<128 && value.Length<=256)
                    result.Metadata.TryAdd($"PDF · /Page {page} 0 R · {++line}",value);
            }
        }
        return result;
    }
}
