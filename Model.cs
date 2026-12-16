using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    internal sealed class Entry
    {
        public string Name, Path;
        public Entry Parent;
        public bool Folder, Defined, Exact;
        internal byte CategoryTag, ContextFlags;
        internal long WriteStamp, CreationStamp;
        // File rows dominate real snapshots. Allocate folder state only for directories.
        sealed class Branch
        {
            public bool? ListedComplete;
            public long? Declared;
            public long Remainder;
            public int DirCount, FileCount;
            public long[] TypeBytes;
            public List<Entry> Children, Ordered, Leading;
            public Func<Entry,List<Entry>> Project;
        }
        readonly Branch branch;
        public long Size;
        int siblingOrder;
        public long? Declared { get { return Folder ? branch.Declared : Size; } set { if (Folder) branch.Declared=value; else if(value.HasValue) Size=value.Value; } }
        public bool? ListedComplete { get { return Folder ? branch.ListedComplete : null; } set { if(Folder) branch.ListedComplete=value; } }
        public long Remainder { get { return Folder ? branch.Remainder : 0; } set { branch.Remainder=value; } }
        public int DirCount { get { return Folder ? branch.DirCount : 0; } set { branch.DirCount=value; } }
        public int FileCount { get { return Folder ? branch.FileCount : 0; } set { branch.FileCount=value; } }
        public long[] TypeBytes { get { return Folder ? branch.TypeBytes : null; } set { branch.TypeBytes=value; } }
        public List<Entry> Children
        {
            get {
                if (branch==null) return null;
                if (branch.Children==null) {
                    branch.Children=branch.Project==null ? new List<Entry>() : branch.Project(this);
                    branch.Project=null;
                }
                return branch.Children;
            }
        }
        internal void OnExpand(Func<Entry,List<Entry>> load) { branch.Project=load; }
        public string Kind
        {
            get {
                if (Folder) return FileTypes.FolderKind(this);
                int dot=Name.LastIndexOf('.');
                return dot>0 && dot+1<Name.Length ? Name.Substring(dot+1).ToUpperInvariant()+" 文件" : "无扩展名文件";
            }
        }

        public Entry(string path, string name, Entry parent, bool folder)
        {
            Name = name; Path = path; Parent = parent; Folder = folder;
            if (folder) branch=new Branch();
        }

        static int Rank(Entry a,Entry b)
        {
            int c=b.Size.CompareTo(a.Size);
            if (c==0) c=b.Folder.CompareTo(a.Folder);
            if (c==0) c=StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
            return c==0 ? String.CompareOrdinal(a.Name,b.Name) : c;
        }
        // Details and breadcrumbs only need a small prefix. Bound the extra memory even for a
        // folder holding millions of files. Use the same tie-breaks as the full sorted list.
        internal IEnumerable<Entry> Top(int count,bool foldersOnly=false)
        {
            if(count<=0 || !Folder)return Enumerable.Empty<Entry>();
            if(Children.Count<=2048 || branch.Ordered!=null)
                return (foldersOnly?Ordered.Where(x=>x.Folder):Ordered).Take(count);
            if(!foldersOnly && count<=10 && branch.Leading!=null)return branch.Leading.Take(count);
            int limit=foldersOnly?count:Math.Max(10,count);
            var prefix=new List<Entry>(limit+1);
            foreach(var child in Children) {
                if(foldersOnly && !child.Folder)continue;
                if(prefix.Count==limit && Rank(child,prefix[limit-1])>=0)continue;
                int lo=0,hi=prefix.Count;
                while(lo<hi) {
                    int mid=lo+(hi-lo)/2;
                    if(Rank(prefix[mid],child)<0)lo=mid+1;else hi=mid;
                }
                prefix.Insert(lo,child);
                if(prefix.Count>limit)prefix.RemoveAt(limit);
            }
            if(!foldersOnly && limit==10)branch.Leading=prefix;
            return prefix.Take(count);
        }
        internal int TintRank
        {
            get {
                if(Parent==null || Parent.Children.Count<=2048)return SiblingOrder;
                int index=0;
                foreach(var entry in Parent.Top(10)) {
                    if(entry==this)return index;
                    index++;
                }
                return Name.GetHashCode()&0x7fffffff;
            }
        }
        void SortChildren()
        {
            if (branch.Ordered!=null) return;
            var list = new List<Entry>(Children);
            list.Sort(Rank);
            for (int i=0;i<list.Count;i++) if(list[i].Parent==this) list[i].siblingOrder=i;
            branch.Ordered=list;
        }
        public IList<Entry> Ordered { get { SortChildren(); return branch.Ordered; } }
        public void ResetOrder() { branch.Ordered = branch.Leading = null; ContextFlags = 0; }
        public int Depth { get { int d = 0; for (var p = Parent; p != null; p = p.Parent) d++; return d; } }
        public bool IsUnder(Entry ancestor) { for (var p = this; p != null; p = p.Parent) if (p == ancestor) return true; return false; }
        public int SiblingOrder { get { if (Parent != null) Parent.SortChildren(); return siblingOrder; } }

        public string SizeLabel { get { return Exact ? Format.Bytes(Size) : Size > 0 ? "至少 " + Format.Bytes(Size) : "未统计"; } }
        public string Detail { get { return !Folder ? "文件" : Exact ? "目录占用已统计" : "目录占用部分统计"; } }
    }

    internal static class Format
    {
        static readonly string[] units = { "B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB" };
        public static string Bytes(long value)
        {

            double amount = value; int u = 0;
            while (amount >= 1024 && u < units.Length - 1) { amount /= 1024; u++; }
            var digits = u == 0 ? "0" : amount >= 100 ? "0.#" : "0.##";
            return amount.ToString(digits, CultureInfo.InvariantCulture) + " " + units[u];
        }
        public static string N(int n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
        public static string Percent(long n, long total)
        {
            if (total <= 0) return "—";
            double p = n * 100.0 / total;
            return p > 0 && p < .1 ? "<0.1%" : p.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }
    }

    internal sealed partial class Snapshot
    {
        public string Name, CapturedAt, RootPath, Origin;
        public Snapshot Parent;
        public int Skipped;
        public long? Used, Capacity;
        public Entry Root;
        public Dictionary<string, Entry> Index = new Dictionary<string, Entry>(StringComparer.Ordinal);
        internal bool LiveScan {get; private set;}
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue, RecursionLimit = 256 };

        static string S(IDictionary<string, object> obj, string key)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return null;
            if (!(v is string)) throw new InvalidDataException(key + " 必须是字符串。");
            return (string)v;
        }
        static long? Number(IDictionary<string, object> obj, string key)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return null;
            long n;
            if (!long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 0)
                throw new InvalidDataException(key + " 必须是非负整数字节数。");
            return n;
        }
        static bool? Flag(IDictionary<string, object> obj, string key)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return null;
            if (!(v is bool)) throw new InvalidDataException(key + " 必须是 true 或 false。");
            return (bool)v;
        }

        public static Snapshot Open(string file, CancellationToken token = default(CancellationToken))
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(file))
            {
                var stream = typeof(Snapshot).Assembly.GetManifestResourceStream("example.json");
                if (stream == null) throw new FileNotFoundException("请通过“导入快照”选择一个目录快照。");
                using (stream) return Read(stream, false, false);
            }
            using (Stream f = File.OpenRead(file))
            {
                string underlying = file;
                bool gz = file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);
                if (gz) underlying = file.Substring(0, file.Length - 3);
                bool lines = underlying.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) || underlying.EndsWith(".ndjson", StringComparison.OrdinalIgnoreCase);
                bool detect = gz && !lines;
                return Read(f, gz, lines, detect, token);
            }
        }

        public static Snapshot Read(Stream stream, bool gz, bool lines)
        {
            return Read(stream, gz, lines, false);
        }

        static Snapshot Read(Stream stream, bool gz, bool lines, bool detectGzipContents, CancellationToken token = default(CancellationToken))
        {
            var result = new Snapshot();
            using (var input = gz ? (Stream)new GZipStream(stream, CompressionMode.Decompress, true) : stream)
            using (var text = new StreamReader(input, new UTF8Encoding(false, true), true, 65536))
            {
                var reader=new SnapshotReader(text,token);
                string first = null;
                int index = 0;
                Dictionary<string, object> firstObject = null;
                if (detectGzipContents)
                {
                    do { first = reader.Read(true,128*1024*1024); index++; } while (first != null && String.IsNullOrWhiteSpace(first));
                    if (first == null) throw new InvalidDataException("清单为空。");
                    // A complete first-line header identifies JSONL, including an empty snapshot.
                    // A pretty-printed JSON object may span many lines.
                    if (first.TrimEnd().EndsWith("}", StringComparison.Ordinal))
                    {
                        try { firstObject = result.json.Deserialize<Dictionary<string, object>>(first); }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                    lines = firstObject != null && firstObject.ContainsKey("name") && !firstObject.ContainsKey("entries");
                }
                if (lines)
                {
                    bool initialized = firstObject != null;
                    if (initialized) result.Header(firstObject);
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        index++;
                        token.ThrowIfCancellationRequested();
                        if (String.IsNullOrWhiteSpace(line)) continue;
                        try
                        {
                            if (initialized && result.TryFileLine(line)) continue;
                            var row = result.json.Deserialize<Dictionary<string, object>>(line);
                            if (row == null) throw new InvalidDataException("需要 JSON 对象。");
                            if (initialized) result.Add(row); else { result.Header(row); initialized = true; }
                        }
                        catch (Exception ex) { throw new InvalidDataException("第 " + index + " 行：" + ex.Message, ex); }
                    }
                    if (!initialized) throw new InvalidDataException("清单为空。");
                }
                else
                {
                    var obj = firstObject;
                    if (obj == null)
                    {
                        string contents = reader.ReadToEnd();
                        if (first != null) contents = first + "\n" + contents;
                        obj = result.json.Deserialize<Dictionary<string, object>>(contents);
                    }
                    else if (!String.IsNullOrWhiteSpace(reader.ReadToEnd()))
                        throw new InvalidDataException("JSON 清单末尾包含额外内容。");
                    if (obj == null) throw new InvalidDataException("清单为空。");
                    result.Header(obj);
                    object raw;
                    if (!obj.TryGetValue("entries", out raw) || !(raw is IList))
                        throw new InvalidDataException("JSON 清单需要 entries 数组。");
                    foreach (object item in (IList)raw)
                    {
                        token.ThrowIfCancellationRequested();
                        var record = item as IDictionary<string, object>;
                        if (record == null) throw new InvalidDataException("entries 中每项都必须是对象。");
                        result.Add(record);
                    }
                }
            }
            result.Finish(token);
            return result;
        }

        void Header(IDictionary<string, object> obj)
        {
            long? version = Number(obj, "version");
            if (version.HasValue && version != 1) throw new InvalidDataException("不支持的清单版本。");
            Name = S(obj, "name");
            if (String.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("需填写数据源名称 name。");
            CapturedAt = S(obj, "capturedAt");
            RootPath = S(obj, "root");
            Skipped = checked((int)(Number(obj, "skippedEntries") ?? 0));
            Capacity = Number(obj, "capacityBytes"); Used = Number(obj, "usedBytes");
            if (Capacity.HasValue && Used > Capacity) throw new InvalidDataException("已用容量超过总容量。");
            Root = new Entry("/", Name, null, true);
            Root.ListedComplete = Flag(obj, "complete");
            Root.Declared = Number(obj, "bytes");
            Index.Add("/", Root);
        }

        Entry FindFolder(string path)
        {
            Entry found;
            if (Index.TryGetValue(path, out found))
            {
                if (!found.Folder) throw new InvalidDataException("文件路径不能作为父目录：" + path);
                return found;
            }
            var missing = new Stack<string>();
            string look = path;
            while (!Index.TryGetValue(look, out found))
            {
                if (missing.Count>=1024) throw new InvalidDataException("清单层级过深。");
                missing.Push(look);
                int slash = look.LastIndexOf('/');
                look = slash == 0 ? "/" : look.Substring(0, slash);
            }
            if (!found.Folder) throw new InvalidDataException("文件路径不能作为父目录：" + look);
            while (missing.Count > 0)
            {
                string next = missing.Pop();
                var child = new Entry(next, next.Substring(next.LastIndexOf('/') + 1), found, true);
                found.Children.Add(child); Index.Add(next, child); found = child;
            }
            return found;
        }

        void Add(IDictionary<string, object> row)
        {
            AddItem(S(row, "path"), S(row, "kind"), Number(row,"bytes"), Flag(row,"complete"));
        }

        void AddItem(string path, string kind, long? size, bool? complete)
        {
            if (String.IsNullOrEmpty(path) || path[0] != '/' || (path != "/" && path.EndsWith("/", StringComparison.Ordinal)) ||
                path.IndexOf("//", StringComparison.Ordinal) >= 0 || path.IndexOf('\0') >= 0)
                throw new InvalidDataException("path 应为 / 开头、以 / 分隔的绝对路径。");
            if (kind != "folder" && kind != "file") throw new InvalidDataException("kind 应为 folder 或 file。");
            if (path.Length>32767 || path.IndexOf("/../",StringComparison.Ordinal)>=0 || path.IndexOf("/./",StringComparison.Ordinal)>=0 ||
                path.EndsWith("/..",StringComparison.Ordinal) || path.EndsWith("/.",StringComparison.Ordinal))
                throw new InvalidDataException("清单路径过长或包含上级、当前目录标记。");
            Entry item;
            if (kind == "folder") item = FindFolder(path);
            else
            {
                if (!size.HasValue) throw new InvalidDataException("文件缺少 bytes：" + path);
                if (Index.ContainsKey(path)) throw new InvalidDataException("路径重复或与目录冲突：" + path);
                int slash = path.LastIndexOf('/');
                var parent = FindFolder(slash == 0 ? "/" : path.Substring(0, slash));
                item = new Entry(path, path.Substring(slash + 1), parent, false);
                parent.Children.Add(item); Index.Add(path, item);
            }
            if (item.Defined) throw new InvalidDataException("路径重复：" + path);
            item.Defined = true;
            item.Declared = size ?? item.Declared;
            item.ListedComplete = complete ?? item.ListedComplete;
            if (!item.Folder) { item.Size = size.Value; item.Exact = true; }
        }

        void Finish(CancellationToken token = default(CancellationToken), bool indexScan = false)
        {
            var queue = new List<Entry> { Root };
            for (int i = 0; i < queue.Count; i++)
            {
                var dir = queue[i];
                token.ThrowIfCancellationRequested();
                if (!dir.ListedComplete.HasValue) dir.ListedComplete = dir.Parent != null && dir.Parent.ListedComplete == true;
                foreach (var item in dir.Children) {
                    if (indexScan) Index.Add(item.Path,item);
                    if (item.Folder) queue.Add(item);
                }
            }
            checked
            {
                for (int i = queue.Count - 1; i >= 0; i--)
                {
                    var dir = queue[i]; long known = 0; bool exact = dir.ListedComplete == true;
                    var types = dir.TypeBytes = new long[FileTypes.Count];
                    foreach (var item in dir.Children)
                    {
                        token.ThrowIfCancellationRequested();
                        known += item.Size;
                        FileTypes.Accumulate(types,item);
                        if (item.Folder) { dir.DirCount += 1 + item.DirCount; dir.FileCount += item.FileCount; }
                        else dir.FileCount++;
                        exact &= item.Exact;
                    }
                    if (dir.Declared.HasValue && dir.Declared < known)
                        throw new InvalidDataException("目录汇总小于已列子项：" + dir.Path);
                    dir.Size = dir.Declared ?? known;
                    dir.Remainder = dir.Size - known;
                    dir.Exact = dir.Declared.HasValue || exact;
                }
            }
        }

        // 删除到回收站之后，从清单中移除该项并更新所有上级的统计。
        public void Remove(Entry item)
        {
            if (item == null || item.Parent == null) return;
            var parent = item.Parent;
            parent.Children.Remove(item);
            parent.ResetOrder();
            int dirs = item.Folder ? 1 + item.DirCount : 0, files = item.Folder ? item.FileCount : 1;
            var types = new long[FileTypes.Count];
            if (item.Folder) { if (item.TypeBytes != null) Array.Copy(item.TypeBytes, types, types.Length); }
            else types[FileTypes.Of(item)] = item.Size;
            for (var p = parent; p != null; p = p.Parent)
            {
                p.Size = Math.Max(0, p.Size - item.Size);
                if (p.Declared.HasValue) p.Declared = Math.Max(0, p.Declared.Value - item.Size);
                p.DirCount -= dirs; p.FileCount -= files;
                if (p.TypeBytes != null) for (int k = 0; k < types.Length; k++) p.TypeBytes[k] = Math.Max(0, p.TypeBytes[k] - types[k]);
                if (p.Parent != null) p.Parent.ResetOrder();
            }
            var pending = new Stack<Entry>(); pending.Push(item);
            while (pending.Count > 0)
            {
                var e = pending.Pop(); Index.Remove(e.Path);
                if (e.Folder) foreach (var c in e.Children) pending.Push(c);
            }
            if (Used.HasValue) Used = Math.Max(0, Used.Value - item.Size);
        }

        // 由一组文件生成新的快照（用于对比结果），保留原有目录层级。
        public static Snapshot Derive(string name, Snapshot source, IEnumerable<Entry> files)
        {
            var result = new Snapshot { Name = name, CapturedAt = source.CapturedAt, RootPath = source.RootPath, Parent = source };
            result.Root = new Entry("/", name, null, true) { ListedComplete = true, Defined = true };
            result.Index.Add("/", result.Root);
            foreach (var file in files)
            {
                if (file.Folder || result.Index.ContainsKey(file.Path)) continue;
                int slash = file.Path.LastIndexOf('/');
                var parent = result.FindFolder(slash == 0 ? "/" : file.Path.Substring(0, slash));
                var copy = new Entry(file.Path, file.Name, parent, false) { Defined = true, Size = file.Size, Declared = file.Size, Exact = true };
                parent.Children.Add(copy); result.Index.Add(file.Path, copy);
            }
            foreach (var e in result.Index.Values) if (e.Folder) { e.Defined = true; e.ListedComplete = true; }
            result.Finish();
            return result;
        }
    }
}
