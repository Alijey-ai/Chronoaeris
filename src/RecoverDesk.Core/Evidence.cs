using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

public readonly record struct Extent(long Start, int Count);

public sealed record Evidence(string Source, string Name, string Path, DateTime? When, long Length,
    SearchItem? Current = null, Candidate? Backup = null, long Offset = 0, string? Hash = null, string? PreviousName = null, DateTime? RecoveredUtc = null, Extent[]? Runs=null)
{
    internal void ReadRange(Stream input, Span<byte> buffer,long position)
    {
        if(Runs==null){input.ReadExactly(buffer);return;}
        if(Runs.Length is 0 or >128 || Hash==null || Current!=null || Backup!=null) throw new InvalidDataException();
        foreach(var run in Runs)
        {
            if(run.Count<=0 || run.Start<0 || run.Start>input.Length-run.Count) throw new InvalidDataException();
            if(position>=run.Count){ position-=run.Count; continue; }
            int n=Math.Min(buffer.Length,run.Count-(int)position);
            input.Position=run.Start+position;
            input.ReadExactly(buffer[..n]);
            buffer=buffer[n..];
            if(buffer.IsEmpty) return;
            position=0;
        }
        throw new EndOfStreamException();
    }

    public bool CanCopy => Current is {Folder:false} || Backup?.Format.CanCopy == true || Hash != null;
    // Public packages permit inspection of forensic ranges, pending physical export qualification.
#if PUBLIC_RELEASE
    public bool CanExport => CanCopy && Hash == null;
#else
    public bool CanExport => CanCopy;
#endif
    public DateTime? LocalTime => When?.ToLocalTime();
    public string Details => $"{Path}\n{Source}    {LocalTime:g}\n{Length:N0} B" +
        (Current == null ? "" : $"\n{Current.Created.ToLocalTime():g}    {Current.Attributes}") +
        (Hash == null ? "" : $"\n0x{Offset:X}\nSHA-256\n{Hash}") +
        (Backup == null ? "" : "\n"+Backup.Format.Detail);

    public static Evidence Existing(SearchItem row, string source) =>
        new(source,row.Name,row.Path,row.Modified,row.Size,row);

    public string Export(string folder, CancellationToken token,string? expected=null)
    {
        Destinations.Validate(folder,[this]);
        return TransferVerified(folder,token,expected);
    }

    internal string TransferVerified(string folder,CancellationToken token,string? expected=null)
    {
        Investigation.RequireWritable();
        if (!CanCopy || !LocalPaths.IsLocal(folder) || !SearchAccess.Safe(folder)) throw new IOException("Destination");
        if (Backup is not null) return new Recovery().Copy(Backup,folder,false,token);
        if (Current != null && !SearchAccess.Readable(Current)) throw new IOException("Source");
        string source = Current?.Path ?? Path;
        if (!SearchAccess.Safe(source)) throw new IOException("Source");
        using var input = LocalPaths.OpenStable(source);
        if (Current != null && (input.Length!=Length || File.GetLastWriteTimeUtc(input.SafeFileHandle)!=Current.Modified))
            throw new IOException("Source modifiée");
        string draft = System.IO.Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
        string name = System.IO.Path.GetFileName(Name);
        if (name.Length==0 || name.TrimEnd(' ','.')!=name || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0) throw new IOException("Nom");
        if (Source.StartsWith("Corbeille") || Source.StartsWith("Recycle") || Source.StartsWith("MFT") || Hash!=null) name += ".recovered";
        string final = System.IO.Path.Combine(folder,name);
        bool created = false;
        try
        {
            using (var output = new FileStream(draft, FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                created = true;
                input.Position = Offset;
                var digest = Transfer(input,Length,output,token,this);
                if ((Hash!=null && digest!=Hash) || (expected!=null && digest!=expected)) throw new IOException("Source · SHA-256");
                output.Flush(true);
                if (Scanner.Hash(output,token)!=digest) throw new IOException("Copie · SHA-256");
            }
            token.ThrowIfCancellationRequested();
            File.Move(draft,final,false);
            created = false;
            return final;
        }
        finally { if (created) File.Delete(draft); }
    }

    internal static string Transfer(Stream input, long length, Stream? output, CancellationToken token,Evidence? source=null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        while (length>0)
        {
            token.ThrowIfCancellationRequested();
            int n = (int)Math.Min(length,buffer.Length);
            if(source==null) input.ReadExactly(buffer,0,n);
            else source.ReadRange(input,buffer.AsSpan(0,n),source.Length-length);
            output?.Write(buffer,0,n);
            hash.AppendData(buffer,0,n);
            length-=n;
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // Sequential carving on an explicit local image. No raw device handles, no writes to the image.
    public static List<Evidence> Carve(string image,IProgress<long>? progress,CancellationToken token)
    {
        if (!LocalPaths.SafeExisting(image)) throw new IOException("Image");
        using var input = LocalPaths.OpenStable(image);
        List<Evidence> results = [];
        byte[] block = new byte[1048576+8];
        ReadOnlySpan<byte> jpegHeader=[255,216,255], jpegEnd=[255,217];
        long start = -1;
        bool pdf = false;
        int carry = 0;
        while (input.Position < input.Length && results.Count < 1000)
        {
            token.ThrowIfCancellationRequested();
            long origin = input.Position-carry;
            int n = input.Read(block,carry,block.Length-carry)+carry;
            var bytes = block.AsSpan(0,n);
            int cursor=0;
            while (cursor<n && results.Count<1000)
            {
                token.ThrowIfCancellationRequested();
                if (start<0)
                {
                    int pos = bytes[cursor..].IndexOfAny((byte)'%',(byte)255);
                    if (pos<0) break;
                    cursor+=pos;
                    pdf=bytes[cursor..].StartsWith("%PDF-"u8);
                    if (!pdf && !bytes[cursor..].StartsWith(jpegHeader)) { cursor++; continue; }
                    start=origin+cursor;
                    cursor+=pdf ? 5 : 3;
                }
                int end = pdf ? bytes[cursor..].IndexOf("%%EOF"u8) : bytes[cursor..].IndexOf(jpegEnd);
                if (end<0)
                {
                    if (origin+n-start>67108864) start=-1;
                    break;
                }
                cursor+=end+(pdf ? 5 : 2);
                long size=origin+cursor-start;
                if (size is >= 16 and <= 67108864)
                {
                    long resume=input.Position;
                    input.Position=start;
                    string digest=Transfer(input,size,null,token);
                    input.Position=resume;
                    results.Add(new("Fragment", $"fragment-{start:X}."+(pdf?"pdf":"jpg"),image,null,size,Offset:start,Hash:digest));
                }
                start=-1;
            }
            carry=Math.Min(4,n);
            bytes[^carry..].CopyTo(block);
            if ((origin & 0xFFFFFF)<1048576) progress?.Report(input.Position);
        }
        return results;
    }

    // Offline, explicitly selected $UsnJrnl:$J export. Names alone never enable recovery.
    public static List<Evidence> Journal(string file,CancellationToken token)
    {
        if (!LocalPaths.SafeExisting(file)) throw new IOException("USN");
        using var input = LocalPaths.OpenStable(file);
        var rows = new List<Evidence>();
        var previous=new Dictionary<ulong,(string Name,ulong Parent,DateTime Stamp)>();
        byte[] bytes = new byte[65536];
        while (input.Position+60<=input.Length && rows.Count<20000)
        {
            token.ThrowIfCancellationRequested();
            long offset = input.Position;
            input.ReadExactly(bytes,0,8);
            int size = ReadInt32LittleEndian(bytes);
            if (size is < 60 or > 65536 || size%8!=0 || offset+size>input.Length || ReadUInt16LittleEndian(bytes.AsSpan(4))!=2) continue;
            input.ReadExactly(bytes,8,size-8);
            int count = ReadUInt16LittleEndian(bytes.AsSpan(56));
            int name = ReadUInt16LittleEndian(bytes.AsSpan(58));
            long stamp = ReadInt64LittleEndian(bytes.AsSpan(32));
            if (name<60 || count is 0 or > 510 || count%2!=0 || name+count>size || stamp<0 || stamp>2650467743999999999) continue;
            uint reason = ReadUInt32LittleEndian(bytes.AsSpan(40));
            var id=ReadUInt64LittleEndian(bytes.AsSpan(8));
            var parent=ReadUInt64LittleEndian(bytes.AsSpan(16));
            string leaf=Encoding.Unicode.GetString(bytes,name,count);
            if(leaf.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0) continue;
            var when=DateTime.FromFileTimeUtc(stamp);
            string? old=null;
            string action=(reason&0x200)!=0?"DELETE":(reason&0x100)!=0?"CREATE":
                (reason&0x1000)!=0?"OLD":(reason&0x2000)!=0?"NEW":(reason&7)!=0?"WRITE":"0x"+reason.ToString("X");
            if(id!=0 && action=="OLD") previous[id]=(leaf,parent,when);
            if(id!=0 && action=="NEW" && previous.Remove(id,out var before) && when>=before.Stamp && (when-before.Stamp).TotalSeconds<=60)
            {
                action=parent==before.Parent?"RENAME":"MOVE";
                old=before.Name;
            }
            if(action is "DELETE" or "CREATE") previous.Remove(id);
            rows.Add(new("USN · "+action,leaf,file+" @ "+offset,stamp==0?null:when,0,PreviousName:old));
        }
        return rows;
    }

    public static List<Evidence> Recycle(IEnumerable<string> roots, bool english, CancellationToken token)
    {
        List<Evidence> rows = [];
        string sid = WindowsIdentity.GetCurrent().User!.Value;
        foreach (var drive in roots.Where(LocalPaths.IsLocal).Select(System.IO.Path.GetPathRoot).Distinct(LocalPaths.Comparer))
        {
            string bin=System.IO.Path.Combine(drive!,"$Recycle.Bin",sid);
            try
            {
                if (!Directory.Exists(bin) || !SearchAccess.Safe(bin)) continue;
                foreach (var file in Directory.EnumerateFiles(bin,"$I*").Take(5000))
                {
                    token.ThrowIfCancellationRequested();
                    try { if (BinEntry(file,english) is {} row) rows.Add(row); }
                    catch(Exception e) when(LocalPaths.IsIo(e) || e is ArgumentException) { }
                }
            }
            catch(Exception e) when(LocalPaths.IsIo(e)) { }
        }
        return rows;
    }

    internal static Evidence? BinEntry(string file,bool english)
    {
        if (!SearchAccess.Safe(file)) return null;
        using var input=LocalPaths.OpenStable(file);
        if (input.Length is < 28 or > 65536) return null;
        var bytes=new byte[input.Length];
        input.ReadExactly(bytes);
        long version=ReadInt64LittleEndian(bytes), size=ReadInt64LittleEndian(bytes.AsSpan(8));
        if (version is not (1 or 2) || size<0) return null;
        var time=DateTime.FromFileTimeUtc(ReadInt64LittleEndian(bytes.AsSpan(16)));
        var original=Encoding.Unicode.GetString(bytes.AsSpan(version==1?24:28)).TrimEnd('\0');
        if(!System.IO.Path.IsPathFullyQualified(original) || original.Contains('\0') ||
            System.IO.Path.GetFileName(original).IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0) return null;
        string source=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file)!,"$R"+System.IO.Path.GetFileName(file)[2..]);
        var info=new FileInfo(source);
        SearchItem? current=info.Exists && info.Length==size && SearchAccess.Safe(source) ?
            new(source,size,info.LastWriteTimeUtc,info.CreationTimeUtc,info.Attributes) : null;
        return new(english?"Recycle Bin":"Corbeille",System.IO.Path.GetFileName(original),original,time,size,current);
    }
}
