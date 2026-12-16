using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal static class Palette
    {
        static readonly Dictionary<long, SolidColorBrush> cache = new Dictionary<long, SolidColorBrush>();
        static readonly Dictionary<Color, SolidColorBrush> inks = new Dictionary<Color, SolidColorBrush>();
        public static readonly SolidColorBrush Aggregate = new SolidColorBrush();
        public static readonly SolidColorBrush Neutral = new SolidColorBrush();
        public static readonly SolidColorBrush Header = new SolidColorBrush();
        static readonly SolidColorBrush stripe = new SolidColorBrush();
        public static readonly Brush Unexpanded = Hatch();
        static readonly Color paper = Color.FromRgb(0xFF, 0xFF, 0xFF), ink = Color.FromRgb(0x14, 0x18, 0x20);
        static bool dark;

        public static void SetMode(bool isDark)
        {
            dark = isDark;
            cache.Clear(); inks.Clear();
            Aggregate.Color = Theme.Brush(dark ? "#3A424D" : "#C9D0D9").Color;
            Neutral.Color = Theme.Brush(dark ? "#313744" : "#E6EAF1").Color;
            Header.Color = Theme.Brush(dark ? "#323944" : "#D5DBE3").Color;
            stripe.Color = Theme.Brush(dark ? "#3E4652" : "#CDD4DD").Color;
        }

        public static Color Mix(Color a, Color b, double t)
        { return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t)); }

        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) { return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B); }
        public static double Contrast(Color a, Color b)
        { double first = Luminance(a), second = Luminance(b); return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05); }

        // 文字按实际填色计算，避免白字落在中等明度的色块上。
        public static SolidColorBrush TextOn(Color fill)
        {
            SolidColorBrush brush;
            if (inks.TryGetValue(fill, out brush)) return brush;
            var white = Contrast(fill, paper);
            var choice = white >= Contrast(fill, ink) ? paper : ink;
            if(Contrast(fill,choice)<4.5) choice=Contrast(fill,Colors.Black)>white ? Colors.Black : paper;
            brush = new SolidColorBrush(choice); brush.Freeze();
            inks[fill] = brush;
            return brush;
        }
        public static SolidColorBrush TileInk(SolidColorBrush fill) { return TextOn(fill.Color); }

        static SolidColorBrush Cached(long key, Func<Color> make)
        {
            SolidColorBrush brush;
            if (!cache.TryGetValue(key, out brush))
            {
                brush = new SolidColorBrush(make()); brush.Freeze(); cache[key] = brush;
            }
            return brush;
        }

        // 分支色：当前视图的每个顶层子项一个色相，越深的层级越浅（深色主题下越暗）。
        public static SolidColorBrush Branch(int index, int depth, int sibling = 0)
        {
            index = ((index % 10) + 10) % 10;
            depth = Math.Max(0, Math.Min(depth, 4));
            int variant = sibling % 3;
            long key = 1000000L + index * 100 + depth * 10 + variant;
            return Cached(key, () =>
            {
                var hue = Theme.Brush("#"+Appearance.Selected.Colors[index]).Color;
                var towards = dark ? Color.FromRgb(0x1F, 0x23, 0x2A) : Colors.White;
                double t = depth == 0 ? 0 : (dark ? .12 : .18) + (depth - 1) * .135 + variant * .105;
                return Mix(hue, towards, Math.Min(.65, t));
            });
        }

        public static SolidColorBrush Type(int category, int depth = 0)
        {
            category = Math.Max(0, Math.Min(FileTypes.Count - 1, category));
            depth = Math.Max(0, Math.Min(depth, 4));
            long key = 2000000L + category * 10 + depth;
            return Cached(key, () =>
            {
                var hue = Theme.Brush("#"+Appearance.Selected.Colors[category]).Color;
                var towards = dark ? Color.FromRgb(0x1F, 0x23, 0x2A) : Colors.White;
                return Mix(hue, towards, Math.Min(.5, depth * .1));
            });
        }

        // 容器标题条：比内部色块略深，层级清楚。
        public static SolidColorBrush Darker(SolidColorBrush brush, double amount)
        {
            long key = 3000000L + ((long)brush.Color.R << 24 | (long)brush.Color.G << 16 | (long)brush.Color.B << 8) + (long)(amount * 100);
            return Cached(key, () => Mix(brush.Color, dark ? Color.FromRgb(0x10, 0x12, 0x16) : Color.FromRgb(0x1B, 0x1F, 0x27), amount));
        }

        // 侧栏与清单使用：按所在顶层分支着色。
        public static SolidColorBrush For(Entry item)
        {
            if (item == null || item.Parent == null || item.Size == 0) return Aggregate;
            int depth = 0;
            while (item.Parent.Parent != null) { item = item.Parent; depth++; }
            return Branch(item.TintRank, Math.Min(depth, 2));
        }

        public static SolidColorBrush ForGroup(int rank) { return Branch(rank, 0); }

        static Brush Hatch()
        {
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                dc.DrawRectangle(Neutral, null, new Rect(0, 0, 8, 8));
                dc.DrawLine(new Pen(stripe, 1.2), new Point(0, 8), new Point(8, 0));
            }
            return new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 8, 8), ViewboxUnits = BrushMappingMode.Absolute };
        }
    }
}
