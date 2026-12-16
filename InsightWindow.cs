using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    internal sealed partial class InsightWindow : Window
    {
        readonly Snapshot data;
        readonly Entry scope;
        readonly Action<Entry> locate;
        public Action<Entry> ToggleReview { get; set; }
        public Func<Entry,bool> InReview { get; set; }
        readonly StackPanel body = new StackPanel { Margin = new Thickness(26, 21, 26, 20) };
        readonly ScrollViewer scroll;
        readonly WrapPanel tabs = new WrapPanel();
        readonly List<Action> pages = new List<Action>();
        readonly TextBlock status;
        readonly Button copy;
        InsightFacts facts;
        CancellationTokenSource pending;
        List<InsightFacts.Match> repeats;
        internal bool OpenAiPage { get; set; }
        internal Action<IEnumerable<Entry>> OpenPlanEditor {get;set;}
        internal readonly PlanRequest Planning;
        internal List<PlanStep> Suggestions;

        public InsightWindow(Snapshot data, Entry scope, Action<Entry> locate, PlanRequest planning=null)
        {
            Planning=planning;
            this.data = data; this.scope = scope; this.locate = locate;
            Title = scope.Folder ? "目录分析" : "文件分析";
            FontFamily = Theme.Font; Background = Theme.Panel; Foreground = Theme.TextColor;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            MinWidth = 600; MinHeight = 440;
            Width = Math.Min(790, SystemParameters.WorkArea.Width);
            Height = Math.Min(676, SystemParameters.WorkArea.Height);
            ShowInTaskbar = false; UseLayoutRounding = true;
            SourceInitialized += delegate { Theme.TitleBar(this); };
            var view = new Grid { Background = Theme.Panel }; Theme.Rows(view, 0, -1, 0); Content = view;
            var top = Theme.GridCols(0, -1, 0);
            Theme.Rows(top, 0, 0);
            Theme.Put(top, new Border { Background = Theme.Active, CornerRadius = new CornerRadius(10),
                Width = 46, Height = 46, Child = Theme.Outline(Theme.EntryShape(scope), 25, Theme.Accent) });
            var name = new StackPanel { Margin = new Thickness(13, 0, 14, 0) };
            string path = data.Name + (scope.Parent == null ? " /" : scope.Path);
            name.Children.Add(Line(scope.Name, 20, Theme.TextColor, true));
            name.Children.Add(Line(path, 12, Theme.Muted));
            Theme.Put(top, name, 1);
            var total = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            total.Children.Add(Theme.Number(scope.SizeLabel, 20, Theme.Accent, FontWeights.SemiBold));
            var detail = Theme.Text(scope.Folder ? "已列 " + Format.N(scope.FileCount) + " 个文件" : FileTypes.Names[FileTypes.Of(scope)], 12, Theme.Muted);
            detail.HorizontalAlignment = HorizontalAlignment.Right; total.Children.Add(detail);
            Theme.Put(top, total, 2);
            tabs.Margin = new Thickness(0, 16, 0, 0); tabs.IsEnabled = false;
            Tab(scope.Folder ? "谁最占空间" : "占多少空间", SizePage);
            if (scope.Folder) Tab("哪类文件最多", TypePage);
            Tab("有重复吗", DuplicatePage);
            if (scope.Folder) Tab("明细齐了吗", GapPage);
            else if (new[] { "txt", "md" }.Contains(FileTypes.Extension(scope.Name))) Tab("查找原文", TextPage);
            Tab("AI 解读", ModelPage);
            Grid.SetColumnSpan(tabs, 3); Theme.Put(top, tabs, 0, 1);
            Theme.Put(view, Theme.Edge(top, Theme.Background, new Thickness(0,0,0,1), new Thickness(26,20,22,12)));
            scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Theme.Put(view, scroll, 0, 1);
            var bottom = Theme.GridCols(-1,0,0);
            status = Theme.Text("本机统计  ·  未读取正文", 12, Theme.Muted);
            status.TextTrimming = TextTrimming.CharacterEllipsis; Theme.Put(bottom, status);
            copy = Theme.Button("复制去标识摘要", "\uE8C8", true); copy.IsEnabled = false;
            copy.ToolTip = "可粘贴给 AI。仅含类别、数量和容量，省去路径、文件名和正文。";
            copy.Click += delegate { status.Text = Shell.Copy(InsightModel.Instruction + "\r\n\r\n" + facts.Brief(data.Parent != null)) ?
                "已复制统计摘要，不含名称、路径或正文" : "剪贴板忙，请重试"; };
            Theme.Put(bottom, copy, 1);
            var close = Theme.Button("关闭"); close.IsCancel = true; close.Margin = new Thickness(8,0,0,0);
            close.Click += delegate { Close(); }; Theme.Put(bottom, close, 2);
            Theme.Put(view, Theme.Edge(bottom, Theme.Background, new Thickness(0,1,0,0), new Thickness(26,12,20,12)), 0, 2);
            if(Planning!=null) {
                tabs.Visibility=Visibility.Collapsed; copy.Visibility=Visibility.Collapsed;
                Title="AI 整理建议"; question="按类别和用途安排整理顺序。只移动有充分依据的项目，同一项目的资料尽量放在一起。";
                name.Children.Clear(); name.Children.Add(Line("AI 整理建议",20,Theme.TextColor,true));
                name.Children.Add(Line("范围限定在勾选的 "+Planning.Items.Length+" 项。建议只会进入预演。",12,Theme.Muted));
                total.Children.Clear();total.Children.Add(Theme.Number(Format.Bytes(Planning.Items.Sum(e=>e.Size)),19,Theme.Accent,FontWeights.SemiBold));
            }
            Loaded += delegate { if(Planning==null) LoadFacts(); else ModelPage(); };
            Closed += delegate { Cancel(); };
        }

        void Cancel()
        {
            if (pending == null) return;
            var old = pending; pending = null; old.Cancel();
        }

        async void Run<T>(Func<CancellationToken,T> work, Action<T> done, Action<string> fail)
        {
            Cancel();
            using (var current = new CancellationTokenSource())
            {
                pending = current;
                T result;
                try { result = await Task.Run(() => work(current.Token), current.Token); }
                catch (Exception e)
                {
                    if (current != pending) return;
                    pending = null;
                    fail(e is IOException ? e.Message : "无法完成，请检查数据或本机服务后重试。");
                    return;
                }
                if (pending != current) return;
                pending = null;
                done(result);
            }
        }

        void LoadFacts()
        {
            Note("正在按文件大小和类型统计…");
            Run(t => InsightFacts.Collect(scope,t), f =>
            {
                facts = f; tabs.IsEnabled = copy.IsEnabled = true; ShowPage(OpenAiPage ? pages.Count-1 : 0);
            }, error => { body.Children.Clear(); Note(error); });
        }

        void Tab(string title, Action page)
        {
            int i = pages.Count;
            pages.Add(page);
            var b = Theme.Button(title, title == "AI 解读" ? "\uE945" : null);
            b.Margin = new Thickness(0, 0, 4, 3);
            b.Click += delegate { ShowPage(i); };
            tabs.Children.Add(b);
        }

        void ShowPage(int i)
        {
            Cancel(); aiBusy=false; checking=false; body.Children.Clear(); scroll.ScrollToTop();
            for (int k = 0; k < tabs.Children.Count; k++)
            {
                var b = (Button)tabs.Children[k];
                b.Background = k == i ? Theme.Active : Brushes.Transparent;
                b.BorderBrush = k == i ? Theme.ActiveLine : Brushes.Transparent;
                foreach (var t in ((StackPanel)b.Content).Children.OfType<TextBlock>())
                    t.Foreground = k == i ? Theme.Accent : Theme.Muted;
            }
            status.Text = data.Parent == null ? "本机统计  ·  只读" : "仅统计对比结果中列出的文件";
            pages[i]();
        }

        static TextBlock Line(string text, double size, Brush ink, bool bold = false)
        {
            var t = Theme.Text(text, size, ink, bold ? FontWeights.SemiBold : FontWeights.Normal);
            t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = text;
            return t;
        }

        TextBlock Note(string text, bool heading = false)
        {
            var t = Theme.Text(text, heading ? 18 : 13, heading ? Theme.TextColor : Theme.Muted, heading ? FontWeights.SemiBold : FontWeights.Normal);
            t.TextWrapping = TextWrapping.Wrap; t.LineHeight = heading ? 26 : 21;
            t.Margin = new Thickness(0,0,0,heading ? 5 : 12);
            body.Children.Add(t); return t;
        }

        void Label(string text)
        {
            var t = Line(text, 12, Theme.Muted, true); t.Margin = new Thickness(0, 10, 0, 7);
            body.Children.Add(t);
            body.Children.Add(new Border { Height = 1, Background = Theme.Line });
        }

        static Grid Meter(long value, long total, Brush fill)
        {
            var bar = new Grid { Height = 7, Background = Appearance.Get("Track"), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0) };
            double part = total > 0 ? (double)value / total : 0;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
            bar.Children.Add(new Border { Background = fill });
            return bar;
        }

        void Row(Entry e, string title, string sub, string size, long bytes, long basis, Brush fill, int rank = 0, bool allowReview = true)
        {
            var row = Theme.GridCols(35,-1,rank > 0 ? 0 : 118,92,basis > 0 ? 65 : 0,25);
            if (rank == 0) Theme.Put(row, Theme.Outline(e.Folder ? Theme.FolderShape : Theme.FileShape, 18, fill));
            else
            {
                var number = Theme.Number(rank.ToString("00"),12,Palette.TileInk((SolidColorBrush)fill),FontWeights.SemiBold);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                Theme.Put(row, new Border { Background = fill, CornerRadius = new CornerRadius(5), Width = 25, Height = 25,
                    HorizontalAlignment = HorizontalAlignment.Left, Child = number });
            }
            var names = new StackPanel();
            names.Children.Add(Line(title, 13.5, Theme.TextColor, true));
            names.Children.Add(Line(sub, 11.5, Theme.Muted));
            Theme.Put(row, names, 1);
            if (basis > 0 && rank == 0) Theme.Put(row, Meter(bytes, basis, fill), 2);
            else { Grid.SetColumnSpan(names, 2); }
            var n = Theme.Number(size, 13.5, Theme.TextColor, FontWeights.SemiBold);
            n.HorizontalAlignment = HorizontalAlignment.Right; Theme.Put(row, n, 3);
            var pct = Theme.Number(basis > 0 ? Format.Percent(bytes,basis) : "", 12, Theme.Muted, FontWeights.Normal);
            pct.HorizontalAlignment = HorizontalAlignment.Right; Theme.Put(row, pct, 4);
            var arrow = Theme.Icon("\uE76C", 12, Theme.Accent); arrow.HorizontalAlignment = HorizontalAlignment.Right;
            Theme.Put(row, arrow, 5);
            var button = new Button { Style = Theme.ButtonStyle, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = row, Padding = new Thickness(6, 8, 8, 8), ToolTip = "在图中定位  " + e.Path + "\n" + e.Size.ToString("N0") + " B" };
            AutomationProperties.SetName(button, title + " " + size + " 在图中定位 " + e.Path);
            button.Click += delegate { Close(); locate(e); };
            if (e.Parent == null || ToggleReview == null || InReview == null || !allowReview)
            {
                if (e.Parent == null && ToggleReview != null) button.Margin = new Thickness(0,0,42,0);
                body.Children.Add(button); return;
            }
            var line = Theme.GridCols(-1,0);
            Theme.Put(line, button);
            var mark = Theme.Button("", null, false);
            mark.Margin = new Thickness(6,0,0,0); mark.VerticalAlignment = VerticalAlignment.Center;
            Action sync = delegate
            {
                bool saved = InReview(e);
                string label = saved ? "移出待整理" : "加入待整理";
                mark.Content = Theme.Icon(saved ? "\uE73E" : "\uE710", 14, saved ? Theme.Accent : Theme.Muted);
                mark.Background = saved ? Theme.Active : Theme.Background;
                mark.ToolTip = label + "  ·  " + e.Name;
                AutomationProperties.SetName(mark, label + " " + e.Name);
            };
            mark.Click += delegate
            {
                ToggleReview(e); sync();
                status.Text = (InReview(e) ? "已加入待整理  ·  " : "已移出待整理  ·  ") + e.Name;
            };
            sync(); Theme.Put(line, mark, 1); body.Children.Add(line);
        }

        // 按真实份额累计，不给小文件虚构最小面积。零字节和过窄的项目仍可从排行进入。
        void FileStrip()
        {
            if (facts.Basis <= 0) return;
            var strip = new Grid { Height = 56, Margin = new Thickness(0,4,0,9), ClipToBounds = true };
            long shown = 0;
            for (int i = 0; i < facts.Largest.Count; i++)
            {
                var e = facts.Largest[i];
                if (e.Size == 0) break;
                shown += e.Size;
                strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)e.Size / facts.Basis, GridUnitType.Star) });
                var fill = Palette.Branch(i,0);
                var desc = (i + 1).ToString("00") + "    " + Format.Percent(e.Size,facts.Basis);
                var label = Theme.Number(desc, 14, Palette.TileInk(fill), FontWeights.SemiBold);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                var segment = new Button { Style = Theme.ButtonStyle, Padding = new Thickness(0),
                    Background = fill, Margin = new Thickness(0,0,2,0), Content = label,
                    ToolTip = e.Name + "\n" + e.SizeLabel + "  ·  " + Format.Percent(e.Size, facts.Basis) };
                int rank = i + 1;
                segment.SizeChanged += delegate
                {
                    label.Text = segment.ActualWidth >= 110 ? desc : segment.ActualWidth >= 36 ? rank.ToString("00") : "";
                };
                AutomationProperties.SetName(segment, "定位 " + e.Name + " " + Format.Percent(e.Size,facts.Basis));
                segment.Click += delegate { Close(); locate(e); };
                Theme.Put(strip, segment, i);
            }
            long rest = facts.Listed - shown;
            Action<long,Brush,string> add = (bytes, ink, title) =>
            {
                if (bytes <= 0) return;
                strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)bytes / facts.Basis, GridUnitType.Star) });
                var t = Theme.Text(title,12,Theme.TextColor,FontWeights.SemiBold);
                t.HorizontalAlignment = HorizontalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis;
                var box = new Border { Background = ink, CornerRadius = new CornerRadius(6),
                    ToolTip = title + "  ·  " + Format.Bytes(bytes), Child = t, ClipToBounds = true };
                box.SizeChanged += delegate { t.Visibility = box.ActualWidth > 74 ? Visibility.Visible : Visibility.Hidden; };
                Theme.Put(strip, box, strip.ColumnDefinitions.Count - 1);
            };
            add(rest, Palette.Aggregate, "其余文件");
            if (scope.Exact) add(facts.Hidden, Palette.Unexpanded, "未展开");
            body.Children.Add(strip);
        }

        void SizePage()
        {
            if (!scope.Folder)
            {
                var p = scope.Parent;
                Note(p.Exact && p.Size > 0 ? "占上级目录总量的 " + Format.Percent(scope.Size,p.Size) : "上级目录" + (p.Exact ? "为 0 B" : "总量未知"), true);
                Note("上级目录含子目录合计 " + p.SizeLabel + "，共列出 " + Format.N(p.FileCount) + " 个文件。");
                Label("选中文件  ·  点击定位");
                Row(scope, scope.Name, scope.Path, scope.SizeLabel, scope.Size, p.Exact ? p.Size : 0, Palette.Type(FileTypes.Of(scope)));
                Row(p, p.Name, p.Path, p.SizeLabel, p.Size, 0, Theme.Accent);
                return;
            }
            if (facts.Largest.Count == 0) { Note("这个目录没有列出文件", true); Note(facts.Coverage()); return; }
            var best = facts.Largest[0];
            var heading = Theme.GridCols(-1,0); heading.HorizontalAlignment = HorizontalAlignment.Left;
            Theme.Put(heading, Line(best.Size > 0 ? best.Name : "已列文件均为 0 B",20,Theme.TextColor,true));
            if (best.Size > 0)
                Theme.Put(heading, Line(" 占" + facts.BasisName + "的 " + Format.Percent(best.Size,facts.Basis),20,Theme.TextColor,true),1);
            heading.Margin = new Thickness(0,0,0,5); body.Children.Add(heading);
            Note("已列文件中最大的一项为 " + best.SizeLabel + (facts.Basis > 0 ? "，" + facts.BasisName + "共 " + Format.Bytes(facts.Basis) : "") +
                "。" + (scope.Exact ? facts.Coverage() : "目录总量未知。"));
            FileStrip();
            Label((scope.FileCount > 8 ? "最大的 8 个文件" : "按文件大小排序") + "  ·  含子目录  ·  点击行在图中定位" + (ToggleReview != null ? "  ·  点 ＋ 加入待整理" : ""));
            int i = 0;
            foreach (var e in facts.Largest)
            {
                i++;
                Row(e, e.Name, e.Parent.Path, e.SizeLabel, e.Size, facts.Basis, Palette.Branch(i-1,0), i);
            }
        }

        void TypePage()
        {
            var kinds = facts.Categories().ToArray();
            if (kinds.Length == 0) { Note("没有可分类的文件", true); Note(facts.Coverage()); return; }
            int max = facts.Count.Max();
            var tied = kinds.Where(k => facts.Count[k] == max).Select(k => FileTypes.Names[k]).ToArray();
            Note(String.Join("、",tied) + (tied.Length == 1 ? "数量最多，共 " : "并列最多，各有 ") + Format.N(max) + " 个文件", true);
            Note("按扩展名分类，百分比以" + facts.BasisName + "为准。" + facts.Coverage());
            Label("按类型总大小排序  ·  点击行定位该类最大的文件");
            foreach (var k in kinds)
            {
                var e = facts.TypeExample[k]; long bytes = scope.TypeBytes[k];
                Row(e, FileTypes.Names[k] + "    " + Format.N(facts.Count[k]) + " 个", "最大文件  " + e.Name + "  ·  " + e.SizeLabel, Format.Bytes(bytes), bytes, facts.Basis, Palette.Type(k), 0, false);
            }
        }

        void GapPage()
        {
            Note(scope.Exact ? "目录总量 " + scope.SizeLabel : "目录至少已统计 " + Format.Bytes(scope.Size), true);
            Note(facts.Coverage() + "占用按逻辑大小计算，未展开部分无法按文件名、类型或重复情况核对。");
            if (scope.Size > 0)
            {
                var meter = Meter(facts.Listed, scope.Size, Theme.Accent);
                meter.Background = Palette.Unexpanded; meter.Margin = new Thickness(0,4,0,10); meter.Height = 14;
                body.Children.Add(meter);
                Note("文件明细 " + Format.Bytes(facts.Listed) + "    /    已统计 " + Format.Bytes(scope.Size) + "    ·    斜纹表示只有汇总的部分");
            }
            if (facts.GapCount == 0) return;
            Label("需核实的目录共 " + Format.N(facts.GapCount) + " 个  ·  按本层未展开大小列出前 " + facts.Gaps.Count + " 个");
            foreach (var e in facts.Gaps)
                Row(e, e.Name, e.Path, e.Remainder > 0 ? Format.Bytes(e.Remainder) : "未标完整", e.Remainder, 0, Theme.Accent);
        }

        void DuplicatePage()
        {
            if (repeats == null)
            {
                Note("正在核对名称与字节数，切换问题即可取消…");
                Run(t => InsightFacts.Repeats(data, scope, t), groups => { repeats = groups; body.Children.Clear(); DuplicatePage(); },
                    msg => { body.Children.Clear(); Note(msg); });
                return;
            }
            Note(repeats.Count == 0 ? "已检查的文件中没有匹配项" : "这些文件同名、大小相同，内容待核实", true);
            Note((scope.Folder ? "检查当前目录及子目录中 至少 1 MiB 的已列文件，按组内合计大小展示前 6 组。" : "在整份快照中查找与选中文件同名同大小的文件。") +
                "文件名忽略大小写。未核对内容，不能据此判断可释放容量。");
            foreach (var group in repeats)
            {
                Label(group.Count + " 份  ·  合计 " + Format.Bytes(group.Total) + "  ·  显示 " + group.Sample.Count + " 份");
                foreach (var e in group.Sample)
                    Row(e, e == scope ? "当前选中  ·  " + e.Name : e.Name, e.Parent.Path, e.SizeLabel, e.Size, 0, Palette.Type(FileTypes.Of(e)));
            }
        }

        static TextBox Input(string value, string name)
        {
            var box = new TextBox { Text = value, FontFamily = Theme.Font, Foreground = Theme.TextColor,
                Background = Theme.Panel, BorderBrush = Theme.Line, CaretBrush = Theme.Accent, Padding = new Thickness(8,6,8,6),
                FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 500 };
            AutomationProperties.SetName(box,name); return box;
        }

        static Button Primary(string label)
        {
            var b = Theme.Button(label, null, true, Appearance.Get("OnAccent"));
            b.Background = b.BorderBrush = Theme.Accent; b.Margin = new Thickness(8,0,0,0); return b;
        }

        void TextPage()
        {
            Note("在本地文本里查找关键词", true);
            Note("快照不含正文。请选择本地同名、同大小的 TXT 或 Markdown 文件。仅在此窗口显示匹配行，不加入 AI 摘要。");
            if (scope.Size > 2097152) { Note("当前支持不超过 2 MiB 的文本文件。"); return; }
            var select = Theme.Button("选择并读取本地文件…", Theme.FileShape, true); select.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(select);
            var hint = Note(""); hint.Margin = new Thickness(0, 10, 0, 10);
            select.Click += delegate
            {
                var picker = new OpenFileDialog { Filter = "文本文件|*.txt;*.md", CheckFileExists = true, Title = "选择 " + scope.Name };
                if (picker.ShowDialog(this) != true) return;
                string path = picker.FileName;
                select.IsEnabled = false; hint.Text = "正在读取…";
                Run(t => ReadText(scope, path), contents =>
                {
                    hint.Text = path + "\n同名和大小相同无法证明内容与快照一致。";
                    body.Children.Remove(select);
                    var find = Theme.GridCols(-1,0); var search = Primary("查找");
                    var q = Input("", "查找原文关键词"); Theme.Put(find,q); Theme.Put(find,search,1); body.Children.Add(find);
                    var count = Note("输入关键词，按回车查找。");
                    var matches = new StackPanel(); body.Children.Add(matches);
                    q.KeyDown += (s,e) => { if (e.Key == Key.Enter) { e.Handled = true; search.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } };
                    search.Click += delegate
                    {
                        matches.Children.Clear();
                        string key = q.Text.Trim();
                        if (key.Length == 0) { count.Text = "请输入关键词。"; return; }
                        int n = 0, i = 0; string line;
                        using (var reader = new StringReader(contents))
                            while ((line = reader.ReadLine()) != null)
                            {
                                i++;
                                int at = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                                if (at < 0 || ++n > 50) continue;
                                int start = Math.Max(0, at - 80), end = Math.Min(line.Length, at + key.Length + 100);
                                var match = Theme.Text("第 " + i + " 行    " + (start > 0 ? "…" : "") + line.Substring(start, at-start),13, Theme.TextColor);
                                match.Inlines.Add(new System.Windows.Documents.Run(line.Substring(at,key.Length))
                                    { Background = Theme.Active, Foreground = Theme.Accent, FontWeight = FontWeights.SemiBold });
                                match.Inlines.Add(line.Substring(at + key.Length, end - at - key.Length) + (end < line.Length ? "…" : ""));
                                match.TextWrapping = TextWrapping.Wrap; match.Margin = new Thickness(0,0,0,9); matches.Children.Add(match);
                            }
                        count.Text = "匹配 " + Format.N(n) + " 行" + (n > 50 ? "，显示前 50 行" : "");
                    };
                    q.Focus();
                }, error => { select.IsEnabled = true; hint.Text = error; });
            };
        }

        internal static string ReadText(Entry entry, string path)
        {
            if (!String.Equals(System.IO.Path.GetFileName(path), entry.Name, StringComparison.OrdinalIgnoreCase))
                throw new IOException("文件名不匹配，请选择 " + entry.Name);
            if (path.StartsWith(@"\\") || new DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType == DriveType.Network ||
                (File.GetAttributes(path) & FileAttributes.Offline) != 0) throw new IOException("请选择已下载到本机的文本文件。");
            using (var file = File.OpenRead(path))
            {
                if (file.Length != entry.Size || file.Length > 2097152) throw new IOException("文件大小与快照不符或超过 2 MiB。");
                try
                {
                    using (var reader = new StreamReader(file, new UTF8Encoding(false, true), true))
                    {
                        string text = reader.ReadToEnd();
                        if (text.IndexOf('\0') >= 0) throw new IOException("请选择 UTF-8 文本。");
                        return text;
                    }
                }
                catch (DecoderFallbackException) { throw new IOException("无法解码，请使用 UTF-8 文本。"); }
            }
        }
    }
}
