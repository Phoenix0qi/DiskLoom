// .\build.ps1 -Destination "$env:TEMP\AtlasInsightTests.exe" -TestSource "$PWD\tests\InsightTests.cs"
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static void Check(bool ok, string why)
        {
            if (!ok) throw new Exception(why);
            Console.WriteLine("OK  " + why);
        }

        [STAThread] static void Main(string[] args)
        {
            var none = CancellationToken.None;
            var source = Snapshot.Open(null);
            var unit = source.Index["/影像档案"];
            var f = InsightFacts.Collect(unit,none);
            Check(f.Largest.Count == 3 && f.Largest[0].Size == 3221225472 && f.Basis == 5368709120 &&
                Format.Percent(f.Largest[0].Size,f.Basis) == "60%", "3 GiB / 5 GiB");
            Check(!f.Brief().Contains(".mov") && !f.Brief().Contains("上午场") && !f.Brief().Contains("影像"), "No paths / names in AI summary");
            Check(f.Brief(true).Contains("仅统计对比结果"), "Subset caveat");
            var empty = InsightFacts.Collect(source.Index["/旧盘归档"],none);
            Check(empty.Basis == 0 && empty.Largest.Count == 0 && empty.Coverage().Contains("未知"), "Unknown folder size");
            var file = f.Largest[0];
            Check(!InsightFacts.Collect(file, none).Brief().Contains(file.Name), "Single file summary");
            var audio = InsightFacts.Collect(source.Index["/音频工程"],none);
            Check(audio.Hidden == 536870912 && audio.Coverage().Contains("75%"), "75% coverage");
            var all = InsightFacts.Collect(source.Root,none);
            Check(all.GapCount > 2 && all.Hidden == 536870912 && all.Basis == all.Listed && all.Coverage().Contains("未知"), "Partial coverage");
            bool canceled = false;
            try { InsightFacts.Collect(unit,new CancellationToken(true)); } catch (OperationCanceledException) { canceled = true; }
            Check(canceled, "Cancel");
            string input = @"{""name"":""Demo"",""entries"":[
              {""path"":""/p/a.txt"",""kind"":""file"",""bytes"":2000000},
              {""path"":""/q/A.txt"",""kind"":""file"",""bytes"":2000000},
              {""path"":""/q/a.txt"",""kind"":""file"",""bytes"":2000001},
              {""path"":""/p/s.txt"",""kind"":""file"",""bytes"":4},
              {""path"":""/q/s.txt"",""kind"":""file"",""bytes"":4}]}";
            var sample = Snapshot.Read(new MemoryStream(Encoding.UTF8.GetBytes(input)),false,false);
            var groups = InsightFacts.Repeats(sample,sample.Root,none);
            Check(groups.Count == 1 && groups[0].Count == 2 && groups[0].Sample.Count == 2, "Same name & size, 1 MiB limit");
            Check(InsightFacts.Repeats(sample,sample.Index["/q/s.txt"],none).Count == 1, "Single-file matching ignores limit");
            string path = Path.Combine(Path.GetTempPath(), "Atlas-" + Guid.NewGuid() + ".txt");
            try
            {
                File.WriteAllText(path,"第1行\n第2行");
                var record = new Entry("/",Path.GetFileName(path),null,false) { Size = new FileInfo(path).Length };
                Check(InsightWindow.ReadText(record,path).Contains("第2行"), "TXT line");
            }
            finally { File.Delete(path); }
            var models = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(@"{""models"":[
                {""name"":""local"",""size"":5000000000},{""name"":""cloud-1"",""size"":50000000},
                {""name"":""third"",""size"":6000000000,""remote_host"":""example.test""}]}");
            Check(InsightModel.LocalModels(models).SequenceEqual(new[] {"local"}), "Filter cloud / remote");
            if (args.Contains("--mock"))
            {
                Check(InsightModel.Ask("local", "测试", f.Brief(), none) == "模拟回复", "Local model protocol");
            }
            if (args.Length == 0 || !Directory.Exists(args[0])) return;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Init(app); Appearance.Apply(false);
            Capture(source, unit, args[0], "analysis", 0);
            Capture(source, source.Root, args[0], "analysis-all", 0);
            Capture(source, source.Root, args[0], "analysis-types", 1);
            Capture(source, source.Root, args[0], "analysis-ai", 4);
            Capture(source, source.Index["/音频工程"], args[0], "analysis-audio", 0);
            Capture(source, source.Index["/交接记录.txt"], args[0], "analysis-text", 2);
            Appearance.Apply(true);
            Capture(source, source.Root, args[0], "analysis-gaps", 3);
            app.Shutdown();
        }

        static void Capture(Snapshot source,Entry scope,string dest,string label,int tab)
        {
            var review = new HashSet<Entry>();
            var w = new InsightWindow(source,scope,e => {}) { Left = -5000, Top = -5000,
                ToggleReview = e => { if (!review.Add(e)) review.Remove(e); }, InReview = review.Contains,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
            w.Show();
            var panel = (Grid)w.Content;
            var tabs = (WrapPanel)((Grid)((Border)panel.Children[0]).Child).Children[3];
            for (int i = 0; i < 100 && !tabs.IsEnabled; i++)
            {
                Thread.Sleep(20);
                w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => {}));
            }
            Check(tabs.IsEnabled, "Window " + label);
            ((Button)tabs.Children[tab]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(panel);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = File.Create(Path.Combine(dest,label + ".png"))) png.Save(output);
            if (tab == 0)
            {
                var stack = (StackPanel)((ScrollViewer)panel.Children[1]).Content;
                var row = stack.Children.OfType<Grid>().First(g => g.Children.Count == 2 && g.Children[1] is Button);
                var plus = (Button)row.Children[1];
                plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(review.Count == 1, "Review add");
                plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(review.Count == 0, "Review remove");
            }
            w.Close();
        }
    }
}
