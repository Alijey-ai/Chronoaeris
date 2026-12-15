using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace RecoverDesk.Core;

public static class DocumentText
{
    private const int MaxText = 256 * 1024;
    public static string? Read(SearchItem file, CancellationToken token)
    {
        if (file.Folder || file.Size is <= 0 or > 8388608) return null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!SearchAccess.Readable(file)) return null;
            using var stream = LocalPaths.OpenStable(file.Path);
            if (stream.Length != file.Size) return null;
            var output = new StringBuilder();
            var clock = Stopwatch.StartNew();
            void Check()
            {
                token.ThrowIfCancellationRequested();
                if (clock.ElapsedMilliseconds > 1500) throw new InvalidDataException();
            }
            switch (file.Extension)
            {
                case "txt": case "csv": case "md": case "xml": case "json": case "log":
                case "html": case "htm": case "ini": case "cs": case "sql": case "yaml": case "yml":
                    using (var text = new StreamReader(stream, new UTF8Encoding(false,true),true))
                    {
                        var buffer = new char[(int)Math.Min(MaxText,file.Size)];
                        return new string(buffer,0,text.ReadBlock(buffer,0,buffer.Length));
                    }
                case "docx": case "docm": case "xlsx": case "xlsm": case "pptx":
                    if (!FormatInspector.BoundCentralDirectory(stream)) return null;
                    stream.Position=0;
                    using (var zip = new ZipArchive(stream,ZipArchiveMode.Read))
                    {
                        if (zip.Entries.Count > 1024) return null;
                        long total = 0;
                        foreach (var entry in zip.Entries)
                        {
                            Check();
                            string part = entry.FullName;
                            if (!(part is "word/document.xml" or "xl/sharedStrings.xml" ||
                                part.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && part.EndsWith(".xml") ||
                                part.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && part.EndsWith(".xml"))) continue;
                            if ((total += entry.Length) > 4 * 1024 * 1024) return null;
                            using var section = entry.Open();
                            using var xml = XmlReader.Create(section,new XmlReaderSettings {
                                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4194304 });
                            while (xml.Read())
                            {
                                Check();
                                if (xml.Depth > 64) return null;
                                if (xml.NodeType == XmlNodeType.Text) output.Append(xml.Value.AsSpan(0,Math.Min(xml.Value.Length,MaxText-output.Length))).Append(' ');
                                if (output.Length >= MaxText) return output.ToString();
                            }
                        }
                    }
                    break;
                case "pdf":
                    var raw = new byte[stream.Length];
                    stream.ReadExactly(raw);
                    if (!raw.AsSpan().StartsWith("%PDF-"u8)) return null;
                    int start = 0, budget = 4194304;
                    for (int i=0; i<80 && budget>0; i++)
                    {
                        Check();
                        int next = raw.AsSpan(start).IndexOf("stream"u8);
                        if (next < 0) break;
                        int begin = start+next+6;
                        if (begin<raw.Length && raw[begin]==13) begin++;
                        if (begin<raw.Length && raw[begin]==10) begin++;
                        int size = raw.AsSpan(begin).IndexOf("endstream"u8);
                        if (size < 0) break;
                        var header = raw.AsSpan(start+Math.Max(0,next-512),Math.Min(next,512));
                        start = begin+size+9;
                        if (header.IndexOf("/Image"u8)>=0) continue;
                        using var segment = new MemoryStream(raw,begin,size,false);
                        using Stream body = header.IndexOf("/FlateDecode"u8)>=0 ?
                            new ZLibStream(segment,CompressionMode.Decompress) : segment;
                        var buffer = new byte[Math.Min(budget,524288)];
                        int count = body.ReadAtLeast(buffer,buffer.Length,false);
                        budget -= count;
                        var page = Encoding.Latin1.GetString(buffer,0,count);
                        if (!page.Contains("BT")) continue;
                        foreach (Match literal in Regex.Matches(page,@"\(([^()]{1,4096})\)",RegexOptions.None,TimeSpan.FromMilliseconds(40)))
                        {
                            Check();
                            output.Append(literal.Groups[1].Value).Append(' ');
                            if (output.Length>=MaxText) return output.ToString();
                        }
                    }
                    break;
            }
            return output.Length == 0 ? null : output.ToString();
        }
        catch (Exception e) when (LocalPaths.IsIo(e) || e is InvalidDataException or XmlException or
            ArgumentException or RegexMatchTimeoutException or OverflowException) { return null; }
    }
}
