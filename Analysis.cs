using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DirectoryAtlas
{
    internal sealed class DuplicateGroup
    {
        public string Name;
        public long Size;
        public List<Entry> Copies;
        public long Wasted { get { return Size * (Copies.Count - 1); } }
    }

    internal sealed class TypeRow
    {
        public int Category = -1;
        public string Extension;
        public long Bytes;
        public int Files;
    }

    internal sealed class CompareResult
    {
        public bool ByPath, CompleteA, CompleteB;
        public string NameA, NameB;
        public readonly List<Entry> OnlyA = new List<Entry>(), OnlyB = new List<Entry>();
        public readonly List<Entry> PendingA = new List<Entry>(), PendingB = new List<Entry>();
        public readonly List<Entry> ChangedA = new List<Entry>(), ChangedB = new List<Entry>();
        public long OnlyABytes, OnlyBBytes, PendingABytes, PendingBBytes, Grown, Shrunk, ChangedABytes, ChangedBBytes;
        public int Same;
        public long SameBytes;
        public string Rule { get { return ByPath ? "相对路径" : "文件名 + 大小"; } }
        public long Differences { get { return (long)OnlyA.Count + OnlyB.Count + PendingA.Count + PendingB.Count + ChangedA.Count; } }

        // 总量准确不代表列全了文件。0 字节文件也可能被省略。
        public static bool IsComplete(Snapshot data, CancellationToken token)
        {
            if (data.Parent != null || data.Skipped > 0) return false;
            foreach (var item in data.Index.Values)
            {
                token.ThrowIfCancellationRequested();
                if (item.Folder && (item.ListedComplete != true || item.Remainder != 0)) return false;
            }
            return true;
        }

        // 同路径对比只要求对侧最近的已列父目录完整。跨位置匹配则需要对侧全量明细。
        bool CanConfirm(Entry file, Snapshot other, bool complete)
        {
            if (complete) return true;
            if (!ByPath || other.Skipped > 0 || other.Parent != null) return false;
            for (var p = file; p != null; p = p.Parent)
            {
                Entry peer;
                if (!other.Index.TryGetValue(p.Path, out peer)) continue;
                if (file == p || !peer.Folder) return true; // 文件与目录同路径，或路径上出现了文件。
                return peer.ListedComplete == true && peer.Remainder == 0;
            }
            return false;
        }

        public void Unmatched(Entry file, Snapshot other, bool fromA)
        {
            if (CanConfirm(file, other, fromA ? CompleteB : CompleteA))
            {
                if (fromA) { OnlyA.Add(file); OnlyABytes += file.Size; }
                else { OnlyB.Add(file); OnlyBBytes += file.Size; }
            }
            else if (fromA) { PendingA.Add(file); PendingABytes += file.Size; }
            else { PendingB.Add(file); PendingBBytes += file.Size; }
        }

        internal sealed class ByNameAndSize : IEqualityComparer<Entry>
        {
            public bool Equals(Entry x, Entry y) { return x.Size == y.Size && StringComparer.OrdinalIgnoreCase.Equals(x.Name, y.Name); }
            public int GetHashCode(Entry f) { return StringComparer.OrdinalIgnoreCase.GetHashCode(f.Name) ^ f.Size.GetHashCode(); }
        }
    }

    internal static class Analysis
    {
        static IEnumerable<Entry> Files(Entry root, CancellationToken token)
        {
            var pending = new Stack<Entry>(); pending.Push(root);
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                foreach (var child in pending.Pop().Children)
                {
                    token.ThrowIfCancellationRequested();
                    if (child.Folder) pending.Push(child); else yield return child;
                }
            }
        }

        static IEnumerable<Entry> Folders(Entry root)
        {
            var pending = new Stack<Entry>(); pending.Push(root);
            while (pending.Count > 0)
            {
                var dir = pending.Pop();
                foreach (var child in dir.Children) if (child.Folder) { yield return child; pending.Push(child); }
            }
        }

        // 按“直属文件大小”排出文件真正集中的目录。
        public static List<KeyValuePair<Entry, long>> LargestFolders(Entry root, int limit, CancellationToken token)
        {
            var best = new List<KeyValuePair<Entry, long>>();
            foreach (var dir in new[] { root }.Concat(Folders(root)))
            {
                token.ThrowIfCancellationRequested();
                long own = 0;
                foreach (var c in dir.Children) { token.ThrowIfCancellationRequested(); if (!c.Folder) own += c.Size; }
                if (own <= 0) continue;
                best.Add(new KeyValuePair<Entry, long>(dir, own));
            }
            return best.OrderByDescending(p => p.Value).Take(limit).ToList();
        }

        public static List<Entry> LargestFiles(Entry root, int limit, Func<Entry, bool> filter, CancellationToken token)
        {
            var heap = new SortedSet<Entry>(new SizeOrder());
            foreach (var f in Files(root, token))
            {
                if (filter != null && !filter(f)) continue;
                if (heap.Count < limit || heap.Comparer.Compare(f, heap.Max) < 0)
                {
                    heap.Add(f);
                    if (heap.Count > limit) heap.Remove(heap.Max);
                }
            }
            return heap.ToList();
        }

        internal sealed class SizeOrder : IComparer<Entry>
        {
            public int Compare(Entry a, Entry b) { int n = b.Size.CompareTo(a.Size); return n != 0 ? n : String.CompareOrdinal(a.Path, b.Path); }
        }

        // 名称（不区分大小写）与字节数都相同的文件视为疑似重复。
        public static List<DuplicateGroup> Duplicates(Entry root, long minimum, CancellationToken token)
        {
            var groups = new Dictionary<Entry, DuplicateGroup>(new CompareResult.ByNameAndSize());
            foreach (var f in Files(root, token))
            {
                if (f.Size < minimum) continue;
                DuplicateGroup g;
                if (!groups.TryGetValue(f, out g)) { groups.Add(f, null); continue; }
                if (g == null) {
                    g = new DuplicateGroup { Name = f.Name, Size = f.Size, Copies = new List<Entry>(2) };
                    groups[f] = g;
                }
                g.Copies.Add(f);
            }
            foreach (var pair in groups) {
                token.ThrowIfCancellationRequested();
                if (pair.Value != null) pair.Value.Copies.Insert(0,pair.Key);
            }
            return groups.Values.Where(g => g != null).OrderByDescending(g => g.Wasted).ThenBy(g => g.Name).ToList();
        }

        public static Tuple<int[],List<TypeRow>> TypeBreakdown(Entry root, CancellationToken token, int limit = 40)
        {
            var counts = new int[FileTypes.Count];
            var map = new Dictionary<string, TypeRow>(StringComparer.Ordinal);
            foreach (var f in Files(root, token))
            {
                string ext = FileTypes.Extension(f.Name);
                TypeRow row;
                int category = FileTypes.Of(f);
                if (!map.TryGetValue(ext, out row)) { row = new TypeRow { Extension = ext, Category = category }; map.Add(ext, row); }
                else if (row.Category != category) row.Category = -1;
                counts[category]++; row.Bytes += f.Size; row.Files++;
            }
            return Tuple.Create(counts, map.Values.OrderByDescending(r => r.Bytes).Take(limit).ToList());
        }

        // 快照对比。按路径：同一来源的两次快照；按名称+大小：不同位置的两份数据（例如本地盘与网盘）。
        public static CompareResult Compare(Snapshot a, Snapshot b, bool byPath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var r = new CompareResult { ByPath = byPath, NameA = a.Name, NameB = b.Name,
                CompleteA = CompareResult.IsComplete(a, token), CompleteB = CompareResult.IsComplete(b, token) };
            if (byPath)
            {
                foreach (var f in Files(a.Root, token))
                {
                    token.ThrowIfCancellationRequested();
                    Entry other;
                    if (b.Index.TryGetValue(f.Path, out other) && !other.Folder)
                    {
                        if (other.Size == f.Size) { r.Same++; r.SameBytes += f.Size; }
                        else
                        {
                            r.ChangedA.Add(f); r.ChangedB.Add(other);
                            r.ChangedABytes += f.Size; r.ChangedBBytes += other.Size;
                            if (other.Size > f.Size) r.Grown += other.Size - f.Size;
                            else r.Shrunk += f.Size - other.Size;
                        }
                    }
                    else r.Unmatched(f, b, true);
                }
                foreach (var f in Files(b.Root, token))
                {
                    token.ThrowIfCancellationRequested();
                    Entry other;
                    if (!a.Index.TryGetValue(f.Path, out other) || other.Folder) r.Unmatched(f, a, false);
                }
            }
            else
            {
                // 先保留同一路径的同名等大项，余下副本按份数配对。复用 Entry，避免百万条拼接字符串。
                Func<Entry, Snapshot, bool> samePath = (file, peer) =>
                {
                    Entry match;
                    return peer.Index.TryGetValue(file.Path, out match) && !match.Folder && match.Size == file.Size;
                };
                var pool = new Dictionary<Entry, int>(new CompareResult.ByNameAndSize());
                foreach (var f in Files(b.Root, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (samePath(f, a)) continue;
                    int c; pool[f] = pool.TryGetValue(f, out c) ? c + 1 : 1;
                }
                foreach (var f in Files(a.Root, token))
                {
                    token.ThrowIfCancellationRequested();
                    int c;
                    if (samePath(f, b)) { r.Same++; r.SameBytes += f.Size; }
                    else if (pool.TryGetValue(f, out c) && c > 0) { pool[f] = c - 1; r.Same++; r.SameBytes += f.Size; }
                    else r.Unmatched(f, b, true);
                }
                foreach (var f in Files(b.Root, token))
                {
                    token.ThrowIfCancellationRequested();
                    int c;
                    if (!samePath(f, a) && pool.TryGetValue(f, out c) && c > 0)
                    {
                        pool[f] = c - 1; r.Unmatched(f, a, false);
                    }
                }
            }
            return r;
        }
    }
}
