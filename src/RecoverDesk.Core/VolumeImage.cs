using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

// A partition image starts at its own VBR. Never open a device or infer partition offsets.
public static class VolumeImage
{
    public static List<Evidence> Scan(string path,IProgress<long>? progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!LocalPaths.IsLocal(path) || !SearchAccess.Safe(path)) throw new IOException("Image");
        using var file=LocalPaths.OpenStable(path);
        var boot=At(file,0,512);
        if(ReadUInt16LittleEndian(boot.AsSpan(510))!=0xAA55) throw new InvalidDataException("VBR");
        if(boot.AsSpan(3,8).SequenceEqual("NTFS    "u8)) return Ntfs(file,boot,progress,token);
        if(boot.AsSpan(82,8).SequenceEqual("FAT32   "u8)) return Fat(file,boot,token);
        if(boot.AsSpan(3,8).SequenceEqual("EXFAT   "u8)) return ExFat(file,boot,token);
        throw new InvalidDataException("NTFS / FAT32 / exFAT · partition image");
    }
    private static byte[] At(FileStream f,long offset,int n)
    {
        if(n is <=0 or >16777216 || offset<0 || offset>f.Length-n) throw new InvalidDataException("Image bounds");
        byte[] result=new byte[n];
        f.Position=offset;
        f.ReadExactly(result);
        return result;
    }
    private static bool Free(byte[] bits,long i)=>i>=0 && i/8<bits.Length && (bits[i/8]&(1<<(int)(i%8)))==0;
    private static long D(byte[] data,int p)=>ReadUInt32LittleEndian(data.AsSpan(p));
    private static long Q(byte[] data,int p)=>ReadInt64LittleEndian(data.AsSpan(p));
    private static int W(byte[] data,int p)=>ReadUInt16LittleEndian(data.AsSpan(p));
    private static Evidence Hash(FileStream f,Evidence row,CancellationToken token)
    {
        f.Position=row.Offset;
        var probe=row with {Hash=""};
        return row with {Hash=Evidence.Transfer(f,row.Length,null,token,probe)};
    }
    private static List<Evidence> Ntfs(FileStream f,byte[] b,IProgress<long>? progress,CancellationToken token)
    {
        int cluster=b[13]*512;
        long total=Q(b,40);
        if(W(b,11)!=512 || cluster<1024 || (cluster&(cluster-1))!=0 || b[64]!=246 ||
            total<64 || total>f.Length/512 || Q(b,48)<=0 || Q(b,48)>=total/b[13]) throw new InvalidDataException("NTFS layout");
        long end=total*512,first=Q(b,48)*cluster;
        Evidence? Record(long pos,bool system,byte[]? allocation)=>
            OfflineMft.Parse(At(f,pos,1024),f.Name,pos,attr=>Map(attr.Span,cluster,end,allocation),system);
        var mft=Record(first,true,null);
        // Require a complete contiguous MFT and bitmap. User data may be fragmented.
        if(mft?.Name!="$MFT" || mft.Runs is not [var table] || table.Start!=first || table.Count<16*1024) throw new InvalidDataException("$MFT");
        var bitmap=Record(first+6*1024,true,null);
        if(bitmap?.Runs is not [var block] || bitmap.Name!="$Bitmap" || block.Count>16777216 || block.Count*8L<total/b[13])
            throw new InvalidDataException("$Bitmap");
        var bits=At(f,block.Start,block.Count);
        foreach(var area in new[]{table,block})
            for(long at=area.Start;at<area.Start+area.Count;at+=cluster)
                if(Free(bits,at/cluster)) throw new InvalidDataException("NTFS allocation");
        List<Evidence> rows=[];
        long budget=512L*1024*1024;
        for(int i=16;i<table.Count/1024 && rows.Count<20000;i++)
        {
            token.ThrowIfCancellationRequested();
            if(i%1024==0) progress?.Report(i*1024L);
            var row=Record(first+i*1024L,false,bits);
            if(row==null) continue;
            if(row.Runs!=null && row.Length<=budget)
            {
                budget-=row.Length;
                row=Hash(f,row with {Source="MFT · DATA · DELETE"},token);
            }
            rows.Add(row);
        }
        // Carve contiguous PDF/JPEG fragments only where every covered cluster is free.
        var fragments=Evidence.Carve(f.Name,progress,token);
        foreach(var e in fragments)
        {
            if(e.Offset+e.Length>end) continue;
            bool clear=true;
            for(long j=e.Offset/cluster;j<=(e.Offset+e.Length-1)/cluster;j++)
                if(!Free(bits,j)){clear=false;break;}
            if(clear) rows.Add(e with {Source="Fragment · NTFS"});
        }
        return rows;
    }

    internal static Extent[]? Map(ReadOnlySpan<byte> a,int cluster,long end,byte[]? allocation)
    {
        if(a.Length<64 || a[8]!=1 || a[9]!=0 || ReadUInt16LittleEndian(a[12..])!=0 ||
           ReadInt64LittleEndian(a[16..])!=0 || a[34]!=0) return null;
        int p=ReadUInt16LittleEndian(a[32..]);
        long length=ReadInt64LittleEndian(a[48..]),lcn=0;
        if(p<64 || length<=0 || length>(allocation==null?1073741824:67108864) ||
            ReadInt64LittleEndian(a[56..])!=length || ReadInt64LittleEndian(a[24..])!=(length-1)/cluster) return null;
        List<Extent> runs=[];
        while(p<a.Length && a[p]!=0 && runs.Count<128)
        {
            int size=a[p]&15,delta=a[p++]>>4;
            if(size is 0 or >4 || delta is 0 or >6 || p+size+delta>a.Length) return null;
            long count=0;
            for(int i=0;i<size;i++) count|=(long)a[p++]<<(8*i);
            long move=(a[p+delta-1]&128)==0?0:-1;
            for(int i=delta-1;i>=0;i--) move=(move<<8)|a[p+i];
            p+=delta;
            lcn+=move;
            if(lcn<=0 || count<=0 || lcn+count>end/cluster || count>(length+cluster-1)/cluster) return null;
            if(allocation!=null)
                for(long j=lcn;j<lcn+count;j++) if(!Free(allocation,j)) return null;
            int n=(int)Math.Min(length,count*cluster);
            long start=lcn*cluster;
            if(runs.Any(r=>r.Start<start+n && r.Start+r.Count>start)) return null;
            runs.Add(new(start,n));
            length-=n;
        }
        return length==0 && p<a.Length && a[p]==0?runs.ToArray():null;
    }

    private static List<Evidence> Fat(FileStream f,byte[] b,CancellationToken token)
    {
        int sectors=b[13],reserved=W(b,14),copies=b[16];
        long fat=D(b,36),total=D(b,32),root=D(b,44);
        long heap=reserved+fat*copies;
        if(W(b,11)!=512 || sectors is 0 or >64 || (sectors&(sectors-1))!=0 || reserved==0 ||
            copies is not (1 or 2) || fat==0 || total>f.Length/512 || total<=heap || W(b,17)!=0 || W(b,22)!=0)
            throw new InvalidDataException("FAT32");
        long clusters=(total-heap)/sectors;
        if(clusters<65525 || root<2 || root>=clusters+2 || fat*128<clusters+2) throw new InvalidDataException("FAT32 geometry");
        int unit=sectors*512;
        long Start(long c)=>heap*512+(c-2)*unit;
        var dir=At(f,Start(root),unit);
        List<Evidence> result=[];
        for(int p=0;p<dir.Length && dir[p]!=0;p+=32)
        {
            token.ThrowIfCancellationRequested();
            if(dir[p]!=229 || (dir[p+11]&0x18)!=0) continue;
            long c=((long)W(dir,p+20)<<16)|((uint)W(dir,p+26));
            long length=D(dir,p+28);
            string name="_"+Encoding.ASCII.GetString(dir,p+1,7).TrimEnd()+"."+Encoding.ASCII.GetString(dir,p+8,3).TrimEnd();
            if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || length==0) continue;
            var e=new Evidence("FAT32 · DELETE",name,f.Name,null,length);
            bool safe=c>=2 && c<clusters+2 && c!=root && length<=unit;
            for(int i=0;safe && i<copies;i++)
                safe=(D(At(f,(reserved+fat*i)*512+c*4,4),0)&0xfffffff)==0;
            result.Add(safe?Hash(f,e with{Offset=Start(c)},token):e);
        }
        return result;
    }

    private static List<Evidence> ExFat(FileStream f,byte[] b,CancellationToken token)
    {
        long sectors=Q(b,72),heap=D(b,88),count=D(b,92),root=D(b,96);
        if(b[108]!=9 || b[109]>7 || b[110]!=1 || sectors<=0 || sectors>f.Length/512 || heap<24 ||
            D(b,80)+D(b,84)>heap || root<2 || root>=count+2 || heap+(count<<b[109])>sectors)
            throw new InvalidDataException("exFAT");
        int cluster=512<<b[109];
        long Start(long c)=>heap*512+(c-2)*cluster;
        var dir=At(f,Start(root),cluster);
        byte[]? bits=null;
        for(int p=0;p<dir.Length && dir[p]!=0;p+=32)
        {
            if(dir[p]!=0x81 || dir[p+1]!=0) continue;
            long c=D(dir,p+20),n=Q(dir,p+24);
            if(c<2 || c>=count+2 || c==root || n<1 || n>cluster || n*8<count) continue;
            bits=At(f,Start(c),(int)n);
            if(Free(bits,c-2)||Free(bits,root-2)) throw new InvalidDataException("exFAT bitmap");
        }
        if(bits==null) throw new InvalidDataException("exFAT · bitmap");
        List<Evidence> result=[];
        long budget=512L*1024*1024;
        for(int p=0;p+96<=dir.Length && dir[p]!=0;p+=32)
        {
            token.ThrowIfCancellationRequested();
            if(dir[p]!=5 || dir[p+1]!=2 || dir[p+32]!=0x40 || dir[p+64]!=0x41 || (W(dir,p+4)&16)!=0) continue;
            int n=dir[p+35];
            if(n is 0 or >15) continue;
            ushort checksum=0;
            for(int i=0;i<96;i++) if(i!=2 && i!=3)
                checksum=(ushort)(((checksum>>1)|(checksum<<15))+(dir[p+i]|(i%32==0?128:0)));
            if(checksum!=W(dir,p+2)) continue;
            string name=Encoding.Unicode.GetString(dir,p+66,n*2);
            long start=D(dir,p+52),length=Q(dir,p+56);
            if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || length<=0) continue;
            var e=new Evidence("exFAT · DELETE",name,f.Name,null,length);
            bool safe=length<=budget && (dir[p+33]&3)==3 && Q(dir,p+40)==length && start>=2 && length<=67108864 &&
                start+(length+cluster-1)/cluster<=count+2;
            for(long j=0;safe && j*cluster<length;j++) safe=Free(bits,start-2+j);
            if(safe) budget-=length;
            result.Add(safe?Hash(f,e with{Offset=Start(start)},token):e);
        }
        return result;
    }
}
