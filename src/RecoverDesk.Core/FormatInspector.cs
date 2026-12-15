using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace RecoverDesk.Core;

public sealed partial class FormatInspector
{
    private static readonly byte[] Compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly HashSet<string> DwgCodes = new(StringComparer.Ordinal)
    { "AC1002", "AC1003", "AC1004", "AC1006", "AC1009", "AC1012", "AC1014",
      "AC1015", "AC1018", "AC1021", "AC1024", "AC1027", "AC1032" };
    private static readonly HashSet<string> Temporary = new(StringComparer.OrdinalIgnoreCase)
    { ".bak", ".sv$", ".asd", ".wbk", ".tmp", ".temp", ".xar", ".xlk", ".autosave", ".recovery", ".save" };

    public static bool IsBackupName(string path) =>
        Temporary.Contains(Path.GetExtension(path)) ||
        Path.GetFileNameWithoutExtension(path).EndsWith("_recover", StringComparison.OrdinalIgnoreCase);

    public static DocumentKind ExpectedKind(string extension) => extension.ToLowerInvariant() switch
    {
        ".dwg" or ".sv$" => DocumentKind.AutoCad,
        ".xlsx" or ".xls" or ".xlsm" or ".xlk" or ".xar" or ".xlsb" => DocumentKind.Excel,
        ".doc" or ".docx" or ".asd" or ".wbk" or ".docm" => DocumentKind.Word,
        ".pdf" => DocumentKind.Pdf,
        _ => DocumentKind.Unknown
    };

    public Classification? Inspect(Stream stream, string name, ScanRoot root)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (Path.GetFileName(name).StartsWith("~$", StringComparison.Ordinal)) return null;
        var expected = ExpectedKind(extension);
        Span<byte> head = stackalloc byte[1024];
        stream.Position = 0;
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var data = head[..read];

        if (extension is ".asd" or ".xar")
            return read == 0 ? Suspect(expected) : Native(expected);

        int pdfOffset = data.IndexOf("%PDF-"u8);
        if (pdfOffset >= 0) return InspectPdf(stream, data[pdfOffset..]);
        if (data.Length >= 6 && data.StartsWith("AC10"u8))
        {
            string signature = Encoding.ASCII.GetString(data[..6]);
            return DwgCodes.Contains(signature) && read >= 128 && data[6..].IndexOfAnyExcept((byte)0) >= 0
                ? new(DocumentKind.AutoCad, RecoveryStatus.Partial, ".dwg",
                    "En-tête DWG identifiable. Ouvrez ensuite la copie dans AutoCAD avec RECUPERER si nécessaire.")
                : Suspect(DocumentKind.AutoCad);
        }

        if (data.StartsWith(Compound))
        {
            try
            {
                var kind = CompoundInspector.Identify(stream);
                return kind switch
                {
                    DocumentKind.Word => new(kind, RecoveryStatus.Partial, ".doc", "Structure OLE et flux Word identifiés."),
                    DocumentKind.Excel => new(kind, RecoveryStatus.Partial, ".xls", "Structure OLE et flux Excel identifiés."),
                    _ when expected is DocumentKind.Word or DocumentKind.Excel => Native(expected),
                    _ => null
                };
            }
            catch (InvalidDataException) { return Suspect(expected); }
            catch (EndOfStreamException) { return Suspect(expected); }
        }

        if (data.StartsWith("PK\u0003\u0004"u8))
        {
            var context = expected != DocumentKind.Unknown ? expected : root.RecoveryContext;
            try { return InspectOfficePackage(stream, context) ?? (expected == DocumentKind.Unknown ? null : Suspect(expected)); }
            catch (Exception error) when (error is InvalidDataException or XmlException or EndOfStreamException)
            {
                return context is DocumentKind.Word or DocumentKind.Excel ? Suspect(context) : null;
            }
        }

        if (extension is ".wbk" or ".xlk" or ".xlsb" &&
            read > 0 && root.RecoveryContext == expected) return Native(expected);
        if (expected != DocumentKind.Unknown) return Suspect(expected);
        if (read > 0 && root.IsRecoveryFolder && root.RecoveryContext != DocumentKind.Unknown && IsBackupName(name))
            return Native(root.RecoveryContext);
        return extension == ".bak" && root.RecoveryContext == DocumentKind.AutoCad ? Suspect(DocumentKind.AutoCad) : null;
    }

    private static Classification InspectPdf(Stream stream, ReadOnlySpan<byte> header)
    {
        var kind = DocumentKind.Pdf;
        if (header.Length < 9 || header[5] is not ((byte)'1' or (byte)'2') || header[6] != '.' ||
            header[7] is < (byte)'0' or > (byte)'9' || header[8] is not ((byte)'\r' or (byte)'\n'))
            return Suspect(kind);
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            int size = (int)Math.Min(8192, stream.Length);
            stream.Position = stream.Length - size;
            stream.ReadExactly(buffer.AsSpan(0, size));
            string tail = Encoding.Latin1.GetString(buffer, 0, size);
            int marker = tail.LastIndexOf("startxref", StringComparison.Ordinal);
            if (marker < 0) return Suspect(kind);
            var match = PdfEnd().Match(tail[marker..]);
            if (!match.Success || !long.TryParse(match.Groups[1].Value, out long offset) ||
                offset < 9 || offset >= stream.Length - size + marker)
                return Suspect(kind);

            int trailerIndex = tail.LastIndexOf("trailer", marker, StringComparison.Ordinal);
            string trailer = trailerIndex >= 0 ? tail[trailerIndex..marker] : "";
            long boundary = stream.Length - size + marker;
            bool hasTrailer = PdfTrailer().IsMatch(trailer) && PdfSize().IsMatch(trailer) && PdfTrailerLink().IsMatch(trailer);
            return WellFormedXref(offset, hasTrailer, true)
                ? new(kind, RecoveryStatus.Recognized, ".pdf", "En-tête, fin de fichier et renvoi PDF identifiés.")
                : Suspect(kind);

            bool WellFormedXref(long at, bool trailerAvailable, bool followHybrid)
            {
                if (at < 9 || at >= boundary) return false;
                stream.Position = at;
                int bytes = stream.ReadAtLeast(buffer.AsSpan(0, 2048), 2048, throwOnEndOfStream: false);
                string xref = Encoding.Latin1.GetString(buffer, 0, bytes);
                if (PdfTable().IsMatch(xref) && trailerAvailable) return true;
                if (PdfObject().IsMatch(xref))
                {
                    string dictionary = xref.Split("stream", 2)[0];
                    return PdfXrefType().IsMatch(dictionary) && PdfSize().IsMatch(dictionary) &&
                        PdfXrefWidths().IsMatch(dictionary);
                }
                if (!followHybrid || !trailerAvailable || !PdfEmptyTable().IsMatch(xref)) return false;
                foreach (Match link in PdfHybridLinks().Matches(trailer))
                    if (long.TryParse(link.Groups[1].Value, out long linked) && linked != at &&
                        WellFormedXref(linked, trailerAvailable, false)) return true;
                return false;
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static Classification? InspectOfficePackage(Stream stream, DocumentKind expected)
    {
        if (!BoundCentralDirectory(stream))
            return expected is DocumentKind.Word or DocumentKind.Excel
                ? new(expected, RecoveryStatus.Partial, null, "Le répertoire ZIP dépasse les limites d’inspection ou est incomplet.") : null;
        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: Encoding.UTF8);
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
            if (entry.FullName.Length>1024 || entry.FullName.StartsWith('/') || entry.FullName.Contains('\\') || entry.FullName.Split('/').Contains("..") || !entries.TryAdd(entry.FullName, entry)) throw new InvalidDataException("Nom de partie en double.");
        if (!entries.TryGetValue("[Content_Types].xml", out var types) ||
            !entries.TryGetValue("_rels/.rels", out var rootRels))
            return null;
        if (types.Length is < 1 or > 524288 || rootRels.Length is < 1 or > 131072)
            throw new InvalidDataException("Métadonnées ZIP hors limites.");

        const string typeNs = "http://schemas.openxmlformats.org/package/2006/content-types";
        const string relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string officeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
        var target = ReadSingleAttribute(rootRels, relNs, "Relationships", "Relationship", "Type",
            value => value == officeRel || value == "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument",
            "Target", ignoreExternal: true)?.TrimStart('/');
        if (target is null || !entries.TryGetValue(target, out var mainPart)) return null;
        string? contentType = ReadSingleAttribute(types, typeNs, "Types", "Override", "PartName",
            value => value == "/" + target, "ContentType");
        var format = contentType switch
        {
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml" => (DocumentKind.Word, ".docx", "document"),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml" => (DocumentKind.Excel, ".xlsx", "workbook"),
            "application/vnd.ms-excel.sheet.macroEnabled.main+xml" => (DocumentKind.Excel, ".xlsm", "workbook"),
            "application/vnd.ms-excel.sheet.binary.macroEnabled.main" or "application/vnd.ms-excel.sheet.binary.macroEnabled.main+xml"
                => (DocumentKind.Excel, "", ""),
            "application/vnd.ms-word.document.macroEnabled.main+xml" => (DocumentKind.Word, "", ""),
            _ => (DocumentKind.Unknown, "", "")
        };
        if (format.Item1 == DocumentKind.Unknown) return null;
        if (format.Item2.Length == 0) return Native(format.Item1);
        if (mainPart.Length <= 0 || mainPart.CompressedLength <= 0) return Suspect(format.Item1);

        using var main = OpenXml(mainPart, 131072);
        main.MoveToContent();
        string family = format.Item1 == DocumentKind.Word ? "wordprocessingml" : "spreadsheetml";
        if (main.LocalName != format.Item3 ||
            (main.NamespaceURI != $"http://schemas.openxmlformats.org/{family}/2006/main" &&
             main.NamespaceURI != $"http://purl.oclc.org/ooxml/{family}/main"))
            return Suspect(format.Item1);
        return new(format.Item1, RecoveryStatus.Recognized, format.Item2,
            "Paquet Office, relation principale et racine XML identifiés.");
    }

    private static string? ReadSingleAttribute(ZipArchiveEntry entry, string ns, string root, string child,
        string selector, Predicate<string?> matches, string attribute, bool ignoreExternal = false)
    {
        using var reader = OpenXml(entry, 524288);
        reader.MoveToContent();
        if (reader.LocalName != root || reader.NamespaceURI != ns) throw new InvalidDataException("Métadonnées Office invalides.");
        string? found = null;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1 || reader.LocalName != child ||
                reader.NamespaceURI != ns || !matches(reader.GetAttribute(selector))) continue;
            if (found is not null || (ignoreExternal && reader.GetAttribute("TargetMode") == "External"))
                throw new InvalidDataException("Relation Office ambiguë.");
            found = reader.GetAttribute(attribute) ?? throw new InvalidDataException("Métadonnées Office incomplètes.");
        }
        return found;
    }

    private static XmlReader OpenXml(ZipArchiveEntry entry, int chars) =>
        XmlReader.Create(entry.Open(), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = chars,
            CloseInput = true, IgnoreComments = true, IgnoreProcessingInstructions = true
        });

    internal static bool BoundCentralDirectory(Stream stream)
    {
        const int maxDirectoryBytes = 4 * 1024 * 1024;
        var tail = ArrayPool<byte>.Shared.Rent(65557);
        try
        {
            int length = (int)Math.Min(65557, stream.Length);
            stream.Position = stream.Length - length;
            stream.ReadExactly(tail.AsSpan(0, length));
            var data = tail.AsSpan(0, length);
            for (int i = length - 22; i >= 0; i--)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) != 0x06054B50 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(data[(i + 20)..]) != length - i - 22) continue;
                var end = data[i..];
                int entries = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
                return BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) == 0 &&
                    BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) == entries &&
                    entries is > 0 and <= 4096 && size >= entries * 46 && size <= maxDirectoryBytes &&
                    (long)offset + size == stream.Length - length + i;
            }
            return false;
        }
        finally { ArrayPool<byte>.Shared.Return(tail); }
    }

    public static Classification Suspect(DocumentKind kind, string detail = "Le contenu est incomplet, incompatible ou indisponible.") =>
        new(kind, RecoveryStatus.Suspect, null, detail);

    public static Classification Native(DocumentKind kind) =>
        new(kind, RecoveryStatus.Native, null, "Cette sauvegarde nécessite l’application d’origine.");

    [GeneratedRegex(@"\Astartxref[\x00\t\r\n\f ]+(\d{1,19})[\x00\t\r\n\f ]+%%EOF[\x00\t\r\n\f ]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PdfEnd();
    [GeneratedRegex(@"\Axref[\r\n \t]+\d{1,10}[ \t]+\d{1,10}[\r\n \t]+\d{10}[ \t]+\d{5}[ \t]+[nf](?=[ \t\r\n])", RegexOptions.CultureInvariant)]
    private static partial Regex PdfTable();
    [GeneratedRegex(@"\A\d{1,10}[ \t]+\d{1,5}[ \t]+obj\s*<<", RegexOptions.CultureInvariant)]
    private static partial Regex PdfObject();
    [GeneratedRegex(@"/Type\s*/XRef(?=[\s/><\[\]()])", RegexOptions.CultureInvariant)]
    private static partial Regex PdfXrefType();
    [GeneratedRegex(@"\Axref\s+0[ \t]+0\s+trailer\s*<<", RegexOptions.CultureInvariant)]
    private static partial Regex PdfEmptyTable();
    [GeneratedRegex(@"\Atrailer\s*<<", RegexOptions.CultureInvariant)]
    private static partial Regex PdfTrailer();
    [GeneratedRegex(@"/Size\s+\d{1,19}(?=[\s/>])", RegexOptions.CultureInvariant)]
    private static partial Regex PdfSize();
    [GeneratedRegex(@"/(Root\s+\d{1,10}\s+\d{1,5}\s+R|Prev\s+\d{1,19})(?=[\s/>])", RegexOptions.CultureInvariant)]
    private static partial Regex PdfTrailerLink();
    [GeneratedRegex(@"/(?>XRefStm|Prev)\s+(\d{1,19})(?=[\s/>])", RegexOptions.CultureInvariant)]
    private static partial Regex PdfHybridLinks();
    [GeneratedRegex(@"/W\s*\[\s*\d{1,2}\s+\d{1,2}\s+\d{1,2}\s*\]", RegexOptions.CultureInvariant)]
    private static partial Regex PdfXrefWidths();
}
