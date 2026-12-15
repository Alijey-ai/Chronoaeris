using System.Text.RegularExpressions;

namespace RecoverDesk.Core;

// Opt-in by sentence form. Ordinary names, explicit filters and regular expressions are never rewritten.
public static class NaturalSearch
{
    private static readonly string[] Months=["january|janvier","february|fevrier","march|mars","april|avril",
        "may|mai","june|juin","july|juillet","august|aout","september|septembre","october|octobre","november|novembre","december|decembre"];
    public static string? Interpret(string raw,DateTime today)
    {
        if(raw.Length is <5 or >500 || raw.IndexOfAny([':', '*','?','"','\\','/'])>=0) return null;
        var text=SearchQuery.Fold(raw.Trim().TrimEnd('.'));
        if(text.Contains('.') || !Regex.IsMatch(text,@"^(find|show|retrouve|affiche|cherche|trouve|recherche)\s")) return null;
        List<string> filters=[];
        today=today.Date;
        void Range(DateTime start,DateTime end) { filters.Add($"after:{start:yyyy-MM-dd} before:{end:yyyy-MM-dd}"); }
        bool Take(string pattern)
        {
            string changed=Regex.Replace(text,@"\b(?:"+pattern+@")\b"," ");
            bool found=changed!=text;
            text=changed;
            return found;
        }
        if(Take("deleted|supprimees?|supprimes?|effaces?")) filters.Add("scope:deleted");
        else if(Take("anciennes versions|older versions|old versions|previous versions|versions precedentes")) filters.Add("scope:versions");
        if(Take("autocad|dessins? cao")) filters.Add("ext:dwg,dxf");
        else if(Take("excel|spreadsheets?|classeurs?")) filters.Add("ext:xlsx,xlsm,xls");
        else if(Take("pdf|pdfs")) filters.Add("ext:pdf");
        else if(Take("word")) filters.Add("ext:doc,docx,docm");
        else if(Take("documents?")) filters.Add("type:document");
        else if(Take("images?|photos?")) filters.Add("type:image");
        else if(Take("dwg|dxf")) filters.Add(SearchQuery.Fold(raw).Contains("dwg")?"ext:dwg":"ext:dxf");
        if(Take("hidden|masquees?|masques?|caches?|cachees?")) filters.Add("hidden:true");
        var size=Regex.Match(text,@"\b(larger than|bigger than|smaller than|plus de|moins de|depassant)\s+(\d+)\s*([kmg])[bo]\b");
        if(size.Success)
        {
            string op=size.Groups[1].Value is "moins de" or "smaller than"?"<":">";
            filters.Add($"size:{op}{size.Groups[2]}{size.Groups[3]}b");
            text=text.Replace(size.Value," ");
        }
        if(Take("yesterday|hier")) filters.Add($"date:{today.AddDays(-1):yyyy-MM-dd}");
        else if(Take("today|aujourd.hui")) filters.Add($"date:{today:yyyy-MM-dd}");
        else if(Take("last month|mois dernier"))
        {
            var month=new DateTime(today.Year,today.Month,1);
            Range(month.AddMonths(-1),month.AddDays(-1));
        }
        else if(Take("last week|semaine derniere"))
        {
            var monday=today.AddDays(-((int)today.DayOfWeek+6)%7);
            Range(monday.AddDays(-7),monday.AddDays(-1));
        }
        else for(int i=0;i<12;i++)
        {
            var date=Regex.Match(text,@"\b(?:"+Months[i]+@")\b(?:\s+((?:19|20)\d\d))?");
            if(!date.Success) continue;
            int year=date.Groups[1].Success?int.Parse(date.Groups[1].Value):today.Year-(i+1>today.Month?1:0);
            var start=new DateTime(year,i+1,1);
            Range(start,start.AddMonths(1).AddDays(-1));
            text=text.Replace(date.Value," ");
            break;
        }
        if(filters.Count==0) return null;
        Take("find|show|retrouve|affiche|cherche|trouve|recherche|me|mes|mon|ma|les|le|la|l|des|de|du|en|dans|the|of|my|from|in|last|projet|project|fichiers?|files?|drawings?|dessins?|plans?|documents?|modified|modifiees?|modifies?");
        string rest=Regex.Replace(text.Replace('’',' ').Replace('\'',' '),@"\s+"," ").Trim();
        if(rest.Length!=0) filters.Add(rest);
        return string.Join(' ',filters);
    }
}
