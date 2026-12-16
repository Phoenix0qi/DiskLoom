using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    // 所有可定位的证据都保留原 Entry。默认 Brief 不含路径、名称、后缀或正文。AI 面板可单独选用名称样本。
    internal sealed class InsightFacts
    {
        public readonly Entry Scope;
        public readonly List<Entry> Largest = new List<Entry>();
        public readonly List<Entry> Gaps = new List<Entry>();
        public readonly Entry[] TypeExample = new Entry[FileTypes.Count];
        public readonly int[] Count = new int[FileTypes.Count];
        public long Listed;
        public long Hidden { get { return Scope.Size - Listed; } }
        public long Basis { get { return Scope.Exact ? Scope.Size : Listed; } }
        public string BasisName { get { return Scope.Exact ? "目录总量" : "已列文件"; } }
        public int GapCount;

        InsightFacts(Entry scope) { Scope = scope; }

        static IEnumerable<Entry> Walk(Entry root, CancellationToken token)
        {
            var pending = new Stack<Entry>();
            pending.Push(root);
            while (pending.Count != 0)
            {
                token.ThrowIfCancellationRequested();
                var dir = pending.Pop();
                yield return dir;
                foreach (var child in dir.Children)
                {
                    token.ThrowIfCancellationRequested();
                    if (child.Folder) pending.Push(child);
                    else yield return child;
                }
            }
        }

        // 固定长度的排行，不对整份快照排序。相同大小按路径给出稳定顺序。
        static void Keep(List<Entry> top, Entry item, long value, bool gaps)
        {
            int i = top.Count;
            while (i > 0)
            {
                var prev = top[i - 1];
                long other = gaps ? prev.Remainder : prev.Size;
                if (other > value || (other == value && String.CompareOrdinal(prev.Path, item.Path) <= 0)) break;
                i--;
            }
            if (i >= 8) return;
            top.Insert(i, item);
            if (top.Count > 8) top.RemoveAt(8);
        }

        public static InsightFacts Collect(Entry scope, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var result = new InsightFacts(scope);
            if (!scope.Folder) { result.Listed = scope.Size; return result; }
            foreach (var e in Walk(scope, token))
            {
                if (e.Folder)
                {
                    if (e.Remainder > 0 || e.ListedComplete != true)
                    {
                        result.GapCount++;
                        Keep(result.Gaps, e, e.Remainder, true);
                    }
                    continue;
                }
                result.Listed += e.Size;
                Keep(result.Largest, e, e.Size, false);
                int k = FileTypes.Of(e);
                result.Count[k]++;
                var best = result.TypeExample[k];
                if (best == null || best.Size < e.Size) result.TypeExample[k] = e;
            }
            return result;
        }

        public IEnumerable<int> Categories()
        {
            return Enumerable.Range(0, Count.Length).Where(i => Count[i] > 0).OrderByDescending(i => Scope.TypeBytes[i]);
        }

        public string Coverage()
        {
            if (!Scope.Exact)
                return "总量未知。已列文件合计 " + Format.Bytes(Listed) +
                    (Hidden > 0 ? "，另有 " + Format.Bytes(Hidden) + " 仅提供汇总。" : "。");
            if (Hidden > 0)
                return "文件明细覆盖 " + Format.Percent(Listed, Scope.Size) + "，另有 " + Format.Bytes(Hidden) + " 未展开。";
            return GapCount == 0 ? "已列出全部文件。" : "已列文件合计与总量相符，部分目录未标记为完整。";
        }

        public string Brief(bool subset = false)
        {
            var sb = new StringBuilder();
            if (subset) sb.AppendLine("仅统计对比结果中列出的记录，不能据此推断源目录完整。");
            if (!Scope.Folder)
            {
                sb.AppendLine("选中文件 · " + FileTypes.Names[FileTypes.Of(Scope)] + " · " + Scope.SizeLabel);
                sb.AppendLine("上级目录含子目录共 " + Scope.Parent.SizeLabel + "，已列 " + Format.N(Scope.Parent.FileCount) + " 个文件。");
                if (Scope.Parent.Exact && Scope.Parent.Size > 0)
                    sb.AppendLine("此文件占上级目录总量的 " + Format.Percent(Scope.Size, Scope.Parent.Size) + "。");
                return sb.ToString().TrimEnd();
            }
            sb.AppendLine("当前目录含子目录共 " + Scope.SizeLabel + "，已列 " + Format.N(Scope.FileCount) + " 个文件。");
            sb.AppendLine(Coverage());
            foreach (int k in Categories())
                sb.AppendLine(FileTypes.Names[k] + " · " + Format.N(Count[k]) + " 个 · " + Format.Bytes(Scope.TypeBytes[k]));
            for (int i = 0; i < Largest.Count; i++)
            {
                var e = Largest[i];
                sb.AppendLine("文件 " + (i + 1) + " · " + FileTypes.Names[FileTypes.Of(e)] + " · " + e.SizeLabel +
                    (Basis > 0 ? " · 占" + BasisName + " " + Format.Percent(e.Size, Basis) : ""));
            }
            return sb.ToString().TrimEnd();
        }

        sealed class SameNameAndSize : IEqualityComparer<Entry>
        {
            public bool Equals(Entry a, Entry b)
            { return a.Size == b.Size && String.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); }
            public int GetHashCode(Entry e)
            { return e.Size.GetHashCode() ^ StringComparer.OrdinalIgnoreCase.GetHashCode(e.Name); }
        }

        internal sealed class Match
        {
            public int Count;
            public List<Entry> Sample = new List<Entry>();
            public long Total { get { return Sample[0].Size * Count; } }
        }

        // 文件夹与“重复”视图的门槛一致。只在用户询问时计算，单文件不设下限。
        public static List<Match> Repeats(Snapshot data, Entry scope, CancellationToken token)
        {
            var byName = new SameNameAndSize();
            var seen = new Dictionary<Entry, Match>(byName);
            var top = new List<Match>();
            foreach (var item in Walk(scope.Folder ? scope : data.Root, token))
            {
                if (item.Folder || (scope.Folder ? item.Size < 1048576 : !byName.Equals(item, scope))) continue;
                Match m;
                if (!seen.TryGetValue(item, out m))
                {
                    // 仅为命中第二次的文件分配组，避免为百万条单例建立列表。
                    seen[item] = null;
                    continue;
                }
                if (m == null) seen[item] = new Match { Count = 2, Sample = { item } };
                else { m.Count++; if (m.Sample.Count < 5) m.Sample.Add(item); }
            }
            foreach (var pair in seen)
            {
                token.ThrowIfCancellationRequested();
                Match m = pair.Value;
                if (m == null) continue;
                m.Sample.Insert(0, pair.Key);
                if (!scope.Folder && !m.Sample.Contains(scope)) m.Sample[m.Sample.Count - 1] = scope;
                int pos = top.Count;
                while (pos > 0 && top[pos - 1].Total < m.Total) pos--;
                if (pos >= 6) continue;
                top.Insert(pos, m);
                if (top.Count > 6) top.RemoveAt(6);
            }
            return top;
        }
    }
}
