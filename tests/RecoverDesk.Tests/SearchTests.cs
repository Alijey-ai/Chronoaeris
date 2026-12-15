using RecoverDesk.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.IO.Compression;

internal static partial class Program
{
    private static async Task ConcurrentIndex(string folder)
    {
        var root=Directory.CreateDirectory(Path.Combine(folder,"docs")).FullName;
        var index=new SearchIndex(Path.Combine(folder,"store"));
        for(int i=0;i<60;i++) File.WriteAllText(Path.Combine(root,$"trace-{i}.txt"),"test");
        index.Build([root],[],null,default);
        int progress=0;
        Check(index.Find(new("trace"),default,firstPage:page=>progress=page.Length).Items.Count==60 && progress==40);
        var file=new FileInfo(Path.Combine(root,"trace-1.txt"));
        var real=new SearchItem(file.FullName,file.Length,file.LastWriteTimeUtc,file.CreationTimeUtc,file.Attributes);
        IEnumerable<SearchItem> LargeIndex(bool last)
        {
            if(!last) yield return real;
            for(int i=0;i<85000;i++) yield return real with {Path=Path.Combine(root,$"sample-{i:D6}.txt")};
            if(last) yield return real;
        }
        void Replace(bool last)=>index.Write(LargeIndex(last),n=>new([root],n,0,[],DateTime.UtcNow),null,default);
        Replace(true);
        Check(index.Find(new("trace ext:pdf"),default).Items.Count==0);
        Check(index.Find(new("trace"),default).Items.Single()==real);
        Check(index.Find(new("trace-1"),default).Items.Single()==real);
        // Simulate a short-lived reader without delete sharing during the atomic commit.
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task writer;
        using(var reader=File.Open(index.FilePath,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            writer=Task.Run(()=>index.Write(LargeIndex(false),n=>
            {
                ready.TrySetResult();
                return new([root],n,0,[],DateTime.UtcNow);
            },null,default));
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20));
            await Task.Delay(100);
            Check(index.Load()?.Count==85001);
        }
        for(int i=0;i<30;i++) Check(index.Find(new("trace"),default).Items.Single()==real);
        await writer;
        Check(index.Find(new("trace"),default).Items.Single()==real);
        File.Delete(file.FullName);
        Check(index.Find(new("trace"),default).Items.Count==0);
        foreach(var word in new[]{"abcde","abcdex","abcdefgh"})
            for(int i=1;i<word.Length;i++)
            {
                var letters=word.ToCharArray();
                (letters[i-1],letters[i])=(letters[i],letters[i-1]);
                Check(new SearchQuery("~"+word).NameMatches(new string(letters)));
            }
    }

    private static void Million(string folder)
    {
        var index = new SearchIndex(Path.Combine(folder,"index"));
        const int dataset=1200000;
        var sample = new FileInfo(Path.Combine(folder,"Dossier-1199999.txt"));
        File.WriteAllText(sample.FullName, "test");
        IEnumerable<SearchItem> Synthetic()
        {
            for(int i=0;i<dataset;i++)
                yield return new(Path.Combine(folder,$"Dossier-{i:D6}.txt"),4,sample.LastWriteTimeUtc,sample.CreationTimeUtc,sample.Attributes);
        }
        var time = Stopwatch.StartNew();
        index.Write(Synthetic(),n => new([folder],n,0,[],DateTime.UtcNow),null,default);
        double build = time.Elapsed.TotalMilliseconds;
        time.Restart();
        Check(index.Load()?.Count == dataset);
        double verify = time.Elapsed.TotalMilliseconds;
        var times = new List<double>();
        for(int i=0;i<21;i++)
        {
            time.Restart();
            Check(index.Find(new("1199999"),default).Items.Single().Name == sample.Name);
            times.Add(time.Elapsed.TotalMilliseconds);
        }
        var warm = times.Skip(1).Order().ToArray();
        using var process = Process.GetCurrentProcess();
        Console.WriteLine($"N={dataset} build_ms={build:F1} index_bytes={new FileInfo(index.FilePath).Length} verify_ms={verify:F1} first_ms={times[0]:F2} warm_median_ms={(warm[9]+warm[10])/2:F2} warm_p95_ms={warm[18]:F2} WS={process.WorkingSet64} peak={process.PeakWorkingSet64}");
        List<double> varied=[];
        for(int i=0;i<30;i++)
        {
            time.Restart();
            Check(index.Find(new($"Dossier-{2000000+i}"),default).Items.Count==0);
            varied.Add(time.Elapsed.TotalMilliseconds);
        }
        varied.Sort();
        Console.WriteLine($"unseen_negative_median_ms={(varied[14]+varied[15])/2:F2} unseen_negative_p95_ms={varied[28]:F2}");
    }

    private static void FileSystemBench(string folder)
    {
        var root=Directory.CreateDirectory(Path.Combine(folder,"bench")).FullName;
        int count=0;
        for(int n=0;n<20;n++)
        {
            var d=Directory.CreateDirectory(Path.Combine(root,"sub"+n)).FullName;
            for(int j=0;j<250;j++) File.WriteAllText(Path.Combine(d,$"Projet-{count++:D6}.txt"),"Synthétique");
        }
        var index=new SearchIndex(Path.Combine(folder,"catalog"));
        var clock=Stopwatch.StartNew();
        var snapshot=index.Build([root],[],null,default);
        double elapsed=clock.Elapsed.TotalMilliseconds;
        Check(snapshot.Count==5020);
        List<double> times=[];
        for(int i=0;i<21;i++)
        {
            clock.Restart();
            Check(index.Find(new($"Projet-{i*223:D6}"),default).Items.Count==1);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        var warm=times.Skip(1).Order().ToArray();
        Console.WriteLine($"FILESYSTEM N={snapshot.Count} build_ms={elapsed:F2} bytes={new FileInfo(index.FilePath).Length} first_ms={times[0]:F2} median_ms={(warm[9]+warm[10])/2:F2} p95_ms={warm[18]:F2}");
    }

    private static void Universal(string folder)
    {
        var index = new SearchIndex(Path.Combine(folder,"index"));
        var root = Directory.CreateDirectory(Path.Combine(folder,"Étage")).FullName;
        string path = Path.Combine(root,"Façade 東京.TXT");
        File.WriteAllText(path,"Numéro de facture 83");
        var hidden = Path.Combine(root,"Secret");
        File.WriteAllText(hidden,"test");
        File.SetAttributes(hidden,FileAttributes.Hidden | FileAttributes.System);
        string deep = Directory.CreateDirectory(Path.Combine(root,new string('a',140),new string('b',140))).FullName;
        File.WriteAllText(Path.Combine(deep,"très-long.jpg"),"x");
        var report = index.Build([root],[],null,default);
        Check(report.Count==5);
        int Hits(string q) => index.Find(new(q),default).Items.Count;
        foreach(var q in new[]{"facade","~facdae","*東京.*","ext:txt","type:image","path:etage facade",
            "hidden:true ext:","re:^fac.de","size:>10b","très-long","date:"+DateTime.Now.ToString("yyyy-MM-dd")+" facade"})
            Check(Hits(q)==1,q);
        Check(Hits("type:folder")==2);
        Throws<InvalidOperationException>(()=>Hits("content:facture"));
        Check(index.Find(new("content:facture"),default,content:true).Items.Count==1);
        Check(index.Find(new("content:numero"),default,content:true).Items.Count==1);
        index.ForgetText();
        using var locked = File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None);
        Check(Hits("facade")==0);
    }

    private static void Rebuild(string folder)
    {
        var index = new SearchIndex(Path.Combine(folder,"index"));
        var root = Directory.CreateDirectory(Path.Combine(folder,"root")).FullName;
        var sub = Directory.CreateDirectory(Path.Combine(root,"old")).FullName;
        File.WriteAllText(Path.Combine(sub,"a.txt"),"a");
        index.Build([root],[],null,default);
        File.Move(Path.Combine(sub,"a.txt"),Path.Combine(sub,"b.txt"));
        Directory.Move(sub,Path.Combine(root,"new"));
        Check(index.Find(new("old"),default).Items.Count==0);
        index.Build([root],[],null,default);
        Check(index.Find(new("path:new b.txt"),default).Items.Count==1);
        Throws<OperationCanceledException>(()=>index.Build([root],[],null,new(true)));
        Check(index.Load()?.Count==2);
        Directory.Move(root,root+"Gone");
        Check(index.Find(new(""),default).Items.Count==0);
        Check(index.Build([root],[],null,default).Skipped==1);
        Directory.Move(root+"Gone",root);
        File.WriteAllText(index.FilePath,"damaged");
        Throws<InvalidDataException>(()=>index.Load());
        Check(index.Build([root],[],null,default).Count==2);
        File.Delete(Path.Combine(root,"new","b.txt"));
        Check(index.Build([root],[],null,default).Count==1);
        index.Clear();
        Check(index.Load()==null);
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    private static extern bool CreateHardLink(string link,string path,IntPtr unused);

    private static void Identical(string folder)
    {
        var index = new SearchIndex(Path.Combine(folder,"index"));
        var a = Path.Combine(folder,"a.bin");
        var payload = new byte[100000];
        File.WriteAllBytes(a,payload);
        File.Copy(a,Path.Combine(folder,"b.bin"));
        Check(CreateHardLink(Path.Combine(folder,"alias.bin"),a,0));
        payload[^1]=1;
        File.WriteAllBytes(Path.Combine(folder,"c.bin"),payload);
        index.Build([folder],[],null,default);
        var result = Duplicates.Find(index,new(""),default);
        Check(result.Groups.Single().Length==2 && result.RepeatedBytes==100000);
    }

    private static void TextFormats(string folder)
    {
        var index = new SearchIndex(Path.Combine(folder,"index"));
        foreach (var ext in new[]{"docx","xlsx","docm"})
        {
            using var zip = ZipFile.Open(Path.Combine(folder,"doc."+ext),ZipArchiveMode.Create);
            using var entry = new StreamWriter(zip.CreateEntry(ext=="xlsx" ? "xl/sharedStrings.xml":"word/document.xml").Open());
            entry.Write(ext=="docm" ? "<!DOCTYPE test [<!ENTITY e 'facture'>]><test>&e;</test>" : "<test>facture</test>");
        }
        File.WriteAllText(Path.Combine(folder,"doc.pdf"),"%PDF-1.7\nstream\nBT (Facture) Tj ET\nendstream\n%%EOF");
        index.Build([folder],[],null,default);
        Check(index.Find(new("content:facture"),default,content:true).Items.Count==3);
    }

    private static async Task WatchChanges(string folder)
    {
        var old=new JournalCursor(12,4,9);
        Check(old.Lost(new(13,0,16)) && old.Lost(new(12,10,17)) && old.Lost(new(12,4,7)));
        Check(!old.Lost(new(12,5,14)));
        var path=Directory.CreateDirectory(Path.Combine(folder,"watch")).FullName;
        using var monitor=new IndexWatch([path],Path.Combine(folder,"index"));
        Check(monitor.Active==1);
        var index=new SearchIndex(Path.Combine(folder,"index"));
        index.Build([path],[],null,default);
        File.WriteAllText(Path.Combine(path,"created"),"a");
        File.Move(Path.Combine(path,"created"),Path.Combine(path,"renamed"));
        int n=0;
        while (!monitor.NeedsRefresh() && n++<60) await Task.Delay(100);
        Check(n<=60,"Notification Windows absente");
        Check(index.ApplyChanges(monitor.Drain()!,[]));
        Check(index.Find(new("renamed"),default).Items.Count==1);
        File.Delete(Path.Combine(path,"renamed"));
        Check(index.ApplyChanges([Path.Combine(path,"renamed")],[]));
        Check(index.Find(new("renamed"),default).Items.Count==0);
        Check(!index.ApplyChanges([path],[]));
    }

    private static void Forensics(string folder)
    {
        var image=Path.Combine(folder,"image.raw");
        var prefix=new byte[1048576+6];
        byte[] pdf="%PDF-1.7\nfragment\n%%EOF"u8.ToArray();
        File.WriteAllBytes(image,[..prefix,..pdf,0,255,216,255,..new byte[21],255,217]);
        string original=HashFile(image);
        var list=Evidence.Carve(image,null,default);
        Check(list.Count==2 && list[0].Offset==prefix.Length);
        var output=Directory.CreateDirectory(Path.Combine(folder,"out")).FullName;
        Throws<IOException>(()=>list[0].Export(output,default));
        // The copy primitive is tested on a generated fixture, without a second physical drive.
        string destination=list[0].TransferVerified(output,default);
        Check(HashFile(destination)==Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf)));
        var jpeg=list[1].TransferVerified(output,default);
        Check(HashFile(jpeg)==list[1].Hash);
        Throws<IOException>(()=>list[0].TransferVerified(output,default));
        Throws<IOException>(()=>list[0].Export(output,default));
        Check(HashFile(image)==original);
        var meta=Path.Combine(folder,"$Itest.txt");
        var data=Path.Combine(folder,"$Rtest.txt");
        using(var writer=new BinaryWriter(File.Create(meta)))
        {
            writer.Write(2L); writer.Write(3L); writer.Write(DateTime.UtcNow.ToFileTimeUtc());
            writer.Write(11); writer.Write(Encoding.Unicode.GetBytes(@"C:\test.txt"+"\0"));
        }
        Check(Evidence.BinEntry(meta,true) is {CanCopy:false});
        File.WriteAllText(data,"123");
        var bin=Evidence.BinEntry(meta,true)!;
        Check(bin.CanCopy && HashFile(bin.Export(output,default))==HashFile(data));
        var usn=Path.Combine(folder,"usn");
        byte[] record=new byte[80];
        BitConverter.GetBytes(80).CopyTo(record,0); record[4]=2;
        BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(record,32);
        record[41]=2; record[56]=16; record[58]=60;
        Encoding.Unicode.GetBytes("test.txt").CopyTo(record,60);
        File.WriteAllBytes(usn,record);
        Check(Evidence.Journal(usn,default).Single() is {Name:"test.txt",CanCopy:false,Source:"USN · DELETE"});
        record[8]=3;record[41]=16;
        byte[] newer=record.ToArray(); newer[41]=32;
        Encoding.Unicode.GetBytes("next.txt").CopyTo(newer,60);
        File.WriteAllBytes(usn,[..record,..newer]);
        var rename=Evidence.Journal(usn,default).Last();
        Check(rename.PreviousName=="test.txt" && rename.Source=="USN · RENAME" && !rename.CanCopy);
        newer[16]=42;
        File.WriteAllBytes(usn,[..record,..newer]);
        Check(Evidence.Journal(usn,default).Last().Source=="USN · MOVE");
        var mft=Path.Combine(folder,"mft");
        byte[] segment=new byte[1024];
        "FILE"u8.CopyTo(segment);
        segment[4]=48; segment[6]=3; segment[20]=56; segment[24]=208; segment[29]=4;
        segment[48]=segment[510]=segment[1022]=33;
        segment[56]=0x30; segment[60]=112; segment[72]=82; segment[76]=24;
        segment[144]=8;
        Encoding.Unicode.GetBytes("test.txt").CopyTo(segment,146);
        segment[168]=0x80; segment[172]=32; segment[184]=3; segment[188]=24;
        "abc"u8.CopyTo(segment.AsSpan(192));
        segment.AsSpan(200,4).Fill(255);
        File.WriteAllBytes(mft,segment);
        var deleted=OfflineMft.Deleted(mft,default).Single();
        Check(deleted.Name=="test.txt" && deleted.CanCopy && deleted.Length==3);
        // The recycle entry has the same name. A second provider must not overwrite it.
        Throws<IOException>(()=>deleted.TransferVerified(output,default));
        var recovered=deleted.TransferVerified(Directory.CreateDirectory(Path.Combine(folder,"resident")).FullName,default);
        Check(HashFile(recovered)==Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("abc"u8)));
        segment[510]=22;
        File.WriteAllBytes(mft,segment);
        Check(OfflineMft.Deleted(mft,default).Count==0);
        Environment.SetEnvironmentVariable("SAVETRACE_INVESTIGATION","test");
        try
        {
            Throws<IOException>(()=>list[1].Export(output,default));
            Throws<IOException>(()=>new SearchIndex(output).Build([folder],[],null,default));
            Throws<IOException>(()=>new SettingsStore(output).Save(new()));
        }
        finally { Environment.SetEnvironmentVariable("SAVETRACE_INVESTIGATION",null); }
    }

    private static void Migration(string folder)
    {
        var store=new SettingsStore(folder);
        var profile=new Settings { VaultParent=folder,WatchFolders=[folder],StartWithWindows=true,RetentionDays=123 };
        store.Save(profile);
        var file=Path.Combine(folder,"preferences.json");
        var before=HashFile(file);
        var loaded=store.Load();
        Check(loaded.RetentionDays==123 && loaded.StartWithWindows && loaded.VaultPath==Path.Combine(folder,"RecoverDesk-Vault"));
        var index=new SearchIndex(Path.Combine(folder,"SaveTraceIndex"));
        index.Build([folder],[file],null,default);
        index.Clear();
        Check(before==HashFile(file) && Path.GetFileName(LocalPaths.StateDirectory)=="RecoverDesk");
    }
}
