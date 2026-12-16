using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    internal enum PlanAction { Move, Recycle }

    // Paths in drafts are snapshot-relative. They are never shell commands or physical paths.
    internal sealed class PlanStep
    {
        internal readonly Entry Source;
        internal readonly PlanAction Action;
        internal readonly string Folder, Reason;
        internal readonly bool FromAI;
        internal string Target { get { return Action==PlanAction.Move ? PlanPath.Join(Folder,Source.Name) : null; } }
        internal string Summary { get { return Action==PlanAction.Move ? "移至 "+Folder : "移到回收站"; } }
        internal PlanStep(Entry source, PlanAction action, string folder=null, string reason=null, bool ai=false)
        {
            Source=source; Action=action; Folder=folder; Reason=reason; FromAI=ai;
        }
    }

    internal static class PlanPath
    {
        static readonly char[] Bad=Path.GetInvalidFileNameChars();
        internal static readonly StringComparer Comparer=StringComparer.OrdinalIgnoreCase;
        internal static string Join(string folder,string name) { return folder=="/" ? "/"+name : folder+"/"+name; }
        internal static string Parent(string path)
        {
            int i=path.LastIndexOf('/'); return i<1 ? "/" : path.Substring(0,i);
        }
        internal static string Name(string path) { return path.Substring(path.LastIndexOf('/')+1); }
        internal static string Normalize(string text)
        {
            string path=(text??"").Replace('\\','/');
            if (String.IsNullOrWhiteSpace(path)) throw new InvalidDataException("请输入目标目录。用 / 表示当前扫描的根目录。");
            if (path.StartsWith("//",StringComparison.Ordinal)) throw new InvalidDataException("请选择扫描范围内的目录。");
            if (path[0]!='/') path="/"+path;
            if (path.Length>1 && path.EndsWith("/",StringComparison.Ordinal)) path=path.Substring(0,path.Length-1);
            Validate(path); return path;
        }
        internal static bool ValidName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length>255 || name.IndexOfAny(Bad)>=0 ||
                name.EndsWith(".",StringComparison.Ordinal) || name.EndsWith(" ",StringComparison.Ordinal) ||
                name.Any(c=>Char.GetUnicodeCategory(c)==UnicodeCategory.Format)) return false;
            int dot=name.IndexOf('.');
            string n=(dot<0 ? name : name.Substring(0,dot)).TrimEnd().ToUpperInvariant();
            if (n=="CON" || n=="PRN" || n=="NUL" || n=="AUX" || n=="CONIN$" || n=="CONOUT$" || n=="CLOCK$") return false;
            return !(n.Length==4 && (n.StartsWith("COM",StringComparison.Ordinal)||n.StartsWith("LPT",StringComparison.Ordinal)) &&
                "0123456789¹²³".IndexOf(n[3])>=0);
        }
        internal static void Validate(string path)
        {
            if (path=="/") return;
            if (String.IsNullOrEmpty(path) || path[0]!='/' || path.Length>32767 ||
                path.Count(c=>c=='/')>1024 || path.Substring(1).Split('/').Any(n=>!ValidName(n)))
                throw new InvalidDataException("请输入扫描范围内的相对目录，例如 /归档/相片。不能包含盘符、..、设备名或无效字符。");
        }
        internal static bool Within(string child,string ancestor)
        {
            return ancestor=="/" || Comparer.Equals(child,ancestor) ||
                child.StartsWith(ancestor+"/",StringComparison.OrdinalIgnoreCase);
        }

        internal static IEnumerable<string> Lineage(string path)
        {
            for(;;) {
                yield return path;
                if (path=="/") yield break;
                path=Parent(path);
            }
        }
    }

    internal sealed class PlanBook
    {
        internal bool Dirty;
        internal List<PlanStep> Steps=new List<PlanStep>();
        internal static IEnumerable<PlanStep> Allowed(IEnumerable<PlanStep> plan,HashSet<Entry> marks,Func<Entry,string> intent)
        {
            var keep=new HashSet<Entry>();
            var covered=new HashSet<Entry>();
            foreach(var e in marks)if(intent(e)=="保留") {
                keep.Add(e);
                for(var p=e;p!=null && covered.Add(p);p=p.Parent) {}
            }
            foreach(var s in plan) {
                if(!marks.Contains(s.Source) || covered.Contains(s.Source))continue;
                var p=s.Source.Parent;
                while(p!=null && !keep.Contains(p))p=p.Parent;
                if(p==null)yield return s;
            }
        }
        internal static List<Entry> Outer(IEnumerable<Entry> entries)
        {
            var unique=new HashSet<Entry>(entries.Where(e=>e!=null && e.Parent!=null));
            return unique.Where(e=>{
                for(var p=e.Parent;p!=null;p=p.Parent) if(unique.Contains(p))return false;
                return true;
            }).OrderByDescending(e=>e.Size).ThenBy(e=>e.Path,StringComparer.Ordinal).ToList();
        }

        // Only referenced directories are indexed, never all files in a multi-million-entry snapshot.
        sealed class Lookup
        {
            readonly Snapshot snapshot;
            readonly Dictionary<Entry,Dictionary<string,Entry>> cache=new Dictionary<Entry,Dictionary<string,Entry>>();
            internal Lookup(Snapshot s) { snapshot=s; }
            internal Entry Child(Entry parent,string name)
            {
                if (parent==null) return null;
                string path=PlanPath.Join(parent.Path,name);
                Entry found;
                if (snapshot.Index.TryGetValue(path,out found)) return found;
                if (parent.Children.Count<80) return parent.Children.FirstOrDefault(x=>PlanPath.Comparer.Equals(x.Name,name));
                Dictionary<string,Entry> names;
                if (!cache.TryGetValue(parent,out names)) {
                    names=new Dictionary<string,Entry>(PlanPath.Comparer);
                    foreach(var item in parent.Children) names[item.Name]=item;
                    cache.Add(parent,names);
                }
                return names.TryGetValue(name,out found) ? found : null;
            }
        }

        internal static void Validate(Snapshot snapshot,IList<PlanStep> steps)
        {
            if(snapshot==null) throw new InvalidOperationException("请先打开扫描结果或快照。");
            var sources=new HashSet<string>(PlanPath.Comparer);
            var targets=new HashSet<string>(PlanPath.Comparer);
            var lookup=new Lookup(snapshot);
            foreach(var step in steps)
            {
                Entry source=step==null ? null : step.Source, canonical;
                if (source==null || source.Parent==null || !snapshot.Index.TryGetValue(source.Path,out canonical) || source!=canonical)
                    throw new InvalidDataException("请从当前图谱选取文件或子目录，不能移动整个数据源。");
                PlanPath.Validate(source.Path);
                if(!sources.Add(source.Path)) throw new InvalidDataException("一个项目只能有一个操作。"+source.Path);
                if (step.Action==PlanAction.Recycle) {
                    if (step.Folder!=null || step.FromAI) throw new InvalidDataException("回收站操作只能由你手动选择。");
                    continue;
                }
                if (step.Action!=PlanAction.Move) throw new InvalidDataException("操作类型无效。");
                PlanPath.Validate(step.Folder);
                PlanPath.Validate(step.Target);
                if (PlanPath.Comparer.Equals(source.Parent.Path,step.Folder)) throw new InvalidDataException("项目已在目标目录中。"+source.Name);
                if (!targets.Add(step.Target)) throw new InvalidDataException("多个项目会写入同一位置。"+step.Target);
            }
            var destinations=new Dictionary<string,string>(PlanPath.Comparer);
            foreach(var step in steps)
            {
                foreach(var parent in PlanPath.Lineage(step.Source.Parent.Path))
                    if(sources.Contains(parent)) throw new InvalidDataException("父目录和内部项目不能同时操作。请先保留其中一项。"+step.Source.Path);
                if (step.Action==PlanAction.Recycle) continue;
                Entry folder=snapshot.Root;
                string path="/";
                if (step.Folder!="/") foreach (string name in step.Folder.Substring(1).Split('/'))
                {
                    path=PlanPath.Join(path,name);
                    if(sources.Contains(path) || targets.Contains(path)) throw new InvalidDataException("目标目录位于本次要移动或回收的项目中。"+path);
                    string spelling;
                    if(destinations.TryGetValue(path,out spelling) && spelling!=path) throw new InvalidDataException("目标目录的大小写不一致。"+path);
                    destinations[path]=path;
                    folder=lookup.Child(folder,name);
                    if (folder!=null && (!folder.Folder || folder.Name!=name)) throw new InvalidDataException("目录名冲突，请使用图中已有的目录名。"+path);
                }
                if(lookup.Child(folder,step.Source.Name)!=null) throw new InvalidDataException("目标已存在，盘序不会覆盖。"+step.Target);
            }
        }
    }

    // A virtual view shares unchanged subtrees and materializes only expanded branches.
    // No projection owns a physical root or can be passed to the file executor as a live scan.
    internal sealed class Projection
    {
        sealed class Delta
        {
            internal long Bytes;
            internal int Files,Dirs;
            internal bool Uncertain;
            internal readonly long[] TypeBytes=new long[FileTypes.Count];
            internal readonly List<Entry> Arrivals=new List<Entry>();
        }
        readonly Snapshot source;
        readonly Dictionary<string,Delta> changes=new Dictionary<string,Delta>(StringComparer.Ordinal);
        readonly HashSet<string> departed=new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string,Entry> newFolders=new Dictionary<string,Entry>(StringComparer.Ordinal);
        internal readonly Dictionary<string,string> Moves=new Dictionary<string,string>(StringComparer.Ordinal);
        internal readonly Entry Root;
        internal long Moved,Removed;
        internal int MoveCount,RecycleCount;
        internal bool Partial;

        Delta Change(string path)
        {
            Delta d;
            if (!changes.TryGetValue(path,out d)) changes.Add(path,d=new Delta());
            return d;
        }
        void Adjust(string folder,Entry entry,int sign)
        {
            foreach(string path in PlanPath.Lineage(folder)) {
                Delta d=Change(path);
                d.Bytes+=sign*entry.Size;
                d.Files+=sign*(entry.Folder ? entry.FileCount : 1);
                if (entry.Folder) d.Dirs+=sign*(1+entry.DirCount);
                if (!entry.Exact) d.Uncertain=true;
                if (entry.Folder) {
                    if (entry.TypeBytes!=null) for(int i=0;i<FileTypes.Count;i++) d.TypeBytes[i]+=sign*entry.TypeBytes[i];
                } else d.TypeBytes[FileTypes.Of(entry)]+=sign*entry.Size;
            }
        }
        void EnsureFolder(string path)
        {
            if (source.Index.ContainsKey(path) || newFolders.ContainsKey(path)) return;
            // Visit each ancestor once. A deep chain of new folders contributes one
            // additional directory at every level, cumulatively, up to the root.
            int added=0;
            foreach(var p in PlanPath.Lineage(path)) {
                if(added>0)Change(p).Dirs+=added;
                if(source.Index.ContainsKey(p)||newFolders.ContainsKey(p))continue;
                var folder=new Entry(p,PlanPath.Name(p),null,true) {Exact=true,ListedComplete=true,Defined=true};
                newFolders.Add(p,folder);
                Change(PlanPath.Parent(p)).Arrivals.Add(folder);
                added++;
            }
        }
        internal Projection(Snapshot data,IList<PlanStep> steps)
        {
            PlanBook.Validate(data,steps);
            source=data;
            foreach(var s in steps) {
                var e=s.Source;
                departed.Add(e.Path);
                Partial|=!e.Exact;
                Adjust(e.Parent.Path,e,-1);
                if(s.Action==PlanAction.Recycle) { Removed+=e.Size;RecycleCount++; continue; }
                EnsureFolder(s.Folder);
                Change(s.Folder).Arrivals.Add(e);
                Adjust(s.Folder,e,1);
                Moves.Add(e.Path,s.Target);
                Moved+=e.Size;MoveCount++;
            }
            Root=steps.Count==0 ? data.Root : Project(data.Root,null,"/");
        }

        Entry Project(Entry original,Entry parent,string path)
        {
            Delta d; changes.TryGetValue(path,out d);
            if (d==null && original.Path==path && original.Parent!=null) return original;
            var item=new Entry(path,original.Name,parent,original.Folder) {
                Defined=true,Size=original.Size+(d==null?0:d.Bytes),Exact=original.Exact && (d==null || !d.Uncertain),
                CategoryTag=original.CategoryTag
            };
            if(!original.Folder) return item;
            item.ListedComplete=original.ListedComplete;
            item.Remainder=original.Remainder;
            item.DirCount=original.DirCount+(d==null?0:d.Dirs);
            item.FileCount=original.FileCount+(d==null?0:d.Files);
            item.TypeBytes=new long[FileTypes.Count];
            for(int i=0;i<FileTypes.Count;i++) item.TypeBytes[i]=(original.TypeBytes==null?0:original.TypeBytes[i])+(d==null?0:d.TypeBytes[i]);
            item.OnExpand(node=>{
                var children=new List<Entry>(original.Children.Count+(d==null ? 0 : d.Arrivals.Count));
                bool same=path==original.Path;
                foreach(var child in original.Children) {
                    if (departed.Contains(child.Path)) continue;
                    if (same && !changes.ContainsKey(child.Path)) children.Add(child);
                    else children.Add(Project(child,node,PlanPath.Join(path,child.Name)));
                }
                if (d!=null) foreach(var e in d.Arrivals) children.Add(Project(e,node,PlanPath.Join(path,e.Name)));
                return children;
            });
            return item;
        }

        internal Entry Find(string path)
        {
            if(path=="/") return Root;
            Entry item=Root;
            foreach(var name in path.Substring(1).Split('/')) {
                if(item==null || !item.Folder) return null;
                item=item.Children.FirstOrDefault(x=>x.Name==name);
            }
            return item;
        }
        internal string AfterPath(string before)
        {
            foreach(var path in PlanPath.Lineage(before)) {
                string target;
                if (Moves.TryGetValue(path,out target)) return target+before.Substring(path.Length);
                if (departed.Contains(path)) return null;
            }
            return before;
        }
    }
}
