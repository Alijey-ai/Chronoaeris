using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RecoverDesk.Core;

// Evidence for Possible only. The full SHA-256 remains the sole equality test.
internal static class Landmarks
{
    private static bool IsBinary(string kind)=>kind is "Binary" or "DWG" or "BMP";

    internal static ulong[] Extract(DocumentParts parts,byte[] bytes,CancellationToken token)
    {
        if(IsBinary(parts.Format)) return Sample(bytes,token);
        IEnumerable<string> values=parts.Format switch
        {
            "DXF"=>parts.Fields.Where(f=>f.Key.EndsWith("Layer",StringComparison.Ordinal) ||
                f.Key.EndsWith("Name",StringComparison.Ordinal)).Select(f=>f.Value),
            "Excel"=>parts.Fields.Where(f=>f.Key.Contains('!')).Select(f=>f.Value),
            "Word" or "PDF" or "Text"=>parts.Lines,
            _=>[]
        };
        // Preserve order for coverage, but ignore repeated rows and short boilerplate.
        var seen=new HashSet<ulong>();
        var markers=new List<ulong>();
        foreach(var line in values)
        {
            token.ThrowIfCancellationRequested();
            string row=line.Trim();
            if(row.Length<10 || row.Length>2048 || !row.Any(char.IsLetter)) continue;
            ulong id=BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(row)));
            if(seen.Add(id)) markers.Add(id);
            if(markers.Count>1024) return []; // never score a truncated prefix as a complete document
        }
        return markers.ToArray();
    }

    // Content-selected 8-byte windows remain aligned after an insertion. Only keep
    // diverse samples. Bound storage and use the existing aligned blocks for larger files.
    private static ulong[] Sample(ReadOnlySpan<byte> data,CancellationToken token)
    {
        if(data.Length is <4096 or >1048576) return [];
        int shift=5;
        while(data.Length>>shift>1024) shift++;
        ulong mask=(1UL<<shift)-1;
        var seen=new HashSet<ulong>();
        var markers=new List<ulong>();
        for(int i=0;i<=data.Length-8;i++)
        {
            if((i&16383)==0) token.ThrowIfCancellationRequested();
            ulong v=BinaryPrimitives.ReadUInt64LittleEndian(data[i..]);
            // Mix before sampling. No raw byte windows retained.
            v=unchecked((v^(v>>30))*0xbf58476d1ce4e5b9UL);
            v=unchecked((v^(v>>27))*0x94d049bb133111ebUL);
            v^=v>>31;
            if((v&mask)!=0 || v==0 || !seen.Add(v)) continue;
            markers.Add(v);
            if(markers.Count>1536) return [];
        }
        return markers.ToArray();
    }

    internal static (bool Match,bool LocalOnly,int Shared) Compare(Fingerprint x,Fingerprint y)
    {
        if(x.Signature!=y.Signature) return default;
        bool binary=IsBinary(x.Signature);
        var a=x.Landmarks;
        var b=y.Landmarks;
        int minimum=binary?80:10;
        if(Math.Min(a.Length,b.Length)<minimum) return default;
        var shared=new HashSet<ulong>(a);
        shared.IntersectWith(b);
        int size=Math.Max(a.Length,b.Length);
        // Require evidence in both outer quarters on both sides. A common preamble,
        // footer or block copied from a shared template is not enough.
        bool Spans(ulong[] values)
        {
            int edge=(values.Length+3)/4;
            int first=0,last=0;
            for(int i=0;i<edge;i++)
            {
                if(shared.Contains(values[i])) first++;
                if(shared.Contains(values[^(i+1)])) last++;
            }
            return Math.Min(first,last)*4>=edge;
        }
        bool spans=Spans(a) && Spans(b);
        return (spans && shared.Count>=minimum && shared.Count*2>=size,
            !spans && shared.Count>=minimum/2 && shared.Count*4<3*size,shared.Count);
    }
}
