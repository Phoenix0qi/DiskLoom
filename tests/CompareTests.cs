using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    // 从源码目录运行 .\build.ps1 -TestSource .\tests\CompareTests.cs -Destination "$env:TEMP\atlas-compare-tests.exe"
    // 执行生成的 exe 可在新建临时目录中查看样本、导出的表格与离屏渲染。
    internal static class Verification
    {
        const string A = @"{""name"":""剪辑工作盘"",""capturedAt"":""2026-12-01T10:00:00+08:00"",""complete"":true,""entries"":[
            {""path"":""/交付/展映版.mov"",""kind"":""file"",""bytes"":12884901888},
            {""path"":""/原片/海边采访.mov"",""kind"":""file"",""bytes"":6442450944},
            {""path"":""/原片/花絮.mp4"",""kind"":""file"",""bytes"":536870912},
            {""path"":""/配乐/工作带.wav"",""kind"":""file"",""bytes"":1073741824},
            {""path"":""/字幕/旧稿.txt"",""kind"":""file"",""bytes"":4096}
        ]}";
        const string B = @"{""name"":""剪辑工作盘"",""capturedAt"":""2026-12-08T10:00:00+08:00"",""complete"":true,""entries"":[
            {""path"":""/交付/展映版.mov"",""kind"":""file"",""bytes"":8589934592},
            {""path"":""/原片"",""kind"":""folder"",""bytes"":7516192768},
            {""path"":""/原片/海边采访.mov"",""kind"":""file"",""bytes"":6442450944},
            {""path"":""/配乐/工作带.wav"",""kind"":""file"",""bytes"":1610612736},
            {""path"":""/字幕/校对版.txt"",""kind"":""file"",""bytes"":8192}
        ]}";
        static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }

        static Snapshot Parse(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return Snapshot.Read(stream, false, false);
        }

        static void Render(CompareWindow dialog, string file, int width, int heightLimit)
        {
            var root = (FrameworkElement)dialog.Content;
            root.SetValue(Control.BackgroundProperty, Theme.Panel);
            root.Measure(new Size(width, heightLimit));
            int height = Math.Max(1, (int)Math.Ceiling(root.DesiredSize.Height));
            root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            var frame = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            frame.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            using (var stream = File.Create(file)) encoder.Save(stream);
        }

        static async Task Verify(string folder)
        {
            var a = Parse(A); var b = Parse(B);
            var token = CancellationToken.None;
            var r = Analysis.Compare(a, b, true, token);
            Check(r.CompleteA && !r.CompleteB, "Exact bytes with a remainder are incomplete");
            Check(r.Same == 1 && r.SameBytes == 6442450944L, "Same path");
            Check(r.PendingA.Count == 1 && r.PendingABytes == 536870912, "Remainder coverage");
            Check(r.OnlyA.Count == 1 && r.OnlyB.Count == 1 && r.Differences == 5, "Known missing paths");
            Check(r.Grown == 536870912 && r.Shrunk == 4294967296L, "A to B direction");
            Check(r.ChangedABytes == 13958643712L && r.ChangedBBytes == 10200547328L, "Both changed totals");
            Check(Enumerable.Range(0, r.ChangedA.Count).All(i => r.ChangedA[i].Path == r.ChangedB[i].Path), "Changed path pairs");
            var reverse = Analysis.Compare(b, a, true, token);
            Check(reverse.PendingB.Count == 1 && reverse.Shrunk == r.Grown && reverse.Grown == r.Shrunk, "Direction reversed");
            var report = new CompareReport(r, a, b, "A.json", "B.json");
            var snap = report.Derive("变化", b, r.ChangedB, token);
            Check(snap.Parent == a && snap.Root.Size == r.ChangedBBytes && snap.RootPath == null, "Return to A after showing B");
            string derivedFile = Path.Combine(folder, "changes.jsonl.gz");
            snap.SaveGzip(derivedFile, token);
            var reopened = Snapshot.Open(derivedFile);
            Check(reopened.Root.Exact && reopened.Root.Size == r.ChangedBBytes && !CompareResult.IsComplete(reopened, token),
                "Reopening a result must not mark the source as fully listed");
            var file = Path.Combine(folder, "results.csv");
            report.Export(file, token);
            var csv = File.ReadAllLines(file);
            Check(csv.Length == 6 && csv.Any(line => line.Contains(",-4294967296,")) && csv.Any(line => line.Contains("待核实")), "CSV");
            bool cancelled = false;
            try { report.Export(file, new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && File.ReadAllLines(file).SequenceEqual(csv), "Canceled export");
            var few = Parse(@"{""name"":""n"",""complete"":true,""entries"":[{""path"":""/p/a"",""kind"":""file"",""bytes"":1}]}");
            var more = Parse(@"{""name"":""m"",""complete"":true,""entries"":[
                 {""path"":""/z/A"",""kind"":""file"",""bytes"":1},{""path"":""/p/a"",""kind"":""file"",""bytes"":1}]}");
            r = Analysis.Compare(few, more, false, token);
            Check(r.Same == 1 && r.OnlyB.Single().Path == "/z/A", "Prefer an exact path before pairing duplicate names");
            r = Analysis.Compare(more, few, false, token);
            Check(r.Same == 1 && r.OnlyA.Single().Path == "/z/A", "Duplicate symmetry");
            var other = Parse(@"{""name"":""ab"",""entries"":[{""path"":""/z/A"",""kind"":""file"",""bytes"":1}]}");
            r = Analysis.Compare(few, other, false, token);
            Check(r.Same == 1 && r.Differences == 0 && !r.CompleteB, "Ignore case in name mode");
            r = Analysis.Compare(a, b, false, token);
            Check(r.PendingA.Count == 4 && r.OnlyA.Count == 0, "Uncertain match if other side is partial");
            var explicitChild = Parse(@"{""name"":""partial"",""entries"":[{""path"":""/p"",""kind"":""folder"",""complete"":true}]}");
            r = Analysis.Compare(more, explicitChild, true, token);
            Check(r.OnlyA.Single().Path == "/p/a" && r.PendingA.Single().Path == "/z/A", "Nearest folder coverage");
            Check(CompareReport.SameTime(a, Parse(A.Replace("10:00:00+08:00", "02:00:00Z"))), "Equal timestamps across offsets");
            cancelled = false;
            try { Analysis.Compare(a, b, true, new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "Canceled compare");

            string left = Path.Combine(folder, "工作盘 · 12 月 1 日.json");
            string right = Path.Combine(folder, "工作盘 · 12 月 8 日.json");
            File.WriteAllText(left, A); File.WriteAllText(right, B);
            var dialog = new CompareWindow(null, a, null, left);
            await dialog.Load(right); dialog.ByPath = true; await dialog.Run();
            var stack = (StackPanel)((ScrollViewer)dialog.Content).Content;
            var results = (StackPanel)stack.Children[stack.Children.Count - 1];
            Check(results.Children.Count >= 7, "Results visible");
            Render(dialog, Path.Combine(folder, "comparison.png"), 700, 900);
            Render(dialog, Path.Combine(folder, "narrow.png"), 420, 520);
            dialog.ByPath = false;
            Check(results.Children.Count == 0, "Mode change clears old results");
            await dialog.Run();
            Check(results.Children.Count >= 3, "Name and size compare available");
            await dialog.Load(Path.Combine(folder, "not-found.json"));
            Check(results.Children.Count == 0, "Failed load clears old results");
            dialog.Close();
        }

        [STAThread] public static int Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Init(app); Appearance.Apply(false);
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atlas-compare-" + Guid.NewGuid().ToString("N")));
            Console.WriteLine(folder.FullName);
            int code = 0;
            app.Startup += async delegate {
                try { await Verify(folder.FullName); Console.WriteLine("Comparison tests passed"); }
                catch (Exception ex) { Console.WriteLine(ex); code = 1; }
                finally { app.Shutdown(code); }
            };
            return app.Run();
        }
    }
}
