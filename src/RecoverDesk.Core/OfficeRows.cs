using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RecoverDesk.Core;

// An additional, positive-only signal for edited schedules. Cell addresses,
// formula syntax, field names and repeated template lines are not content evidence.
internal static class OfficeRows
{
    private static readonly Regex Number = new(@"(?<![\p{L}\d])\d{1,12}(?![\p{L}\d])",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));

    internal static ulong[] Extract(DocumentParts parts,CancellationToken token)
    {
        if (parts.Limited || parts.Format is not ("Word" or "Excel")) return [];
        var rows=parts.Format=="Word" ? parts.Lines.AsEnumerable() :
            parts.Fields.Where(p=>p.Key.Contains('!') && !p.Key.EndsWith(" · fx",StringComparison.Ordinal)).Select(p=>p.Value);
        var unique=new HashSet<ulong>();
        var result=new List<ulong>();
        foreach(string row in rows)
        {
            token.ThrowIfCancellationRequested();
            if(row.Length is <32 or >1024) continue;
            var numbers=Number.Matches(row);
            if(numbers.Count<3 || numbers[2].Value.Length<2) continue;
            var prefix=row[..(numbers[2].Index+numbers[2].Length)].Trim();
            if(prefix.Count(char.IsLetter)<12) continue;
            var hash=BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(prefix)));
            if(unique.Add(hash)) result.Add(hash);
            if(result.Count>1024) return [];
        }
        return result.ToArray();
    }

    internal static bool Match(Fingerprint a,Fingerprint b)
    {
        var x=a.OfficeRows;
        var y=b.OfficeRows;
        if(Math.Min(x.Length,y.Length)<16 || a.Limited || b.Limited) return false;
        // Require whole unchanged rows as corroboration, plus order and broad coverage.
        if(a.Landmarks.Intersect(b.Landmarks).Count()<Math.Max(8,Math.Max(a.Landmarks.Length,b.Landmarks.Length)/4))
            return false;
        var positions=y.Select((id,index)=>(id,index)).ToDictionary(p=>p.id,p=>p.index);
        int previous=-1, count=0, left=0, right=0;
        for(int i=0;i<x.Length;i++)
        {
            if(!positions.TryGetValue(x[i],out var j) || j<=previous) continue;
            previous=j;
            count++;
            if(i<x.Length/4 && j<y.Length/4) left++;
            if(i>=3*x.Length/4 && j>=3*y.Length/4) right++;
        }
        return left>=3 && right>=3 && count*5>=Math.Max(x.Length,y.Length)*4;
    }
}
