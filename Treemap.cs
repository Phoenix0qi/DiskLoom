using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DirectoryAtlas
{
    internal sealed class MapItem
    {
        public Entry Node;
        public List<Entry> Members;
        public bool IsRemainder;
        public Entry RemainderOf;
        public string GroupTitle;
        public int GroupRank;
        public long Size;
        public string Name { get { return IsRemainder ? "未展开明细" : Members != null ? (GroupTitle ?? "较小项目") + " · " + Format.N(Members.Count) : Node.Name; } }
        public string Label { get { return Node != null ? Node.SizeLabel :
            (Members != null && Members.Any(n => !n.Exact) ? "至少 " : "") + Format.Bytes(Size); } }
        public string KindLabel { get { return Node != null ? Node.Kind : IsRemainder ? TableRow.RemainderKind : GroupTitle != null ? "按文件类型汇总" : "较小项目分组"; } }
    }

    internal sealed class MapSlice
    {
        public readonly int Index;
        public readonly bool Vertical;
        public readonly MapSlice First, Second;
        public double Fraction;
        public Rect Bounds { get; private set; }
        public bool Leaf { get { return First == null; } }

        public MapSlice(int index) { Index = index; }
        public MapSlice(bool vertical, double fraction, MapSlice first, MapSlice second)
        { Vertical = vertical; Fraction = fraction; First = first; Second = second; }

        public void Arrange(Rect bounds, Action<MapSlice> visit)
        {
            Bounds = bounds;
            visit(this);
            if (Leaf) return;
            double w = bounds.Width, h = bounds.Height;
            double cut = (Vertical ? w : h) * Fraction;
            Rect a = bounds, b = bounds;
            if (Vertical) { a.Width = cut; b.X += cut; b.Width = Math.Max(0, w - cut); }
            else { a.Height = cut; b.Y += cut; b.Height = Math.Max(0, h - cut); }
            First.Arrange(a, visit);
            Second.Arrange(b, visit);
        }
    }

    internal static class Partition
    {
        // 按面积决定单独显示的项目数，其余合并为“较小项目”。
        public static List<MapItem> Items(Entry dir, double area, int limit, double minArea)
        {
            var result = new List<MapItem>();
            if (dir == null || dir.Size <= 0 || area <= 0) return result;
            if (dir.Children.Count>2048) return ManyItems(dir,area,limit,minArea);
            var grouped = DenseFiles(dir, area, limit, minArea);
            if (grouped != null) return grouped;
            var tail = new List<Entry>();
            foreach (var node in dir.Ordered)
            {
                if (node.Size == 0) break;
                if (result.Count < limit && (result.Count == 0 || node.Size / (double)dir.Size * area >= minArea))
                    result.Add(new MapItem { Node = node, Size = node.Size });
                else tail.Add(node);
            }
            AddTail(result, tail);
            if (dir.Remainder > 0) result.Add(new MapItem { IsRemainder = true, RemainderOf = dir, Size = dir.Remainder });
            return result.Where(x => x.Size > 0).OrderByDescending(x => x.Size).ToList();
        }

        // Bound candidate sorting to visible tiles. Dense folders retain their full membership.
        static List<MapItem> ManyItems(Entry dir,double area,int limit,double minArea)
        {
            var large=new List<Entry>(); var small=new List<Entry>();
            foreach(var child in dir.Children) {
                if (child.Size==0) continue;
                if (child.Size/(double)dir.Size*area>=minArea) large.Add(child); else small.Add(child);
            }
            var result=new List<MapItem>();
            if (large.Count>0) {
                large.Sort(new Analysis.SizeOrder());
                foreach(var entry in large.Take(limit)) result.Add(new MapItem{Node=entry,Size=entry.Size});
                if (large.Count>limit) small.AddRange(large.Skip(limit));
                AddTail(result,small);
            } else {
                foreach(var g in small.GroupBy(e=>e.Folder ? -1 : FileTypes.Of(e))) {
                    var members=g.ToList();
                    if (members.Count==1) AddTail(result,members);
                    else result.Add(new MapItem {Members=members,Size=members.Sum(e=>e.Size),GroupTitle=g.Key<0 ? "子目录" : FileTypes.Names[g.Key],GroupRank=result.Count});
                }
            }
            if(dir.Remainder>0) result.Add(new MapItem{IsRemainder=true,RemainderOf=dir,Size=dir.Remainder});
            return result.OrderByDescending(x=>x.Size).ToList();
        }

        static void AddTail(List<MapItem> result, List<Entry> entries)
        {
            if (entries.Count == 1) result.Add(new MapItem { Node = entries[0], Size = entries[0].Size });
            else if (entries.Count > 1) result.Add(new MapItem { Members = entries, Size = entries.Sum(n => n.Size) });
        }

        // 大量大小相近、以同一类型为主的文件，空间够时逐个画，否则按类型汇总。
        static List<MapItem> DenseFiles(Entry dir, double area, int limit, double minArea)
        {
            if (!dir.Exact || dir.Remainder != 0 || dir.Children.Count < 80 || dir.Size == 0 ||
                dir.Ordered[0].Size > dir.Size * .03 || dir.Children.Any(x => x.Folder)) return null;
            var files = dir.Ordered.TakeWhile(n => n.Size > 0).ToList();
            if (files.Count < 80) return null;
            var groups = files.GroupBy(n => n.Kind, StringComparer.OrdinalIgnoreCase)
                .Select(g => new MapItem { GroupTitle = g.Key, Members = g.ToList(), Size = g.Sum(n => n.Size) })
                .OrderByDescending(g => g.Size).ThenBy(g => g.GroupTitle, StringComparer.OrdinalIgnoreCase).ToList();
            if (groups[0].Size < dir.Size * .85) return null;
            int direct = (int)Math.Min(180, area / Math.Max(1200, minArea * 1.6));
            if (files.Count <= direct) return files.Select(n => new MapItem { Node = n, Size = n.Size }).ToList();
            var result = groups.Take(limit).ToList();
            for (int i = 0; i < result.Count; i++) result[i].GroupRank = i;
            AddTail(result, groups.Skip(limit).SelectMany(g => g.Members).ToList());
            return result.OrderByDescending(g => g.Size).ToList();
        }

        static double Worst(double min, double max, double sum, double side)
        {
            var square = side * side; var area = sum * sum;
            return Math.Max(square * max / area, area / (square * min));
        }

        public static MapSlice Plan(IList<MapItem> items, double width, double height)
        {
            if (items.Count == 0 || width <= 0 || height <= 0) return null;
            var remaining = new double[items.Count + 1];
            for (int i = items.Count - 1; i >= 0; i--) remaining[i] = items[i].Size + remaining[i + 1];
            return Strips(items, remaining, 0, width, height);
        }

        static MapSlice Strips(IList<MapItem> items, double[] remaining, int first, double w, double h)
        {
            if (first == items.Count - 1) return new MapSlice(first);
            bool column = w >= h;
            double side = column ? h : w;
            double scale = w * h / remaining[first];
            double largest = items[first].Size * scale, sum = largest;
            double score = Worst(largest, largest, sum, side);
            int end = first + 1;
            while (end < items.Count)
            {
                double next = items[end].Size * scale;
                double attempt = Worst(next, largest, sum + next, side);
                if (attempt > score) break;
                sum += next; score = attempt; end++;
            }
            MapSlice strip = new MapSlice(end - 1);
            double stripWeight = items[end - 1].Size;
            for (int i = end - 2; i >= first; i--)
            {
                stripWeight += items[i].Size;
                strip = new MapSlice(!column, items[i].Size / stripWeight, new MapSlice(i), strip);
            }
            if (end == items.Count) return strip;
            double rest = remaining[end] / remaining[first];
            var after = Strips(items, remaining, end, column ? w * rest : w, column ? h : h * rest);
            return new MapSlice(column, stripWeight / remaining[first], strip, after);
        }

        public static List<Rect> Layout(IList<MapItem> items, double width, double height)
        {
            var cells = new Rect[items.Count];
            var root = Plan(items, width, height);
            if (root != null) root.Arrange(new Rect(0, 0, width, height), node =>
            {
                if (node.Leaf) cells[node.Index] = node.Bounds;
            });
            return cells.ToList();
        }
    }

    internal enum ColorMode { Branch, Type }

    internal sealed class MapNode
    {
        public MapItem Item;
        public Rect Bounds, Header;
        public int Depth, Branch, Sibling;
        public MapNode Parent;
        public List<MapNode> Children;
        public Brush Fill;
        public bool Container { get { return Children != null; } }
        public Entry Entry { get { return Item.Node; } }
    }

    // 嵌套矩形图：一次画出 1–3 层，父目录带标题条。静态内容画在一个 DrawingVisual 中，
    // 悬停、选中等状态画在覆盖层，指针移动时不需要重建文字。
    internal sealed class MapView : FrameworkElement
    {
        readonly DrawingVisual content = new DrawingVisual(), overlay = new DrawingVisual();
        readonly VisualCollection visuals;
        readonly DispatcherTimer sizeTimer, tipTimer;
        readonly Popup tip;
        readonly TextBlock tipTitle, tipBody;
        Entry current;
        List<MapNode> roots = new List<MapNode>();
        readonly List<MapNode> flat = new List<MapNode>();
        MapNode hovered, selected;
        Entry selectedEntry, highlight;
        int maxDepth = 2;
        ColorMode colors = ColorMode.Branch;
        int highlightCategory = -1;
        readonly HashSet<MapNode> matchingTiles = new HashSet<MapNode>();
        static readonly Dictionary<string, Geometry> shapes = new Dictionary<string, Geometry>();

        public Action<MapItem> Selected, Activated, PreviewChanged, ContextRequested;
        internal ReviewLens Lens;
        public Action UpRequested;

        public MapView()
        {
            visuals = new VisualCollection(this) { content, overlay };
            Focusable = true; FocusVisualStyle = null; ClipToBounds = true;
            AutomationProperties.SetName(this, "空间分布矩形图");
            sizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            sizeTimer.Tick += delegate { sizeTimer.Stop(); Rebuild(); };
            SizeChanged += delegate { sizeTimer.Stop(); sizeTimer.Start(); };

            var stack = new StackPanel { MaxWidth = 420 };
            tipTitle = Theme.Text("", 13, Theme.TextColor, FontWeights.SemiBold); tipTitle.TextWrapping = TextWrapping.Wrap;
            tipBody = Theme.Text("", 12, Theme.Muted); tipBody.TextWrapping = TextWrapping.Wrap; tipBody.Margin = new Thickness(0, 4, 0, 0);
            tipBody.LineHeight = 19;
            stack.Children.Add(tipTitle); stack.Children.Add(tipBody);
            var card = new Border { Child = stack, Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 10, 10),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .18 } };
            tip = new Popup { Child = card, AllowsTransparency = true, Placement = PlacementMode.Relative, PlacementTarget = this,
                IsHitTestVisible = false, StaysOpen = true };
            tipTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            tipTimer.Tick += delegate { tipTimer.Stop(); if (hovered != null && IsMouseOver) ShowTip(); };
            MouseLeave += delegate { SetHover(null); tip.IsOpen = false; tipTimer.Stop(); };
            IsVisibleChanged += delegate { if (!IsVisible) tip.IsOpen = false; };
        }

        protected override int VisualChildrenCount { get { return visuals.Count; } }
        protected override Visual GetVisualChild(int index) { return visuals[index]; }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

        public Entry Folder { get { return current; } }
        public int Depth { get { return maxDepth; } set { value = Math.Max(1, Math.Min(4, value)); if (value == maxDepth) return; maxDepth = value; Rebuild(); } }
        public ColorMode Colors { get { return colors; } set { if (value == colors) return; colors = value; highlightCategory = -1; Rebuild(); } }
        public int HighlightCategory
        {
            get { return highlightCategory; }
            set
            {
                int k = colors == ColorMode.Type && value >= 0 && value < FileTypes.Count ? value : -1;
                if (highlightCategory == k) return;
                highlightCategory = k;
                FindMatches();
                DrawOverlay();
            }
        }

        static bool ContainsType(Entry item, int category)
        {
            return item.Folder ? item.TypeBytes != null && item.TypeBytes[category] > 0 : FileTypes.Of(item) == category;
        }

        void FindMatches()
        {
            matchingTiles.Clear();
            if (highlightCategory == -1) return;
            foreach (var n in flat)
            {
                if (n.Item.IsRemainder || n.Container) continue;
                if (n.Entry != null ? ContainsType(n.Entry, highlightCategory) :
                    n.Item.Members != null && n.Item.Members.Any(m => ContainsType(m, highlightCategory)))
                    matchingTiles.Add(n);
            }
        }
        public int TileCount { get { return flat.Count; } }

        public void SetFolder(Entry dir, Entry select = null)
        {
            if (current != dir) highlightCategory = -1;
            current = dir; selectedEntry = select; highlight = null;
            Rebuild();
        }

        public void Redraw() { Rebuild(); }

        public void Select(Entry entry)
        {
            selectedEntry = entry;
            selected = entry == null ? null : flat.FirstOrDefault(n => n.Entry == entry);
            DrawOverlay();
        }

        public void Highlight(Entry entry)
        {
            if (highlight == entry) return;
            highlight = entry; DrawOverlay();
        }

        public Rect? RectOf(Entry entry)
        {
            if (entry == null) return null;
            var node = flat.FirstOrDefault(n => n.Entry == entry);
            if (node != null) return node.Bounds;
            return null;
        }

        public MapItem SelectedItem { get { return selected == null ? null : selected.Item; } }

        void Rebuild()
        {
            tip.IsOpen = false;
            flat.Clear(); roots = new List<MapNode>(); hovered = null; selected = null;
            double w = ActualWidth, h = ActualHeight;
            if (current != null && w > 8 && h > 8 && current.Size > 0)
            {
                roots = Build(current, new Rect(0, 0, w, h), 0, null);
                if (selectedEntry != null) selected = flat.FirstOrDefault(n => n.Entry == selectedEntry);
            }
            FindMatches();
            DrawContent();
            DrawOverlay();
            if (PreviewChanged != null) PreviewChanged(null);
        }

        List<MapNode> Build(Entry dir, Rect area, int depth, MapNode parent)
        {
            double size = area.Width * area.Height;
            int limit = depth == 0 ? (int)Math.Max(10, Math.Min(40, size / 14000)) : (int)Math.Max(2, Math.Min(28, size / 5200));
            double minArea = depth == 0 ? Math.Max(1500, size * .0035) : Math.Max(700, size * .006);
            var items = Partition.Items(dir, size, limit, minArea);
            var cells = Partition.Layout(items, area.Width, area.Height);
            var list = new List<MapNode>(items.Count);
            double gap = depth == 0 ? 2 : 1;
            for (int i = 0; i < items.Count; i++)
            {
                var c = cells[i];
                var r = new Rect(area.X + c.X + gap, area.Y + c.Y + gap, Math.Max(0, c.Width - gap * 2), Math.Max(0, c.Height - gap * 2));
                if (r.Width < 1 || r.Height < 1) continue;
                var node = new MapNode { Item = items[i], Bounds = r, Depth = depth, Parent = parent, Sibling = i,
                    Branch = parent == null ? (items[i].Node != null && dir.Children.Count<=2048 ? items[i].Node.SiblingOrder : i) : parent.Branch };
                flat.Add(node);
                var e = items[i].Node;
                double header = depth == 0 && r.Width > 125 && r.Height > 100 ? 29 : 23;
                if (e != null && e.Folder && depth + 1 < maxDepth && e.Size > 0 && e.Children.Count > 0 && r.Width >= 76 && r.Height >= header + 34)
                {
                    var inner = new Rect(r.X + 2, r.Y + header, r.Width - 4, r.Height - header - 2);
                    node.Header = new Rect(r.X, r.Y, r.Width, header);
                    node.Children = Build(e, inner, depth + 1, node);
                    if (node.Children.Count == 0) { node.Children = null; node.Header = Rect.Empty; }
                }
                else if (items[i].Members != null && items[i].Members.Count > 1 && r.Width >= 64 && r.Height >= header + 26)
                {
                    node.Header = new Rect(r.X, r.Y, r.Width, header);
                    BuildMembers(node, new Rect(r.X + 2, r.Y + header, r.Width - 4, r.Height - header - 2));
                    if (node.Children == null || node.Children.Count == 0) { node.Children = null; node.Header = Rect.Empty; }
                }
                node.Fill = FillFor(node);
                list.Add(node);
            }
            return list;
        }

        // “较小项目”也画成容器：标题条下用小图块展示成员，而不是一块灰色。
        void BuildMembers(MapNode node, Rect area)
        {
            // Dense aggregate tiles already have a category; don't sort a million members to draw a thumbnail.
            if(node.Item.Members.Count>4096) return;
            var members = node.Item.Members.Where(m => m.Size > 0).OrderByDescending(m => m.Size).ToList();
            double total = members.Sum(m => (double)m.Size);
            if (members.Count < 2 || total <= 0) return;
            double size = area.Width * area.Height;
            int limit = (int)Math.Max(2, Math.Min(180, size / 500));
            double minArea = Math.Max(110, size * .0012);
            var items = new List<MapItem>(); var tail = new List<Entry>();
            foreach (var m in members)
            {
                if (items.Count < limit && (items.Count == 0 || m.Size / total * size >= minArea)) items.Add(new MapItem { Node = m, Size = m.Size });
                else tail.Add(m);
            }
            if (tail.Count == 1) items.Add(new MapItem { Node = tail[0], Size = tail[0].Size });
            else if (tail.Count > 1) items.Add(new MapItem { Members = tail, Size = tail.Sum(n => n.Size) });
            var cells = Partition.Layout(items, area.Width, area.Height);
            node.Children = new List<MapNode>();
            for (int i = 0; i < items.Count; i++)
            {
                var c = cells[i];
                var r = new Rect(area.X + c.X + 1, area.Y + c.Y + 1, Math.Max(0, c.Width - 2), Math.Max(0, c.Height - 2));
                if (r.Width < 1 || r.Height < 1) continue;
                var child = new MapNode { Item = items[i], Bounds = r, Depth = node.Depth + 1, Parent = node, Sibling = i,
                    Branch = node.Depth == 0 ? node.Sibling + 1 + i : node.Branch };
                flat.Add(child);
                child.Fill = FillFor(child);
                node.Children.Add(child);
            }
        }

        Brush FillFor(MapNode node)
        {
            var item = node.Item;
            if (item.IsRemainder) return Palette.Unexpanded;
            if (Lens!=null) return Lens.Fill(item,node.Depth);
            if (colors == ColorMode.Type)
            {
                if (node.Container) return Palette.Header;
                if (item.Members != null) return Palette.Type(DominantOf(item.Members));
                return Palette.Type(FileTypes.Dominant(item.Node));
            }
            if (item.Members != null && item.GroupTitle == null)
            {
                if (node.Depth == 0) return node.Container ? Palette.Header : Palette.Aggregate;
                var light = Palette.Branch(node.Branch, node.Depth + 1);
                return node.Container ? Palette.Darker(light, Appearance.IsDark ? .24 : .065) : light;
            }
            var tone = Palette.Branch(node.Branch, node.Depth, node.Depth == 0 ? 0 : node.Sibling);
            return node.Container ? Palette.Darker(tone, Appearance.IsDark ? .24 : .065) : tone;
        }

        static int DominantOf(List<Entry> members)
        {
            var sum = new long[FileTypes.Count];
            foreach (var m in members)
            {
                if (m.Folder) { if (m.TypeBytes != null) for (int k = 0; k < sum.Length; k++) sum[k] += m.TypeBytes[k]; }
                else sum[FileTypes.Of(m)] += m.Size;
            }
            int best = FileTypes.Other; long most = 0;
            for (int k = 0; k < sum.Length; k++) if (sum[k] > most) { most = sum[k]; best = k; }
            return best;
        }

        double Dip { get { return VisualTreeHelper.GetDpi(this).PixelsPerDip; } }

        FormattedText Text(string value, double size, Brush ink, FontWeight weight, double width, int lines)
        {
            var text = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(Theme.Font, FontStyles.Normal, weight, FontStretches.Normal), size, ink, Dip);
            text.MaxTextWidth = Math.Max(1, width);
            text.MaxLineCount = Math.Max(1, lines);
            text.Trimming = TextTrimming.CharacterEllipsis;
            return text;
        }

        void DrawContent()
        {
            using (var dc = content.RenderOpen())
            {
                double w = ActualWidth, h = ActualHeight;
                dc.DrawRectangle(Theme.Card, null, new Rect(0, 0, Math.Max(0, w), Math.Max(0, h)));
                foreach (var node in roots) DrawNode(dc, node);
            }
        }

        void DrawNode(DrawingContext dc, MapNode node)
        {
            var r = node.Bounds;
            double radius = node.Depth == 0 ? Math.Min(6, Math.Min(r.Width, r.Height) / 5) : Math.Min(4, Math.Min(r.Width, r.Height) / 5);
            dc.DrawRoundedRectangle(node.Fill, null, r, radius, radius);
            var solid = node.Fill as SolidColorBrush;
            var ink = solid != null ? Palette.TextOn(solid.Color) : Theme.TextColor;
            if (node.Container)
            {
                DrawHeader(dc, node, ink);
                foreach (var child in node.Children) DrawNode(dc, child);
                return;
            }
            DrawLabel(dc, node, ink);
        }

        static void Icon(DrawingContext dc, string shape, Brush ink, double x, double y, double size)
        {
            Geometry path;
            if (!shapes.TryGetValue(shape, out path))
            {
                path = Geometry.Parse(shape); path.Freeze(); shapes[shape] = path;
            }
            dc.PushTransform(new MatrixTransform(size / 20, 0, 0, size / 20, x, y));
            dc.DrawGeometry(null, new Pen(ink, 1.55) { LineJoin = PenLineJoin.Round }, path);
            dc.Pop();
        }

        void DrawHeader(DrawingContext dc, MapNode node, Brush ink)
        {
            var r = node.Header;
            double pad = r.Width > 135 ? 10 : 6, size = r.Height >= 28 ? 13 : 12;
            bool icon = r.Width >= 135;
            var sizeText = Text(node.Item.Label, size - .5, ink, FontWeights.Normal, r.Width, 1);
            bool showSize = r.Width >= sizeText.Width + pad * 2 + (icon ? 20 : 0) + size * 4.25;
            double nameWidth = r.Width - pad * 2 - (showSize ? sizeText.WidthIncludingTrailingWhitespace + 8 : 0) - (icon ? 20 : 0);
            if (nameWidth < 14) return;
            var name = Text(node.Item.Name, size, ink, FontWeights.SemiBold, nameWidth, 1);
            double y = r.Y + (r.Height - name.Height) / 2;
            if (icon) Icon(dc, node.Item.Members != null ? Theme.GroupShape : Theme.FolderShape, ink, r.X + pad - 1, r.Y + (r.Height - 15) / 2, 15);
            dc.DrawText(name, new Point(r.X + pad + (icon ? 20 : 0), y));
            if (showSize)
            {
                dc.DrawText(sizeText, new Point(r.Right - pad - sizeText.WidthIncludingTrailingWhitespace, r.Y + (r.Height - sizeText.Height) / 2));
            }
        }

        void DrawLabel(DrawingContext dc, MapNode node, Brush ink)
        {
            var r = node.Bounds;
            if (r.Width < 22 || r.Height < 18) return;
            // 把细长图块的标签沿长边排版，避免文件名和单位都只剩省略号。
            bool rotate = r.Width < 66 && r.Height > Math.Max(108, r.Width * 2.4);
            if (rotate)
            {
                dc.PushTransform(new MatrixTransform(0, 1, -1, 0, r.Right, r.Top));
                r = new Rect(0, 0, r.Height, r.Width);
            }
            else if (r.Width < 40) return;
            dc.PushClip(new RectangleGeometry(r));
            bool large = r.Width >= 288 && r.Height >= 184;
            bool big = r.Width >= 167 && r.Height >= 108;
            bool medium = r.Width >= 94 && r.Height >= 46;
            double pad = large ? 18 : big ? 13 : medium ? 9 : 5;
            double nameSize = large ? 19 : big ? 16 : medium ? 13 : 11.5;
            double width = r.Width - pad * 2;
            double icon = big && node.Entry != null ? nameSize + 2 : 0;
            double x = r.X + pad, left = x + (icon > 0 ? icon + 6 : 0);
            int lines = big && r.Height > 150 ? 2 : 1;
            var name = Text(node.Item.Name, nameSize, ink, FontWeights.SemiBold, width - (left - x), lines);
            var size = Text(node.Item.Label, large ? 17 : big ? 14 : medium ? 12 : 11, ink, FontWeights.Medium, 280, 1);
            bool showSize = width >= size.Width && r.Height >= size.Height + name.Height + 5;
            bool inline = !showSize && width >= size.Width + 64;
            if (inline) name = Text(node.Item.Name, nameSize, ink, FontWeights.SemiBold, width - size.Width - 10, 1);
            double y = r.Y + (big ? pad - 2 : Math.Min(pad, (r.Height - name.Height - (showSize ? size.Height + 1 : 0)) / 2));
            if (!showSize && !big) y = r.Y + (r.Height - name.Height) / 2;
            if (icon > 0)
                Icon(dc, node.Entry.Folder ? Theme.FolderShape : Theme.EntryShape(node.Entry), ink, x, y + Math.Max(0, (Math.Min(name.Height, nameSize * 1.36) - icon) / 2), icon);
            dc.DrawText(name, new Point(left, y));
            if (showSize) dc.DrawText(size, new Point(left + size.Width <= r.Right - pad ? left : x, y + name.Height + (big ? 4 : 1)));
            else if (inline) dc.DrawText(size, new Point(r.Right - pad - size.Width, r.Y + (r.Height - size.Height) / 2));
            if (big)
            {
                string pct = Format.Percent(node.Item.Size, current.Size);
                string share = (current.Exact ? "占当前目录 " : "占已统计空间 ") + pct;
                var foot = Text(share, large ? 13 : 12, ink, FontWeights.Normal, width, 1);
                dc.DrawText(foot, new Point(x, r.Bottom - pad - foot.Height + 1));
                if (large && node.Entry != null && node.Entry.Folder && node.Entry.FileCount > 0)
                {
                    var files = Text("已列 " + Format.N(node.Entry.FileCount) + " 个文件", 13, ink, FontWeights.Normal, 220, 1);
                    if (files.Width + foot.Width + 20 < width) dc.DrawText(files, new Point(r.Right - pad - files.Width, r.Bottom - pad - files.Height + 1));
                }
            }
            dc.Pop();
            if (rotate) dc.Pop();
        }

        void DrawOverlay()
        {
            using (var dc = overlay.RenderOpen())
            {
                if (highlightCategory >= 0)
                {
                    var dim = Theme.Brush(Appearance.IsDark ? "#72101320" : "#72FFFFFF");
                    foreach (var node in flat)
                    {
                        if (node.Container) continue;
                        if (!matchingTiles.Contains(node)) dc.DrawRoundedRectangle(dim, null, node.Bounds, 4, 4);
                        else dc.DrawRoundedRectangle(null, new Pen(Theme.Accent, 2), Inset(node.Bounds, 1), 4, 4);
                    }
                }
                if (highlight != null)
                {
                    var target = flat.FirstOrDefault(n => n.Entry == highlight);
                    if (target == null) target = flat.Where(n => n.Entry != null && highlight.IsUnder(n.Entry)).OrderByDescending(n => n.Depth).FirstOrDefault();
                    if (target != null)
                    {
                        var r = target.Bounds;
                        if(Lens==null) {
                            var veil=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight)),new RectangleGeometry(r,5,5));
                            dc.DrawGeometry(Theme.Brush(Appearance.IsDark?"#33000000":"#35FFFFFF"),null,veil);
                        }
                        dc.DrawRoundedRectangle(null, new Pen(Theme.Accent, 3), Inset(r, 1.5), 5, 5);
                        dc.DrawRoundedRectangle(null, new Pen(Brushes.White, 1), Inset(r, 3.5), 3, 3);
                    }
                }
                if (hovered != null && hovered != selected)
                {
                    var r = hovered.Container ? hovered.Header : hovered.Bounds;
                    dc.DrawRoundedRectangle(Appearance.Get("TileHover"), new Pen(Appearance.Get("TileEdge"), 1.5), Inset(r, .75), 4, 4);
                    if (hovered.Container) dc.DrawRoundedRectangle(null, new Pen(Appearance.Get("TileEdge"), 1), Inset(hovered.Bounds, .5), 5, 5);
                }
                if (selected != null)
                {
                    var r = selected.Bounds;
                    var pen = new Pen(Theme.Brush(Appearance.IsDark ? "#FFFFFF" : "#17223D"), IsKeyboardFocused ? 3 : 2.5);
                    dc.DrawRoundedRectangle(null, pen, Inset(r, 1.25), 5, 5);
                    dc.DrawRoundedRectangle(null, new Pen(Theme.Brush(Appearance.IsDark ? "#0B1220" : "#FFFFFF"), 1), Inset(r, 3), 3, 3);
                }
            }
        }

        static Rect Inset(Rect r, double d)
        {
            return new Rect(r.X + d, r.Y + d, Math.Max(0, r.Width - d * 2), Math.Max(0, r.Height - d * 2));
        }

        MapNode NodeAt(Point p)
        {
            MapNode found = null;
            var level = roots;
            while (level != null)
            {
                MapNode next = null;
                foreach (var n in level) if (n.Bounds.Contains(p)) { next = n; break; }
                if (next == null) break;
                found = next;
                if (!next.Container || next.Header.Contains(p)) break;
                level = next.Children;
            }
            return found;
        }

        public MapItem ItemAt(Point p) { var n = NodeAt(p); return n == null ? null : n.Item; }

        void SetHover(MapNode node)
        {
            if (hovered == node) return;
            hovered = node;
            DrawOverlay();
            if (PreviewChanged != null) PreviewChanged(node == null ? null : node.Item);
            if (tip.IsOpen) { if (node == null) tip.IsOpen = false; else ShowTip(); }
            else { tipTimer.Stop(); if (node != null) tipTimer.Start(); }
        }

        void ShowTip()
        {
            if (hovered == null) return;
            var item = hovered.Item;
            tipTitle.Text = item.Node != null ? item.Node.Name : item.Name;
            string body = item.KindLabel + "  ·  " + item.Label + "  ·  " + (current.Exact ? "占当前目录 " : "占已统计空间 ") + Format.Percent(item.Size, current.Size);
            if (item.Node != null && item.Node.Folder) body += "\n已列 " + Format.N(item.Node.FileCount) + " 个文件  ·  " + Format.N(item.Node.DirCount) + " 个目录";
            if (item.RemainderOf != null) body += "\n" + item.RemainderOf.Path + " 目录汇总与已列子项的差额";
            if (item.Node != null) body += "\n" + item.Node.Path;
            body += item.Node != null && item.Node.Folder ? "\n双击进入  ·  右键更多操作" : item.Members != null ? "\n双击查看成员" : "";
            tipBody.Text = body;
            MoveTip(Mouse.GetPosition(this));
            tip.IsOpen = true;
        }

        void MoveTip(Point p)
        {
            double x = p.X + 16, y = p.Y + 20;
            var card = (FrameworkElement)tip.Child;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (x + card.DesiredSize.Width > ActualWidth) x = Math.Max(0, p.X - card.DesiredSize.Width - 6);
            if (y + card.DesiredSize.Height > ActualHeight) y = Math.Max(0, p.Y - card.DesiredSize.Height - 8);
            tip.HorizontalOffset = x; tip.VerticalOffset = y;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            SetHover(NodeAt(p));
            if (tip.IsOpen) MoveTip(p);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            tip.IsOpen = false; tipTimer.Stop();
            var node = NodeAt(e.GetPosition(this));
            if (node == null) return;
            if (e.ClickCount >= 2) { if (Activated != null) Activated(node.Item); }
            else Choose(node);
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.ChangedButton == MouseButton.Middle && UpRequested != null) { UpRequested(); e.Handled = true; }
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            tip.IsOpen = false; tipTimer.Stop();
            var node = NodeAt(e.GetPosition(this));
            if (node == null) return;
            Choose(node);
            if (ContextRequested != null) ContextRequested(node.Item);
            e.Handled = true;
        }

        void Choose(MapNode node)
        {
            selected = node; selectedEntry = node == null ? null : node.Entry;
            DrawOverlay();
            if (Selected != null) Selected(node == null ? null : node.Item);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); DrawOverlay(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); DrawOverlay(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Keyboard.Modifiers != ModifierKeys.None && !(e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)) return;
            if (e.Key == Key.Enter && selected != null) { if (Activated != null) Activated(selected.Item); e.Handled = true; return; }
            if ((e.Key == Key.Apps || e.Key == Key.F10) && selected != null) { if (ContextRequested != null) ContextRequested(selected.Item); e.Handled = true; return; }
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0, dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            e.Handled = true;
            if (flat.Count == 0) return;
            if (selected == null) { Choose(roots.FirstOrDefault()); return; }
            var from = Center(selected.Bounds);
            MapNode best = null; double bestScore = double.MaxValue;
            foreach (var n in flat)
            {
                if (n == selected || n.Depth != selected.Depth) continue;
                var c = Center(n.Bounds);
                double along = (c.X - from.X) * dx + (c.Y - from.Y) * dy;
                if (along <= 1) continue;
                double across = Math.Abs((c.X - from.X) * dy) + Math.Abs((c.Y - from.Y) * dx);
                double score = along + across * 2;
                if (score < bestScore) { bestScore = score; best = n; }
            }
            if (best != null) Choose(best);
        }

        static Point Center(Rect r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        // 进入目录：新内容从原图块位置展开；返回上级：画面从子目录位置收回。
        public void ZoomIn(Rect from) { Animate(from.Width / Math.Max(1, ActualWidth), from.Height / Math.Max(1, ActualHeight), from.X, from.Y); }

        public void ZoomOut(Rect to)
        {
            if (to.Width < 1 || to.Height < 1) return;
            double sx = ActualWidth / to.Width, sy = ActualHeight / to.Height;
            Animate(sx, sy, -to.X * sx, -to.Y * sy);
        }

        void Animate(double sx, double sy, double tx, double ty)
        {
            if (double.IsNaN(sx) || double.IsNaN(sy) || sx <= 0 || sy <= 0 || !Appearance.Motion) return;
            var scale = new ScaleTransform(sx, sy);
            var move = new TranslateTransform(tx, ty);
            var group = new TransformGroup(); group.Children.Add(scale); group.Children.Add(move);
            RenderTransform = group;
            var duration = new Duration(TimeSpan.FromMilliseconds(260));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var last = new DoubleAnimation(1, duration) { EasingFunction = ease };
            last.Completed += delegate { if (RenderTransform == group) RenderTransform = Transform.Identity; };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, last);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, duration) { EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, duration) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, duration));
        }
    }
}
