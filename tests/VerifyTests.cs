using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace DirectoryAtlas
{
    // 从源码目录运行 .\build.ps1 -TestSource .\tests\VerifyTests.cs -Destination "$env:TEMP\atlas-verify-tests.exe"
    // 再运行生成的 exe。仅在本次随机生成的临时目录内创建和清理测试文件。
    internal static class Verification
    {
        sealed class ProgressHook : IProgress<int>
        {
            public Action<int> OnStep;
            public void Report(int value) { if (OnStep != null) OnStep(value); }
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
        }

        static void Verify(string root, string[] names)
        {
            var group = new DuplicateGroup { Copies = new List<Entry>(), Name = "sample.txt", Size = 4 };
            foreach (var name in names)
            {
                Directory.CreateDirectory(Path.Combine(root, name));
                File.WriteAllText(Path.Combine(root, name, group.Name), name == "乙" ? "tEst" : "test");
                var dir = new Entry("/" + name, name, null, true);
                group.Copies.Add(new Entry(dir.Path + "/" + group.Name, group.Name, dir, false) { Size = group.Size });
            }

            var token = CancellationToken.None;
            var steps = new ProgressHook();
            var values = DetailsPanel.CheckCopies(root, group, token, steps);
            Check(values.All(v => v.Error == null && v.Hash != null), "All three files readable");
            Check(values[0].Hash == "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", "Known SHA-256");
            Check(values[0].Hash == values[2].Hash && values[0].Hash != values[1].Hash, "Same name and length, different contents");
            Check(DetailsPanel.ReadDigest(null, group.Copies[0], token).Hash == null, "Detached snapshot");
            Check(DetailsPanel.ReadDigest(root, new Entry("/../sample.txt", group.Name, null, false), token).Error == "无效路径", "Path escape");
            Check(DetailsPanel.ReadDigest(root, new Entry("/甲/missing", "missing", null, false), token).Hash == null, "Missing file");

            string first = Path.Combine(root, names[0], group.Name);
            steps.OnStep = i => { if (i == 2) File.WriteAllText(first, "changed"); };
            values = DetailsPanel.CheckCopies(root, group, token, steps);
            Check(values[0].Hash == null && values[0].Error == "核验时发生变化", "Changed while checking group");
            Check(DetailsPanel.ReadDigest(root, group.Copies[0], token).Error == "大小已变化", "Stale length");
            steps.OnStep = null;
            group.Copies.Add(group.Copies[1]);
            values = DetailsPanel.CheckCopies(root, group, token, steps);
            Check(values.Last().Hash == null && values.Last().Error == "重复路径", "Duplicate path");
            using (var cts = new CancellationTokenSource())
            {
                steps.OnStep = i => { if (i == 2) cts.Cancel(); };
                bool cancelled = false;
                try { DetailsPanel.CheckCopies(root, group, cts.Token, steps); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled, "Cancellation");
            }
        }

        [STAThread] public static int Main()
        {
            var names = new[] { "甲", "乙", "丙" };
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atlas-verify-" + Guid.NewGuid().ToString("N"))).FullName;
            try { Verify(root, names); Console.WriteLine("SHA-256 verification tests passed"); return 0; }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                foreach (var name in names)
                {
                    string dir = Path.Combine(root, name);
                    if (!Directory.Exists(dir)) continue;
                    File.Delete(Path.Combine(dir, "sample.txt"));
                    Directory.Delete(dir);
                }
                Directory.Delete(root);
            }
        }
    }
}
