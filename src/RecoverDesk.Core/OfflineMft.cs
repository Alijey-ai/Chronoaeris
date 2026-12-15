using System.Security.Cryptography;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

// NTFS 3, 1024-byte FILE records on 512-byte sectors. Reject torn writes.
// Never use a deleted file's data runs to read clusters from the current volume.
public static class OfflineMft
{
    public static List<Evidence> Deleted(string path,CancellationToken token)
    {
        if (!LocalPaths.SafeExisting(path)) throw new IOException("MFT");
        var results=new List<Evidence>();
        using var stream=LocalPaths.OpenStable(path);
        byte[] data=new byte[1024];
        while (stream.Position+data.Length<=stream.Length && results.Count<20000)
        {
            token.ThrowIfCancellationRequested();
            long offset=stream.Position;
            stream.ReadExactly(data);
            if (Parse(data,path,offset) is {} deleted) results.Add(deleted);
        }
        return results;
    }

    internal static Evidence? Parse(Span<byte> record,string path,long offset, Func<ReadOnlyMemory<byte>,Extent[]?>? map=null,bool system=false)
    {
        if (!record.StartsWith("FILE"u8) || ReadUInt16LittleEndian(record[6..])!=3 ||
            (ReadUInt16LittleEndian(record[22..])&3)!=(system?1:0) || ReadUInt32LittleEndian(record[28..])!=1024 ||
            ReadUInt64LittleEndian(record[32..])!=0) return null;
        int fix=ReadUInt16LittleEndian(record[4..]);
        int start=ReadUInt16LittleEndian(record[20..]);
        int used=ReadInt32LittleEndian(record[24..]);
        if (fix<42 || fix+6>start || fix+6>510 || used>1024 || start>used-4 || used<0) return null;
        for(int i=1;i<=2;i++)
        {
            var tail=record.Slice(i*512-2,2);
            if (!tail.SequenceEqual(record.Slice(fix,2))) return null;
            record.Slice(fix+i*2,2).CopyTo(tail);
        }
        string? name=null,hash=null;
        DateTime? modified=null;
        long size=0,position=0;
        Extent[]? runs=null;
        bool end=false, dataSeen=false;
        for(int p=start;p<=used-4;)
        {
            int type=ReadInt32LittleEndian(record[p..]);
            if (type==-1) { end=true; break; }
            if (p+24>used) return null;
            int length=ReadInt32LittleEndian(record[(p+4)..]);
            if (length<24 || length%8!=0 || length>used-p) return null;
            var attr=record.Slice(p,length);
            if(type==0x80 && attr[9]==0)
            {
                if(dataSeen) return null;
                dataSeen=true;
                if(attr[8]==1 && map!=null && ReadUInt16LittleEndian(attr[12..])==0)
                {
                    runs=map(attr.ToArray());
                    if(runs!=null) { position=runs[0].Start; size=runs.Sum(r=>(long)r.Count); }
                }
            }
            if (attr[8]==0 && attr[9]==0 && ReadUInt16LittleEndian(attr[12..])==0)
            {
                int n=ReadInt32LittleEndian(attr[16..]);
                int value=ReadUInt16LittleEndian(attr[20..]);
                if (value<24 || n<0 || n>length-value) return null;
                var bytes=attr.Slice(value,n);
                if (type==0x30 && n>=68 && bytes[65]!=2 && bytes[64]*2+66<=n)
                {
                    name=Encoding.Unicode.GetString(bytes.Slice(66,bytes[64]*2));
                    long time=ReadInt64LittleEndian(bytes[16..]);
                    if (time>0 && time<=2650467743999999999) modified=DateTime.FromFileTimeUtc(time);
                }
                if (type==0x80 && n>0 && (p+value+n<=510 || p+value>=512 && p+value+n<=1022))
                {
                    size=n;
                    position=offset+p+value;
                    hash=Convert.ToHexString(SHA256.HashData(bytes));
                }
            }
            p+=length;
        }
        if (!end || string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0) return null;
        return new("MFT · DELETE",name,path,modified,size,Offset:position,Hash:hash,Runs:runs);
    }
}
