using System.Diagnostics;
using RecoverDesk.Core;

internal static partial class Program
{
    private static async Task<int> Main(string[] args)
    {
        if(args is ["--interrupt-index"])
        {
            var scratch=Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            var file=Path.Combine(scratch,"fixture.txt");
            File.WriteAllText(file,"Known bytes");
            var index=new SearchIndex(Path.Combine(scratch,"index"));
            var item=FileRow(file).Current!;
            index.Write([item],n=>new([scratch],n,0,[],DateTime.UtcNow),null,default);
            Console.WriteLine(scratch);
            Console.WriteLine(HashFile(index.FilePath));
            Console.Out.Flush();
            index.Write(Enumerable.Repeat(item,12000),n=>new([scratch],n,0,[],DateTime.UtcNow),
                new Immediate<long>(n=>{ if(n==8192) Environment.Exit(73); }),default);
            return 1;
        }
        if(args is ["--office"] or ["--office-independent"])
        {
            var temp=Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { if(args[0]=="--office") OfficeHoldout(temp); else OfficeIndependent(temp); } finally { DeleteScratch(temp); }
            return 0;
        }
        if(args is ["--scan-endurance"])
        {
            var scratch=Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { ScanEndurance(scratch); } finally { DeleteScratch(scratch); }
            return 0;
        }
        if(args is ["--dna","audit" or "freeze-audit"])
        {
            var scratch=Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { AuditBatch(scratch,args[1]=="audit"); } finally { DeleteScratch(scratch); }
            return 0;
        }
        if(args is ["--dna","independent"])
        {
            var scratch = Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { IndependentDna(scratch); } finally { DeleteScratch(scratch); }
            return 0;
        }
        if(args is ["--dna", "development" or "validation"])
        {
            var temp=Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { Qualify(temp,args[1]=="validation"); } finally {DeleteScratch(temp);}
            return 0;
        }
        if (args is ["--filesystem"] or ["--million"])
        {
            var scratch = Directory.CreateTempSubdirectory("RecoverDesk-test-").FullName;
            try { if(args[0]=="--million") Million(scratch); else FileSystemBench(scratch); } finally { DeleteScratch(scratch); }
            return 0;
        }
        var cases = new (string Name, Func<string, Task> Run)[]
        {
            ("Reprise après interruption du processus d’indexation",Run(InterruptedIndex)),
            ("Images NTFS fragmentée, FAT32, exFAT, rejet chiffré",Run(VolumeTests)),
            ("Recherche naturelle bilingue et horodatage manquant",Run(NaturalTests)),
            ("Restauration multidossier, rejets, intégrité et destination",Run(ProjectTests)),
            ("Comparaisons Word, Excel, texte, PDF, DXF, BMP",Run(CompareTests)),
            ("Smart Shield, fichier individuel et coffre altéré",ShieldTests),
            ("Mesures File Intelligence",Run(Metrics)),
            ("File DNA, remplacement, trace et rejet", Run(DnaTests)),
            ("File DNA · décalage, préfixe partagé et limites",Run(LandmarkTests)),
            ("Relations étiquetées", Run(Labelled)),
            ("Recherche progressive, cache et remplacement concurrent",ConcurrentIndex),
            ("Recherche universelle, Unicode, accès et longueur", Run(Universal)),
            ("Renommage, déconnexion, annulation et reconstruction", Run(Rebuild)),
            ("Doublons, préfixes et liens physiques", Run(Identical)),
            ("Contenu PDF/Office et rejet DTD", Run(TextFormats)),
            ("ZIP Office incomplet, CRC et bornes", Run(OfficeFragmentChecks)),
            ("Notifications et rupture de journal", WatchChanges),
            ("Image, corbeille, USN, vérification et lecture seule", Run(Forensics)),
            ("Migration du profil RecoverDesk", Run(Migration)),
            ("AES-GCM · intégrité, ordre, volumes, interruption", Run(AuthenticatedVault)),
            ("DPAPI · perte, rotation et restauration de clé", Run(VaultLifecycle)),
            ("Migration v1 · interruption, reprise, restauration", Run(VaultUpgrade)),
            ("File DNA · variations de dossiers de projet", Run(ProjectVariations)),
            ("DWG, BAK, SV$ et extension inconnue", Run(Dwg)),
            ("Word DOCX et paquets Excel XLSX/XLSM", Run(Office)),
            ("Conteneurs OLE hérités et sauvegardes natives", Run(LegacyAndNative)),
            ("PDF et renvois xref", Run(Pdf)),
            ("Fichiers tronqués, ZIP surdimensionnés et XML malformé", Run(Corrupt)),
            ("Empreintes et rattachement prudent des versions", Run(Grouping)),
            ("Récupération AutoCAD et horodatage", Run(RecoverAutoCad)),
            ("Collisions et copies simultanées", ConcurrentRecovery),
            ("Source modifiée et copie du coffre altérée", Run(Integrity)),
            ("Fichiers verrouillés", Run(Locked)),
            ("Répertoire inaccessible et exclusions", Run(Permissions)),
            ("Jonction Windows et boucles", Run(Junction)),
            ("Annulation de l’analyse", Run(Cancel)),
            ("Analyse de 12 000 fichiers", Run(Large)),
            ("Surveillance, stabilité, reprise et coffre", Monitor),
            ("Surveillance désactivée", MonitorDisabled),
            ("Rétention sûre, authenticité et quota", Run(Retention)),
            ("Persistance des paramètres et validation des chemins", Run(Preferences))
        };
        if (args is ["--vault"]) cases = cases.Where(t => t.Name.StartsWith("AES-") || t.Name.StartsWith("DPAPI") ||
            t.Name.StartsWith("Migration v1")).ToArray();
        if (cases.Length==0) return 1;
        int failed = 0;
        foreach (var test in cases)
        {
            var scratch = Path.Combine(Path.GetTempPath(), "RecoverDesk-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var clock = Stopwatch.StartNew();
            try
            {
                await test.Run(scratch);
                Console.WriteLine($"OK   {test.Name} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine($"ECHEC {test.Name}: {error}");
            }
            finally { DeleteScratch(scratch); }
        }
        Console.WriteLine($"SYNTHETIQUE {cases.Length - failed}/{cases.Length} réussis");
        if (args is ["--integration", var folder]) failed += Integration(Path.GetFullPath(folder));
        return failed == 0 ? 0 : 1;
    }

    private static int Integration(string path)
    {
        var output = Directory.CreateTempSubdirectory("RecoverDesk-IntegrationCopies-").FullName;
        Console.WriteLine($"COPIES {output}");
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Plan.dwg"] = ".dwg", ["Plan.bak"] = ".dwg", ["Note.doc"] = ".doc",
            ["Note.docx"] = ".docx", ["Calcul.xls"] = ".xls", ["Calcul.xlsx"] = ".xlsx",
            ["Calcul.xlsm"] = ".xlsm", ["ExportWord.pdf"] = ".pdf"
        };
        if (File.Exists(Path.Combine(path, "ExportAcrobat.pdf"))) expected.Add("ExportAcrobat.pdf", ".pdf");
        else Console.WriteLine("FACULTATIF Acrobat Pro : aucun fichier COM généré. Reader peut contrôler visuellement le PDF copié.");
        var real = new Scanner(new()).Scan([new(path, "Intégration", Recursive: false)], [], false, null, default);
        int tested = 0, integrated = 0;
        foreach ((string name, string extension) in expected)
        {
            string original = Path.Combine(path, name);
            if (!File.Exists(original)) { Console.WriteLine($"ABSENT {name}"); continue; }
            tested++;
            try
            {
                var candidate = real.Candidates.SingleOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new Exception("Document non détecté.");
                Check(candidate.Format.OutputExtension == extension, candidate.Format.Detail);
                string copy = new Recovery().Copy(candidate, output, false, default);
                Check(HashFile(original) == HashFile(copy), "Octets différents.");
                Console.WriteLine($"INTEGRATION OK {name} -> {Path.GetFileName(copy)}");
                integrated++;
            }
            catch (Exception error) { Console.WriteLine($"INTEGRATION ECHEC {name} : {error.Message}"); }
        }
        Console.WriteLine($"INTEGRATION {integrated}/{tested} fichiers présents réussis sur {expected.Count} attendus");
        return expected.Count - integrated;
    }

    private static Func<string, Task> Run(Action<string> action) => path => { action(path); return Task.CompletedTask; };

    private static void Check(bool valid, string detail = "Assertion non satisfaite.")
    {
        if (!valid) throw new InvalidOperationException(detail);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Exception {typeof(T).Name} attendue.");
    }

    private static void DeleteScratch(string path)
    {
        var absolute = Path.GetFullPath(path);
        var temp = Path.GetFullPath(Path.GetTempPath());
        if (!LocalPaths.Within(absolute, temp) || !Path.GetFileName(absolute).StartsWith("RecoverDesk-test-", StringComparison.Ordinal))
            throw new InvalidOperationException("Répertoire de test non reconnu.");
        // Indexing and antivirus can hold a transient rename handle on Windows.
        for (int retry=0; ;retry++)
        {
            try { Directory.Delete(absolute, recursive:true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (IOException) when (retry<6) { Thread.Sleep(50 << retry); }
        }
    }

    private static ScanResult Scan(string path, DocumentKind context = DocumentKind.Unknown) =>
        new Scanner(new()).Scan([new(path, "Test", context, context != DocumentKind.Unknown)], [], false, null, default);
    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Scanner.Hash(stream, default);
    }

    private static string WriteDwg(string path, string file, byte marker, int bytes = 512)
    {
        string target = Path.Combine(path, file);
        var data = new byte[bytes];
        "AC1032"u8.CopyTo(data);
        data[100] = marker;
        File.WriteAllBytes(target, data);
        return target;
    }
}
