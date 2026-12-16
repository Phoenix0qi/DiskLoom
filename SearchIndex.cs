using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace DirectoryAtlas
{
    // 同一份解释器用于搜索栏、组合搜索回填和预览。先解析，再逐项匹配，避免每条记录重复拆词。
    internal static class SearchIndex
    {
        internal static readonly Regex Size = new Regex(@"^(?:size:?)?(>=|<=|>|<|=)([0-9]+(?:\.[0-9]+)?)([KMGT]?)(?:i?B)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static readonly string[] Units = { "B","KiB","MiB","GiB","TiB" };
        static readonly char[] SuffixSplit = { ',', '，', ';', '；', ' ', '\t', '\u3000', '、' };
        static readonly char[] GlobChars = { '*','?' };

        internal static IEnumerable<string> Tokens(string query)
        {
            bool quote = false;
            int start = 0;
            for (int i = 0; i < query.Length; i++)
            {
                if (query[i] == '"') quote = !quote;
                if (!quote && Char.IsWhiteSpace(query[i]))
                {
                    if (i > start) yield return query.Substring(start,i-start);
                    start = i+1;
                }
            }
            if (start < query.Length) yield return query.Substring(start);
        }

        internal static bool Excluded(string word) { return word.Length > 1 && (word[0] == '-' || word[0] == '!'); }

        internal static int Mode(string word)
        {
            if (word == "文件:" || word.Equals("file:",StringComparison.OrdinalIgnoreCase)) return 1;
            if (word == "目录:" || word == "文件夹:" || word.Equals("folder:",StringComparison.OrdinalIgnoreCase)) return 2;
            return 0;
        }

        // 只替换操作符的冒号，保留真实文件名（如“第一章：引言”）中的中文标点。
        internal static string Normalize(string word)
        {
            int i = word.IndexOf('：');
            if (i <= 0 || i > 6) return word;
            switch (word.Substring(0,i).ToLowerInvariant())
            {
                case "文件": case "目录": case "文件夹": case "file": case "folder":
                case "类型": case "ext": case "后缀": case "路径": case "path": case "size":
                    return word.Substring(0,i) + ":" + word.Substring(i+1);
            }
            return word;
        }

        internal static string[] Suffixes(string input)
        {
            return input.Split(SuffixSplit,StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.StartsWith("*.",StringComparison.Ordinal) ? s.Substring(2) : s.TrimStart('.'))
                .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static bool TrySize(Match match, out decimal bytes, out int power)
        {
            bytes = 0; power = 0;
            if (!match.Success || !Decimal.TryParse(match.Groups[2].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,out bytes))
                return false;
            power = " KMGT".IndexOf(match.Groups[3].Value.ToUpperInvariant(),StringComparison.Ordinal);
            for (int i=0;i<power;i++) bytes = Math.Min((decimal)Int64.MaxValue+1,bytes)*1024;
            return true;
        }

        internal static int Category(string value)
        {
            if (value=="代码与数据") return 5;
            return value.Length==0 ? -1 : Array.FindIndex(FileTypes.Names, label => label.StartsWith(value,StringComparison.Ordinal));
        }

        // 通配符匹配整个名称或相对路径。只记最后一个 *，不拼接用户提供的正则表达式。
        static bool Glob(string text, string pattern)
        {
            int i=0, j=0, restart=-1, next=0;
            while (i < text.Length)
            {
                if (j < pattern.Length && pattern[j]=='*') { restart=++j; next=i; }
                else if (j < pattern.Length && (pattern[j]=='?' || pattern[j]==text[i] ||
                    Char.ToUpperInvariant(pattern[j])==Char.ToUpperInvariant(text[i]))) { i++; j++; }
                else if (restart >= 0) { j=restart; i=++next; }
                else return false;
            }
            while (j < pattern.Length && pattern[j]=='*') j++;
            return j==pattern.Length;
        }

        static bool AnySuffix(string name,string[] suffixes)
        {
            foreach (var suffix in suffixes) if (name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // 引号保留短语中的空格。带 / 的普通词默认查路径。显式 path: 也能匹配单个目录名。
        static Func<Entry,bool> Predicate(string raw)
        {
            bool quoted = raw[0]=='"';
            string word = raw.Replace("\"","").Replace('\\','/');
            if (!quoted)
            {
                decimal bytes; int power;
                var match = Size.Match(word);
                if (TrySize(match,out bytes,out power))
                {
                    string op = match.Groups[1].Value;
                    return e => !e.Folder && (op == ">" ? e.Size > bytes : op == "<" ? e.Size < bytes : op == ">=" ? e.Size >= bytes : op == "<=" ? e.Size <= bytes : e.Size == bytes);
                }
                int kind = Mode(word);
                if (kind==1) return e => !e.Folder;
                if (kind==2) return e => e.Folder;
                if (word.StartsWith("类型:",StringComparison.Ordinal) && word.Length > 3)
                {
                    if (word=="类型:代码与数据") return e=>!e.Folder && (FileTypes.Of(e)==5 || FileTypes.Of(e)==9);
                    int k = Category(word.Substring(3));
                    return e => !e.Folder && FileTypes.Of(e) == k;
                }
                if (word.StartsWith("ext:",StringComparison.OrdinalIgnoreCase) || word.StartsWith("后缀:",StringComparison.Ordinal))
                {
                    var tails = Suffixes(word.Substring(word.IndexOf(':')+1)).Select(s => "." + s).ToArray();
                    return e => !e.Folder && AnySuffix(e.Name,tails);
                }
                if (word.StartsWith("*.",StringComparison.Ordinal) && word.Length>2 && word.IndexOfAny(GlobChars,1)<0 && word.IndexOf('/')<0)
                {
                    var suffix = word.Substring(1);
                    return e => !e.Folder && e.Name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase);
                }
            }
            bool explicitPath = !quoted && (word.StartsWith("路径:",StringComparison.Ordinal) || word.StartsWith("path:",StringComparison.OrdinalIgnoreCase));
            if (explicitPath) word = word.Substring(word.IndexOf(':')+1);
            bool path = explicitPath || word.IndexOf('/')>=0;
            if (!quoted && word.IndexOfAny(GlobChars)>=0)
                return e => Glob(path ? e.Path : e.Name,word);
            return e => (path ? e.Path : e.Name).IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0;
        }

        static int Scan(Snapshot source, Entry scope, string text, CancellationToken token, List<Entry> hits)
        {
            token.ThrowIfCancellationRequested();
            var terms = new List<Func<Entry,bool>>();
            foreach (var raw in Tokens(text))
            {
                if (raw == "*") continue;
                bool exclude = Excluded(raw);
                var test = Predicate(Normalize(exclude ? raw.Substring(1) : raw));
                if (exclude) terms.Add(e => !test(e)); else terms.Add(test);
            }
            int count=0, checks=0;
            foreach (var e in source.Index.Values)
            {
                if ((checks++ & 2047)==0) token.ThrowIfCancellationRequested();
                if (e == scope || e.Parent == null || scope != source.Root && !e.IsUnder(scope)) continue;
                bool ok=true;
                foreach (var term in terms) if (!term(e)) {ok=false;break;}
                if (!ok) continue;
                if (hits != null) hits.Add(e);
                count++;
            }
            token.ThrowIfCancellationRequested();
            return count;
        }

        internal static int Count(Snapshot source, Entry scope, string text, CancellationToken token)
        {
            return Scan(source,scope,text,token,null);
        }

        internal static List<Entry> Find(Snapshot source, Entry scope, string text, SortField sort, bool descending, CancellationToken token)
        {
            var hits = new List<Entry>();
            Scan(source,scope,text,token,hits);
            int checks = 0;
            var language = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
            try {
                hits.Sort((a,b) => {
                    if ((checks++ & 4095)==0) token.ThrowIfCancellationRequested();
                    int order;
                    if (sort == SortField.Name) order = language.Compare(a.Name,b.Name,CompareOptions.IgnoreCase);
                    else if (sort == SortField.Kind) order = language.Compare(a.Parent.Path,b.Parent.Path,CompareOptions.IgnoreCase);
                    else order = a.Size.CompareTo(b.Size);
                    return order == 0 ? String.CompareOrdinal(a.Path,b.Path) : descending ? -order : order;
                });
            } catch (InvalidOperationException) { token.ThrowIfCancellationRequested(); throw; }
            token.ThrowIfCancellationRequested();
            return hits;
        }
    }
}
