using System.IO.Compression;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

// Evidence only. Walk contiguous ZIP32 members from offset zero, never scan for
// embedded headers or reconstruct a file. A central-directory prefix must survive.
internal sealed class OfficeFragments
{
    private readonly Dictionary<string,Member> _members=new(StringComparer.OrdinalIgnoreCase);
    private readonly record struct Member(int Offset,int Packed,int Length,uint Crc,bool Deflated);
    private static readonly uint[] Table=BuildTable();

    // ZIP CRC-32 (IEEE). Accidental damage check only, not authentication.
    private static uint[] BuildTable()
    {
        var table=new uint[256];
        for(uint i=0;i<table.Length;i++)
        {
            uint n=i;
            for(int j=0;j<8;j++) n=(n>>1)^((n&1)==0?0u:0xedb88320u);
            table[i]=n;
        }
        return table;
    }

    internal static void Check(ReadOnlySpan<byte> bytes,uint crc)
    {
        uint n=uint.MaxValue;
        foreach(byte b in bytes) n=Table[(byte)(n^b)]^(n>>8);
        if(~n!=crc) throw new InvalidDataException();
    }

    internal static OfficeFragments? Inspect(byte[] data,CancellationToken token)
    {
        var result=new OfficeFragments();
        int offset=0;
        while(offset<=data.Length-4)
        {
            token.ThrowIfCancellationRequested();
            var h=data.AsSpan(offset);
            if(h.StartsWith("PK\x01\x02"u8))
            {
                int end=h.LastIndexOf("PK\x05\x06"u8);
                if(h.Length>4194304 || (end>=0 && h.Length-end>=22)) return null;
                bool word=result._members.ContainsKey("word/document.xml");
                bool sheet=result._members.ContainsKey("xl/workbook.xml");
                return word!=sheet?result:null;
            }
            if(h.Length<30 || !h.StartsWith("PK\x03\x04"u8) || result._members.Count>=1024) return null;
            int flags=ReadUInt16LittleEndian(h[6..]),method=ReadUInt16LittleEndian(h[8..]);
            if((flags & ~0x806)!=0 || method is not (0 or 8)) return null;
            int packed=ReadInt32LittleEndian(h[18..]),length=ReadInt32LittleEndian(h[22..]);
            int count=ReadUInt16LittleEndian(h[26..]),extra=ReadUInt16LittleEndian(h[28..]);
            int prefix=30+count+extra;
            if(count is 0 or >512 || packed<0 || packed>h.Length-prefix || length<0 ||
                (method==0 && packed!=length)) return null;
            var path=h.Slice(30,count);
            if(path.IndexOfAnyExceptInRange((byte)32,(byte)126)>=0) return null;
            string name=Encoding.ASCII.GetString(path);
            if(name.StartsWith('/') || name.Contains('\\') || name.Contains(':') || name.Split('/').Contains("..") ||
                !result._members.TryAdd(name,new(offset+prefix,packed,length,ReadUInt32LittleEndian(h[14..]),method==8)))
                return null;
            offset+=prefix+packed;
        }
        return null;
    }

    internal byte[]? Part(byte[] data,string name,ref int budget)
    {
        if(!_members.TryGetValue(name,out var m)) return null;
        using var input=new MemoryStream(data,m.Offset,m.Packed,false);
        using var inflate=m.Deflated ? new DeflateStream(input,CompressionMode.Decompress) : null;
        return Read(inflate ?? (Stream)input,m.Length,m.Crc,ref budget);
    }

    internal static byte[] Read(Stream stream,long length,uint crc,ref int budget)
    {
        if(length<1 || length>budget) throw new InvalidDataException();
        budget-=(int)length;
        byte[] bytes=new byte[length];
        stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1) throw new InvalidDataException();
        Check(bytes,crc);
        return bytes;
    }
}
