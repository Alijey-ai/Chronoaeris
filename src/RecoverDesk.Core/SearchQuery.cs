using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RecoverDesk.Core;

public sealed record SearchItem(string Path, long Size, DateTime Modified, DateTime Created, FileAttributes Attributes)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public bool Folder => (Attributes & FileAttributes.Directory) != 0;
    public string Extension => Folder ? "" : System.IO.Path.GetExtension(Name).TrimStart('.').ToLowerInvariant();
    public string Kind => Folder ? "folder" : Extension switch
    {
        "jpg" or "jpeg" or "png" or "webp" or "gif" or "svg" or "bmp" or "heic" or "tif" or "tiff" or "raw" => "image",
        "mp4" or "webm" or "avi" or "mkv" or "mov" or "wmv" or "m4v" => "video",
        "mp3" or "aac" or "ogg" or "wav" or "flac" or "m4a" => "audio",
        "zip" or "rar" or "7z" or "tar" or "gz" or "bz2" or "xz" => "archive",
        "exe" or "dll" or "msi" or "com" or "bat" or "cmd" or "ps1" => "program",
        "dwg" or "dxf" or "sv$" or "rvt" or "dwt" or "bak" => "cad",
        "doc" or "docx" or "xls" or "xlsx" or "xlsm" or "pdf" or "txt" or "csv" or "pptx" or "odt" or "rtf" => "document",
        _ => "other"
    };
    public DateTime LocalTime => Modified.ToLocalTime();
}

public sealed partial class SearchQuery
{
    private readonly List<Func<SearchItem,bool>> _filters = [];
    private readonly List<Func<string,bool>> _names = [];
    private readonly List<string> _contents = [];
    internal byte[] Needle { get; private set; } = [];
    public string Scope {get;private set;}="";
    private bool _dates;
    public bool NeedsText => _contents.Count != 0;

    public static string Fold(string text)
    {
        if (System.Text.Ascii.IsValid(text)) return text.ToLowerInvariant();
        var result = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(char.ToLowerInvariant(c));
        return result.ToString();
    }

    public SearchQuery(string query, bool fuzzy = false, bool regex = false)
    {
        if (query.Length > 512) throw new FormatException("512 caractères maximum");
        if (query.Length==0 && !regex) return;
        if (regex) { AddRegex(query); return; }
        foreach (Match part in Tokens().Matches(query))
        {
            string raw = part.Value.Replace("\"", "");
            if (raw.Length == 0) continue;
            int colon = raw.IndexOf(':');
            string key = colon < 0 ? "" : raw[..colon].ToLowerInvariant();
            string value = Fold(raw[(colon + 1)..]);
            switch (key)
            {
                case "scope":
                    if(value is not ("deleted" or "versions")) throw new FormatException("scope:deleted | scope:versions");
                    Scope=value; break;
                case "ext":
                    var extensions=value.Split(',').Select(v=>v.TrimStart('.')).ToHashSet();
                    _filters.Add(f => !f.Folder && extensions.Contains(f.Extension)); break;
                case "type": _filters.Add(f => f.Kind == value); break;
                case "system":
                    bool system=bool.Parse(value);
                    _filters.Add(f=>f.Attributes.HasFlag(FileAttributes.System)==system); break;
                case "extensionless":
                    bool bare=bool.Parse(value);
                    _filters.Add(f=>!f.Folder && (f.Extension.Length==0)==bare); break;
                case "hidden":
                    bool hidden = bool.Parse(value);
                    _filters.Add(f => f.Attributes.HasFlag(FileAttributes.Hidden) == hidden); break;
                case "path": _filters.Add(f => Fold(f.Path).Contains(value)); break;
                case "content":
                    if (value.Length == 0) throw new FormatException("content:…");
                    _contents.Add(value); break;
                case "size":
                    var m = Regex.Match(value, @"^(>=|<=|>|<|=)?(\d+)(kb|mb|gb|b)?$");
                    if (!m.Success) throw new FormatException("size:>100MB");
                    long size = checked(long.Parse(m.Groups[2].Value) * (m.Groups[3].Value switch
                        { "kb" => 1024L, "mb" => 1048576L, "gb" => 1073741824L, _ => 1L }));
                    _filters.Add(f => !f.Folder && (m.Groups[1].Value switch {
                        ">" => f.Size > size, ">=" => f.Size >= size, "<" => f.Size < size,
                        "<=" => f.Size <= size, _ => f.Size == size }));
                    break;
                case "after": case "before": case "date":
                    _dates=true;
                    var date = DateTime.ParseExact(value,"yyyy-MM-dd", CultureInfo.InvariantCulture);
                    _filters.Add(f => key == "after" ? f.LocalTime.Date >= date :
                        key == "before" ? f.LocalTime.Date <= date : f.LocalTime.Date == date);
                    break;
                case "re": AddRegex(raw[(colon + 1)..]); break;
                default:
                    string term = Fold(raw);
                    if (term.Contains('\\') || term.Contains('/'))
                        _filters.Add(f => Fold(f.Path).Contains(term.Replace('/','\\')));
                    else if (term.Contains('*') || term.Contains('?'))
                        AddRegex("^" + Regex.Escape(term).Replace("\\*", ".*").Replace("\\?", ".") + "$");
                    else if ((fuzzy || term.StartsWith('~')) && term.TrimStart('~').Length > 2)
                    {
                        string needle=term.TrimStart('~');
                        _names.Add(n => Near(n, needle));
                    }
                    else
                    {
                        var bytes = Encoding.UTF8.GetBytes(term);
                        if (bytes.Length > Needle.Length) Needle = bytes;
                        _names.Add(n => n.Contains(term, StringComparison.Ordinal));
                    }
                    break;
            }
        }
    }

    [GeneratedRegex(@"(?:[^\s""]+|""[^""]*"")+")]
    private static partial Regex Tokens();

    private void AddRegex(string pattern)
    {
        var compiled = new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase |
            RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(30));
        _names.Add(compiled.IsMatch);
    }

    // One edit, including an adjacent swap, anywhere in the name.
    private static bool Near(string name, string term)
    {
        if (name.Contains(term)) return true;
        // One edit (including a transposition) must leave one of these separated ends intact.
        int edge=(term.Length-1)/2;
        if (edge>=2 && !name.AsSpan().Contains(term.AsSpan(0,edge),StringComparison.Ordinal) &&
            !name.AsSpan().Contains(term.AsSpan(term.Length-edge),StringComparison.Ordinal)) return false;
        for (int i = 0; i <= name.Length - term.Length + 1; i++)
        {
            var span = name.AsSpan(i);
            int j = span.CommonPrefixLength(term);
            if (j >= term.Length - 1 || span[j..].StartsWith(term.AsSpan(j+1))) return true;
            if (span.Length > j && (span[(j+1)..].StartsWith(term.AsSpan(j+1)) ||
                span[(j+1)..].StartsWith(term.AsSpan(j)))) return true;
            if (span.Length > j+1 && span[j] == term[j+1] && span[j+1] == term[j] &&
                span[(j+2)..].StartsWith(term.AsSpan(j+2))) return true;
        }
        return false;
    }

    public bool MatchesRecord(Evidence item)
    {
        if(_dates && (item.When==null || (Scope=="deleted" && item.Source.StartsWith("MFT")))) return false;
        if(Scope=="deleted" && !(item.Source.Contains("DELETE") || item.Source is "Corbeille" or "Recycle Bin")) return false;
        if(Scope=="versions" && !(item.Backup!=null || item.Source is "History / VSS" or "File History" || FormatInspector.IsBackupName(item.Name))) return false;
        if(!NameMatches(Fold(item.Name)) && (item.PreviousName==null || !NameMatches(Fold(item.PreviousName)))) return false;
        var path=Path.Combine(Path.GetDirectoryName(item.Path)??"",item.Name);
        return Accept(new(path,item.Length,item.When??DateTime.MinValue,item.When??DateTime.MinValue,item.Current?.Attributes??0));
    }

    // The page reader already matched the longest literal on UTF-8 bytes.
    internal bool NeedsNameDecode => _names.Count > (Needle.Length==0 ? 0 : 1);
    internal bool NameMatches(string folded) => _names.TrueForAll(test => test(folded));
    internal bool Accept(SearchItem item) => _filters.TrueForAll(test => test(item));
    internal bool ContentMatches(string text)
    {
        var folded = Fold(text);
        return _contents.TrueForAll(term => folded.Contains(term));
    }
}
