using System.IO.Compression;
using System.Text;
using RecoverDesk.Core;

internal static partial class Program
{
    private static void Dwg(string path)
    {
        foreach (var extension in new[] { ".dwg", ".bak", ".sv$", ".mystere" })
        {
            string file = WriteDwg(path, "Plan" + extension, 3);
            var item = Scan(path).Candidates.Single(candidate => candidate.SourcePath == file);
            Check(item.Format is { Kind: DocumentKind.AutoCad, CanCopy: true, Status: RecoveryStatus.Partial, OutputExtension: ".dwg" });
        }
    }

    private static void Office(string path)
    {
        WritePackage(path, "lettre.foo", "word", "document", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
        WritePackage(path, "classeur.xlsx", "xl", "workbook", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        WritePackage(path, "macro.tmp", "xl", "workbook", "application/vnd.ms-excel.sheet.macroEnabled.main+xml");
        var map = Scan(path).Candidates.ToDictionary(item => item.Name, item => item.Format.OutputExtension);
        Check(map.Count == 3 && map["lettre.foo"] == ".docx" && map["classeur.xlsx"] == ".xlsx" && map["macro.tmp"] == ".xlsm");
    }

    private static void LegacyAndNative(string path)
    {
        FixtureOle(Path.Combine(path, "ancien.doc"), word: true);
        FixtureOle(Path.Combine(path, "ancien.XLS"), word: false);
        File.WriteAllText(Path.Combine(path, "rapport.asd"), "Contenu AutoRecover factice");
        File.WriteAllText(Path.Combine(path, "cellules.xar"), "Contenu AutoRecover factice");
        File.WriteAllText(Path.Combine(path, "temporaire.tmp"), "Données Acrobat factices");
        var candidates = Scan(path, DocumentKind.Pdf).Candidates.ToDictionary(item => item.Name);
        Check(candidates["ancien.doc"].Format.OutputExtension == ".doc");
        Check(candidates["ancien.XLS"].Format.OutputExtension == ".xls");
        foreach (string name in new[] { "rapport.asd", "cellules.xar", "temporaire.tmp" })
        {
            var item = candidates[name];
            Check(item.Format.Status == RecoveryStatus.Native && !item.Format.CanCopy);
            Throws<InvalidOperationException>(() => new Recovery().Copy(item, path, false, default));
            string copied = new Recovery().Copy(item, path, true, default);
            Check(Path.GetExtension(copied) == Path.GetExtension(name) && HashFile(copied) == HashFile(item.SourcePath));
        }
    }

    private static void Pdf(string path)
    {
        string pdf = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\n";
        File.WriteAllText(Path.Combine(path, "test.tmp"), pdf + "xref\n0 2\n0000000000 65535 f \n0000000009 00000 n \ntrailer\n<< /Size 2 /Root 1 0 R >>\nstartxref\n" + pdf.Length + "\n%%EOF\n");
        var found = Scan(path).Candidates.Single();
        Check(found.Format is { Kind: DocumentKind.Pdf, Status: RecoveryStatus.Recognized, OutputExtension: ".pdf" });

        string initialTable = pdf + "xref\n0 2\n0000000000 65535 f \n0000000009 00000 n \ntrailer\n<< /Size 2 /Root 1 0 R >>\nstartxref\n" + pdf.Length + "\n%%EOF\n";
        string hybrid = initialTable + "xref\n0 0\ntrailer\n<< /Size 2 /Root 1 0 R /Prev " + pdf.Length +
            " >>\nstartxref\n" + initialTable.Length + "\n%%EOF\n";
        File.WriteAllText(Path.Combine(path, "hybride.pdf"), hybrid);
        File.WriteAllText(Path.Combine(path, "sans-remorque.pdf"), pdf + "xref\n0 1\n0000000000 65535 f \nstartxref\n" + pdf.Length + "\n%%EOF\n");
        var variants = Scan(path).Candidates.ToDictionary(item => item.Name, item => item.Format.Status);
        Check(variants["hybride.pdf"] == RecoveryStatus.Recognized && variants["sans-remorque.pdf"] == RecoveryStatus.Suspect);
    }

    private static void Corrupt(string path)
    {
        File.WriteAllText(Path.Combine(path, "faux.dwg"), "AC1032");
        File.WriteAllText(Path.Combine(path, "faux.pdf"), "%PDF-1.7\nstartxref\n1000\n%%EOF");
        File.WriteAllBytes(Path.Combine(path, "tronque.xls"), [0xD0, 0xCF, 17, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);
        var xml = """<?xml version="1.0"?><!DOCTYPE Types [<!ENTITY load SYSTEM "file:///C:/donnees-inexistantes">]><Types>&load;</Types>""";
        WritePackage(path, "xml.docx", "word", "document", "", xml);
        using (var stream = File.Create(Path.Combine(path, "limite.xlsx")))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            for (int i = 0; i < 4097; i++) Add(zip, i + ".xml", "<x/>");
        File.WriteAllText(Path.Combine(path, "hors-sujet"), "aucun document");
        var candidates = Scan(path).Candidates;
        Check(candidates.Count == 5 && candidates.All(item => !item.Format.CanCopy));
        Check(candidates.Single(item => item.Name == "limite.xlsx").Format.Status == RecoveryStatus.Partial);
    }

    private static void WritePackage(string path, string name, string family, string root, string type, string? custom = null)
    {
        string target = family + "/" + root + ".xml";
        using var stream = File.Create(Path.Combine(path, name));
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Add(zip, "[Content_Types].xml", custom ?? $"""
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/{target}" ContentType="{type}"/></Types>
            """);
        Add(zip, "_rels/.rels", $"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Target="{target}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"/></Relationships>
            """);
        var ns = family == "word" ? "wordprocessingml" : "spreadsheetml";
        Add(zip, target, $"""<{root} xmlns="http://schemas.openxmlformats.org/{ns}/2006/main"/>""");
    }

    private static void Add(ZipArchive zip, string name, string text)
    {
        using var output = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        output.Write(text);
    }

    private static void FixtureOle(string path, bool word)
    {
        const uint free = uint.MaxValue, end = uint.MaxValue - 1;
        var data = new byte[512 * 12];
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(data, 0);
        U16(26, 3); U16(28, 0xFFFE); U16(30, 9); U16(32, 6);
        U32(44, 1); U32(48, 1); U32(56, 4096); U32(60, end); U32(68, end);
        for (int i = 76; i < 512; i += 4) U32(i, free);
        U32(76, 0);
        for (int i = 512; i < 1024; i += 4) U32(i, free);
        U32(512, free - 2); U32(516, end);
        for (uint i = 2; i <= 8; i++) U32(512 + (int)i * 4, i + 1);
        U32(548, end);
        Entry(0, "Root Entry", 5, free, 1, end, 0);
        Entry(1, word ? "WordDocument" : "Workbook", 2, word ? 2u : free, free, 2, 4096);
        if (word) Entry(2, "1Table", 2, free, free, 10, 0);
        U16(1536, word ? (ushort)0xA5EC : (ushort)0x0809);
        File.WriteAllBytes(path, data);

        void U16(int offset, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset), value);
        void U32(int offset, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        void Entry(int id, string name, byte type, uint left, uint child, uint first, uint size)
        {
            int offset = 1024 + id * 128;
            var wide = Encoding.Unicode.GetBytes(name + '\0');
            wide.CopyTo(data, offset);
            U16(offset + 64, (ushort)wide.Length);
            data[offset + 66] = type;
            U32(offset + 68, left); U32(offset + 72, free); U32(offset + 76, child);
            U32(offset + 116, first); U32(offset + 120, size);
        }
    }
}
