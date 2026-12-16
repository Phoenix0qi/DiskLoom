using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed class DetailTarget
    {
        public Entry Entry;
        public MapItem Item;
        public DuplicateGroup Duplicate;
        public Entry Context;
    }

    // 右侧详情面板：取代原来的弹窗。单击选中任何图块、行或节点都会在这里显示。
    internal sealed partial class DetailsPanel : Border
    {
        readonly StackPanel stack;
        readonly ScrollViewer scroll;
        public Action<Entry> Analyze, ToggleReview, AskAI, Organize;
        public Func<Entry, bool> InReview;
        public Func<bool> AllowDelete;
        public Func<Entry, string> LocalPath;
        public Func<Snapshot> Data;
        public Action<Entry> Enter, Locate, OpenItem, Reveal, CopyPath, ScanHere, Delete;
        public Action<MapItem> OpenGroup;
        public Action Close;
        DetailTarget last;

        public DetailsPanel()
        {
            Background = Theme.Card; CornerRadius = new CornerRadius(10);
            BorderBrush = Theme.Line; BorderThickness = new Thickness(1);
            var grid = new Grid();
            Theme.Rows(grid, 40, -1);
            var head = Theme.GridCols(-1, 0);
            head.Margin = new Thickness(16, 0, 8, 0);
            Theme.Put(head, Theme.Text("详细信息", 13, Theme.TextColor, FontWeights.SemiBold));
            var close = Theme.Button("", "\uE711");
            close.Width = 28; close.Height = 28; close.MinHeight = 0; close.Padding = new Thickness(0); close.ToolTip = "收起详情面板（Ctrl+I）";
            close.Click += delegate { if (Close != null) Close(); };
            Theme.Put(head, close, 1);
            Theme.Put(grid, head);
            stack = new StackPanel { Margin = new Thickness(16, 2, 16, 16) };
            scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Theme.Put(grid, scroll, 0, 1);
            Child = grid;
            IsVisibleChanged += delegate { if (!IsVisible) CancelVerification(); };
        }

        public void Refresh() { if (last != null) Show(last); }

        public void Show(DetailTarget t)
        {
            CancelVerification();
            if (t == null || last == null || t.Entry != last.Entry || t.Duplicate != last.Duplicate || t.Item != last.Item)
                scroll.ScrollToTop();
            last = t;
            stack.Children.Clear();
            if (t == null || (t.Entry == null && t.Item == null && t.Duplicate == null))
            {
                var hint = Theme.Text("单击图块、圆弧或清单中的行，在这里查看大小、路径和最大的子项。\n\n双击进入目录，右键打开更多操作。", 12.5, Theme.Muted);
                hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 10, 0, 0); hint.LineHeight = 20;
                stack.Children.Add(hint);
                return;
            }
            if (t.Duplicate != null) { ShowDuplicate(t.Duplicate); return; }
            if (t.Entry == null) { ShowGroup(t.Item, t.Context); return; }
            ShowEntry(t.Entry, t.Context);
        }

        static UIElement Swatch(Brush fill, string shape, double size = 40)
        {
            var solid = fill as SolidColorBrush;
            var ink = solid != null ? Palette.TextOn(solid.Color) : Theme.TextColor;
            var box = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(9), Background = fill, VerticalAlignment = VerticalAlignment.Top };
            box.Child = Theme.Outline(shape, size * .5, ink);
            return box;
        }

        void Title(Brush fill, string shape, string name, string kind)
        {
            var row = Theme.GridCols(0, -1);
            row.Margin = new Thickness(0, 6, 0, 12);
            Theme.Put(row, Swatch(fill, shape));
            var names = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var title = Theme.Text(name, 15, Theme.TextColor, FontWeights.SemiBold);
            title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 64; title.TextTrimming = TextTrimming.CharacterEllipsis; title.ToolTip = name;
            names.Children.Add(title);
            var sub = Theme.Text(kind, 11.5, Theme.Muted); sub.Margin = new Thickness(0, 2, 0, 0);
            names.Children.Add(sub);
            Theme.Put(row, names, 1);
            stack.Children.Add(row);
        }

        void Big(string text)
        {
            var size = Theme.Number(text, 26, Theme.TextColor, FontWeights.SemiBold);
            stack.Children.Add(size);
        }

        void ShareLine(string label, long part, long whole, Brush color)
        {
            if (whole <= 0) return;
            var g = Theme.GridCols(-1, 0);
            g.Margin = new Thickness(0, 8, 0, 0);
            var caption = Theme.Text(label, 12, Theme.Muted);
            caption.TextTrimming = TextTrimming.CharacterEllipsis; caption.ToolTip = label;
            Theme.Put(g, caption);
            Theme.Put(g, Theme.Number(Format.Percent(part, whole), 11.5, Theme.TextColor, FontWeights.Medium), 1);
            stack.Children.Add(g);
            stack.Children.Add(Bar((double)part / whole, color, 5));
        }

        static FrameworkElement Bar(double fraction, Brush color, double height)
        {
            var track = new Border { Height = height, CornerRadius = new CornerRadius(height / 2), Background = Appearance.Get("Track"), Margin = new Thickness(0, 4, 0, 0) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, Math.Min(1, fraction)), GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - Math.Min(1, fraction)), GridUnitType.Star) });
            var fill = new Border { CornerRadius = new CornerRadius(height / 2), Background = color, MinWidth = fraction > 0 ? 2 : 0 };
            g.Children.Add(fill);
            track.Child = g;
            return track;
        }

        void Section(string text)
        {
            var t = Theme.Text(text, 12, Theme.TextColor, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 18, 0, 6);
            stack.Children.Add(t);
        }

        void Fact(string label, string value, bool selectable = false)
        {
            var g = Theme.GridCols(54, -1);
            g.Margin = new Thickness(0, 3, 0, 3);
            var l = Theme.Text(label, 12, Theme.Muted); l.VerticalAlignment = VerticalAlignment.Top;
            Theme.Put(g, l);
            if (selectable)
            {
                var box = new TextBox { Text = value, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent, Foreground = Theme.TextColor, FontFamily = Theme.Font, FontSize = 12, Padding = new Thickness(0),
                    CaretBrush = Theme.Accent };
                Theme.Put(g, box, 1);
            }
            else
            {
                var v = Theme.Text(value, 12, Theme.TextColor); v.TextWrapping = TextWrapping.Wrap;
                Theme.Put(g, v, 1);
            }
            stack.Children.Add(g);
        }

        Button AddAction(WrapPanel panel, string label, string glyph, System.Action act, bool enabled = true, string disabledHint = null, bool danger = false)
        {
            var b = Theme.Button(label, glyph, true, danger ? Appearance.Get("Danger") : null);
            b.MinHeight = 30; b.Padding = new Thickness(10, 3, 10, 3); b.Margin = new Thickness(0, 0, 6, 6);
            b.IsEnabled = enabled;
            if (!enabled && disabledHint != null) { b.ToolTip = disabledHint; ToolTipService.SetShowOnDisabled(b, true); }
            b.Click += delegate { act(); };
            panel.Children.Add(b);
            return b;
        }

        void EntryActions(Entry e, Entry context, bool local)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 14, -6, 0) };
            if (Analyze != null)
            {
                var analyse = Theme.Button(e.Folder ? "分析目录" : "分析文件",
                    "M1,17 L19,17 M4,13 L4,10 M10,13 L10,3 M16,13 L16,7", true, Appearance.Get("OnAccent"));
                analyse.Padding = new Thickness(9, 4, 9, 4); analyse.MinHeight = 32;
                analyse.Margin = new Thickness(0, 0, 6, 6);
                analyse.Background = analyse.BorderBrush = Theme.Accent;
                analyse.Click += delegate { Analyze(e); };
                actions.Children.Add(analyse);
            }
            if (e.Parent != null && ToggleReview != null)
            {
                bool marked = InReview != null && InReview(e);
                var mark = AddAction(actions, marked ? "已加入" : "待整理", marked ? "\uE73E" : "\uE710", () => ToggleReview(e));
                mark.MinHeight = 32; mark.ToolTip = (marked ? "从待整理移除" : "加入待整理") + "（Ctrl+J）";
                if (marked) { mark.Background = Theme.Active; mark.BorderBrush = Theme.ActiveLine; }
            }
            stack.Children.Add(actions);

            var links = new WrapPanel { Margin = new Thickness(-5, 0, -6, 0) };
            if (Organize!=null) AddAction(links,"整理预演","\uE8DE",()=>Organize(e)).ToolTip="预演移动、移到回收站或生成 AI 建议";
            if (AskAI!=null)
            {
                var ask=AddAction(links, "AI 解读", "\uE945", () => AskAI(e));
                ask.ToolTip="选择本机智能体或模型提问（Ctrl+Shift+K）";
            }
            if (e.Folder && e != context) AddAction(links, "进入", "\uE8A7", () => Enter(e));
            else if (local) AddAction(links, "打开", "\uE8E5", () => OpenItem(e));
            else if (context != null && e.Parent != null && context != e.Parent)
                AddAction(links, "定位", "\uE8A7", () => Locate(e));
            AddAction(links, "复制路径", "\uE8C8", () => CopyPath(e));
            if (local || (e.Folder && context != null && e.Parent != null && context != e.Parent))
            {
                var menu = Theme.Menu();
                if (context != null && e.Parent != null && context != e.Parent)
                    Theme.Item(menu, "定位到所在目录", "\uE8A7", () => Locate(e));
                if (local)
                {
                    Theme.Item(menu, "打开", "\uE8E5", () => OpenItem(e));
                    Theme.Item(menu, "在资源管理器中显示", "\uE838", () => Reveal(e));
                    if (e.Folder) Theme.Item(menu, "单独扫描", "\uE72C", () => ScanHere(e));
                    if (e.Parent != null && (AllowDelete == null || AllowDelete()))
                    {
                        Theme.Separator(menu);
                        Theme.Item(menu, "预演移到回收站", "\uE74D", () => Delete(e)).Foreground = Appearance.Get("Danger");
                    }
                }
                var more = AddAction(links, "更多", "\uE712", () => menu.IsOpen = true);
                menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                more.ContextMenu = menu;
            }
            foreach (Button link in links.Children)
            {
                link.Background = link.BorderBrush = Brushes.Transparent;
                link.Padding = new Thickness(5, 3, 5, 3); link.Margin = new Thickness(0, 0, 2, 0);
            }
            stack.Children.Add(links);
        }

        void ShowEntry(Entry e, Entry context)
        {
            var data = Data == null ? null : Data();
            var local = LocalPath == null ? null : LocalPath(e);
            Brush fill = e.Folder ? Palette.For(e) : Palette.Type(FileTypes.Of(e));
            string scope = local != null ? "本地" : "快照";
            Title(fill, Theme.EntryShape(e), e.Name, scope + "  ·  " + e.Kind);
            Big(e.SizeLabel);
            if (e.Parent != null) ShareLine((e.Parent.Exact ? "占上级目录 " : "占上级已统计空间 · ") + e.Parent.Name, e.Size, e.Parent.Size, Theme.Accent);
            if (context != null && context != e && context != e.Parent && e.IsUnder(context))
                ShareLine((context.Exact ? "占当前目录 " : "占当前已统计空间 · ") + context.Name, e.Size, context.Size, Theme.Accent);
            if (data != null && data.Used > 0 && e.Size <= data.Used.Value && e.Parent == null)
                ShareLine(e.Exact ? "占数据源已用空间" : "已统计量占数据源已用空间", e.Size, data.Used.Value, Theme.Accent);
            EntryActions(e, context, local != null);
            if (e.Folder && e.Size > 0 && e.TypeBytes != null) Composition(e);

            Section("信息");
            Fact("位置", local ?? e.Path, true);
            if (e.Folder)
            {
                Fact("已列", Format.N(e.FileCount) + " 个文件，" + Format.N(e.DirCount) + " 个文件夹");
                int folders = e.Children.Count(x => x.Folder);
                Fact("直属", Format.N(e.Children.Count - folders) + " 个文件，" + Format.N(folders) + " 个文件夹");
                Fact("总量", e.Exact ? "已知" : e.Size > 0 ? "未知，显示已统计的下限" : "未知，尚未统计到占用");
                if (e.Parent != null && data != null && data.Used > 0 && e.Size <= data.Used.Value)
                    Fact("占已用", Format.Percent(e.Size, data.Used.Value) + "（数据源）");
            }
            else
            {
                Fact("字节数", e.Size.ToString("N0") + " B");
                Fact("类型", FileTypes.Names[FileTypes.Of(e)]);
                Fact("依据", FileTypes.Basis(e));
            }

            if (e.Folder && e.Children.Count > 0) Children(e);
        }

        void Composition(Entry e)
        {
            long known = e.TypeBytes.Sum();
            long missing = e.Size - known;
            var header = Theme.GridCols(-1, 0); header.Margin = new Thickness(0, 16, 0, 7);
            Theme.Put(header, Theme.Text("类型构成", 13, Theme.TextColor, FontWeights.SemiBold));
            bool byTotal = e.Exact;
            var basis = Theme.Text("", 11.5, Theme.Muted);
            var host = new StackPanel();
            Action render = delegate
            {
                host.Children.Clear();
                basis.Text = byTotal ? "按目录总量" : "按已列文件";
                DrawComposition(host, e, byTotal ? e.Size : known, byTotal ? missing : 0);
                if (!e.Exact || missing > 0)
                {
                    var note = Theme.Text(e.Exact ? "已列文件覆盖 " + Format.Percent(known, e.Size) + "，另有 " + Format.Bytes(missing) + " 未展开。" :
                        "总量未知，按已列的 " + Format.Bytes(known) + " 计算。" + (missing > 0 ? " 另有 " + Format.Bytes(missing) + " 未展开。" : ""), 11.5, Theme.Muted);
                    note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 5, 0, 0); host.Children.Add(note);
                }
            };
            if (e.Exact && missing > 0 && known > 0)
            {
                var toggle = Theme.Button("", "\uE8AB");
                toggle.Padding = new Thickness(6, 2, 6, 2); toggle.MinHeight = 24; toggle.Background = Theme.Active;
                toggle.ToolTip = "切换占比基准"; System.Windows.Automation.AutomationProperties.SetName(toggle, "切换占比基准");
                basis.Foreground = Theme.Accent; basis.Margin = new Thickness(5, 0, 0, 0);
                ((StackPanel)toggle.Content).Children.Add(basis);
                toggle.Click += delegate { byTotal = !byTotal; render(); };
                Theme.Put(header, toggle, 1);
            }
            else Theme.Put(header, basis, 1);
            stack.Children.Add(header); stack.Children.Add(host); render();
        }

        static void DrawComposition(StackPanel host, Entry e, long total, long missing)
        {
            if (total <= 0) return;
            var bar = new Grid { Height = 9, Margin = new Thickness(0, 1, 0, 7), ClipToBounds = true };
            var order = Enumerable.Range(0, FileTypes.Count).Where(k => e.TypeBytes[k] > 0).OrderByDescending(k => e.TypeBytes[k]).ToList();
            if (missing > 0) order.Add(-1);
            host.Children.Add(bar);
            foreach (var k in order)
            {
                string name = k < 0 ? "未展开" : FileTypes.Names[k];
                Brush color = k < 0 ? Palette.Unexpanded : Palette.Type(k);
                long size = k < 0 ? missing : e.TypeBytes[k];
                string hint = name + "  ·  " + Format.Bytes(size) + " / " + Format.Bytes(total);
                int i = bar.ColumnDefinitions.Count;
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)size / total, GridUnitType.Star) });
                Theme.Put(bar, new Border { Background = color, ToolTip = hint, Margin = new Thickness(0, 0, i + 1 < order.Count ? 1 : 0, 0) }, i);
                var g = Theme.GridCols(15, -1, 0, 48); g.ToolTip = hint;
                g.Margin = new Thickness(0, 3, 0, 3);
                Theme.Put(g, new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = color, HorizontalAlignment = HorizontalAlignment.Left });
                var label = Theme.Text(name, 12, Theme.TextColor); label.TextTrimming = TextTrimming.CharacterEllipsis;
                Theme.Put(g, label, 1);
                Theme.Put(g, Theme.Number(Format.Bytes(size), 12, Theme.Muted, FontWeights.Normal), 2);
                var p = Theme.Number(Format.Percent(size, total), 12, Theme.TextColor, FontWeights.Medium);
                p.HorizontalAlignment = HorizontalAlignment.Right;
                Theme.Put(g, p, 3);
                host.Children.Add(g);
            }
        }

        void Children(Entry e)
        {
            Section("最大的子项");
            int i = 0;
            foreach (var c in e.Top(10).Where(x=>x.Size>0))
            {
                var child = c;
                var row = ListRow(Palette.Branch(i, 0), child.Name, child.SizeLabel, (double)child.Size / Math.Max(1, e.Size),
                    child.Folder ? "单击定位，双击进入" : "单击定位");
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { if (Locate != null) Locate(child); };
                row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { if (a.ClickCount == 2 && child.Folder && Enter != null) { Enter(child); a.Handled = true; } };
                stack.Children.Add(row);
                i++;
            }
            int rest = e.Children.Count - i;
            if (rest > 0)
            {
                var more = Theme.Text("另有 " + Format.N(rest) + " 项", 11, Theme.Dim);
                more.Margin = new Thickness(4, 4, 0, 0); stack.Children.Add(more);
            }
        }

        FrameworkElement ListRow(Brush color, string name, string size, double fraction, string hint)
        {
            var g = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = hint };
            Theme.Rows(g, 0, 0);
            var top = Theme.GridCols(14, -1, 0);
            Theme.Put(top, new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = color, HorizontalAlignment = HorizontalAlignment.Left });
            var n = Theme.Text(name, 12, Theme.TextColor); n.TextTrimming = TextTrimming.CharacterEllipsis;
            Theme.Put(top, n, 1);
            var s = Theme.Number(size, 11.5, Theme.Muted, FontWeights.Normal); s.Margin = new Thickness(8, 0, 0, 0);
            Theme.Put(top, s, 2);
            Theme.Put(g, top);
            var bar = Bar(fraction, color, 3); bar.Margin = new Thickness(14, 3, 0, 0);
            Theme.Put(g, bar, 0, 1);
            var host = new Border { Child = g, Padding = new Thickness(6, 5, 6, 6), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent };
            host.MouseEnter += delegate { host.Background = Appearance.Get("Hover"); };
            host.MouseLeave += delegate { host.Background = Brushes.Transparent; };
            host.Margin = new Thickness(-6, 0, -6, 0);
            return host;
        }

        void ShowGroup(MapItem item, Entry context)
        {
            if (item.IsRemainder)
            {
                Title(Palette.Neutral, Theme.GroupShape, "未展开明细", TableRow.RemainderKind);
                Big(Format.Bytes(item.Size));
                var parent = item.RemainderOf ?? context;
                if (parent != null)
                {
                    ShareLine("占 " + parent.Name, item.Size, parent.Size, Theme.Accent);
                    Fact("目录", parent.Path, true);
                }
                var t = Theme.Text("目录汇总中有这部分空间尚未分配到已列子项。导入更多子项后，相应的面积会划给这些项目。", 12, Theme.Muted);
                t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 14, 0, 0); stack.Children.Add(t);
                return;
            }
            var fill = item.GroupTitle != null ? (Brush)Palette.Type(FileTypes.OfKind(item.GroupTitle)) : Palette.Aggregate;
            Title(fill, Theme.GroupShape, item.Name, item.KindLabel);
            Big(item.Label);
            if (context != null) ShareLine("占当前目录", item.Size, context.Size, Theme.Accent);
            var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            AddAction(actions, "查看全部成员", "\uE8FD", () => OpenGroup(item));
            stack.Children.Add(actions);
            Section("最大的成员");
            int i = 0;
            foreach (var c in item.Members.OrderByDescending(x => x.Size).Take(10))
            {
                var child = c;
                var row = ListRow(Palette.Branch(i++, 1), child.Name, child.SizeLabel, (double)child.Size / Math.Max(1, item.Size), child.Folder ? "单击查看，双击进入" : "单击查看");
                row.MouseLeftButtonUp += delegate { if (Locate!=null) Locate(child); };
                row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { if (a.ClickCount == 2 && child.Folder && Enter != null) { Enter(child); a.Handled = true; } };
                stack.Children.Add(row);
            }
        }

        void ShowDuplicate(DuplicateGroup g)
        {
            Title(Palette.Type(FileTypes.Of(g.Name)), Theme.FileShape, g.Name, "疑似重复 · 名称与大小相同");
            Big(Format.Bytes(g.Size) + " × " + g.Copies.Count);
            var t = Theme.Text("多余副本的逻辑大小合计 " + Format.Bytes(g.Wasted) + "。内容和实际可释放的空间仍需确认。", 12, Theme.Muted);
            t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 8, 0, 0); t.LineHeight = 19; stack.Children.Add(t);
            VerificationSection(g);
        }
    }
}
