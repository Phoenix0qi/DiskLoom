using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    internal sealed class CompareWindow : Window
    {
        readonly Snapshot a;
        readonly string aFile;
        Snapshot b;
        string bFile;
        bool byPath, closed;
        readonly TextBlock status, rule, warning;
        readonly Button pick, run, modeName, modePath, cancel;
        readonly StackPanel sideA, sideB, results;
        readonly ScrollViewer scroll;
        CancellationTokenSource job;
        public Action<Snapshot, string> ShowResult;

        internal bool ByPath
        {
            get { return byPath; }
            set { if (job == null && value != byPath) { byPath = value; Modes(); } }
        }

        public CompareWindow(Window owner, Snapshot current, string other, string currentFile = null)
        {
            a = current; aFile = current.Parent == null ? currentFile : null;
            Title = "快照对比 · 盘序 DiskLoom"; Owner = owner;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Background = Theme.Panel; Foreground = Theme.TextColor; FontFamily = Theme.Font;
            Width = Math.Min(724, SystemParameters.WorkArea.Width - 24); MinWidth = 440;
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 24); MinHeight = 320;
            SizeToContent = SizeToContent.Height; ShowInTaskbar = false; UseLayoutRounding = true;
            SourceInitialized += delegate { Theme.TitleBar(this); };
            SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                if (e.HeightChanged && e.PreviousSize.Height > 0 && SizeToContent == SizeToContent.Height && !Double.IsNaN(Top))
                    Top += (e.PreviousSize.Height - e.NewSize.Height) / 2;
            };

            var stack = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };
            var head = Theme.GridCols(-1, 0);
            Theme.Put(head, Theme.Text("快照对比", 21, Theme.TextColor, FontWeights.SemiBold));
            pick = Theme.Button("选择 B 快照", "\uE70D", true);
            pick.Click += delegate { PickMenu(); };
            Theme.Put(head, pick, 1);
            stack.Children.Add(head);

            var pair = Theme.GridCols(-1, 32, -1);
            pair.Margin = new Thickness(0, 14, 0, 0);
            sideA = new StackPanel(); sideB = new StackPanel();
            Theme.Put(pair, SideBox(sideA));
            var arrow = Theme.Icon("\uE72A", 15, Theme.Muted);
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            Theme.Put(pair, arrow, 1);
            Theme.Put(pair, SideBox(sideB), 2);
            stack.Children.Add(pair);
            Side(sideA, "A", a, aFile, null);
            Side(sideB, "B", null, null, null);

            var modes = Theme.GridCols(0, 0);
            modeName = Theme.Button("文件名 + 大小");
            modePath = Theme.Button("相对路径");
            Theme.Put(modes, modeName); Theme.Put(modes, modePath, 1);
            modeName.Click += delegate { ByPath = false; };
            modePath.Click += delegate { ByPath = true; };
            var modeBox = Theme.Edge(modes, Theme.Background, new Thickness(1), new Thickness(2));
            modeBox.CornerRadius = new CornerRadius(9); modeBox.HorizontalAlignment = HorizontalAlignment.Left;
            var controls = Theme.GridCols(-1, 0);
            controls.Margin = new Thickness(0, 16, 0, 0);
            Theme.Put(controls, modeBox);
            run = Theme.Button("开始对比", "\uE8AB", true, Appearance.Get("OnAccent"));
            run.Background = run.BorderBrush = Theme.Accent; run.MinHeight = 34; run.Padding = new Thickness(14, 4, 14, 4);
            run.IsEnabled = false; run.IsDefault = true;
            run.Click += async delegate { await Run(); };
            Theme.Put(controls, run, 1);
            cancel = Theme.Button("取消", "\uE711", true);
            cancel.Click += delegate { Cancel(); };
            cancel.Visibility = Visibility.Collapsed;
            Theme.Put(controls, cancel, 1);
            stack.Children.Add(controls);
            rule = Note("", 8); stack.Children.Add(rule);
            warning = Note("", 6); stack.Children.Add(warning);
            status = Note("", 8); stack.Children.Add(status);
            results = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            stack.Children.Add(results);
            scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Content = scroll;
            Modes(); // 必须等结果区和状态栏创建后再初始化。
            Closed += delegate { closed = true; if (job != null) job.Cancel(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                if (job != null && cancel.IsVisible) Cancel(); else Close();
                e.Handled = true;
            };
            Loaded += async delegate {
                var check = Task.Run(() => CompareResult.IsComplete(a, CancellationToken.None));
                if (other != null) await Load(other);
                bool full = await check;
                if (!closed) Side(sideA, "A", a, aFile, full);
            };
        }

        static Border SideBox(StackPanel panel)
        {
            var box = Theme.Edge(panel, Theme.Background, new Thickness(1), new Thickness(13, 10, 13, 11));
            box.CornerRadius = new CornerRadius(9); return box;
        }

        static TextBlock Note(string text, int above, Brush color = null)
        {
            var item = Theme.Text(text, 12.5, color ?? Theme.Muted);
            item.TextWrapping = TextWrapping.Wrap; item.LineHeight = 19; item.Margin = new Thickness(0, above, 0, 0);
            return item;
        }

        static void Side(StackPanel side, string label, Snapshot data, string file, bool? complete)
        {
            side.Children.Clear();
            var head = Theme.GridCols(0, -1);
            Theme.Put(head, Theme.Text(label, 13, Theme.Accent, FontWeights.SemiBold));
            var tag = Theme.Text(data == null ? "对比对象" : !complete.HasValue ? "检查明细…" : CompareReport.Coverage(complete.Value),
                12, complete == true ? Appearance.Get("Success") : Theme.Muted);
            tag.HorizontalAlignment = HorizontalAlignment.Right;
            Theme.Put(head, tag, 1); side.Children.Add(head);
            if (data == null)
            {
                side.Children.Add(Note("选择另一份快照，查看两边列出的文件有何不同。", 12));
                return;
            }
            string name = String.IsNullOrEmpty(file) ? data.Name : Path.GetFileName(file);
            var title = Theme.Text(name, 14, Theme.TextColor, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis; title.Margin = new Thickness(0, 5, 0, 0);
            title.ToolTip = data.Name + (file == null ? "" : "\n" + file);
            side.Children.Add(title);
            var count = Note(Format.N(data.Root.FileCount) + " 个文件  ·  " + data.Root.SizeLabel, 3);
            side.Children.Add(count);
            DateTimeOffset date;
            var time = Note(DateTimeOffset.TryParse(data.CapturedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                ? date.ToString("yyyy-MM-dd HH:mm:ss zzz") : "未提供采集时间", 0);
            time.ToolTip = data.CapturedAt; side.Children.Add(time);
        }

        void SetStatus(string text, bool error = false)
        {
            status.Text = text;
            status.Foreground = error ? Appearance.Get("Danger") : Theme.Accent;
            status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void Modes()
        {
            modeName.Background = !byPath ? Theme.Active : Brushes.Transparent;
            modeName.BorderBrush = !byPath ? Theme.ActiveLine : Brushes.Transparent;
            modePath.Background = byPath ? Theme.Active : Brushes.Transparent;
            modePath.BorderBrush = byPath ? Theme.ActiveLine : Brushes.Transparent;
            AutomationProperties.SetHelpText(modeName, !byPath ? "已选" : "未选");
            AutomationProperties.SetHelpText(modePath, byPath ? "已选" : "未选");
            rule.Text = byPath
                ? "适合同一目录的两次快照。路径区分大小写，按 A → B 计算大小变化，不核对内容。"
                : "适合本地盘与网盘。忽略文件名大小写，同名等大按份数匹配，未核对内容。";
            warning.Text = b != null && CompareReport.SameTime(a, b)
                ? "两边采集时间相同。请先核对收录范围，精简快照可能省略文件。" : "";
            warning.Visibility = warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            results.Children.Clear(); results.Visibility = Visibility.Collapsed; SetStatus("");
        }

        void PickMenu()
        {
            var menu = Theme.Menu();
            Theme.Item(menu, "浏览文件…", "\uE838", async () =>
            {
                var dlg = new OpenFileDialog { Title = "选择用于对比的快照", Filter = "目录快照|*.json;*.jsonl;*.ndjson;*.gz|所有文件|*.*", CheckFileExists = true };
                if (dlg.ShowDialog(this) == true) await Load(dlg.FileName);
            });
            foreach (var f in StartPage.KnownSnapshots().Where(path => !String.Equals(path, aFile, StringComparison.OrdinalIgnoreCase)).Take(14))
            {
                if (menu.Items.Count == 1) Theme.Separator(menu);
                string file = f;
                Theme.Item(menu, Path.GetFileName(file), "\uE8A5", async () => await Load(file), true, file);
            }
            menu.PlacementTarget = pick; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        void Cancel()
        {
            if (job == null) return;
            cancel.IsEnabled = false; SetStatus("正在取消…"); job.Cancel();
        }

        async Task Work(string message, bool cancellable, Func<CancellationToken, Task> task)
        {
            if (job != null || closed) return;
            using (var cts = new CancellationTokenSource())
            {
                job = cts;
                run.IsEnabled = pick.IsEnabled = modeName.IsEnabled = modePath.IsEnabled = results.IsEnabled = false;
                run.Visibility = cancellable ? Visibility.Collapsed : Visibility.Visible;
                cancel.Visibility = cancellable ? Visibility.Visible : Visibility.Collapsed;
                cancel.IsEnabled = true;
                SetStatus(message);
                if (scroll.IsVisible) status.BringIntoView();
                try { await task(cts.Token); }
                catch (OperationCanceledException) { if (!closed) SetStatus("已取消"); }
                catch (Exception ex) { if (!closed) SetStatus("操作未完成，" + ex.Message, true); }
                finally
                {
                    job = null;
                    run.IsEnabled = b != null;
                    pick.IsEnabled = modeName.IsEnabled = modePath.IsEnabled = results.IsEnabled = true;
                    run.Visibility = Visibility.Visible; cancel.Visibility = Visibility.Collapsed;
                }
            }
        }

        internal Task Load(string file)
        {
            return Work("正在读取快照…", true, async token =>
            {
                b = null; bFile = null; Side(sideB, "B", null, null, null);
                results.Children.Clear(); results.Visibility = warning.Visibility = Visibility.Collapsed;
                var next = await Task.Run(() => Snapshot.Open(file, token), token);
                bool full = await Task.Run(() => CompareResult.IsComplete(next, token), token);
                token.ThrowIfCancellationRequested();
                b = next; bFile = file; Side(sideB, "B", b, bFile, full);
                Modes();
            });
        }

        internal Task Run()
        {
            if (b == null) return Task.FromResult(0);
            return Work("正在对比文件记录…", true, async token =>
            {
                // 执行期间保留原结果高度，避免反复点击时窗口跳动。
                var result = await Task.Run(() => Analysis.Compare(a, b, byPath, token), token);
                token.ThrowIfCancellationRequested();
                Side(sideA, "A", a, aFile, result.CompleteA);
                Side(sideB, "B", b, bFile, result.CompleteB);
                SetStatus("");
                Display(new CompareReport(result, a, b, aFile, bFile));
            });
        }

        void Display(CompareReport report)
        {
            results.Children.Clear(); results.Visibility = Visibility.Visible;
            var r = report.Result;
            var heading = Theme.GridCols(-1, 0);
            heading.Margin = new Thickness(0, 0, 0, 4);
            long pending = (long)r.PendingA.Count + r.PendingB.Count;
            var summary = Theme.Text("已匹配 " + Format.N(r.Same) + " 项  ·  " + Format.Bytes(r.SameBytes),
                14, Theme.TextColor, FontWeights.SemiBold);
            summary.TextWrapping = TextWrapping.Wrap;
            Theme.Put(heading, summary);
            if (r.Differences > 0)
            {
                var export = Theme.Button("导出差异 CSV", "\uEDE1", true);
                export.ToolTip = "导出全部 " + r.Differences.ToString("N0", CultureInfo.InvariantCulture)
                    + " 项差异与待核实记录，包含匹配规则、收录范围和两侧字节数";
                export.Click += async delegate { await Export(report); };
                Theme.Put(heading, export, 1);
            }
            results.Children.Add(heading);
            if (pending > 0)
                results.Children.Add(Note("待核实项在另一份快照中未匹配到。对侧明细不全，无法确定文件是否缺失。", 0));
            if (r.Differences == 0)
                results.Children.Add(Note(r.CompleteA && r.CompleteB ? "按当前规则，文件记录没有差异。" :
                    "已列出的记录没有差异。明细不全，无法确认两边的文件是否一致。", 2));
            Row(report, "待核实 · B 未匹配", r.PendingA, r.PendingABytes, a, Theme.Muted);
            Row(report, "待核实 · A 未匹配", r.PendingB, r.PendingBBytes, b, Theme.Muted);
            Row(report, "仅 A 列出", r.OnlyA, r.OnlyABytes, a, Theme.Accent);
            Row(report, "仅 B 列出", r.OnlyB, r.OnlyBBytes, b, Appearance.Get("Success"));
            if (r.ChangedA.Count > 0)
            {
                var text = "增加 " + Format.Bytes(r.Grown) + "  ·  减少 " + Format.Bytes(r.Shrunk);
                Row(report, "大小变化 · A → B", r.ChangedB, r.ChangedBBytes, b, Theme.Accent, text);
                for (int i = 0; i < Math.Min(3, r.ChangedA.Count); i++)
                {
                    var left = r.ChangedA[i]; var right = r.ChangedB[i];
                    var line = Theme.GridCols(-1, 0);
                    line.Margin = new Thickness(13, 4, 0, 0);
                    var path = Theme.Text(left.Path, 12, Theme.Muted);
                    path.Margin = new Thickness(0, 0, 8, 0);
                    path.TextTrimming = TextTrimming.CharacterEllipsis;
                    path.ToolTip = left.Path;
                    Theme.Put(line, path);
                    var sizes = Theme.Number(Format.Bytes(left.Size) + " → " + Format.Bytes(right.Size), 12, Theme.TextColor, FontWeights.Medium);
                    sizes.ToolTip = left.Size + " B → " + right.Size + " B";
                    Theme.Put(line, sizes, 1); results.Children.Add(line);
                }
                if (r.ChangedA.Count > 3)
                    results.Children.Add(Note("以上为前 3 项变化。导出差异 CSV 可查看所有记录。", 4));
            }
        }

        void Row(CompareReport report, string title, List<Entry> files, long bytes, Snapshot source, Brush accent, string changes = null)
        {
            if (files.Count == 0) return;
            var grid = Theme.GridCols(3, -1, 0);
            Theme.Put(grid, new Border { Background = accent, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 2) });
            var body = new StackPanel { Margin = new Thickness(10, 0, 9, 0) };
            body.Children.Add(Theme.Text(title, 13, Theme.TextColor, FontWeights.SemiBold));
            body.Children.Add(Note(Format.N(files.Count) + " 项  ·  " + (changes ?? Format.Bytes(bytes)), 1));
            Theme.Put(grid, body, 1);
            string label = source == a ? "A" : "B";
            var view = Theme.Button("查看 " + label + " 图谱", "\uECA5", true);
            view.VerticalAlignment = VerticalAlignment.Center;
            view.ToolTip = "按 " + label + " 的目录层级查看这组文件（" + Format.Bytes(bytes) + "）。可在图谱中导出快照。";
            view.Click += async delegate {
                await Work("正在生成图谱…", true, async token =>
                {
                    var derived = await Task.Run(() => report.Derive(title + "（取 " + label + "）", source, files, token), token);
                    token.ThrowIfCancellationRequested();
                    if (ShowResult != null) ShowResult(derived, derived.Origin);
                    Close();
                });
            };
            Theme.Put(grid, view, 2);
            var row = Theme.Edge(grid, Brushes.Transparent, new Thickness(0, 1, 0, 0), new Thickness(0, 9, 0, 2));
            row.Margin = new Thickness(0, 7, 0, 0);
            results.Children.Add(row);
        }

        async Task Export(CompareReport report)
        {
            var save = new SaveFileDialog { Title = "导出差异和待核实记录", Filter = "CSV 表格|*.csv",
                AddExtension = true, OverwritePrompt = true, FileName = "快照对比-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" };
            if (save.ShowDialog(this) != true) return;
            string file = save.FileName;
            await Work("正在导出差异…", true, async token =>
            {
                await Task.Run(() => report.Export(file, token), token);
                if (!closed) SetStatus("已导出 " + report.Result.Differences.ToString("N0", CultureInfo.InvariantCulture) + " 行至 " + Path.GetFileName(file));
            });
        }
    }
}
