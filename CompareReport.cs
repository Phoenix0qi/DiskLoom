using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    // 保留两份清单的出处。差异表逐项记录 A、B，图谱则只取一侧的目录树。
    internal sealed class CompareReport
    {
        public readonly Snapshot A, B;
        public readonly CompareResult Result;
        readonly string fileA, fileB;

        public CompareReport(CompareResult result, Snapshot a, Snapshot b, string currentFile, string otherFile)
        {
            Result = result; A = a; B = b;
            fileA = Path.GetFileName(currentFile);
            fileB = Path.GetFileName(otherFile);
        }

        public static bool SameTime(Snapshot a, Snapshot b)
        {
            DateTimeOffset t1, t2;
            return DateTimeOffset.TryParse(a.CapturedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out t1)
                && DateTimeOffset.TryParse(b.CapturedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out t2)
                && t1 == t2;
        }

        public static string Coverage(bool complete) { return complete ? "完整收录" : "明细不全或未知"; }

        public Snapshot Derive(string title, Snapshot source, IEnumerable<Entry> files, CancellationToken token)
        {
            string name = title + " · " + Result.Rule
                + " · A " + (fileA ?? A.Name) + "（" + Coverage(Result.CompleteA) + "）"
                + " → B " + (fileB ?? B.Name) + "（" + Coverage(Result.CompleteB) + "）";
            var derived = Snapshot.Derive(name, source, files.Select(f => { token.ThrowIfCancellationRequested(); return f; }));
            token.ThrowIfCancellationRequested();
            // 差异图谱的容量是精确的，但不能代表整个来源。重导入后仍按部分明细对待。
            foreach (var entry in derived.Index.Values)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Folder) { entry.ListedComplete = false; entry.Declared = entry.Size; }
            }
            derived.RootPath = null; derived.Parent = A;
            derived.Origin = "对比结果 · " + Result.Rule;
            return derived;
        }

        static string Cell(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            string start = value.TrimStart();
            if (start.Length > 0 && "=+-@".IndexOf(start[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        public void Export(string file, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string target = Path.GetFullPath(file);
            string temp = Path.Combine(Path.GetDirectoryName(target), ".atlas-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    using (var writer = new StreamWriter(output, new UTF8Encoding(true), 65536))
                    {
                        writer.WriteLine("状态,A路径,B路径,A字节,B字节,差额字节(B-A),匹配规则,A名称,A快照文件,A采集时间,A收录,B名称,B快照文件,B采集时间,B收录");
                        var r = Result;
                        var meta = String.Join(",", new[] { r.Rule, A.Name, fileA, A.CapturedAt, Coverage(r.CompleteA),
                            B.Name, fileB, B.CapturedAt, Coverage(r.CompleteB) }.Select(Cell));
                        Action<string, Entry, Entry> row = (status, left, right) =>
                        {
                            token.ThrowIfCancellationRequested();
                            writer.Write(status); writer.Write(',');
                            if (left != null) writer.Write(Cell(left.Path));
                            writer.Write(',');
                            if (right != null) writer.Write(Cell(right.Path));
                            writer.Write(',');
                            if (left != null) writer.Write(left.Size.ToString(CultureInfo.InvariantCulture));
                            writer.Write(',');
                            if (right != null) writer.Write(right.Size.ToString(CultureInfo.InvariantCulture));
                            writer.Write(',');
                            if (left != null && right != null) writer.Write((right.Size - left.Size).ToString(CultureInfo.InvariantCulture));
                            writer.Write(','); writer.WriteLine(meta);
                        };
                        foreach (var item in r.OnlyA) row("仅 A 匹配到", item, null);
                        foreach (var item in r.OnlyB) row("仅 B 匹配到", null, item);
                        foreach (var item in r.PendingA) row("待核实（B 未匹配）", item, null);
                        foreach (var item in r.PendingB) row("待核实（A 未匹配）", null, item);
                        for (int i = 0; i < r.ChangedA.Count; i++) row("大小变化", r.ChangedA[i], r.ChangedB[i]);
                    }
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
                created = false;
            }
            finally { if (created) File.Delete(temp); }
        }
    }
}
