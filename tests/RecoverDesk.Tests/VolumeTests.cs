using System.Text;
using System.Security.Cryptography;
using RecoverDesk.Core;
using static System.Buffers.Binary.BinaryPrimitives;

internal static partial class Program
{
    private static void VolumeTests(string folder)
    {
        byte[] payload=Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("CHRONOAERIS - reference\n",70)));
        string image=Path.Combine(folder,"isolated.img");
        void Verify(byte[] expected,string name)
        {
            string before=HashFile(image);
            var rows=VolumeImage.Scan(image,null,default);
            var row=rows.Single(r=>r.Name==name);
            Check(row.CanCopy && row.Hash==Convert.ToHexString(SHA256.HashData(expected)));
            Check(FileDna.Read(row,default).Dna.Hash==row.Hash);
            Throws<IOException>(()=>row.Export(folder,default));
#if PUBLIC_RELEASE
            Check(!row.CanExport);
            try { Destinations.Validate(folder,[row]); throw new Exception("Public export"); }
            catch(IOException error) { Check(error.Message.Contains("image export disabled")); }
#else
            Check(row.CanExport);
#endif
            var output=row.TransferVerified(folder,default);
            Check(HashFile(output)==row.Hash && HashFile(image)==before);
            Console.WriteLine($"IMAGE {row.Source} {row.Length} B · {row.Hash}");
        }

        byte[] boot=new byte[512];
        void Header(string label,int index)
        {
            Array.Clear(boot);
            boot[510]=85;boot[511]=170;boot[12]=2;
            Encoding.ASCII.GetBytes(label).CopyTo(boot,index);
        }
        Header("NTFS    ",3);
        boot[13]=2;boot[40]=128;boot[48]=4;boot[64]=246;
        var imageBytes=new byte[64*1024];
        boot.CopyTo(imageBytes,0);
        void Record(int id,string name,int lcn,int size,byte[] mapping)
        {
            var r=imageBytes.AsSpan((4+id)*1024,1024);
            "FILE"u8.CopyTo(r);
            r[4]=48;r[6]=3;r[20]=56;r[22]=(byte)(id<16?1:0);r[29]=4;
            WriteInt32LittleEndian(r[24..],264);
            r[48]=r[510]=r[1022]=33;
            r[56]=48;r[60]=112;r[72]=(byte)(66+name.Length*2);r[76]=24;
            r[144]=(byte)name.Length;
            Encoding.Unicode.GetBytes(name).CopyTo(r[146..]);
            var a=r[168..];
            a[0]=128;a[4]=88;a[8]=1;a[24]=(byte)((size-1)/1024);a[32]=64;
            WriteInt64LittleEndian(a[40..],(size+1023)/1024*1024);
            WriteInt64LittleEndian(a[48..],size);
            WriteInt64LittleEndian(a[56..],size);
            a[64]=17;a[65]=(byte)(mapping.Length==0?(size+1023)/1024:1);a[66]=(byte)lcn;
            mapping.CopyTo(a[67..]);
            a.Slice(88,4).Fill(255);
        }
        Record(0,"$MFT",4,17*1024,[]);
        Record(6,"$Bitmap",24,8,[]);
        Record(16,"lot.txt",39,payload.Length,[17,1,249,0]);
        imageBytes.AsSpan(24*1024,4).Fill(255);
        payload.AsSpan(0,1024).CopyTo(imageBytes.AsSpan(39*1024));
        payload.AsSpan(1024).CopyTo(imageBytes.AsSpan(32*1024));
        "%PDF-1.4\nsynthetic candidate\n%%EOF"u8.CopyTo(imageBytes.AsSpan(43*1024));
        "%PDF-1.4\nallocated candidate\n%%EOF"u8.CopyTo(imageBytes.AsSpan(27*1024));
        File.WriteAllBytes(image,imageBytes);
        Verify(payload,"lot.txt");
        var scan=VolumeImage.Scan(image,null,default);
        Check(scan.Count==2 && scan.Single(e=>e.Runs!=null).Runs!.Length==2);
        var original=scan.Single(e=>e.Name=="lot.txt");
        imageBytes[32*1024]++;
        File.WriteAllBytes(image,imageBytes);
        Throws<IOException>(()=>original.TransferVerified(folder,default));
        imageBytes[24*1024+4]=1;
        File.WriteAllBytes(image,imageBytes);
        Check(!VolumeImage.Scan(image,null,default).Single(e=>e.Name=="lot.txt").CanCopy);
        imageBytes[20*1024+168+64]=255;
        File.WriteAllBytes(image,imageBytes);
        Check(!VolumeImage.Scan(image,null,default).Single(e=>e.Name=="lot.txt").CanCopy);

        Header("FAT32   ",82);
        boot[13]=1;boot[14]=32;boot[16]=1;
        WriteInt32LittleEndian(boot.AsSpan(32),67000);
        WriteInt32LittleEndian(boot.AsSpan(36),520);boot[44]=2;
        using(var file=File.Create(image))
        {
            file.SetLength(67000L*512);file.Write(boot);
            file.Position=32*512+8;file.Write([255,255,255,15]);
            byte[] entry=new byte[32];entry[0]=229;"ECORD  TXT"u8.CopyTo(entry.AsSpan(1));
            entry[26]=3;entry[28]=120;
            file.Position=552*512;file.Write(entry);
            file.Position=553*512;file.Write(payload.AsSpan(0,120));
        }
        Verify(payload[..120],"_ECORD.TXT");
        using(var file=File.OpenWrite(image)){file.Position=32*512+12;file.WriteByte(5);}
        Check(!VolumeImage.Scan(image,null,default).Single().CanCopy);

        Header("EXFAT   ",3);
        boot[12]=0;boot[72]=96;boot[80]=24;boot[84]=1;boot[88]=25;boot[92]=71;boot[96]=2;boot[108]=9;boot[110]=1;
        imageBytes=new byte[96*512];boot.CopyTo(imageBytes,0);
        var dir=imageBytes.AsSpan(25*512,512);
        dir[0]=129;dir[20]=3;dir[24]=9;
        var set=dir.Slice(32,96);
        set[0]=5;set[1]=2;set[32]=64;set[33]=3;set[35]=8;set[52]=4;set[64]=65;
        WriteInt64LittleEndian(set[40..],payload.Length);WriteInt64LittleEndian(set[56..],payload.Length);
        Encoding.Unicode.GetBytes("note.txt").CopyTo(set[66..]);
        ushort sum=0;
        for(int i=0;i<96;i++) if(i!=2 && i!=3) sum=(ushort)(((sum>>1)|(sum<<15))+(set[i]|(i%32==0?128:0)));
        WriteUInt16LittleEndian(set[2..],sum);
        imageBytes[26*512]=3;
        payload.CopyTo(imageBytes.AsSpan(27*512));
        File.WriteAllBytes(image,imageBytes);
        Verify(payload,"note.txt");
        imageBytes[26*512]|=8;File.WriteAllBytes(image,imageBytes);
        Check(!VolumeImage.Scan(image,null,default).Single().CanCopy);
        imageBytes[25*512+34]++;File.WriteAllBytes(image,imageBytes);
        Check(VolumeImage.Scan(image,null,default).Count==0);
        Header("-FVE-FS-",3);
        File.WriteAllBytes(image,boot);
        Throws<InvalidDataException>(()=>VolumeImage.Scan(image,null,default));
    }
}
