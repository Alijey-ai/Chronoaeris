using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RecoverDesk.Core;

// An Evidence may denote a segment inside an image or a vault container.
// No parser ever receives bytes outside the verified segment.
public sealed record Fingerprint(string Hash, string Signature, string Structure,
    RecoveryStatus? Integrity, string[] Blocks, HashSet<ulong> Phrases,
    IReadOnlyDictionary<string,string> Properties, string Sample, bool Limited,HashSet<ulong> Identifiers,HashSet<ulong> Families)
{
    internal ulong[] Landmarks { get; init; } = [];
    internal ulong[] OfficeRows { get; init; } = [];
}

public sealed record DocumentSnapshot(Fingerprint Dna, byte[] Bytes, DocumentParts Parts);

public sealed class DocumentParts(string format)
{
    public string Format { get; } = format;
    public Dictionary<string,string> Metadata { get; } = [];
    public Dictionary<string,string> Fields { get; } = [];
    public List<string> Lines { get; } = [];
    public bool Limited { get; set; }
    private int _remaining=262144;
    public void Add(string value,string? label=null)
    {
        if (Lines.Count+Fields.Count>=5000 || value.Length>8192 || (label?.Length??0)>300 ||
            (_remaining-=value.Length+(label?.Length??0))<0) { Limited=true; return; }
        if (label==null) Lines.Add(value);
        else if (!Fields.TryAdd(label,value)) Limited=true;
    }
}

public static class FileDna
{
    public const int ParseLimit=8*1024*1024;
    public const long HashLimit=512L*1024*1024;
    public static DocumentSnapshot Read(Evidence item,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!item.CanCopy || item.Length is <0 or >HashLimit) throw new IOException("File DNA · 512 MiB");
        string path=item.Backup?.SourcePath??item.Current?.Path??item.Path;
        if (!LocalPaths.IsLocal(path) || !(item.Backup?.InVault==true ? LocalPaths.SafeExisting(path):SearchAccess.Safe(path))
            || (item.Current is {} file && !SearchAccess.Readable(file))) throw new IOException("Source");
        using var input=LocalPaths.OpenStable(path);
        using var cipher=item.Backup is {Encrypted:true} version ? Vault.OpenEntry(version,input,out _) : null;
        long offset=item.Backup?.DataOffset??item.Offset;
        if (offset<0 || (item.Runs==null && input.Length-offset<item.Length) ||
            (cipher==null && item.Hash==null && input.Length-offset!=item.Length) ||
            (item.Current!=null && File.GetLastWriteTimeUtc(input.SafeFileHandle)!=item.Current.Modified))
            throw new IOException("Source modifiée / changed");
        input.Position=offset;
        var data=item.Length<=ParseLimit?new byte[item.Length]:Array.Empty<byte>();
        using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] chunk=data.Length==0 && item.Length!=0 ? new byte[65536] : [];
        var blocks=new HashSet<string>();
        for(long pos=0;pos<item.Length;)
        {
            token.ThrowIfCancellationRequested();
            int n=(int)Math.Min(item.Length-pos,65536);
            var span=data.Length>0?data.AsSpan((int)pos,n):chunk.AsSpan(0,n);
            if (cipher!=null) cipher.Read(input,span);
            else item.ReadRange(input,span,pos);
            sha.AppendData(span);
            for(int i=0;i+1024<=n && blocks.Count<256;i+=1024)
            {
                if ((pos+i)/1024 % Math.Max(1,(item.Length+262143)/262144)!=0) continue;
                var part=span.Slice(i,1024);
                if (part.IndexOfAnyExcept(part[0])>=0)
                    blocks.Add(Convert.ToHexString(SHA256.HashData(part)));
            }
            pos+=n;
        }
        string hash=Convert.ToHexString(sha.GetHashAndReset());
        if ((item.Backup?.Sha256??item.Hash) is {} expected && expected!=hash) throw new IOException("SHA-256");
        var parts=new DocumentParts("Binary"){Limited=item.Length>ParseLimit};
        RecoveryStatus? integrity=null;
        if (data.Length>0)
        {
            try
            {
                using var stream=new MemoryStream(data,false);
                integrity=new FormatInspector().Inspect(stream,item.Name,new("",""))?.Status;
                parts=FormatReaders.Analyze(data,token);
            }
            catch(Exception e) when(e is InvalidDataException or IOException or ArgumentException or
                System.Xml.XmlException or OverflowException or RegexMatchTimeoutException or NotSupportedException)
            {
                if(data.AsSpan().StartsWith("PK\x03\x04"u8)) parts=new("ZIP");
                parts.Limited=true;
                integrity=RecoveryStatus.Suspect;
            }
        }
        string shape=string.Join('\n',parts.Fields.Keys.Prepend(parts.Format).Append(parts.Lines.Count.ToString()));
        string structure=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shape)));
        string content=string.Join('\n',parts.Lines.Concat(parts.Fields.Values));
        var phrases=new HashSet<ulong>();
        var words=Regex.Matches(content,@"[\p{L}\p{N}_]+",RegexOptions.NonBacktracking)
            .Take(4096).Where(m=>m.Length<=64).Select(m=>m.Value.ToLowerInvariant()).ToArray();
        for(int i=0;i+3<words.Length && phrases.Count<1024;i++)
        {
            var bytes=Encoding.UTF8.GetBytes(string.Join(" ",words,i,4));
            phrases.Add(BitConverter.ToUInt64(SHA256.HashData(bytes)));
        }
        // Mixed alphanumeric identifiers distinguish drawings and reports sharing a template.
        // Keep only digests. Recurring numbered series can survive a change of field terminology.
        var ids=new HashSet<ulong>();
        var series=new HashSet<ulong>();
        static ulong Digest(string text)=>BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        foreach(string word in words.SelectMany(w=>w.Split('_')).Take(2048))
        {
            if(word.Length<5 || !word.Any(char.IsLetter) || !word.Any(char.IsAsciiDigit)) continue;
            if(ids.Count<512) ids.Add(Digest(word));
            int i=0;
            while(i<word.Length && char.IsLetter(word[i])) i++;
            int j=i;
            while(j<word.Length && char.IsAsciiDigit(word[j])) j++;
            int k=word.Length;
            while(k>j && char.IsAsciiDigit(word[k-1])) k--;
            if(i>=2 && j>i && k>j && k<word.Length && series.Count<512)
                series.Add(Digest(word[..j]+"#"+word[k..]));
        }
        return new(new(hash,parts.Format,structure,integrity,blocks.ToArray(),phrases,parts.Metadata,
            content[..Math.Min(content.Length,2000)],parts.Limited,ids,series) { Landmarks=Landmarks.Extract(parts,data,token), OfficeRows=OfficeRows.Extract(parts,token) },data,parts);
    }
}

public enum Affinity { None, Hint, Possible, Identical, Reference }
public sealed record Relationship(Affinity Strength,string Reason);
public static class Relationships
{
    public static Relationship Evaluate(Evidence a,Evidence b,Fingerprint? x,Fingerprint? y,bool en=false)
    {
        string T(string fr,string eng)=>en?eng:fr;
        if (x!=null && y!=null && x.Hash==y.Hash && a.Length==b.Length)
            return new(Affinity.Identical,T("Même contenu · SHA-256","Same content · SHA-256"));
        List<string> facts=[];
        bool possible=false;
        if (x!=null && y!=null)
        {
            var overlap=Landmarks.Compare(x,y);
            int shared=x.Phrases.Intersect(y.Phrases).Count();
            int chunks=x.Blocks.Intersect(y.Blocks).Count();
            int anchors=x.Identifiers.Intersect(y.Identifiers).Count();
            int series=x.Families.Intersect(y.Families).Count();
            int largest=Math.Max(x.Identifiers.Count,y.Identifiers.Count);
            bool incompatible=Math.Min(x.Identifiers.Count,y.Identifiers.Count)>0 && anchors*5<largest*4;
            if(series>=8 && series*5>=4*Math.Max(x.Families.Count,y.Families.Count) && x.Signature==y.Signature)
            { possible=true; facts.Add($"{series} "+T("repères de séries concordants","matching numbered markers")); }
            else if(incompatible) facts.Add(T("identifiants divergents","conflicting identifiers"));
            if(!incompatible && ((!overlap.LocalOnly && shared>=5 && shared*2>=Math.Max(x.Phrases.Count,y.Phrases.Count)) ||
                (anchors>=4 && anchors*4>=largest*3 && (shared>=2 || (anchors>=12 && anchors==largest && x.Signature==y.Signature)))))
            { possible=true; facts.Add($"{shared} "+T("séquences communes de 4 mots","shared 4-word sequences")); }
            if(!incompatible && x.Signature==y.Signature && OfficeRows.Match(x,y))
            {
                possible=true;
                facts.Add(T("Séries structurées et lignes de contenu communes","Matching structured series and full content rows"));
            }
            if(overlap.Match)
            {
                possible=true;
                facts.Add($"{overlap.Shared} "+T("repères de contenu répartis","distributed content markers"));
            }
            // Common headers alone carry little information. Require coverage across the file.
            int ends=(Math.Max(x.Blocks.Length,y.Blocks.Length)+3)/4;
            bool distributed=x.Blocks.Take(ends).Intersect(y.Blocks.Take(ends)).Count()*2>=ends
                && x.Blocks.TakeLast(ends).Intersect(y.Blocks.TakeLast(ends)).Count()*2>=ends;
            if(distributed && chunks>=3 && chunks*5>=3*Math.Max(x.Blocks.Length,y.Blocks.Length)
                && x.Signature==y.Signature && x.Signature is "Binary" or "DWG" or "BMP")
            { possible=true; facts.Add($"{chunks} "+T("blocs identiques de 1 Kio","identical 1 KiB blocks")); }
            if(anchors>0) facts.Add($"{anchors} "+T("identifiants communs","shared identifiers"));
            if(x.Structure==y.Structure && x.Signature!="Binary") facts.Add(T("même profil structurel","matching structural profile"));
            foreach(var key in x.Properties.Keys.Intersect(y.Properties.Keys))
                if (y.Properties[key]==x.Properties[key]) facts.Add(key+" =");
        }
        string left=Path.GetFileNameWithoutExtension(a.Name), right=Path.GetFileNameWithoutExtension(b.Name);
        bool path=LocalPaths.Comparer.Equals(a.Path,b.Path) && a.Offset==b.Offset && a.Name==b.Name;
        bool name=left.Length>=3 && right.Length>=3 && (left.Contains(right,StringComparison.OrdinalIgnoreCase) ||
            right.Contains(left,StringComparison.OrdinalIgnoreCase));
        if (a.PreviousName==b.Name || b.PreviousName==a.Name) facts.Add(T("ancien nom consigné","previous name on record"));
        if (path) facts.Add(T("même chemin déclaré","same recorded path"));
        else if(name) facts.Add(T("noms proches","similar names"));
        if (a.Length>0 && Math.Abs(a.Length-b.Length)<=a.Length/20) facts.Add(T("tailles proches","similar sizes"));
        if (a.When is {} at && b.When is {} bt && Math.Abs((at-bt).TotalHours)<=24) facts.Add(T("dates proches","close timestamps"));
        return new(possible?Affinity.Possible:path||name?Affinity.Hint:Affinity.None,string.Join(" · ",facts));
    }
}
