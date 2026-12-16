using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

public sealed record Difference(string Label,string Left,string Right,bool Changed);
public sealed record Comparison(List<Difference> Rows,bool Limited,long BytesDifferent);
public static class SmartCompare
{
    public static Comparison Compare(Evidence first,Evidence second,bool en,CancellationToken token)
    {
        var a=FileDna.Read(first,token);
        var b=FileDna.Read(second,token);
        var result=new List<Difference>();
        bool limited=a.Dna.Limited || b.Dna.Limited;
        string T(string fr,string english)=>en?english:fr;
        void Add(string key,string? x,string? y,bool all=false)
        {
            if(!all && x==y) return;
            token.ThrowIfCancellationRequested();
            if(result.Count>6000){limited=true;return;}
            result.Add(new(key,x??"—",y??"—",x!=y));
        }
        Add("SHA-256",a.Dna.Hash,b.Dna.Hash,true);
        Add("Format",a.Dna.Signature,b.Dna.Signature,true);
        Add(T("Octets","Bytes"),first.Length.ToString(),second.Length.ToString(),true);
        Add(T("Date source","Source date"),first.LocalTime?.ToString("g"),second.LocalTime?.ToString("g"),true);
        foreach(var key in a.Dna.Properties.Keys.Union(b.Dna.Properties.Keys))
            Add(key,a.Dna.Properties.GetValueOrDefault(key),b.Dna.Properties.GetValueOrDefault(key),
                !key.StartsWith("↕ ") && !key.StartsWith("¶ ") && !key.StartsWith("PDF · "));
        long count=-1;
        if(first.Length==a.Bytes.Length && second.Length==b.Bytes.Length)
        {
            count=Math.Abs(first.Length-second.Length);
            int start=-1;
            for(int i=0;i<Math.Min(a.Bytes.Length,b.Bytes.Length);i++)
            {
                if((i&65535)==0) token.ThrowIfCancellationRequested();
                if(a.Bytes[i]==b.Bytes[i]) continue;
                if(start<0) start=i;
                count++;
            }
            if(start<0 && count>0) start=Math.Min(a.Bytes.Length,b.Bytes.Length);
            if(start>=0) Add($"0x{start:X}",Sample(a.Bytes,start),Sample(b.Bytes,start),true);
            if(Bmp(a.Bytes) is {} left && Bmp(b.Bytes) is {} right && left.w==right.w && left.h==right.h)
            {
                int pixels=0;
                for(int j=0;j<left.h;j++)
                {
                    token.ThrowIfCancellationRequested();
                    for(int i=0;i<left.w;i++)
                        if(!a.Bytes.AsSpan(left.offset+(left.top?j:left.h-1-j)*left.stride+3*i,3).SequenceEqual(b.Bytes.AsSpan(right.offset+(right.top?j:right.h-1-j)*right.stride+3*i,3))) pixels++;
                }
                Add("Pixels Δ","0",pixels.ToString(),true);
            }
        }
        if(a.Dna.Signature==b.Dna.Signature)
        {
            foreach(string key in a.Parts.Fields.Keys.Union(b.Parts.Fields.Keys))
                Add(key,a.Parts.Fields.GetValueOrDefault(key),b.Parts.Fields.GetValueOrDefault(key));
            var x=a.Parts.Lines;
            var y=b.Parts.Lines;
            int n=x.Count,m=y.Count;
            // LCS aligns insertions. Above the working set cap, explicitly fall back to positional comparison.
            if((long)n*m>2000000)
            {
                limited=true;
                for(int i=0;i<Math.Max(n,m);i++) Add("#"+(i+1),x.ElementAtOrDefault(i),y.ElementAtOrDefault(i));
            }
            else
            {
                int[,] lcs=new int[n+1,m+1];
                for(int i=n-1;i>=0;i--)
                {
                    token.ThrowIfCancellationRequested();
                    for(int j=m-1;j>=0;j--)
                        lcs[i,j]=x[i]==y[j]?1+lcs[i+1,j+1]:Math.Max(lcs[i+1,j],lcs[i,j+1]);
                }
                int p=0,q=0;
                while(p<n || q<m)
                {
                    if(p<n && q<m && x[p]==y[q]) { p++;q++;continue; }
                    int old=p,next=q;
                    while((p<n || q<m) && !(p<n && q<m && x[p]==y[q]))
                    {
                        if(q==m || (p<n && lcs[p+1,q]>=lcs[p,q+1])) p++; else q++;
                    }
                    while(old<p || next<q)
                    {
                        string key=old==p?"+ "+(next+1):next==q?"− "+(old+1):$"{old+1} → {next+1}";
                        Add(key,old<p?x[old++]:null,next<q?y[next++]:null,true);
                    }
                }
            }
        }
        return new(result,limited,count);
    }

    private static string Sample(byte[] bytes,int start)=>Convert.ToHexString(bytes.AsSpan(start,Math.Min(8,bytes.Length-start)));
    private static (int w,int h,int offset,int stride,bool top)? Bmp(ReadOnlySpan<byte> b)
    {
        if(b.Length<54 || !b.StartsWith("BM"u8) || ReadInt32LittleEndian(b[14..])!=40 ||
            ReadUInt16LittleEndian(b[28..])!=24 || ReadInt32LittleEndian(b[30..])!=0 || ReadUInt16LittleEndian(b[26..])!=1) return null;
        int w=ReadInt32LittleEndian(b[18..]),h=ReadInt32LittleEndian(b[22..]),offset=ReadInt32LittleEndian(b[10..]);
        if(w is <=0 or >32768 || h is 0 or < -32768 or >32768 || offset<54) return null;
        bool top=h<0;
        h=Math.Abs(h);
        int stride=(w*3+3)&~3;
        return offset+(long)h*stride<=b.Length?(w,h,offset,stride,top):null;
    }
}
