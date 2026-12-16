using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DirectoryAtlas
{
    internal static class Theme
    {
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush;
            if (!brushes.TryGetValue(hex,out brush))
            {
                brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); brush.Freeze(); brushes.Add(hex,brush);
            }
            return brush;
        }
        public static SolidColorBrush Background {get{return Appearance.Get("Canvas");}}
        public static SolidColorBrush Panel {get{return Appearance.Get("Panel");}}
        public static SolidColorBrush Sidebar {get{return Appearance.Get("Side");}}
        public static SolidColorBrush Card {get{return Appearance.Get("Card");}}
        public static SolidColorBrush Chrome {get{return Appearance.Get("Chrome");}}
        public static SolidColorBrush Line {get{return Appearance.Get("Line");}}
        public static SolidColorBrush Muted {get{return Appearance.Get("Muted");}}
        public static SolidColorBrush Dim {get{return Appearance.Get("Dim");}}
        public static SolidColorBrush TextColor {get{return Appearance.Get("Ink");}}
        public static SolidColorBrush Accent {get{return Appearance.Get("Accent");}}
        public static SolidColorBrush Active {get{return Appearance.Get("Active");}}
        public static SolidColorBrush ActiveLine {get{return Appearance.Get("ActiveLine");}}
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        public static readonly FontFamily TitleFont = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        // 数字与正文同字体，只启用等宽数字，避免等宽编程字体与中文混排的生硬感。
        public static readonly FontFamily NumberFont = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static Style ButtonStyle, TileStyle;
        public static void Init(Application app)
        {
            Appearance.Register(app);
            ScrollIndicators.Register(); UiScale.Register();
            app.Resources["AtlasUiFont"] = Font; app.Resources["AtlasNumberFont"] = NumberFont;
            using (var stream = typeof(Theme).Assembly.GetManifestResourceStream("theme.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            ButtonStyle = (Style)app.FindResource("Action"); TileStyle=(Style)app.FindResource("Cell");
            ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement),new FrameworkPropertyMetadata(16000));
        }
        public static TextBlock Number(string value,double size,Brush color,FontWeight weight)
        {
            var text=Text(value,size,color,weight);text.FontFamily=NumberFont;
            Typography.SetNumeralAlignment(text,FontNumeralAlignment.Tabular);return text;
        }
        public static TextBlock Text(string value, double size, Brush color, FontWeight? weight = null)
        {
            return new TextBlock { Text=value, FontSize=size, Foreground=color, FontFamily=Font,
                FontWeight=weight ?? FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center };
        }
        public static TextBlock Icon(string value, double size, Brush color)
        {
            return new TextBlock { Text=value, FontSize=size, FontFamily=IconFont, Foreground=color,
                VerticalAlignment=VerticalAlignment.Center };
        }
        public static ContextMenu Menu()
        {
            return new ContextMenu { Style=(Style)Application.Current.FindResource("AtlasMenu") };
        }
        public static MenuItem Item(ContextMenu menu, string header, string glyph, Action act, bool enabled = true, string hint = null)
        {
            var item = new MenuItem { Header=header, IsEnabled=enabled, Style=(Style)Application.Current.FindResource("AtlasMenuItem") };
            if (glyph != null) item.Icon = Icon(glyph, 13, Muted);
            if (hint != null) { item.ToolTip = hint; ToolTipService.SetShowOnDisabled(item, true); }
            if (act != null) item.Click += delegate { act(); };
            menu.Items.Add(item);
            return item;
        }
        public static void Separator(ContextMenu menu)
        {
            menu.Items.Add(new Separator { Style=(Style)Application.Current.FindResource("AtlasMenuSeparator") });
        }
        public const string FolderShape="M2,6 Q2,4 4,4 L7.1,4 9,6 16.3,6 Q18.2,6 18.2,8 L18.2,14.8 Q18.2,16.8 16.3,16.8 L4,16.8 Q2,16.8 2,14.8 Z M2.4,8.2 L17.8,8.2";
        public const string FileShape="M4.4,1.5 L11.8,1.5 16.3,6 16.3,18.5 4.4,18.5 Z M11.5,1.8 L11.5,6.4 16,6.4";
        public const string GroupShape="M1.8,3 L10,3 10,17 1.8,17 Z M12.6,3 L18.3,3 18.3,8.8 12.6,8.8 Z M12.6,11.4 L18.3,11.4 18.3,17 12.6,17 Z";
        public const string DriveShape="M3.8,5 L16.2,5 18.5,13 18.5,16 1.5,16 1.5,13 Z M2,12.5 L18,12.5 M13.4,14.3 L15.8,14.3";
        public const string CameraShape="M2,7 Q2,5 4,5 L6.5,5 8,3.4 12,3.4 13.6,5 16,5 Q18,5 18,7 L18,14.7 Q18,16.5 16,16.5 L4,16.5 Q2,16.5 2,14.7 Z M13.2,10.6 A3.2,3.2 0 1 1 6.8,10.6 A3.2,3.2 0 1 1 13.2,10.6 Z";
        public const string MusicShape="M7,14.3 L7,5 16.4,2.8 16.4,12.4 M7,8 L16.4,5.7 M7,14.4 A2.6,2.2 0 1 1 1.8,14.4 A2.6,2.2 0 1 1 7,14.4 M16.4,12.5 A2.6,2.2 0 1 1 11.2,12.5 A2.6,2.2 0 1 1 16.4,12.5";
        public const string ScienceShape="M7,2.8 L13,2.8 M8.2,3 L8.2,8.4 3.3,15.5 Q2.5,17.3 4.5,17.3 L15.5,17.3 Q17.5,17.3 16.7,15.5 L11.8,8.4 11.8,3 M6.2,12.1 Q8.2,10.6 10.1,12 Q12,13.1 13.8,12.1";
        public const string FilmShape="M2,4.2 L18,4.2 18,15.8 2,15.8 Z M5.5,4.4 L5.5,15.5 M14.5,4.4 L14.5,15.5 M2,8 L5.5,8 M2,12 L5.5,12 M14.5,8 L18,8 M14.5,12 L18,12";
        public const string StackShape="M1.8,6 L10,2.4 18.2,6 10,9.7 Z M2,10 L10,13.7 18,10 M2,14 L10,17.7 18,14";
        public const string SunShape="M13,10 A3,3 0 1 1 7,10 A3,3 0 1 1 13,10 M10,1.8 L10,4 M10,16 L10,18.2 M1.8,10 L4,10 M16,10 L18.2,10 M4.2,4.2 L5.8,5.8 M14.2,14.2 L15.8,15.8 M4.2,15.8 L5.8,14.2 M14.2,5.8 L15.8,4.2";
        public const string MoonShape="M15.9,13.4 A7.3,7.3 0 0 1 7,3.2 A7.5,7.5 0 1 0 16.9,13.1 Z";
        public static string EntryShape(Entry item)
        {
            if(item.Parent==null)return DriveShape;
            int k=item.Folder ? FileTypes.FolderCategory(item) : FileTypes.Of(item);
            switch(k) {
                case 0: return FilmShape;
                case 1: return CameraShape;
                case 2: return MusicShape;
                case 4: return StackShape;
                case 9: return ScienceShape;
                default: return item.Folder ? FolderShape : FileShape;
            }
        }
        public static FrameworkElement Outline(string shape,double size,Brush color)
        {
            var drawing=new Path { Data=Geometry.Parse(shape), Stroke=color,StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round };
            var canvas=new Canvas{Width=20,Height=20};canvas.Children.Add(drawing);
            return new Viewbox{Width=size,Height=size,Child=canvas,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
        }
        public static Button Button(string label, string glyph = null, bool outlined = false, Brush ink = null)
        {
            ink=ink ?? TextColor;
            var btn = new Button { Style=ButtonStyle, Background=outlined ? Panel : Brushes.Transparent, BorderBrush=outlined ? Line : Brushes.Transparent,
                FontFamily=Font, MinHeight=30, Foreground=ink };
            var stack = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            if (glyph!=null) { FrameworkElement i=glyph.StartsWith("M",StringComparison.Ordinal)?Outline(glyph,15,ink): (FrameworkElement)Icon(glyph,13,ink); if(label.Length>0) i.Margin=new Thickness(0,0,7,0); stack.Children.Add(i); }
            if(label.Length>0) stack.Children.Add(Text(label,12.5,ink,FontWeights.Medium));
            btn.Content=stack; Motion.Install(btn); AutomationProperties.SetName(btn,label); return btn;
        }
        public static ToolTip Tip(string title,string body)
        {
            var values=new StackPanel{MaxWidth=445};
            var line=Text(title,13,TextColor,FontWeights.SemiBold); line.TextWrapping=TextWrapping.Wrap;
            values.Children.Add(line); var info=Text(body,12,Muted);info.Margin=new Thickness(0,4,0,0);info.TextWrapping=TextWrapping.Wrap;values.Children.Add(info);
            return new ToolTip { Content=values, Background=Panel, BorderBrush=ActiveLine, Foreground=TextColor, Padding=new Thickness(12,9,12,9) };
        }
        public static Grid Mark()
        {
            var g=new Grid { Width=32, Height=32, VerticalAlignment=VerticalAlignment.Center };
            var c=new Canvas{Width=64,Height=64};
            var bg=new Rectangle{Width=64,Height=64,RadiusX=16,RadiusY=16,Fill=new LinearGradientBrush(Brush("#6688FF").Color,Brush("#3943C7").Color,65)};
            c.Children.Add(bg);
            c.Children.Add(new Path{Data=Geometry.Parse("M 15,14 Q 12,14 12,17 L 12,47 Q 12,50 15,50 L 24,50 L 24,14 Z"),Fill=Brush("#FFFFFF")});
            c.Children.Add(new Path{Data=Geometry.Parse("M 29,14 L 34,14 A 18,18 0 0 1 52,30 L 29,30 Z"),Fill=Brush("#A0EDFF")});
            c.Children.Add(new Path{Data=Geometry.Parse("M 29,35 L 52,35 A 18,18 0 0 1 34,50 L 29,50 Z"),Fill=Brush("#FFCC92")});
            g.Children.Add(new Viewbox{Child=c});return g;
        }
        public static Grid GridCols(params double[] widths)
        {
            var g=new Grid();
            foreach(var n in widths) g.ColumnDefinitions.Add(new ColumnDefinition{Width=n<0 ? new GridLength(1,GridUnitType.Star) : n==0 ? GridLength.Auto : new GridLength(n)});
            return g;
        }
        public static void Rows(Grid g,params double[] heights)
        {
            foreach(var n in heights) g.RowDefinitions.Add(new RowDefinition{Height=n<0 ? new GridLength(1,GridUnitType.Star) : n==0 ? GridLength.Auto : new GridLength(n)});
        }
        public static void Put(Grid g,UIElement child,int col=0,int row=0)
        {
            Grid.SetColumn(child,col);Grid.SetRow(child,row);g.Children.Add(child);
        }
        public static void Divider(Grid grid, bool vertical, int col, int row, string label, int span = 1)
        {
            var splitter = new GridSplitter {
                ResizeDirection = vertical ? GridResizeDirection.Columns : GridResizeDirection.Rows,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = false,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                BorderBrush = Line, Background = Brushes.Transparent, KeyboardIncrement = 12,
                Template = (ControlTemplate)Application.Current.FindResource(vertical ? "VerticalEdge" : "HorizontalEdge")
            };
            AutomationProperties.SetName(splitter, label);
            splitter.ToolTip = label;
            // Start from the measured layout, then share the available space between resizable panes.
            // Auto-sized cards can finish measuring their text before the first drag.
            splitter.PreviewMouseLeftButtonDown += delegate { FlexiblePanes(grid, vertical); };
            splitter.PreviewKeyDown += delegate { FlexiblePanes(grid, vertical); };
            if (vertical) Grid.SetRowSpan(splitter, span); else Grid.SetColumnSpan(splitter, span);
            Put(grid, splitter, col, row);
        }

        static void FlexiblePanes(Grid grid, bool vertical)
        {
            if (vertical)
            {
                var panes = grid.ColumnDefinitions.Where(p => p.MinWidth > 0).ToArray();
                if (panes.All(p => p.Width.IsStar)) return;
                var widths = panes.Select(p => p.ActualWidth).ToArray();
                for (int i = 0; i < panes.Length; i++) panes[i].Width = new GridLength(widths[i], GridUnitType.Star);
            }
            else
            {
                var panes = grid.RowDefinitions.Where(p => p.MinHeight > 0).ToArray();
                if (panes.All(p => p.Height.IsStar)) return;
                var heights = panes.Select(p => p.ActualHeight).ToArray();
                for (int i = 0; i < panes.Length; i++) panes[i].Height = new GridLength(heights[i], GridUnitType.Star);
            }
            grid.UpdateLayout();
        }
        public static Border Edge(UIElement child,Brush background,Thickness stroke,Thickness pad)
        {
            return new Border{Child=child,Background=background,BorderBrush=Line,BorderThickness=stroke,Padding=pad};
        }
        public static void TitleBar(Window window)
        {
            try {
                var h=new WindowInteropHelper(window).Handle;
                if (h == IntPtr.Zero) return;
                int dark=Appearance.IsDark?1:0, caption=ColorRef(Background.Color), foreground=ColorRef(TextColor.Color);
                int corners=2;
                DwmSetWindowAttribute(h,33,ref corners,sizeof(int));
                int darkResult = DwmSetWindowAttribute(h, DwmImmersiveDarkMode, ref dark, sizeof(int));
                int captionResult = DwmSetWindowAttribute(h, DwmCaptionColor, ref caption, sizeof(int));
                if (captionResult >= 0)
                    DwmSetWindowAttribute(h, DwmTextColor, ref foreground, sizeof(int));
                else if (captionResult == InvalidArgument && darkResult >= 0 && window.IsVisible)
                {
                    // Windows 10 caches the caption until its non-client activation state changes.
                    // Suppress the intermediate paint, then draw once with the real activation state.
                    // WM_NCACTIVATE changes only the caption; keyboard focus stays where it is.
                    bool active = GetForegroundWindow() == h;
                    SendMessage(h, WM_NCACTIVATE, new IntPtr(active ? 0 : 1), new IntPtr(-1));
                    SendMessage(h, WM_NCACTIVATE, new IntPtr(active ? 1 : 0), IntPtr.Zero);
                }
            } catch (DllNotFoundException) { }
        }
        // Windows 11 22H2 起可用系统 Mica 背景。较旧的系统保持纯色底。
        public static bool MicaSupported
        {
            get
            {
                try
                {
                    var build = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string;
                    int n; return Int32.TryParse(build, out n) && n >= 22621;
                }
                catch (Exception) { return false; }
            }
        }
        public static void ApplyMica(Window window)
        {
            try
            {
                var h=new WindowInteropHelper(window).Handle;
                if (h == IntPtr.Zero) return;
                var source=HwndSource.FromHwnd(h);
                if (source != null && source.CompositionTarget != null) source.CompositionTarget.BackgroundColor = Colors.Transparent;
                int dark=Appearance.IsDark?1:0, backdrop=2;
                DwmSetWindowAttribute(h, DwmImmersiveDarkMode, ref dark, sizeof(int));
                DwmSetWindowAttribute(h, DwmSystemBackdrop, ref backdrop, sizeof(int));
            } catch (DllNotFoundException) { }
        }
        const int DwmImmersiveDarkMode = 20, DwmCaptionColor = 35, DwmTextColor = 36, DwmSystemBackdrop = 38;
        const int InvalidArgument = unchecked((int)0x80070057);
        const int WM_NCACTIVATE = 0x0086;
        static int ColorRef(Color color) { return color.R | (color.G<<8) | (color.B<<16); }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int message, IntPtr wParam, IntPtr lParam);
    }
}
