using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RecoverDesk.Core;

internal static partial class Program
{
    private sealed class InterruptStream(byte[] data, CancellationTokenSource stop) : MemoryStream(data)
    {
        public override int Read(Span<byte> buffer)
        {
            int n = base.Read(buffer);
            stop.Cancel();
            return n;
        }
    }

    private static void AuthenticatedVault(string dir)
    {
        var settings = new Settings{VaultParent=dir,MaximumMiB=64};
        var vault = new Vault(settings.VaultPath);
        string source = WriteDwg(dir,"Private-architecte.bak",9,16*1024*1024+327);
        var item = Scan(dir).Candidates.Single();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Check(vault.Preserve(item,settings,DateTime.UtcNow,default)==VaultCapture.Saved);
        Console.WriteLine($"Vault save + reread bytes={item.Length} ms={timer.Elapsed.TotalMilliseconds:F2}");
        var version = vault.Snapshot().Candidates.Single();
        var tick = System.Diagnostics.Stopwatch.StartNew();
        Check(vault.Verify(default)==(1,0));
        Console.WriteLine($"Vault verify bytes={item.Length} ms={tick.Elapsed.TotalMilliseconds:F2}");
        Check(!SearchAccess.Safe(version.SourcePath) && Scan(vault.EncryptedPath).Candidates.Count==0);
        Throws<ArgumentException>(()=>(settings with {Destination=vault.EncryptedPath}).Validate());
        var bytes = File.ReadAllBytes(version.SourcePath);
        Check(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(item.Name))<0 &&
              bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(item.Sha256!))<0 &&
              bytes.AsSpan().IndexOf(File.ReadAllBytes(source).AsSpan(0,128))<0);
        var row = new Evidence("Vault",item.Name,item.Origin,null,item.Length,Backup:version);
        Check(FileDna.Read(row,default).Dna.Hash==item.Sha256);
        string dest = Path.Combine(dir,"output");
        tick.Restart();
        var copy=new Recovery().Copy(version,dest,false,default);
        Console.WriteLine($"Vault restore + reread bytes={item.Length} ms={tick.Elapsed.TotalMilliseconds:F2}");
        Check(HashFile(copy)==HashFile(source));
        Check(Chronology.Build([new Finding(row,null,new(Affinity.None,""))],default)
            .Any(m=>m.Type==EventType.Preserved && m.Stamp==version.SavedUtc && !m.Inferred));
        int start = checked((int)version.DataOffset);
        int frame = VaultCipher.Block+VaultCipher.Tag;
        void Reject(byte[] damaged)
        {
            File.WriteAllBytes(version.SourcePath,damaged);
            Throws<IOException>(()=>new Recovery().Copy(version,dest,false,default));
            Check(Directory.GetFiles(dest).Length==1 && vault.Verify(default)==(0,1));
            var ring=Path.Combine(vault.EncryptedPath,VaultKeys.Name);
            string before=HashFile(ring);
            Throws<IOException>(()=>vault.InitializeOrRotate());
            Check(HashFile(ring)==before);
        }
        foreach(int i in new[]{0,12,47,start-1,start,start+frame-1,bytes.Length-1})
        {
            bytes[i]^=1;
            Reject(bytes);
            bytes[i]^=1;
        }
        Reject(bytes[..^1]);
        Reject(bytes[..^frame]);
        Reject([..bytes,0]);
        byte[] swap = (byte[])bytes.Clone();
        bytes.AsSpan(start,frame).CopyTo(swap.AsSpan(start+frame));
        Reject(swap);
        bytes.AsSpan(start+frame,frame).CopyTo(swap.AsSpan(start));
        Reject(swap);
        File.WriteAllBytes(version.SourcePath,bytes);
        using var keys = VaultKeys.Open(vault.EncryptedPath,false)!;
        var record = new VaultRecord("sample",item.Origin,item.Length,item.ModifiedUtc,item.CreatedUtc,
            DateTime.UtcNow,item.Format,item.Sha256!);
        using var stop = new CancellationTokenSource();
        string stage = Path.Combine(vault.EncryptedPath,Guid.NewGuid().ToString("N")+".rdstage");
        using (var output = File.Create(stage))
        using (var input = new InterruptStream(File.ReadAllBytes(source),stop))
            Throws<OperationCanceledException>(()=>VaultCipher.Write(input,output,keys,[1],record,stop.Token));
        Check(new FileInfo(stage).Length>VaultCipher.Block && vault.Verify(default)==(1,0));
        Check(new Vault(settings.VaultPath).Snapshot().Candidates.Single()==version);
        Check(HashFile(source)==item.Sha256);
    }

    private static void VaultLifecycle(string dir)
    {
        var settings = new Settings{VaultParent=dir};
        var vault = new Vault(settings.VaultPath);
        WriteDwg(dir,"secret.bak",4);
        var first = Scan(dir).Candidates.Single();
        vault.Preserve(first,settings,DateTime.UtcNow,default);
        string ring = Path.Combine(vault.EncryptedPath,VaultKeys.Name);
        Check(new DirectoryInfo(vault.EncryptedPath).GetAccessControl().AreAccessRulesProtected);
        var backup = File.ReadAllBytes(ring);
        File.Delete(ring);
        Throws<IOException>(()=>vault.Snapshot());
        Throws<IOException>(()=>vault.Preserve(first,settings,DateTime.UtcNow,default));
        Check(!File.Exists(ring));
        File.WriteAllBytes(ring,RandomNumberGenerator.GetBytes(200));
        Throws<IOException>(()=>vault.InitializeOrRotate());
        var other = new Vault(Path.Combine(dir,"second",Vault.DirectoryName));
        other.InitializeOrRotate();
        File.Copy(Path.Combine(other.EncryptedPath,VaultKeys.Name),ring,true);
        Check(vault.Verify(default)==(0,1));
        Throws<IOException>(()=>new Vault(settings.VaultPath).Preserve(first,settings,DateTime.UtcNow,default));
        Throws<IOException>(()=>vault.InitializeOrRotate());
        File.WriteAllBytes(ring,backup);
        vault.InitializeOrRotate();
        Check(vault.Status().Generation==2);
        WriteDwg(dir,"secret.bak",7);
        vault.Preserve(Scan(dir).Candidates.Single(),settings,DateTime.UtcNow,default);
        Check(vault.Verify(default,true)==(2,0) && vault.Status().LastCheck!=null);
        var restored = new Vault(Path.Combine(dir,"backup",Vault.DirectoryName));
        Directory.CreateDirectory(restored.EncryptedPath);
        foreach(var file in Directory.EnumerateFiles(vault.EncryptedPath))
            File.Copy(file,Path.Combine(restored.EncryptedPath,Path.GetFileName(file)));
        Check(restored.Verify(default)==(2,0));
        foreach(var entry in restored.Snapshot().Candidates)
            Check(HashFile(new Recovery().Copy(entry,dir,false,default))==entry.Sha256);
        File.WriteAllBytes(ring,backup);
        Check(vault.Verify(default)==(1,1));
        Throws<IOException>(()=>vault.Preserve(first,settings,DateTime.UtcNow,default));
        Check(restored.Verify(default)==(2,0));
    }

    private static void VaultUpgrade(string dir)
    {
        var settings = new Settings{VaultParent=dir};
        var vault = new Vault(settings.VaultPath);
        Directory.CreateDirectory(settings.VaultPath);
        byte[] key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(Path.Combine(settings.VaultPath,".recoverdesk-vault-v1"),key);
        for (int i=0;i<3;i++)
        {
            var source = WriteDwg(dir,"Dossier.bak",(byte)(7+i),145043);
            var item = Scan(dir).Candidates.Single();
            Check(item.Sha256!=null && item.Format.CanCopy,item.Format.Detail);
            var record = new VaultRecord(Guid.NewGuid().ToString("N"),source,item.Length,item.ModifiedUtc,item.CreatedUtc,
                DateTime.UtcNow.AddYears(-2),item.Format,item.Sha256!);
            // rc.6 had no Imported property in its authenticated JSON.
            var data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(record,CoreJson.Default.VaultRecord)
                .Replace(",\"Imported\":false","").Replace(",\"imported\":false",""));
            using var output = File.Create(Path.Combine(settings.VaultPath,record.Id+".rdvault"));
            output.Write(BitConverter.GetBytes(data.Length));
            output.Write(HMACSHA256.HashData(key,data));
            output.Write(data);
            output.Write(File.ReadAllBytes(source));
        }
        var original = Directory.GetFiles(settings.VaultPath).ToDictionary(p=>p,HashFile);
        Check(vault.Status().Legacy,"v1 not detected");
        Check(vault.Snapshot().Candidates.Count==3,$"v1 count={vault.Snapshot().Candidates.Count}, files={original.Count}");
        Check(!Directory.Exists(vault.EncryptedPath));
        using var stop = new CancellationTokenSource();
        Throws<OperationCanceledException>(()=>vault.Migrate(stop.Token,new Immediate<int>(_=>stop.Cancel())));
        Check(!vault.Status().Complete && vault.Snapshot().Candidates.Count==3);
        Check(Directory.GetFiles(vault.BackupPath,"*.rdvault").Length==3 && !SearchAccess.Safe(vault.BackupPath));
        var independent = new Vault(Path.Combine(dir,"independent",Vault.DirectoryName));
        Directory.CreateDirectory(independent.EncryptedPath);
        foreach(string part in Directory.GetFiles(vault.BackupPath))
            File.Copy(part,Path.Combine(independent.EncryptedPath,Path.GetFileName(part)));
        Check(independent.Verify(default)==(3,0));
        foreach(var saved in independent.Snapshot().Candidates)
            Check(HashFile(new Recovery().Copy(saved,dir,false,default))==saved.Sha256);
        var broken=Directory.GetFiles(vault.BackupPath,"*.rdvault")[0];
        FlipBit(broken);
        Throws<IOException>(()=>vault.Migrate(default));
        Check(Directory.GetFiles(vault.EncryptedPath,"*.rdvault").Length==1);
        FlipBit(broken);
        var restart = new Vault(settings.VaultPath);
        Check(restart.Migrate(default)==new MigrationResult(3,3,2));
        Check(restart.Migrate(default)==new MigrationResult(3,3,0) && restart.Status().Complete);
        restart.Maintain(settings,DateTime.UtcNow);
        var versions = restart.Snapshot().Candidates;
        Check(versions.Count==3 && restart.Verify(default)==(6,0));
        foreach(var version in versions)
            Check(version.Encrypted && HashFile(new Recovery().Copy(version,dir,false,default))==version.Sha256);
        Check(Directory.GetFiles(settings.VaultPath).Length==original.Count && original.All(p=>HashFile(p.Key)==p.Value));
        string archive = Path.Combine(dir,"legacy-offline");
        Directory.Move(settings.VaultPath,archive);
        try
        {
            restart.Maintain(settings,DateTime.UtcNow);
            Check(restart.Snapshot().Candidates.Count==3);
        }
        finally { Directory.Move(archive,settings.VaultPath); }
        var damaged = versions[0].SourcePath;
        using (var file = File.OpenWrite(damaged)) file.SetLength(file.Length-1);
        Throws<IOException>(()=>restart.Migrate(default));
        Check(!restart.Status().Complete && original.All(p=>HashFile(p.Key)==p.Value));
        Check(restart.Snapshot().Candidates.Count==3);
    }

    private static void ProjectVariations(string dir)
    {
        string rows = "Level,Room,Area,Finish,Notes\n" + string.Join('\n',Enumerable.Range(1,96).Select(i =>
            $"{i/12},Atelier {i},{17+i*3},Terrazzo,Check expansion joint on grid {i*7}"));
        Evidence Make(string name,string text)
        {
            var path=Path.Combine(dir,name);
            File.WriteAllText(path,text);
            return FileRow(path);
        }
        var source = Make("Schedule.csv",rows);
        var copy = Make("Annexe-Façade.csv",rows);
        var edited = Make("Rev B.csv",rows.Replace("Atelier 29","Réserve 29").Replace("Atelier 40","Office 40"));
        var unrelated = Make("Schedule-2.csv","Level,Room,Area,Finish,Notes\n" + string.Join('\n',
            Enumerable.Range(1,96).Select(i=>$"West,Storage {i},{32+i},Stone,Inventory {918+i}")));
        var x=FileDna.Read(source,default).Dna;
        Affinity Match(Evidence other) => Relationships.Evaluate(source,other,x,FileDna.Read(other,default).Dna).Strength;
        var changed = Match(edited);
        Console.WriteLine($"Project schedule CSV · copy={Match(copy)} · revision={changed} · unrelated={Match(unrelated)}");
        Check(Match(copy)==Affinity.Identical && changed==Affinity.Possible && Match(unrelated)<Affinity.Possible);
    }
}
