using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    internal sealed class SideRow : System.ComponentModel.INotifyPropertyChanged
    {
        bool linked;
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        public bool Linked {
            get {return linked;}
            set {
                if(linked==value)return;
                linked=value;
                var change=PropertyChanged;
                if(change!=null)change(this,new System.ComponentModel.PropertyChangedEventArgs("Linked"));
            }
        }
        public Entry Item; public int Depth, More; public bool Expanded, HasFolders;
        public string Label { get { return More > 0 ? "更多目录（" + Format.N(More) + "）" : Item.Name; } }
        public string Hint { get { return More > 0 ? "显示下一批目录" : Item.Path + "\n" + Item.SizeLabel + "  ·  " +
            (Item.Parent == null ? "占清单已统计空间 " : "占父目录已统计空间 ") + Share; } }
        public string Chevron { get { return Expanded ? "\uE70D" : "\uE76C"; } }
        public string Drawing { get { return More > 0 ? Theme.GroupShape : Theme.EntryShape(Item); } }
        public Brush Marker { get { return More > 0 ? Palette.Aggregate : Palette.For(Item); } }
        public double Fraction { get { return More > 0 || Item.Size == 0 ? 0 : Item.Parent == null ? 1 : (double)Item.Size / Item.Parent.Size; } }
        public string Size { get { return More > 0 ? "" : Item.SizeLabel.Replace(' ', '\u00A0'); } }
        public string Share { get { return More > 0 ? "" : !Item.Exact && Item.Size == 0 ? "—" :
            Format.Percent(Item.Size, Item.Parent == null ? Item.Size : Item.Parent.Size); } }
        public GridLength IndentWeight { get { return new GridLength(Math.Min(Depth, 8), GridUnitType.Star); } }
        public double IndentLimit { get { return Math.Min(Depth, 8) * 11; } }
        public Visibility ToggleVisibility { get { return HasFolders && More == 0 ? Visibility.Visible : Visibility.Hidden; } }
    }

    internal sealed class TableRow
    {
        public bool Linked { get { return false; } }
        public const string RemainderName = "未展开明细", RemainderKind = "汇总差额";
        public Entry Item; public long Total; public bool Residual;
        public long? Override; public string KindText, SubtitleText; public DuplicateGroup Duplicate;
        public string Name { get { return Duplicate != null ? Duplicate.Name : Residual ? RemainderName : Item.Name; } }
        public string Drawing { get { return Residual ? Theme.GroupShape : Duplicate != null ? Theme.FileShape : Theme.EntryShape(Item); } }
        public SolidColorBrush Marker { get { return Residual ? Palette.Aggregate : Duplicate != null ? Palette.Type(FileTypes.Of(Duplicate.Name)) :
            Item.Folder ? Palette.For(Item) : Palette.Type(FileTypes.Of(Item)); } }
        public Brush Ink { get { return Palette.TextOn(Marker.Color); } }
        public string Kind { get { return KindText ?? (Residual ? RemainderKind : Item.Kind); } }
        public long Value { get { return Override ?? (Residual ? Item.Remainder : Item.Size); } }
        public bool Unknown { get { return !Residual && Duplicate == null && !Override.HasValue && Item.Folder && !Item.Exact && Item.Size == 0; } }
        public double Fraction { get { return Total > 0 ? Math.Min(1, (double)Value / Total) : 0; } }
        public string Size { get { return Duplicate != null ? Format.Bytes(Duplicate.Size) + " × " + Duplicate.Copies.Count : Override.HasValue || Residual ? Format.Bytes(Value) : Item.SizeLabel; } }
        public string Share { get { return Unknown ? "—" : Format.Percent(Value, Total); } }
        public string Subtitle { get { return SubtitleText; } }
        public Visibility SubtitleVisibility { get { return String.IsNullOrEmpty(SubtitleText) ? Visibility.Collapsed : Visibility.Visible; } }
        public string Hint { get { return Residual ? "已知目录总量中尚无逐项明细的部分" : Duplicate != null ? Duplicate.Copies.Count + " 份同名同大小文件，待核实 " + Format.Bytes(Duplicate.Wasted) :
            Item.Path + "\n" + Item.Detail + "  ·  " + Size; } }
    }

    internal enum ViewKind { Map, List, Types, Folders, Duplicates, Rings, Search, Review }

    internal sealed class Place
    {
        public Entry Folder;
        public ViewKind View;
        public List<Entry> Group;
        public string GroupTitle;
        public string Filter = "全部", Query = "", Search = "";
        public Entry Select;
        public int Page; public bool Scoped;
        public Place Copy() { return (Place)MemberwiseClone(); }
    }

    internal sealed partial class MainWindow : Window
    {
        Snapshot data;
        Place place;
        readonly Stack<Place> history = new Stack<Place>(), forward = new Stack<Place>();
        readonly HashSet<Entry> expanded = new HashSet<Entry>();
        readonly Dictionary<Entry, int> limits = new Dictionary<Entry, int>();
        readonly Dictionary<Entry, List<Entry>> sideFolders = new Dictionary<Entry, List<Entry>>();
        readonly Dictionary<Entry, List<DuplicateGroup>> duplicateCache = new Dictionary<Entry, List<DuplicateGroup>>();
        readonly BrowseOrder sideOrder = new BrowseOrder(), tableOrder = new BrowseOrder();
        const int PageSize = 48;
        bool refreshing, closed, closeAfterOperation;
        CancellationTokenSource operation, background;
        readonly string initialFile;
        string snapshotFile;
        DetailTarget selection;

        Grid shell, body, mainContent, listPane, typesPane, loadingPane, toastHost, mapHost, emptyMap;
        StartPage startPage;
        TextBlock sourceKind, sourceLabel, sourceStats, sourceMeta, loadingTitle, loadingDetail, tableEmpty, tableCount, readout, legendText, searchHint, tableSearchHint, toastText, emptyTitle;
        StackPanel headerActions, headerFind;
        StackPanel crumbs, legendChips, mapTools, listTools, typesBody;
        ScrollViewer crumbScroll;
        SpaceStrip space;
        Button back, forwardButton, up, scan, open, save, compare, themeButton, moreButton, cancel, detailsToggle, exportView, sourceButton, parentLink, missingLink, emptyAction, maxButton;
        Button[] viewButtons, colorButtons, depthButtons, filterButtons;
        ListView side, table;
        BrowseColumns tableColumns;
        TextBox search, tableSearch;
        MapView map;
        DetailsPanel details;
        ColumnDefinition detailsColumn, detailsSplitColumn, sideColumn;
        Border toast, mainCard;
        readonly DispatcherTimer searchTimer, toastTimer;
        static readonly string[] viewNames = { "矩形图", "清单", "类型", "文件夹", "重复", "环形图" };

        internal bool HasData { get { return data != null; } }
        internal Entry Current { get { return place == null ? null : place.Folder; } }
        internal Snapshot Data { get { return data; } }
        internal MapView Map { get { return map; } }
        bool DetailsOpen { get { return detailsColumn.Width.Value > 0; } }

        public MainWindow(string file)
        {
            initialFile = file;
            Title = "盘序 DiskLoom"; FontFamily = Theme.Font; Foreground = Theme.TextColor;
            bool mica = Theme.MicaSupported && Settings.Flag("Mica", true);
            Appearance.UseMica(mica);
            Background = mica ? Brushes.Transparent : (Brush)Theme.Chrome;
            LoadBounds();
            MinWidth = 900; MinHeight = 560;
            UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            try { using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("app.ico"))
                if (stream != null) Icon = System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad); } catch (IOException) { }
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 50, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0),
                GlassFrameThickness = mica ? new Thickness(-1) : new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = mica });
            SourceInitialized += delegate { Theme.TitleBar(this); if (Appearance.Mica) Theme.ApplyMica(this); };
            searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) };
            searchTimer.Tick += delegate { searchTimer.Stop(); RunSearch(search.Text.Trim()); };
            toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            toastTimer.Tick += delegate { toastTimer.Stop(); toast.BeginAnimation(OpacityProperty,null); if(Appearance.Motion)toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));else toast.Opacity=0; };
            Content = Build(); WirePlanDrag(); UpdateThemeControls(); SetAvailableActions();
            StateChanged += delegate { UpdateMaximized(); };
            Loaded += async delegate {
                UpdateMaximized();
                if (initialFile != null) await LoadFile(initialFile);
                else ShowStart(true);
            };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (ShouldPark() && ParkWindow()) { e.Cancel=true;return; }
                SaveBounds();
                if (operation == null || cancel.Visibility != Visibility.Visible) { e.Cancel=!LeaveDraft(null);return; }
                e.Cancel = true; closeAfterOperation = true; CancelOperation();
            };
            Closed += delegate { ReleaseTray(); closed = true; if (operation != null) operation.Cancel(); if (background != null) background.Cancel(); };
            if(Application.Current!=null)Application.Current.SessionEnding+=OnSessionEnding;
            PreviewKeyDown += Keys;
            DragOver += delegate(object s, DragEventArgs e) { e.Effects = operation == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            Drop += async delegate(object s, DragEventArgs e) {
                if (operation != null) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                if (files.Length == 2 && files.All(File.Exists))
                {
                    var previous = data;
                    await LoadFile(files[0]);
                    if (data != null && data != previous) OpenCompare(files[1]);
                }
                else if (files.Length == 1) await LoadFile(files[0]);
                else ShowInfo("打开数据源", "请拖入一个文件夹或一份快照；拖入两份快照可以直接对比。");
            };
            MouseDown += delegate(object s, MouseButtonEventArgs e) {
                if (operation != null) return;
                if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.XButton2) { GoForward(); e.Handled = true; }
            };
        }

        // ───────────────────────── 布局 ─────────────────────────

        Grid Build()
        {
            shell = new Grid();
            Theme.Rows(shell, 50, -1);
            Theme.Put(shell, BuildTitleBar());

            body = new Grid { Margin = new Thickness(0, 0, 8, 8) };
            sideColumn = new ColumnDefinition { Width = new GridLength(Settings.Number("SideWidth", 270)), MinWidth = 200, MaxWidth = 520 };
            body.ColumnDefinitions.Add(sideColumn);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 420 });
            detailsSplitColumn = new ColumnDefinition { Width = new GridLength(8) };
            body.ColumnDefinitions.Add(detailsSplitColumn);
            bool open = Settings.Flag("DetailsOpen", true);
            detailsColumn = new ColumnDefinition { Width = new GridLength(open ? Settings.Number("DetailsWidth", 300) : 0), MaxWidth = 560 };
            body.ColumnDefinitions.Add(detailsColumn);
            sidebar = (Grid)BuildSide(); Theme.Put(body, sidebar);
            var split = leftGrip = Splitter("调整目录导航宽度"); Theme.Put(body, split, 1);
            Theme.Put(body, BuildMain(), 2);
            var split2 = rightGrip = Splitter("调整详情面板宽度"); split2.Margin = new Thickness(1, 0, 1, 0); Theme.Put(body, split2, 3);
            details = new DetailsPanel();
            details.AllowDelete = () => place != null && place.View != ViewKind.Review && data.Parent == null;
            details.Organize=e=>OpenStudio(e.Parent==null?null:new[]{e}); details.Analyze = Analyze; details.AskAI = e=>ShowAnalysis(e,true); details.ToggleReview = ToggleReview; details.InReview = e => review.Contains(e);
            details.Data = () => data; details.LocalPath = LocalPath;
            details.Enter = e => Enter(e); details.Locate = Locate; details.OpenItem = OpenLocal; details.Reveal = Reveal; details.CopyPath = CopyPath;
            details.ScanHere = ScanHere; details.Delete = DeleteEntry; details.OpenGroup = OpenGroup; details.Close = delegate { ToggleDetails(false); };
            Theme.Put(body, details, 4);
            if (!open) { details.Visibility = Visibility.Collapsed; detailsSplitColumn.Width = new GridLength(0); }
            Theme.Put(shell, body, 0, 1);
            body.SizeChanged += delegate { FitPanels(); };
            leftGrip.DragDelta += delegate { FitPanels(); };
            rightGrip.DragDelta += delegate { FitPanels(); };
            mainCard.SizeChanged += delegate { FitTools(); };

            loadingPane = BuildLoadingPane(); Theme.Put(shell, loadingPane, 0, 1);
            startPage = new StartPage { Visibility = Visibility.Collapsed };
            startPage.OpenFile = async f => await LoadFile(f);
            startPage.ScanFolder = async f => await ScanFolder(f);
            startPage.ChooseFolder = ChooseFolder; startPage.ChooseFile = ChooseFile;
            startPage.OpenExample = ()=>OpenTour(false);
            startPage.TryStudio = ()=>OpenTour(true);
            startPage.Help = ShowGuide;
            startPage.Back = delegate { ShowStart(false); };
            Theme.Put(shell, startPage, 0, 1);
            Panel.SetZIndex(loadingPane, 5);

            toastHost = new Grid { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 34) };
            toastText = Theme.Text("", 12.5, Brushes.White);
            toast = new Border { Child = toastText, Background = Theme.Brush("#E6202530"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 9, 16, 10), Opacity = 0,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = .25 } };
            Panel.SetZIndex(toastHost, 6); toastHost.Children.Add(toast);
            Grid.SetRowSpan(toastHost, 2); shell.Children.Add(toastHost);
            return shell;
        }

        static GridSplitter Splitter(string label)
        {
            var s = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent, Focusable = false, ShowsPreview = false,
                Template = (ControlTemplate)Application.Current.FindResource("VerticalEdge") };
            s.ToolTip = label; AutomationProperties.SetName(s, label);
            return s;
        }

        void UpdateMaximized()
        {
            bool max = WindowState == WindowState.Maximized;
            shell.Margin = max ? new Thickness(7) : new Thickness(0);
            if (maxButton != null) { maxButton.Content = max ? "\uE923" : "\uE922"; maxButton.ToolTip = max ? "向下还原" : "最大化"; }
        }

        static T Chrome<T>(T element) where T : UIElement { WindowChrome.SetIsHitTestVisibleInChrome(element, true); return element; }

        UIElement BuildTitleBar()
        {
            var bar = Theme.GridCols(0, 0, -1, 0, 0, 0, 0);
            bar.Background = Theme.Chrome;
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };
            var mark = Theme.Mark(); mark.Width = mark.Height = 24;
            brand.Children.Add(mark);
            var brandName = Theme.Text("盘序", 15, Theme.TextColor, FontWeights.SemiBold); brandName.Margin = new Thickness(9, 0, 0, 0);
            brand.Children.Add(brandName);
            var home = Chrome(new Button { Style = Theme.ButtonStyle, Content = brand, Padding = new Thickness(0), ToolTip = "主页：磁盘与快照", VerticalAlignment = VerticalAlignment.Center, Height = 36, Margin = new Thickness(4, 0, 0, 0) });
            home.Click += delegate { ShowStart(true); };
            Theme.Put(bar, home);

            var actions = headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            scan = Theme.Button("扫描文件夹", Theme.FolderShape, true, Appearance.Get("OnAccent"));
            scan.Background = scan.BorderBrush = Theme.Accent;
            open = Theme.Button("导入", "\uE8E5");
            save = Theme.Button("存快照", "\uE74E");
            compare = Theme.Button("对比", "\uE8AB");
            scan.ToolTip = "选择本地文件夹并扫描（Ctrl+Shift+O）";
            open.ToolTip = "导入 JSON、JSONL 或 Gzip 快照（Ctrl+O）";
            save.ToolTip = "将整个数据源导出为 .jsonl.gz 快照（Ctrl+S）";
            compare.ToolTip = "比较两份快照列出的文件和大小（Ctrl+D）";
            scan.Click += delegate { ChooseFolder(); };
            open.Click += delegate { ChooseFile(); };
            save.Click += delegate { ChooseExport(); };
            compare.Click += delegate { OpenCompare(null); };
            foreach (var b in new[] { scan, open, save, compare }) { b.MinHeight = 32; b.Padding = new Thickness(11, 3, 12, 3); b.Margin = new Thickness(0, 0, 4, 0); actions.Children.Add(Chrome(b)); }
            scan.Margin = new Thickness(0, 0, 10, 0);
            Theme.Put(bar, actions, 1);

            var searchBox = Theme.GridCols(30, -1, 0, 31);
            searchBox.Children.Add(Theme.Icon("\uE721", 12, Theme.Dim));
            ((FrameworkElement)searchBox.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            search = new TextBox { Foreground = Theme.TextColor, Background = Brushes.Transparent, BorderThickness = new Thickness(0), CaretBrush = Theme.Accent,
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5, FontFamily = Theme.Font, Padding = new Thickness(0) };
            AutomationProperties.SetName(search, "搜索整个快照");
            var overlay = new Grid();
            searchHint = Theme.Text("搜索名称、路径或条件     Ctrl+F", 12, Theme.Dim); searchHint.IsHitTestVisible = false;
            overlay.Children.Add(searchHint); overlay.Children.Add(search);
            Theme.Put(searchBox, overlay, 1);
            var clear = Theme.Button("", "\uE711"); clear.Width = 26; clear.Height = 24; clear.MinHeight = 0; clear.Padding = new Thickness(0); clear.Visibility = Visibility.Collapsed;
            clear.Click += delegate { search.Text = ""; search.Focus(); };
            Theme.Put(searchBox, clear, 2);
            var quick = Theme.Button("","\uE71C",false,Theme.Accent);
            quick.Padding = new Thickness(0); quick.ToolTip = "组合搜索（Ctrl+Shift+F）与常用条件";
            AutomationProperties.SetName(quick,"按大小或类型快速搜索");
            quick.MinHeight = 0; quick.Height = 26; quick.Width = 27;
            quick.Click += delegate { QuickSearch(quick); };
            Theme.Put(searchBox, quick, 3);
            search.TextChanged += delegate {
                searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                clear.Visibility = search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                if (!syncing) { searchTimer.Stop(); searchTimer.Start(); }
            };
            search.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Escape) { search.Text = ""; RunSearch(""); FocusContent(); e.Handled = true; }
                else if (e.Key == Key.Enter) { searchTimer.Stop(); RunSearch(search.Text.Trim()); e.Handled = true; }
                else if (e.Key == Key.Down) { FocusContent(); e.Handled = true; }
            };
            var sb = Chrome(Theme.Edge(searchBox, Theme.Card, new Thickness(1), new Thickness(0, 0, 4, 0)));
            sb.Width = 330; sb.Height = 32; sb.CornerRadius = new CornerRadius(8); sb.VerticalAlignment = VerticalAlignment.Center; sb.Margin = new Thickness(8, 0, 8, 0);
            var find = headerFind = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            find.Children.Add(sb);
            reviewButton = Chrome(Theme.Button("待整理", "\uE73A"));
            reviewButton.Padding = new Thickness(10,3,10,3); reviewButton.Margin = new Thickness(0,0,4,0);
            reviewButton.ToolTip = "查看本次待整理清单（Ctrl+R） · 选中后按 Ctrl+J 加入";
            reviewButton.Click += delegate { OpenReview(); }; find.Children.Add(reviewButton);
            studioButton=Chrome(Theme.Button("整理预演","\uE8DE",true,Theme.Accent));
            studioButton.Padding=new Thickness(9,3,9,3);studioButton.Background=Theme.Active;studioButton.BorderBrush=Theme.ActiveLine;
            studioButton.ToolTip="对照整理前后，获取 AI 建议或执行本机计划（Ctrl+M）";
            studioButton.Click+=delegate{ StartStudio(); };find.Children.Add(studioButton);
            var actionsMenu=Chrome(Theme.Button("命令","\uE756"));
            actionsMenu.ToolTip="按任务或快捷键查找命令（Ctrl+P）"; actionsMenu.Padding=new Thickness(8,3,8,3);
            actionsMenu.Click+=delegate { Commands(); };find.Children.Add(actionsMenu);
            Theme.Put(bar, find, 3);

            themeButton = Chrome(IconButton("\uE708", "选择外观与缩放", AppearanceMenu));
            Theme.Put(bar, themeButton, 4);
            moreButton = Chrome(IconButton("\uE712", "更多", ShowMoreMenu));
            moreButton.Margin = new Thickness(2, 0, 8, 0);
            Theme.Put(bar, moreButton, 5);

            var captions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            captionButtons=captions;
            if (Appearance.Mica) captions.Width = 140;
            else
            {
                var min = Chrome(new Button { Style = (Style)Application.Current.FindResource("Caption"), Content = "\uE921", ToolTip = "最小化" });
                maxButton = Chrome(new Button { Style = (Style)Application.Current.FindResource("Caption"), Content = "\uE922", ToolTip = "最大化" });
                var close = Chrome(new Button { Style = (Style)Application.Current.FindResource("Caption"), Content = "\uE8BB", ToolTip = "关闭", Tag = "close" });
                min.Click += delegate { SystemCommands.MinimizeWindow(this); };
                maxButton.Click += delegate { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); };
                close.Click += delegate { SystemCommands.CloseWindow(this); };
                captions.Children.Add(min); captions.Children.Add(maxButton); captions.Children.Add(close);
            }
            Theme.Put(bar, captions, 6);

            bool compact = false;
            bar.SizeChanged += delegate {
                bool narrow = bar.ActualWidth < 1210;
                ((StackPanel)studioButton.Content).Children[1].Visibility=bar.ActualWidth<975 ? Visibility.Collapsed : Visibility.Visible;
                actionsMenu.Visibility=bar.ActualWidth>=1340 ? Visibility.Visible : Visibility.Collapsed;
                sb.Width = bar.ActualWidth < 820 ? 108 : bar.ActualWidth < 1000 ? 202 : 285;
                searchHint.Text = bar.ActualWidth < 1000 ? "搜索文件或路径    Ctrl+F" : "搜索名称、路径或条件     Ctrl+F";
                if (narrow == compact) return;
                compact = narrow;
                foreach (var button in new[] { scan, open, save, compare })
                {
                    var pieces = (StackPanel)button.Content;
                    pieces.Children[1].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                    ((FrameworkElement)pieces.Children[0]).Margin = new Thickness(0, 0, compact ? 0 : 7, 0);
                    button.Padding = compact ? new Thickness(9, 3, 9, 3) : new Thickness(11, 3, 12, 3);
                }
                brandName.Visibility = Visibility.Visible;
            };
            return bar;
        }

        static TextBlock Trimmed(string value, double size, Brush ink, FontWeight? weight = null)
        {
            var text = Theme.Text(value, size, ink, weight);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            return text;
        }

        UIElement BuildSide()
        {
            var panel = new Grid { Margin = new Thickness(8, 0, 0, 0) };
            Theme.Rows(panel, 0, 0, 34, -1);

            var source = Theme.GridCols(0, -1, 0);
            var sourceIcon = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(9), Background = Theme.Active,
                Child = Theme.Outline(Theme.DriveShape, 19, Theme.Accent), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            Theme.Put(source, sourceIcon);
            var names = new StackPanel { Margin = new Thickness(10, 0, 4, 0) };
            sourceKind = Trimmed("数据源", 12, Theme.Accent);
            sourceLabel = Trimmed("尚未打开", 16, Theme.TextColor, FontWeights.SemiBold);
            sourceStats = Trimmed("", 12, Theme.Muted); sourceStats.Margin = new Thickness(0, 3, 0, 0);
            sourceMeta = Trimmed("", 11, Theme.Dim); sourceMeta.Margin = new Thickness(0, 1, 0, 0);
            names.Children.Add(sourceKind); names.Children.Add(sourceLabel); names.Children.Add(sourceStats); names.Children.Add(sourceMeta);
            Theme.Put(source, names, 1);
            var chevron = Theme.Icon("\uE70D", 10, Theme.Dim); chevron.VerticalAlignment = VerticalAlignment.Top; chevron.Margin = new Thickness(0, 6, 0, 0);
            Theme.Put(source, chevron, 2);
            sourceButton = new Button { Style = Theme.ButtonStyle, Content = source, Padding = new Thickness(10, 10, 10, 10),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "数据源选项", Margin = new Thickness(0, 2, 0, 4) };
            sourceButton.Click += delegate { ShowSourceMenu(); };
            Theme.Put(panel, sourceButton);

            parentLink = Theme.Button("返回原快照", "\uE72B", true);
            parentLink.HorizontalAlignment = HorizontalAlignment.Left; parentLink.Margin = new Thickness(10, 0, 0, 8); parentLink.MinHeight = 28; parentLink.Padding = new Thickness(9, 2, 10, 2);
            parentLink.Visibility = Visibility.Collapsed;
            parentLink.Click += delegate { if (data != null && data.Parent != null) ShowSnapshot(data.Parent, data.Parent.Origin ?? "已导入快照", snapshotFile); };
            Theme.Put(panel, parentLink, 0, 1);

            var navHead = Theme.GridCols(-1, 0);
            navHead.Margin = new Thickness(12, 0, 8, 0);
            Theme.Put(navHead, Theme.Text("目录", 12, Theme.Muted, FontWeights.SemiBold));
            var insight = Theme.Button("分析当前目录", "\uEB05", false,Theme.Accent);
            insight.MinHeight=26;insight.Padding=new Thickness(6,2,6,2);
            insight.ToolTip = "查看当前浏览目录的分析与 AI 解读";
            insight.Click += delegate { Analyze(place.View == ViewKind.Search && !place.Scoped ? data.Root : place.Folder); };
            Theme.Put(navHead,insight,1);
            Theme.Put(panel, navHead, 0, 2);
            side = new ListView { Margin = new Thickness(0, 0, 0, 0) };
            new BrowseColumns(side, sideOrder, true, delegate { sideFolders.Clear(); if (place != null) RefreshSide(); });
            AutomationProperties.SetName(side, "目录导航");
            side.SelectionChanged += SideSelected;
            side.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(ToggleSide));
            side.MouseMove += delegate(object s, MouseEventArgs e) {
                var row = RowAt<SideRow>(side, e.OriginalSource as DependencyObject);
                if (map.IsVisible) map.Highlight(row == null || row.More > 0 ? null : row.Item);
                if (rings.IsVisible) rings.Highlight(row == null || row.More > 0 ? null : row.Item);
            };
            side.MouseLeave += delegate { map.Highlight(null); if (rings.IsVisible) rings.Highlight(null); };
            side.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) {
                var row = RowAt<SideRow>(side, e.OriginalSource as DependencyObject);
                if (row == null || row.More > 0) return;
                OpenMenu(row.Item, null, side); e.Handled = true;
            };
            Theme.Put(panel, side, 0, 3);
            return panel;
        }

        static T RowAt<T>(ListView list, DependencyObject origin) where T : class
        {
            if (origin == null) return null;
            var container = ItemsControl.ContainerFromElement(list, origin) as ListViewItem;
            return container == null ? null : container.DataContext as T;
        }

        UIElement BuildMain()
        {
            var g = new Grid();
            Theme.Rows(g, 52, 46, -1, 33);

            var path = Theme.GridCols(0, 0, 0, 0, -1, 0);
            path.Margin = new Thickness(8, 0, 6, 0);
            back = IconButton("\uE72B", "返回（Alt+←，鼠标后退键）", GoBack);
            forwardButton = IconButton("\uE72A", "前进（Alt+→，鼠标前进键）", GoForward);
            up = IconButton("\uE74A", "上一级（Alt+↑，图中按鼠标中键）", GoUp);
            toggleSide = IconButton("\uE700", "收起目录栏（Ctrl+B）", SideSwitch);
            Theme.Put(path, toggleSide); Theme.Put(path, back, 1); Theme.Put(path, forwardButton, 2); Theme.Put(path, up, 3);
            crumbs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            crumbScroll = new ScrollViewer { Content = crumbs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            Theme.Put(path, crumbScroll, 4);
            space = new SpaceStrip { Visibility = Visibility.Hidden };
            Theme.Put(path, space, 5);
            Theme.Put(g, path);

            var tabs = Theme.GridCols(0, -1, 0, 0, 0);
            tabs.Margin = new Thickness(10, 0, 10, 0);
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            var glyphs = new[] { "\uECA5", "\uE8FD", "\uEB05", "\uE8B7", "\uE8C8", "M10,1.6 A8.4,8.4 0 1 0 10.01,1.6 Z M10,6 A4,4 0 1 0 10.01,6 Z M10,1.6 V6 M13.6,11.7 L17.6,13.6 M7.2,12.8 L4,16" };
            var tips = new[] { "嵌套矩形图（Ctrl+1）", "当前目录的项目清单（Ctrl+2）", "按文件类型统计（Ctrl+3）", "文件最集中的文件夹（Ctrl+4）", "疑似重复的文件（Ctrl+5）", "环形图 · 从内向外看目录层级（Ctrl+6）" };
            viewButtons = new Button[viewNames.Length];
            for (int i = 0; i < viewNames.Length; i++)
            {
                var kind = (ViewKind)i;
                var b = Theme.Button(viewNames[i], glyphs[i]);
                ((TextBlock)((StackPanel)b.Content).Children[1]).FontSize = 13;
                b.MinHeight = 28; b.Padding = new Thickness(10, 2, 11, 2); b.ToolTip = tips[i];
                b.Click += delegate { ChangeView(kind); };
                viewButtons[i] = b; if (kind == ViewKind.Rings) seg.Children.Insert(1,b); else seg.Children.Add(b);
            }
            var segBox = Theme.Edge(seg, Theme.Background, new Thickness(1), new Thickness(2));
            segBox.CornerRadius = new CornerRadius(8); segBox.VerticalAlignment = VerticalAlignment.Center;
            Theme.Put(tabs, segBox);

            mapTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            mapTools.Children.Add(ToolLabel("着色"));
            colorButtons = new[] { Theme.Button("分支"), Theme.Button("类型") };
            colorButtons[0].ToolTip = "每个顶层子项一种颜色"; colorButtons[1].ToolTip = "按文件类型着色：视频、图片、音频、文档……";
            colorButtons[0].Click += delegate { SetColorMode(ColorMode.Branch); };
            colorButtons[1].Click += delegate { SetColorMode(ColorMode.Type); };
            mapTools.Children.Add(Segment(colorButtons));
            mapTools.Children.Add(ToolLabel("层级"));
            depthButtons = new[] { Theme.Button("1"), Theme.Button("2"), Theme.Button("3") };
            for (int i = 0; i < depthButtons.Length; i++)
            {
                int d = i + 1;
                depthButtons[i].ToolTip = "一次显示 " + d + " 层目录";
                depthButtons[i].Click += delegate { SetDepth(d); };
            }
            mapTools.Children.Add(Segment(depthButtons));
            Theme.Put(tabs, mapTools, 1);
            ringTools = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Right };
            ringTools.Children.Add(ToolLabel("层级"));
            ringLevels = Enumerable.Range(1,4).Select(i => {
                var b = Theme.Button(i.ToString());
                b.ToolTip = "最多展开 " + i + " 圈";
                b.Click += delegate { SetRingDepth(i); };
                return b;
            }).ToArray();
            ringTools.Children.Add(Segment(ringLevels));
            Theme.Put(tabs, ringTools, 1);

            listTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            filterButtons = new[] { Theme.Button("全部"), Theme.Button("最大文件"), Theme.Button("未统计") };
            filterButtons[1].ToolTip = "当前目录树中最大的 200 个文件";
            filterButtons[2].ToolTip = "尚无已知字节的直属目录";
            foreach (var b in filterButtons) { var label = ((TextBlock)((StackPanel)b.Content).Children[0]).Text; b.Click += delegate { SetFilter(label); }; }
            listTools.Children.Add(Segment(filterButtons));
            var tsb = Theme.GridCols(24, -1);
            Theme.Put(tsb, Theme.Icon("\uE71C", 11, Theme.Dim));
            tableSearch = new TextBox { Foreground = Theme.TextColor, Background = Brushes.Transparent, BorderThickness = new Thickness(0), CaretBrush = Theme.Accent,
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12, FontFamily = Theme.Font };
            AutomationProperties.SetName(tableSearch, "筛选当前清单");
            var tov = new Grid();
            tableSearchHint = Theme.Text("筛选当前清单", 12, Theme.Dim); tableSearchHint.IsHitTestVisible = false;
            tov.Children.Add(tableSearchHint); tov.Children.Add(tableSearch);
            tableSearch.TextChanged += delegate {
                tableSearchHint.Visibility = tableSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (!refreshing && place != null) { place.Query = tableSearch.Text; place.Select = null; SetSelection(new DetailTarget {Entry = place.Folder, Context = place.Folder}); RefreshTable(); }
            };
            Theme.Put(tsb, tov, 1);
            var tsBorder = quickFilter = Theme.Edge(tsb, Theme.Background, new Thickness(1), new Thickness(6, 0, 6, 0));
            tsBorder.Width = 170; tsBorder.Height = 28; tsBorder.CornerRadius = new CornerRadius(6); tsBorder.Margin = new Thickness(8, 0, 0, 0);
            listTools.Children.Add(tsBorder);
            Theme.Put(tabs, listTools, 2);
            compactTools = IconButton("\uE713", "着色与层级 / 清单筛选", ToolMenu);
            Theme.Put(tabs, compactTools, 2);

            exportView = IconButton("\uEDE1", "导出当前视图为 CSV 或 Markdown", ShowExportMenu);
            exportView.Margin = new Thickness(8, 0, 0, 0);
            Theme.Put(tabs, exportView, 3);
            detailsToggle = IconButton("\uE946", "显示／隐藏详情面板（Ctrl+I）", delegate { ToggleDetails(!DetailsOpen); });
            Theme.Put(tabs, detailsToggle, 4);
            Theme.Put(g, tabs, 0, 1);

            mainContent = new Grid { Margin = new Thickness(8, 2, 8, 0) };
            map = new MapView();
            map.Depth = (int)Settings.Number("Depth", 2);
            map.Colors = Settings.Get("Colors") == "Type" ? ColorMode.Type : ColorMode.Branch;
            map.Selected = item => SetSelection(TargetFor(item));
            map.Activated = ActivateTile;
            map.PreviewChanged = item => ShowReadout(item);
            map.ContextRequested = item => { if (item.Node != null) OpenMenu(item.Node, item, map); else if (item.Members != null) OpenGroupMenu(item); };
            map.UpRequested = GoUp;
            mapHost = new Grid { ClipToBounds = true };
            mapHost.Children.Add(new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = map });
            emptyMap = BuildEmptyMap(); mapHost.Children.Add(emptyMap);
            mainContent.Children.Add(mapHost);
            rings = new RingView { Visibility=Visibility.Collapsed };
            rings.Depth = (int)Settings.Number("RingDepth",3);
            rings.ActivatedSpecial = ActivateTile;
            rings.ContextSpecial = item => { if (item.Members!=null) OpenGroupMenu(item); else ToggleDetails(true); };
            rings.Selected = e => SetSelection(new DetailTarget { Entry=e, Context=place.Folder });
            rings.Activated = e => { if (e.Folder) Enter(e); else ToggleDetails(true); };
            rings.ContextRequested = e => OpenMenu(e, null, rings);
            rings.PreviewChanged = ShowReadout;
            rings.SelectedSpecial = item => SetSelection(TargetFor(item));
            rings.UpRequested = GoUp;
            rings.OpenGroup = (items,title) => Navigate(new Place { Folder=place.Folder, View=ViewKind.List, Group=items, GroupTitle=title });
            mainContent.Children.Add(rings);
            listPane = BuildTable(); listPane.Visibility = Visibility.Collapsed; mainContent.Children.Add(listPane);
            typesPane = BuildTypesPane(); typesPane.Visibility = Visibility.Collapsed; mainContent.Children.Add(typesPane);
            Theme.Put(g, mainContent, 0, 2);

            var foot = Theme.GridCols(-1, 0, 0);
            foot.Margin = new Thickness(14, 0, 10, 0);
            readout = Trimmed("", 11.5, Theme.Muted);
            Theme.Put(foot, readout);
            legendChips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            legendText = Trimmed("", 11, Theme.Dim);
            var legend = new Grid(); legend.Children.Add(legendText); legend.Children.Add(legendChips);
            Theme.Put(foot, legend, 1);
            missingLink = Theme.Button("查看未统计目录", "\uE8FD");
            missingLink.MinHeight = 22; missingLink.Padding = new Thickness(6, 1, 6, 1); missingLink.Margin = new Thickness(8, 0, 0, 0);
            missingLink.Visibility = Visibility.Collapsed;
            missingLink.Click += delegate { ChangeView(ViewKind.List); SetFilter("未统计"); };
            Theme.Put(foot, missingLink, 2);
            Theme.Put(g, foot, 0, 3);

            mainCard = new Border { Child = g, Background = Theme.Card, CornerRadius = new CornerRadius(10), BorderBrush = Theme.Line, BorderThickness = new Thickness(1) };
            return mainCard;
        }

        static TextBlock ToolLabel(string text)
        {
            var t = Theme.Text(text, 11.5, Theme.Muted); t.Margin = new Thickness(12, 0, 6, 0);
            return t;
        }

        static Border Segment(Button[] buttons)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var b in buttons) { b.MinHeight = 26; b.Padding = new Thickness(9, 1, 9, 1); s.Children.Add(b); }
            var box = Theme.Edge(s, Theme.Background, new Thickness(1), new Thickness(2));
            box.CornerRadius = new CornerRadius(8); box.VerticalAlignment = VerticalAlignment.Center;
            return box;
        }

        Grid BuildEmptyMap()
        {
            var frame = new Grid { Background = Theme.Card, Visibility = Visibility.Collapsed };
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Theme.Outline(Theme.FolderShape, 38, Theme.Dim); icon.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(icon);
            emptyTitle = Theme.Text("", 17, Theme.TextColor, FontWeights.SemiBold);
            emptyTitle.HorizontalAlignment = HorizontalAlignment.Center; emptyTitle.Margin = new Thickness(0, 14, 0, 10);
            content.Children.Add(emptyTitle);
            emptyAction = Theme.Button("查看直属项目", "\uE8FD", true);
            emptyAction.HorizontalAlignment = HorizontalAlignment.Center;
            emptyAction.Click += delegate { ChangeView(ViewKind.List); };
            content.Children.Add(emptyAction);
            frame.Children.Add(content);
            return frame;
        }

        Grid BuildLoadingPane()
        {
            var overlay = new Grid { Background = Theme.Chrome, Visibility = Visibility.Collapsed };
            var group = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 40), MaxWidth = 640 };
            loadingTitle = Theme.Text("", 19, Theme.TextColor, FontWeights.SemiBold);
            loadingTitle.TextAlignment = TextAlignment.Center; loadingTitle.HorizontalAlignment = HorizontalAlignment.Center;
            loadingDetail = Trimmed("", 12, Theme.Muted);
            loadingDetail.TextAlignment = TextAlignment.Center; loadingDetail.HorizontalAlignment = HorizontalAlignment.Center;
            loadingDetail.Margin = new Thickness(0, 6, 0, 0);
            group.Children.Add(loadingTitle); group.Children.Add(loadingDetail);
            group.Children.Add(new ProgressBar {
                Style = (Style)Application.Current.FindResource("LoadingProgress"), IsIndeterminate = true,
                Width = 160, Height = 4, Margin = new Thickness(0, 14, 0, 0), Foreground = Theme.Accent, Background = Appearance.Get("Track") });
            cancel = Theme.Button("取消（Esc）", null, true);
            cancel.HorizontalAlignment = HorizontalAlignment.Center; cancel.Margin = new Thickness(0, 16, 0, 0);
            cancel.Click += delegate { CancelOperation(); };
            group.Children.Add(cancel); overlay.Children.Add(group);
            return overlay;
        }

        static Button IconButton(string glyph, string hint, Action act)
        {
            var b = Theme.Button("", glyph); b.Width = 32; b.Height = 30; b.MinHeight = 0; b.Padding = new Thickness(0); b.Margin = new Thickness(1, 0, 1, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = hint; AutomationProperties.SetName(b, hint); b.Click += delegate { act(); };
            return b;
        }

        RingView rings;
        StackPanel ringTools;
        Button[] ringLevels;
        void SetRingDepth(int depth)
        {
            rings.Depth=depth;
            Settings.SetNumber("RingDepth",depth);
            for(int i=0;i<4;i++) StyleSelected(ringLevels[i],i+1==rings.Depth);
        }

        Grid BuildTable()
        {
            var grid = new Grid();
            Theme.Rows(grid, 0, -1, 36);
            Theme.Put(grid,BuildBatchBar());
            var tableBody = new Grid();
            table = new ReviewList(); AutomationProperties.SetName(table, "项目清单");
            tableColumns = new BrowseColumns(table, tableOrder, false, delegate { if (place != null) RefreshTable(); });
            table.MouseMove += delegate(object s, MouseEventArgs e) {
                var row = RowAt<TableRow>(table, e.OriginalSource as DependencyObject);
                LinkSide(row==null || row.Duplicate!=null ? null : row.Item);
            };
            table.MouseLeave += delegate { LinkSide(null); };
            table.SelectionChanged += delegate {
                if (refreshing) return;
                UpdateBatch(); if (Multi) return;
                var row = table.SelectedItem as TableRow;
                SetSelection(row != null ? TargetFor(row) : null);
            };
            table.MouseDoubleClick += delegate(object s, MouseButtonEventArgs e) {
                var row = RowAt<TableRow>(table, e.OriginalSource as DependencyObject);
                if (row != null && !Multi) { OpenRow(row); e.Handled = true; }
            };
            table.PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) {
                var row = RowAt<TableRow>(table, e.OriginalSource as DependencyObject);
                if (Multi && row != null && table.SelectedItems.Contains(row)) e.Handled=true;
            };
            table.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) {
                var row = RowAt<TableRow>(table, e.OriginalSource as DependencyObject);
                if (Multi && row != null && table.SelectedItems.Contains(row)) { BatchMenu(table); e.Handled=true; return; }
                if (row == null || row.Residual) return;
                table.SelectedItem = row;
                if (row.Duplicate != null) { ToggleDetails(true); e.Handled = true; return; }
                OpenMenu(row.Item, null, table); e.Handled = true;
            };
            table.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                var row = table.SelectedItem as TableRow;
                if (row == null || Keyboard.Modifiers != ModifierKeys.None) return;
                if (Multi) { if (e.Key==Key.Apps) { BatchMenu(table); e.Handled=true; } return; }
                if (e.Key == Key.Enter || (e.Key == Key.Right && !row.Residual && row.Duplicate == null && row.Item.Folder)) { OpenRow(row); e.Handled = true; }
                else if (e.Key == Key.Apps && !row.Residual && row.Duplicate == null) { OpenMenu(row.Item, null, table); e.Handled = true; }
            };
            tableBody.Children.Add(table);
            tableEmpty = Theme.Text("没有符合条件的项目", 14, Theme.Muted);
            tableEmpty.HorizontalAlignment = HorizontalAlignment.Center; tableEmpty.IsHitTestVisible = false;
            tableBody.Children.Add(tableEmpty);
            Theme.Put(grid, tableBody, 0, 1);
            tableCount = Theme.Text("", 11, Theme.Dim);
            tableCount.Margin = new Thickness(8, 0, 0, 0);
            var status = Theme.GridCols(-1, 0, 0, 0);
            tableCount.TextTrimming = TextTrimming.CharacterEllipsis; tableCount.FontSize = 12;
            Theme.Put(status,tableCount);
            paging = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            prevPage = IconButton("\uE76B", "上一页", () => ShowPage(place.Page - 1));
            nextPage = IconButton("\uE76C", "下一页", () => ShowPage(place.Page + 1));
            pageLabel = Theme.Text("",12,Theme.Muted);
            paging.Children.Add(prevPage); paging.Children.Add(pageLabel); paging.Children.Add(nextPage);
            Theme.Put(status,paging,1);
            scopeButton = Theme.Button("整个快照",null,true); scopeButton.Padding = new Thickness(6,2,6,2);
            scopeButton.ToolTip = "切换搜索范围（当前目录包含子目录）";
            scopeButton.Click += delegate { place.Scoped = !place.Scoped; place.Page = 0; place.Select = null; Refresh(); };
            Theme.Put(status,scopeButton,2);
            intentButton = Theme.Button("标记计划 ▾",null,true); intentButton.Padding = new Thickness(8,2,8,2);
            intentButton.ToolTip = "给选中项目标记下一步，仅记录计划，不修改文件";
            intentButton.Click += delegate { IntentMenu(); };
            Theme.Put(status,intentButton,2);
            allExport = Theme.Button("导出全部","\uEDE1",false,Theme.Accent); allExport.Padding = new Thickness(7,2,7,2);
            allExport.Click += delegate { ShowExportMenu(); };
            Theme.Put(status,allExport,3);
            Theme.Put(grid, status, 0, 2);
            return grid;
        }

        Grid BuildTypesPane()
        {
            var g = new Grid();
            typesBody = new StackPanel { Margin = new Thickness(8, 6, 14, 16), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Stretch };
            g.Children.Add(new ScrollViewer { Content = typesBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            return g;
        }

        // ───────────────────────── 数据源 ─────────────────────────

        internal Task LoadFile(string path)
        {
            if (path != null && Directory.Exists(path)) return ScanFolder(path);
            return RunOperation("正在导入快照", path == null ? "内置示例" : Path.GetFileName(path), true, async token =>
            {
                var next = await Task.Run(() => Snapshot.Open(path, token));
                // An imported snapshot is data, not permission to open a local directory.
                next.RootPath = null;
                token.ThrowIfCancellationRequested();
                if (path != null) Settings.AddRecent(Path.GetFullPath(path));
                ShowSnapshot(next, path == null ? "内置示例" : "已导入快照", path);
            });
        }

        Task LoadExample() { return LoadFile(null); }

        internal Task ScanFolder(string path, Action<Snapshot,CancellationToken> verify=null)
        {
            return RunOperation("正在扫描文件夹", path, true, async token =>
            {
                IProgress<ScanProgress> progress = new Progress<ScanProgress>(update =>
                {
                    if (operation == null || operation.Token != token || token.IsCancellationRequested) return;
                    loadingDetail.Text = Format.N(update.Folders) + " 个目录   ·   " + Format.N(update.Files) + " 个文件"
                        + (update.Skipped > 0 ? "   ·   跳过 " + Format.N(update.Skipped) + " 项" : "") + "\n" + update.Path;
                });
                var next = await Task.Run(() => {
                    var scanned=Snapshot.Scan(path,token,progress.Report);
                    if(verify!=null) verify(scanned,token);
                    return scanned;
                });
                token.ThrowIfCancellationRequested();
                ShowSnapshot(next, "本地文件夹", null);
            });
        }

        internal Task ExportSnapshot(string path,bool includeRoot=false)
        {
            if (data == null) return Task.FromResult(0);
            return RunOperation("正在导出快照", Path.GetFileName(path), true, async token =>
            {
                var current = data;
                await Task.Run(() => current.SaveGzip(path, token,includeRoot));
                Settings.AddRecent(Path.GetFullPath(path));
                if (!closed) Toast("快照已保存：" + Path.GetFileName(path));
            });
        }

        async Task RunOperation(string title, string detail, bool cancellable, Func<CancellationToken, Task> action)
        {
            if (operation != null || closed) return;
            using (var job = new CancellationTokenSource())
            {
                operation = job;
                searchTimer.Stop(); body.IsEnabled = false; startPage.IsEnabled = false; themeButton.IsEnabled = moreButton.IsEnabled = false;
                space.Dismiss();
                loadingTitle.Text = title; loadingDetail.Text = detail;
                cancel.Visibility = cancellable ? Visibility.Visible : Visibility.Collapsed;
                cancel.IsEnabled = cancellable;
                loadingPane.Visibility = Visibility.Visible;
                SetAvailableActions();
                try { await action(job.Token); }
                catch (OperationCanceledException) { if (!closed) Toast("已取消"); }
                catch (Exception ex)
                {
                    if (!closed && !closeAfterOperation) ShowInfo("操作未完成", ex.Message);
                }
                finally
                {
                    operation = null; body.IsEnabled = startPage.IsEnabled = themeButton.IsEnabled = moreButton.IsEnabled = true;
                    if (closeAfterOperation) {Close();closeAfterOperation=false;}
                    if (!closed)
                    {
                        loadingPane.Visibility = Visibility.Collapsed;
                        if (data == null) ShowStart(true);
                        SetAvailableActions();
                    }
                }
            }
        }

        void CancelOperation()
        {
            if (operation == null || !cancel.IsEnabled) return;
            cancel.IsEnabled = false;
            loadingTitle.Text = "正在取消…";
            operation.Cancel();
        }

        void SetAvailableActions()
        {
            bool ready = operation == null;
            bool browsing = ready && data != null && !startPage.IsVisible;
            reviewButton.IsEnabled = studioButton.IsEnabled = browsing;
            scan.IsEnabled = open.IsEnabled = ready;
            save.IsEnabled = compare.IsEnabled = ready && data != null;
            search.IsEnabled = browsing;
            back.IsEnabled = ready && history.Count > 0;
            forwardButton.IsEnabled = ready && forward.Count > 0;
            up.IsEnabled = ready && place != null && (place.Folder.Parent != null || place.Group != null || place.View == ViewKind.Search);
        }

        void ShowSnapshot(Snapshot next, string kind, string file)
        {
            if(!LeaveDraft(next))return;
            if (background != null) background.Cancel();
            if(next!=reverseSource){reverseSource=null;reverseMoves=null;}
            found=null; countOwner=null; SwitchReview(next); rings.SetFolder(null);
            table.ItemsSource = null; visibleRows.Clear(); typesBody.Children.Clear();
            data = next; snapshotFile = data.Parent == null ? file : snapshotFile;
            history.Clear(); forward.Clear(); expanded.Clear(); limits.Clear(); sideFolders.Clear(); duplicateCache.Clear();
            expanded.Add(data.Root);
            place = new Place { Folder = data.Root };
            if (data.Origin == null) data.Origin = kind;
            sourceKind.Text = data.Origin;
            sourceLabel.Text = data.Name; sourceLabel.ToolTip = file ?? data.RootPath ?? data.Name;
            UpdateSourceStats();
            var meta = new List<string>();
            if (data.Used > 0 && data.Root.Size <= data.Used.Value) meta.Add((data.Root.Exact ? "占已用 " : "占已用至少 ") + Format.Percent(data.Root.Size, data.Used.Value));
            DateTimeOffset dt;
            if (!String.IsNullOrEmpty(data.CapturedAt))
                meta.Add(DateTimeOffset.TryParse(data.CapturedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : data.CapturedAt);
            if (data.Skipped > 0) meta.Add("跳过 " + Format.N(data.Skipped) + " 项");
            if (data.LiveScan) meta.Add((data.ElapsedMs/1000.0).ToString("0.##")+" 秒");
            sourceMeta.Text = String.Join(" · ", meta);
            sourceMeta.ToolTip = sourceMeta.Text + (data.LiveScan ? "\n扫描并发上限  "+data.ScanWorkers+"  ·  逻辑大小，不读取文件正文" : "") +
                (data.SkipExamples.Count>0 ? "\n\n跳过示例\n"+String.Join("\n",data.SkipExamples) : "");
            parentLink.Visibility = data.Parent != null ? Visibility.Visible : Visibility.Collapsed;
            Title = data.Name + " · 盘序 DiskLoom";
            search.Text = "";
            ShowStart(false);
            space.Visibility = Visibility.Visible;
            Refresh();
            SetAvailableActions();
        }

        void UpdateSourceStats()
        {
            sourceStats.Text = data.Root.SizeLabel + " · " + Format.N(data.Root.FileCount) + " 个文件";
            sourceStats.ToolTip = sourceStats.Text + " · " + Format.N(data.Root.DirCount) + " 个目录";
        }

        void ShowStart(bool show)
        {
            if (show && operation != null) return;
            if (show) searchTimer.Stop();
            headerActions.Visibility = headerFind.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            if (show) startPage.Refresh(data == null ? null : data.Name);
            startPage.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = show ? Visibility.Hidden : Visibility.Visible;
            SetAvailableActions();
        }

        async void ChooseFolder()
        {
            if (operation != null) return;
            string folder;
            try { folder = FolderPicker.Choose(this); }
            catch (Exception ex) { ShowInfo("无法选择文件夹", ex.Message); return; }
            if (folder != null) await ScanFolder(folder);
        }

        async void ChooseFile()
        {
            if (operation != null) return;
            var dlg = new OpenFileDialog { Title = "导入目录快照", Filter = "目录快照|*.json;*.jsonl;*.ndjson;*.gz|所有文件|*.*", CheckFileExists = true };
            if (dlg.ShowDialog(this) == true) await LoadFile(dlg.FileName);
        }

        async void ChooseExport()
        {
            if (operation != null || data == null) return;
            var invalid = Path.GetInvalidFileNameChars();
            string name = new string(data.Name.Take(80).Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
            var dlg = new SaveFileDialog { Title = "保存快照（包含文件名、相对路径和大小）",
                Filter = "快照 · 仅相对路径 (*.gz)|*.gz"+(data.RootPath!=null?"|快照 · 另含本机根路径 (*.gz)|*.gz":""),
                RestoreDirectory = true,
                DefaultExt = ".gz", AddExtension = true, OverwritePrompt = true,
                FileName = (name.Length > 0 ? name : "目录") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".jsonl.gz" };
            if (dlg.ShowDialog(this) == true) await ExportSnapshot(dlg.FileName,dlg.FilterIndex==2);
        }

        void OpenCompare(string other)
        {
            if (data == null || operation != null) return;
            var w = new CompareWindow(this, data, other, snapshotFile);
            w.ShowResult = (snap, kind) => ShowSnapshot(snap, kind, snapshotFile);
            w.ShowDialog();
        }

        void ShowSourceMenu()
        {
            var menu = Theme.Menu();
            Theme.Item(menu, "主页：磁盘与快照", "\uE80F", delegate { ShowStart(true); });
            if (data != null)
            {
                Theme.Item(menu,"统计范围与扫描报告","\uE946",SourceInfo);
                bool local = data.RootPath != null && Directory.Exists(data.RootPath);
                Theme.Item(menu, "重新扫描", "\uE72C", delegate { Rescan(); }, local && data.Parent == null, "仅关联了本地文件夹的数据源可以重新扫描").InputGestureText = "F5";
                if (data.Parent == null) Theme.Item(menu, local ? "更换关联的本地文件夹…" : "关联本地文件夹…", "\uE838", AssociateFolder);
                if (local) Theme.Item(menu, "在资源管理器中打开根目录", "\uE8DA", delegate { Shell.Open(data.RootPath); });
                if (snapshotFile != null) Theme.Item(menu, "在资源管理器中显示快照文件", "\uE8A5", delegate { Shell.Reveal(snapshotFile); });
                if (data.Parent != null) { Theme.Separator(menu); Theme.Item(menu, "返回原快照：" + data.Parent.Name, "\uE72B", delegate { ShowSnapshot(data.Parent, data.Parent.Origin, snapshotFile); }); }
            }
            menu.PlacementTarget = sourceButton; menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        void ShowMoreMenu()
        {
            var menu = Theme.Menu();
            Theme.Item(menu,"查找命令…","\uE756",Commands).InputGestureText="Ctrl+P";
            if (data != null && !startPage.IsVisible) Theme.Item(menu,"分析所选项目","\uEB05", () => Analyze(selection != null && selection.Entry != null ? selection.Entry : place.Folder)).InputGestureText = "Ctrl+K";
            if (data != null && !startPage.IsVisible) {
                Theme.Item(menu,"整理预演与 AI 建议","\uE8DE",StartStudio).InputGestureText="Ctrl+M";
                Theme.Item(menu,"统计范围与扫描报告","\uE946",SourceInfo);
                if (recentOperation!=null)Theme.Item(menu,"最近一次操作记录","\uE823",()=>ExecutionSheet.Report(this,recentOperation));
                if (reverseSource==data && reverseMoves!=null && reverseMoves.Count>0)Theme.Item(menu,"预演移回原位置","\uE7A7",ReverseRecent);
                Theme.Item(menu,"AI 解读所选项目","\uE945",AskSelected).InputGestureText = "Ctrl+Shift+K";
                Theme.Item(menu,"组合搜索…","\uE721",AdvancedFind).InputGestureText = "Ctrl+Shift+F";
                Theme.Item(menu,"撤销整理标记","\uE7A7", UndoReview, edits.Count>0).InputGestureText="Ctrl+Z";
                Theme.Item(menu,"保存整理计划…","\uE74E", SavePlan, review.Count > 0);
                Theme.Item(menu,"载入整理计划…","\uE8E5", OpenPlan);
            }
            Theme.Item(menu, "对比快照…", "\uE8AB", delegate { OpenCompare(null); }, data != null).InputGestureText = "Ctrl+D";
            Theme.Item(menu, place != null && place.View == ViewKind.Search ? "全部匹配项导出为 CSV…" : "导出当前视图为 CSV…", "\uEDE1", delegate { ExportView(false); }, data != null);
            Theme.Item(menu, place != null && place.View == ViewKind.Search ? "全部匹配项导出为 Markdown…" : "导出当前视图为 Markdown…", "\uEDE1", delegate { ExportView(true); }, data != null);
            Theme.Separator(menu);
            Theme.Item(menu,"最小化到托盘","\uE921",()=>ParkWindow());
            var closeToTray=Theme.Item(menu,"关闭时收至托盘",null,()=>Settings.SetFlag("TrayOnClose",!Settings.Flag("TrayOnClose",false)));
            closeToTray.IsChecked=Settings.Flag("TrayOnClose",false);
            Theme.Separator(menu);
            var motion=Theme.Item(menu,"界面动效与平滑滚动",null,()=>Appearance.MotionSetting(!Settings.Flag("Motion",true)));
            motion.IsChecked=Settings.Flag("Motion",true);
            var mica = Theme.Item(menu, "Mica 背景（Windows 11）", "\uE790", delegate {
                Settings.SetFlag("Mica", !Settings.Flag("Mica", true));
                ShowInfo("背景效果", "已" + (Settings.Flag("Mica", true) ? "开启" : "关闭") + " Mica 背景，重新启动程序后生效。");
            }, Theme.MicaSupported, "需要 Windows 11 22H2 或更新版本");
            mica.IsChecked = Theme.MicaSupported && Settings.Flag("Mica", true);
            Theme.Item(menu,"隐私与本机记录…","\uE72E",Privacy);
            Theme.Item(menu, "交互使用手册", "\uE736", ShowGuide).InputGestureText="F1";
            Theme.Item(menu, "快捷键与操作说明", "\uE897", ShowHelp);
            Theme.Item(menu,"关于盘序…","\uE946",About);
            menu.PlacementTarget = moreButton; menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        void ShowHelp()
        {
            ShowInfo("快捷键与操作说明",
                "鼠标\n  单击图块、圆弧或行：选中并在右侧查看详情\n  双击：进入目录，或查看“较小项目”的成员\n  右键可定位、复制路径、分析或预演回收\n  中键或点环形图中心：上一级    后退／前进键：返回／前进\n  图表与目录双向高亮。拖到文件夹可预演移动\n\n" +
                "键盘\n  Ctrl+P  查找命令    F1  交互手册\n  Ctrl+F  搜索文件、目录或路径，点漏斗选择常用条件\n  *.mp4 >100MB  搜索大于 100 MiB 的 MP4\n  类型:文档  按类别筛选，空格可组合条件\n  Ctrl+1…6  矩形图／清单／类型／文件夹／重复／环形图\n  Ctrl+Shift+F  组合搜索    Ctrl+Z  撤销整理标记\n  Ctrl 或 Shift + 单击  多选    Ctrl+A  全选表格或本页\n  Ctrl+K  分析所选项目    Ctrl+Shift+K  AI 解读\n  Ctrl+B  目录栏    Ctrl+M  整理预演\n  Ctrl 加减号  缩放全界面    Ctrl+0  还原\n  Ctrl+J  加入或移出待整理    Ctrl+R  查看待整理\n  Ctrl+I  详情面板    Ctrl+D  对比快照\n  Ctrl+Shift+O  扫描文件夹    Ctrl+O  导入    Ctrl+S  导出\n  F5  重新扫描    Delete  预演移到回收站    Ctrl+C  复制路径\n  Alt+←／→  后退／前进    Alt+↑  上一级    Backspace  返回\n  方向键  在图中移动选中    Enter  进入或打开\n\n" +
                "大小采用二进制单位，1 GiB = 1,024 MiB。“至少”表示当前数值是下限。");
        }

        void AssociateFolder()
        {
            if (data == null || data.Parent != null) return;
            string folder;
            try { folder = FolderPicker.Choose(this); } catch (Exception ex) { ShowInfo("无法选择文件夹", ex.Message); return; }
            if (folder == null) return;
            data.RootPath = folder; data.InvalidateScan();
            int hits = data.Root.Children.Take(30).Count(c => LocalPath(c) != null);
            for (var p = data.Parent; p != null; p = p.Parent) p.RootPath = folder;
            Toast(hits > 0 ? "已关联：" + folder : "已关联，但该文件夹中没有找到快照的顶层项目，请确认路径");
            details.Refresh();
        }

        void Rescan()
        {
            if (data == null || data.Parent != null || data.RootPath == null || !Directory.Exists(data.RootPath)) return;
            var _ = ScanFolder(data.RootPath);
        }

        // ───────────────────────── 导航 ─────────────────────────

        void Navigate(Place next, Rect? zoomFrom = null)
        {
            if (place != null) history.Push(place.Copy());
            forward.Clear();
            place = next;
            for (var item = place.Folder; item != null; item = item.Parent) expanded.Add(item);
            Refresh();
            if (zoomFrom.HasValue && place.View == ViewKind.Map) map.ZoomIn(zoomFrom.Value);
        }

        internal void Enter(Entry folder, bool keepView = true)
        {
            if (folder == null || !folder.Folder || place == null) return;
            var view = keepView && (place.View == ViewKind.List || place.View == ViewKind.Types || place.View == ViewKind.Folders || place.View == ViewKind.Duplicates || place.View == ViewKind.Rings) && place.Group == null ? place.View : ViewKind.Map;
            if (place.Folder == folder && place.View == view && place.Group == null && place.Filter == "全部" && place.Query == "") return;
            Rect? from = place.View == ViewKind.Map && view == ViewKind.Map ? map.RectOf(folder) : null;
            Navigate(new Place { Folder = folder, View = view }, from);
        }

        void Locate(Entry e)
        {
            if (e == null || place == null) return;
            var folder = e.Folder && e.Parent == null ? e : e.Parent;
            if (place.Folder == folder && place.View == ViewKind.Map && place.Group == null)
            {
                map.Select(e); SetSelection(new DetailTarget { Entry = e, Context = folder });
                return;
            }
            Navigate(new Place { Folder = folder, View = ViewKind.Map, Select = e });
        }

        internal void GoBack()
        {
            if (history.Count == 0 || operation != null) return;
            var leaving = place;
            forward.Push(place.Copy());
            place = history.Pop();
            AfterJump(leaving);
        }

        void GoForward()
        {
            if (forward.Count == 0 || operation != null) return;
            var leaving = place;
            history.Push(place.Copy());
            place = forward.Pop();
            AfterJump(leaving);
        }

        void AfterJump(Place leaving)
        {
            for (var item = place.Folder; item != null; item = item.Parent) expanded.Add(item);

            Refresh();
            if (leaving != null && place.View == ViewKind.Map && leaving.View == ViewKind.Map)
            {
                if (leaving.Folder != place.Folder && leaving.Folder.IsUnder(place.Folder))
                {
                    var child = leaving.Folder;
                    Rect? r = null;
                    for (var c = child; c != null && c != place.Folder && !r.HasValue; c = c.Parent) r = map.RectOf(c);
                    if (r.HasValue) map.ZoomOut(r.Value);
                }
                else if (place.Folder.IsUnder(leaving.Folder) && place.Folder != leaving.Folder)
                {
                    // 前进到子目录：没有旧图块位置可用，使用轻微展开动画。
                    double w = map.ActualWidth, h = map.ActualHeight;
                    map.ZoomIn(new Rect(w * .1, h * .1, w * .8, h * .8));
                }
            }
        }

        void GoUp()
        {
            if (place == null) return;
            if (place.Group != null || place.View == ViewKind.Search) { Navigate(new Place { Folder = place.Folder, View = ViewKind.Map }); return; }
            if (place.Folder.Parent == null) return;
            var leaving = place;
            Navigate(new Place { Folder = place.Folder.Parent, View = place.View == ViewKind.List ? ViewKind.List : place.View == ViewKind.Map ? ViewKind.Map : place.View, Select = leaving.Folder });
            if (place.View == ViewKind.Map) { var r = map.RectOf(leaving.Folder); if (r.HasValue) map.ZoomOut(r.Value); }
        }

        internal void ChangeView(ViewKind view)
        {
            if (place == null) return;
            if (place.View == view && place.Group == null && (view != ViewKind.List || place.Filter == "全部")) return;
            var keep = (view == ViewKind.Map || view == ViewKind.List || view == ViewKind.Rings) &&
                (place.View == ViewKind.List || place.View == ViewKind.Map || place.View == ViewKind.Rings) ? place.Select : null;
            Navigate(new Place { Folder = place.Folder, View = view, Select = keep });
            if (view==ViewKind.Map || view==ViewKind.Rings) FocusContent();
        }

        void SetFilter(string filter)
        {
            if (place == null) return;
            if (place.View != ViewKind.List) { Navigate(new Place { Folder = place.Folder, View = ViewKind.List, Filter = filter }); return; }
            place.Filter = filter; place.Select = null; Refresh();
        }

        void OpenGroup(MapItem item)
        {
            if (item == null || item.Members == null) return;
            Navigate(new Place { Folder = place.Folder, View = ViewKind.List, Group = item.Members, GroupTitle = item.GroupTitle ?? "较小项目" });
        }

        void ActivateTile(MapItem tile)
        {
            if (tile.IsRemainder) { SetSelection(TargetFor(tile)); ToggleDetails(true); return; }
            if (tile.Members != null) { OpenGroup(tile); return; }
            if (tile.Node.Folder) Enter(tile.Node, false);
            else { SetSelection(TargetFor(tile)); ToggleDetails(true); }
        }

        void OpenRow(TableRow row)
        {
            if (row == null) return;
            if (row.Residual) { ToggleDetails(true); return; }
            if (row.Duplicate != null) { ToggleDetails(true); SetSelection(TargetFor(row)); return; }
            if (place.View == ViewKind.Review) { Locate(row.Item); return; }
            if (place.View == ViewKind.Search || place.View == ViewKind.Duplicates || (place.View == ViewKind.List && place.Filter != "全部" && place.Filter != "未统计"))
            { if (row.Item.Folder) Enter(row.Item, false); else Locate(row.Item); return; }
            if (row.Item.Folder) Enter(row.Item, place.View != ViewKind.Folders);
            else { SetSelection(TargetFor(row)); ToggleDetails(true); }
        }

        void RunSearch(string query)
        {
            if (data == null || place == null) return;
            if (query.Length == 0)
            {
                if (place.View == ViewKind.Search) { if (history.Count > 0) GoBack(); else Navigate(new Place { Folder = place.Folder, View = ViewKind.Map }); }
                return;
            }
            if (place.View == ViewKind.Search) { place.Search = query; place.Page = 0; place.Select = null; Refresh(); }
            else Navigate(new Place { Folder = place.Folder, View = ViewKind.Search, Search = query });
        }

        void FocusContent()
        {
            if (place == null) return;
            if (place.View == ViewKind.Map) map.Focus();
            else if (place.View == ViewKind.Rings) rings.Focus();
            else if (listPane.IsVisible && table.Items.Count > 0)
            {
                if (table.SelectedIndex < 0) table.SelectedIndex = 0;
                table.ScrollIntoView(table.SelectedItem);
                var row = table.ItemContainerGenerator.ContainerFromIndex(table.SelectedIndex) as ListViewItem;
                if (row != null) row.Focus(); else table.Focus();
            }
        }

        // ───────────────────────── 刷新 ─────────────────────────

        static void StyleSelected(Button b, bool active)
        {
            b.Background = active ? Theme.Active : Brushes.Transparent;
            b.BorderBrush = active ? Theme.ActiveLine : Brushes.Transparent;
            AutomationProperties.SetItemStatus(b, active ? "已选中" : "");
        }

        void UpdateThemeControls()
        {
            ((TextBlock)((StackPanel)themeButton.Content).Children[0]).Text = Appearance.IsDark ? "\uE706" : "\uE708";
            themeButton.ToolTip = "外观 · "+Appearance.Selected.Name+"  /  缩放 "+UiScale.Percent+"%";
        }

        internal void SetAppearance(bool dark, bool remember)
        {
            if (Appearance.IsDark != dark) Appearance.Apply(dark);
            {
                if (startPage!=null)startPage.UpdateArt();
                Theme.TitleBar(this);
                if (Appearance.Mica) Theme.ApplyMica(this);
                UpdateThemeControls();
                if (place != null)
                {
                    var keep=selection;
                    var batch=Multi && (place.View==ViewKind.Review || place.View==ViewKind.List && place.Filter=="全部") ? new HashSet<Entry>(SelectedEntries()) : null;
                    Refresh();
                    if (batch!=null && batch.Count>0) ((ReviewList)table).Restore(visibleRows.Where(r=>!r.Residual && batch.Contains(r.Item)));
                    else if (keep!=null && (!listPane.IsVisible || table.SelectedItem!=null)) SetSelection(keep);
                }
            }
            if (remember) Appearance.Remember(dark);
        }

        void SetColorMode(ColorMode mode)
        {
            map.Colors = mode; Settings.Set("Colors", mode == ColorMode.Type ? "Type" : "Branch");
            UpdateTools(); UpdateLegend();
        }

        void SetDepth(int depth)
        {
            map.Depth = depth; Settings.SetNumber("Depth", depth);
            UpdateTools();
        }

        void UpdateTools()
        {
            StyleSelected(colorButtons[0], map.Colors == ColorMode.Branch);
            StyleSelected(colorButtons[1], map.Colors == ColorMode.Type);
            for (int i = 0; i < depthButtons.Length; i++) StyleSelected(depthButtons[i], map.Depth == i + 1);
        }

        void ToggleDetails(bool open)
        {
            if (open == DetailsOpen) return;
            if (!open) Settings.SetNumber("DetailsWidth", detailsColumn.ActualWidth);
            detailsColumn.Width = new GridLength(open ? Math.Max(240, Settings.Number("DetailsWidth", 300)) : 0);
            detailsSplitColumn.Width = new GridLength(open ? 8 : 0);
            details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Settings.SetFlag("DetailsOpen", open);
            StyleSelected(detailsToggle, open);
            FitPanels();
        }

        void Refresh()
        {
            if (place == null || data == null) return;
            if (background != null) background.Cancel();
            found = null;
            SyncSearchBox();
            waitingForTable = false;
            refreshing = true;
            try
            {
                var dir = place.View == ViewKind.Search && !place.Scoped ? data.Root : place.Folder;
                long viewedBytes = place.Group == null ? dir.Size : place.Group.Sum(x => x.Size);
                bool exact = place.Group == null ? dir.Exact : place.Group.All(x => x.Exact);
                if (place.View == ViewKind.Review) {
                    var distinct = review.Where(e => !Covered(e)).ToList();
                    viewedBytes = distinct.Sum(e => e.Size); exact = distinct.All(e => e.Exact);
                }
                space.SetFolder(data, viewedBytes, exact);
                BuildBreadcrumbs(); RefreshSide();
                for (int i=0;i<viewButtons.Length;i++) {
                    bool active = (int)place.View==i && place.Group==null;
                    var tab = viewButtons[i]; StyleSelected(tab,active);
                    var label = (TextBlock)((StackPanel)tab.Content).Children[1];
                    label.Foreground = active ? Theme.Accent : Theme.TextColor;
                    label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                }
                bool mapView = place.View == ViewKind.Map, ringView = place.View == ViewKind.Rings;
                if (!ringView && rings.Visibility==Visibility.Visible) rings.SetFolder(null);
                rings.Visibility = ringView ? Visibility.Visible : Visibility.Collapsed;
                mapHost.Visibility = mapView ? Visibility.Visible : Visibility.Collapsed;
                typesPane.Visibility = place.View == ViewKind.Types ? Visibility.Visible : Visibility.Collapsed;
                listPane.Visibility = !mapView && !ringView && place.View != ViewKind.Types ? Visibility.Visible : Visibility.Collapsed;
                mapTools.Visibility = mapView ? Visibility.Visible : Visibility.Collapsed;
                listTools.Visibility = place.View == ViewKind.List ? Visibility.Visible : Visibility.Collapsed;
                UpdateTools();
                StyleSelected(detailsToggle, DetailsOpen);
                if (mapView)
                {
                    map.SetFolder(dir, place.Select);
                    bool empty = dir.Size == 0;
                    emptyMap.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                    emptyTitle.Text = dir.Exact ? (dir.Children.Count == 0 ? "这个目录为空" : "已列项目均为 0 B") : "这个目录的占用尚未统计";
                    emptyAction.Visibility = dir.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                else if (ringView) {
                    rings.SetFolder(dir, place.Select);
                    for(int i=0;i<4;i++) StyleSelected(ringLevels[i],i+1==rings.Depth);
                }
                else if (place.View == ViewKind.Types) BuildTypes();
                else
                {
                    tableSearch.Text = place.Query;
                    RefreshTable();
                }
                int unknown = dir.Children.Count(x => x.Folder && !x.Exact && x.Size == 0);
                missingLink.Visibility = unknown > 0 && (mapView || ringView) ? Visibility.Visible : Visibility.Collapsed;
                FitTools();
                SetAvailableActions();
            }
            finally { refreshing = false; }
            var target = place.Select != null && !(waitingForTable || place.View==ViewKind.Search && found==null) ? new DetailTarget { Entry = place.Select, Context = place.Folder } :
                place.Group != null ? null : new DetailTarget { Entry = place.View == ViewKind.Search && !place.Scoped ? data.Root : place.Folder, Context = place.Folder };
            if (place.Select!=null && (waitingForTable || place.View==ViewKind.Search && found==null)) { selection=null; details.Show(null); }
            else SetSelection(target);
            ShowReadout(null);
            Motion.Reveal(mainContent);
        }

        DetailTarget TargetFor(MapItem item)
        {
            if (item == null) return null;
            return new DetailTarget { Entry = item.Node, Item = item, Context = place == null ? null : place.Folder };
        }

        DetailTarget TargetFor(TableRow row)
        {
            if (row.Duplicate != null) return new DetailTarget { Duplicate = row.Duplicate, Context = place.Folder };
            if (row.Residual) return new DetailTarget { Item = new MapItem { IsRemainder = true, Size = row.Value }, Context = place.Folder };
            return new DetailTarget { Entry = row.Item, Context = place.Folder };
        }

        void SetSelection(DetailTarget t)
        {
            selection = t;
            intentButton.IsEnabled = t != null && t.Entry != null && review.Contains(t.Entry);
            if (place != null) place.Select = t != null && t.Entry != place.Folder && t.Entry != data.Root ? t.Entry : null;
            details.Show(t);
            if (t != null && t.Entry != null && place != null && place.View == ViewKind.Rings) rings.Select(t.Entry);
            if (t != null && t.Entry != null && place != null && place.View == ViewKind.Map && t.Entry != place.Folder) map.Select(t.Entry);
            ShowReadout(null);
        }

        Entry countOwner;
        int directFolders;
        void ShowReadout(MapItem hover)
        {
            Entry entry=hover==null?null:hover.Node??hover.RemainderOf;
            if(entry==null && hover!=null && hover.Members!=null && hover.Members.Count>0)
                entry=hover.Members[0].Parent;
            LinkSide(entry);
            if (place == null) { readout.Text = ""; return; }
            if (hover != null)
            {
                readout.Text = (hover.Node != null ? hover.Node.Path : hover.Name) + "    " + hover.Label + "  ·  " + Format.Percent(hover.Size, place.Folder.Size) +
                    (hover.Node != null && hover.Node.Folder ? "  ·  " + Format.N(hover.Node.FileCount) + " 个文件" : "");
                readout.ToolTip = readout.Text;
                readout.Foreground = Theme.TextColor;
                return;
            }
            readout.Foreground = Theme.Muted;
            var dir = place.Folder;
            if (countOwner != dir) { directFolders = dir.Children.Count(x => x.Folder); countOwner = dir; }
            int ds = directFolders, fs = dir.Children.Count - ds;
            if (place.View == ViewKind.Map && map.Colors == ColorMode.Type && map.HighlightCategory >= 0)
                readout.Text = "高亮 " + FileTypes.Names[map.HighlightCategory] + "  ·  " + Format.Bytes(dir.TypeBytes[map.HighlightCategory]);
            else if (place.View == ViewKind.Search) readout.Text = place.Scoped ? "目录内  ·  " + dir.Name : "整个快照";
            else if (place.View == ViewKind.Review) readout.Text = "Ctrl+M  在矩形图或环形图中预演整理";
            else if (place.Group != null) readout.Text = place.GroupTitle + "  ·  " + Format.N(place.Group.Count) + " 个项目";
            else readout.Text = DisplayPath(dir) + "    " + Format.N(ds) + " 个直属目录  ·  " + Format.N(fs) + " 个直属文件";
            readout.ToolTip = readout.Text;
        }

        void UpdateLegend()
        {
            if (place == null) return;
            legendChips.Children.Clear();
            legendText.Text = "";
            if (place.View == ViewKind.Map && map.Colors == ColorMode.Type && place.Folder.TypeBytes != null)
            {
                TypeLegend();
            }
            else if (place.View == ViewKind.Map) legendText.Text = place.Folder.Exact ? "双击进入 · 右键更多 · 中键上一级" : "面积按已知字节 · “至少”表示下限 · 双击进入";
            else if (place.View == ViewKind.Rings) legendText.Text = "外圈是子项 · 双击进入 · 点中心返回";
            else if (place.View == ViewKind.Folders) legendText.Text = "按直属文件大小排序，不含子文件夹";
            else if (place.View == ViewKind.Duplicates) legendText.Text = "名称与大小均相同（至少 1 MiB）视为疑似重复";
            else if (place.View == ViewKind.Search) legendText.Text = "空格组合条件 · Esc 退出";
            else if (place.View == ViewKind.Review) legendText.Text = "Ctrl+J 移出 · 不改动原文件";
            else if (place.View==ViewKind.List) legendText.Text = "Ctrl / Shift 多选 · Ctrl+J 加入待整理";
            else legendText.Text = "点击类型或扩展名查看文件";
        }

        string DisplayPath(Entry item)
        {
            return MappedPath(item) ?? item.Path;
        }

        string MappedPath(Entry item)
        {
            if (data.RootPath == null || data.Parent != null || item == null) return null;
            try
            {
                var root = Path.GetFullPath(data.RootPath).TrimEnd('\\') + "\\";
                if (item.Parent == null) return root;
                if (item.Path.IndexOfAny(new[] { '\\', ':' }) >= 0) return null;
                for (var e = item; e.Parent != null; e = e.Parent)
                    if (e.Name.EndsWith(".") || e.Name.EndsWith(" ")) return null;
                var full = Path.GetFullPath(Path.Combine(root, item.Path.Substring(1).Replace('/', '\\')));
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.Length > root.Length ? full : null;
            } catch (Exception) { return null; }
        }

        string LocalPath(Entry item)
        {
            if (data == null || data.RootPath == null || item == null) return null;
            var full = MappedPath(item);
            if (full == null) return null;
            try { return (item.Folder ? Directory.Exists(full) : File.Exists(full)) ? full : null; } catch (Exception) { return null; }
        }

        void BuildBreadcrumbs()
        {
            crumbs.Children.Clear(); var chain = new Stack<Entry>();
            for (var item = place.View == ViewKind.Search && !place.Scoped ? data.Root : place.Folder; item != null; item = item.Parent) chain.Push(item);
            foreach (var item in chain)
            {
                var target = item;
                bool last = item == place.Folder && place.Group == null && place.View != ViewKind.Search;
                var b = Theme.Button(item.Name, item.Parent == null ? Theme.DriveShape : null);
                b.Padding = new Thickness(6, 2, 6, 2); b.MinHeight = 28; b.ToolTip = item.Path;
                var labelStack = (StackPanel)b.Content;
                var label = (TextBlock)labelStack.Children[labelStack.Children.Count - 1];
                label.FontSize = last ? 15 : 12.5; label.FontWeight = last ? FontWeights.SemiBold : FontWeights.Normal;
                label.Foreground = last ? Theme.TextColor : Theme.Muted;
                label.MaxWidth = 260; label.TextTrimming = TextTrimming.CharacterEllipsis;
                b.Click += delegate { Enter(target, true); };
                crumbs.Children.Add(b);
                if (item.Children.Any(x => x.Folder)) crumbs.Children.Add(CrumbMenu(item));
            }
            if (place.Group != null) crumbs.Children.Add(CrumbText(place.GroupTitle));
            if (place.View == ViewKind.Review) crumbs.Children.Add(CrumbText("待整理"));
            if (place.View == ViewKind.Search) { var q = CrumbText("搜索 “" + place.Search + "”"); q.MaxWidth = 280; q.TextTrimming = TextTrimming.CharacterEllipsis; crumbs.Children.Add(q); }
            Dispatcher.BeginInvoke(new Action(() => crumbScroll.ScrollToRightEnd()), DispatcherPriority.Loaded);
        }

        static TextBlock CrumbText(string text)
        {
            var t = Theme.Text(text, 15, Theme.TextColor, FontWeights.SemiBold); t.Margin = new Thickness(6, 0, 0, 0);
            return t;
        }

        Button CrumbMenu(Entry folder)
        {
            var b = Theme.Button("", "\uE76C");
            b.Width = 20; b.MinHeight = 24; b.Height = 24; b.Padding = new Thickness(0); b.ToolTip = "跳转到 " + folder.Name + " 的子目录";
            ((FrameworkElement)((StackPanel)b.Content).Children[0]).Opacity = .6;
            ((TextBlock)((StackPanel)b.Content).Children[0]).FontSize = 9;
            b.Click += delegate {
                var menu = Theme.Menu();
                var subs = folder.Top(40,true).ToList();
                foreach (var s in subs)
                {
                    var sub = s;
                    var item = Theme.Item(menu, sub.Name, null, delegate { Enter(sub, true); });
                    item.InputGestureText = sub.SizeLabel;
                    if (place.Folder.IsUnder(sub)) item.FontWeight = FontWeights.SemiBold;
                }
                int more = folder.Children.Count(x => x.Folder) - subs.Count;
                if (more > 0) Theme.Item(menu, "另有 " + Format.N(more) + " 个目录…", null, delegate { Enter(folder, false); ChangeView(ViewKind.List); });
                menu.PlacementTarget = b; menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            };
            return b;
        }

        List<Entry> SortedFolders(Entry item)
        {
            List<Entry> result;
            if (!sideFolders.TryGetValue(item, out result))
            {
                result = item.Children.Where(x => x.Folder).ToList();
                result.Sort(sideOrder.Entries);
                sideFolders[item] = result;
            }
            return result;
        }

        void RefreshSide(Entry reveal = null)
        {
            var rows = new List<SideRow>(); var activePath = new Dictionary<Entry, Entry>();
            for (var item = place.Folder; item.Parent != null; item = item.Parent) activePath[item.Parent] = item;
            var pending = new Stack<SideRow>(); pending.Push(new SideRow { Item = data.Root, Depth = 0 });
            while (pending.Count > 0)
            {
                var row = pending.Pop(); rows.Add(row); if (row.More > 0) continue; var item = row.Item;
                row.Expanded = expanded.Contains(item); row.HasFolders = item.Children.Any(x => x.Folder);
                if (!row.Expanded || !row.HasFolders) continue;
                var folders = SortedFolders(item); int limit;
                if (!limits.TryGetValue(item, out limit)) limit = PageSize;
                var shown = folders.Take(limit).ToList(); Entry onPath;
                if (activePath.TryGetValue(item, out onPath) && !shown.Contains(onPath)) shown.Add(onPath);
                if (shown.Count < folders.Count) pending.Push(new SideRow { Item = item, Depth = row.Depth + 1, More = folders.Count - shown.Count });
                for (int n = shown.Count - 1; n >= 0; n--) pending.Push(new SideRow { Item = shown[n], Depth = row.Depth + 1 });
            }
            LinkSide(null);navigationRows.Clear();
            foreach(var r in rows)if(r.More==0)navigationRows[r.Item]=r;
            bool old = refreshing; refreshing = true; side.ItemsSource = rows;
            var selected = rows.FirstOrDefault(x => x.Item == place.Folder && x.More == 0); side.SelectedItem = selected;
            var scrolled = reveal == null ? selected : rows.FirstOrDefault(x => x.Item == reveal && x.More == 0);
            if (scrolled != null) side.ScrollIntoView(scrolled); refreshing = old;
        }

        void SideSelected(object sender, SelectionChangedEventArgs e)
        {
            if (refreshing || place == null) return; var row = side.SelectedItem as SideRow; if (row == null) return;
            if (row.More > 0) MoreSide(row); else Enter(row.Item, true);
        }

        void MoreSide(SideRow row)
        {
            int limit; if (!limits.TryGetValue(row.Item, out limit)) limit = PageSize;
            var next = SortedFolders(row.Item).Skip(limit).FirstOrDefault();
            limits[row.Item] = limit + PageSize; RefreshSide(next);
        }

        void ToggleSide(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button; if (b == null || !Object.Equals(b.Tag, "toggle")) return; var row = b.DataContext as SideRow;
            if (row != null) { if (!expanded.Remove(row.Item)) expanded.Add(row.Item); RefreshSide(); } e.Handled = true;
        }

        // ───────────────────────── 清单类视图 ─────────────────────────

        bool waitingForTable;
        void RefreshTable()
        {
            if (place == null || place.View == ViewKind.Map || place.View == ViewKind.Rings || place.View == ViewKind.Types) return;
            waitingForTable = false;
            var dir = place.Folder;
            List<TableRow> rows;
            string count = "";
            tableEmpty.Text = "没有符合条件的项目";
            string kindTitle = null, sizeTitle = null;
            switch (place.View)
            {
                case ViewKind.Search:
                    kindTitle = "所在位置";
                    rows = new List<TableRow>();
                    var query = place.Search; var source = data;
                    var scope = place.Scoped ? dir : data.Root;
                    found = null; paging.Visibility = Visibility.Collapsed; allExport.IsEnabled = false;
                    var field = tableOrder.Field; bool desc = tableOrder.Descending;
                    StartBackground(place, token => SearchIndex.Find(source, scope, query, field, desc, token), (List<Entry> result) =>
                    {
                        found = result;
                        ShowPage(place.Page);
                    });
                    tableEmpty.Text = "正在搜索…";
                    break;
                case ViewKind.Review:
                    kindTitle = "整理计划";
                    rows = ReviewRows(out count);
                    break;
                case ViewKind.Duplicates:
                    kindTitle = "份数 / 待核实"; sizeTitle = "单份 × 数量";
                    rows = new List<TableRow>();
                    List<DuplicateGroup> cached;
                    if (duplicateCache.TryGetValue(dir, out cached)) { rows = DuplicateRows(cached, dir); count = DuplicateCount(cached); }
                    else
                    {
                        waitingForTable = true; tableEmpty.Text = "正在查找重复文件…";
                        var folder = dir;
                        StartBackground(place, token => Analysis.Duplicates(folder, 1048576, token), (List<DuplicateGroup> groups) =>
                        {
                            waitingForTable = false; duplicateCache[folder] = groups;
                            var hits = DuplicateRows(groups, folder); hits.Sort(tableOrder.Rows);
                            FillTable(hits, DuplicateCount(groups));
                            if (groups.Count == 0) tableEmpty.Text = "没有发现名称与大小都相同的文件";
                        });
                    }
                    break;
                case ViewKind.Folders:
                    kindTitle = "所在位置"; sizeTitle = "直属文件";
                    waitingForTable = true; rows = new List<TableRow>();
                    tableEmpty.Text = "正在汇总直属文件…";
                    StartBackground(place, token => Analysis.LargestFolders(dir, 300, token).Select(p => new TableRow { Item = p.Key, Override = p.Value, Total = dir.Size,
                        KindText = p.Key.Parent == null ? "/" : p.Key.Parent.Path, SubtitleText = Format.N(p.Key.Children.Count(c => !c.Folder)) + " 个直属文件 · 含子目录共 " + p.Key.SizeLabel }).ToList(),
                        hits => { waitingForTable = false; hits.Sort(tableOrder.Rows); tableEmpty.Text = "没有非空的直属文件";
                            FillTable(hits, Format.N(hits.Count) + " 个文件夹，按直属文件大小取前 300 个"); });
                    break;
                default:
                    IEnumerable<Entry> from = place.Group != null ? (IEnumerable<Entry>)place.Group : dir.Children;
                    string suffix = "";
                    if (place.Filter == "未统计") { from = from.Where(n => n.Folder && !n.Exact && n.Size == 0); suffix = "，仅含尚无已知字节的直属目录"; }
                    else if (place.Filter != "全部")
                    {
                        var filter = place.Filter; Func<Entry,bool> match = null;
                        int limit = filter == "最大文件" ? 200 : 500;
                        string descText = "当前目录树";
                        if (filter.StartsWith("类型:", StringComparison.Ordinal)) {
                            int k = Int32.Parse(filter.Substring(3), CultureInfo.InvariantCulture);
                            match = f => FileTypes.Of(f) == k; descText = FileTypes.Names[k];
                        }
                        else if (filter.StartsWith("扩展:", StringComparison.Ordinal)) {
                            string ext = filter.Substring(3); match = f => FileTypes.Extension(f.Name) == ext;
                            descText = ext.Length == 0 ? "无扩展名" : "." + ext;
                        }
                        kindTitle = "所在位置"; waitingForTable = true; rows = new List<TableRow>();
                        tableEmpty.Text = "正在查找大文件…";
                        StartBackground(place, token => Analysis.LargestFiles(dir,limit,match,token), entries => {
                            waitingForTable = false;
                            var hits = entries.Where(n => n.Name.IndexOf(place.Query, StringComparison.OrdinalIgnoreCase) >= 0)
                                .Select(n => new TableRow { Item=n, Total=dir.Size, KindText=n.Parent.Path }).ToList();
                            hits.Sort(tableOrder.Rows); tableEmpty.Text = "没有符合条件的项目";
                            FillTable(hits, Format.N(hits.Count) + " 项  ·  " + descText + "  ·  在最大的 " + limit + " 个文件内筛选");
                        });
                        break;
                    }
                    bool located = kindTitle != null;
                    rows = from.Select(n => new TableRow { Item = n, Total = dir.Size, KindText = located ? (n.Parent == null ? "/" : n.Parent.Path) : null }).ToList();
                    if (place.Filter == "全部" && place.Group == null && dir.Remainder > 0)
                        rows.Add(new TableRow { Item = dir, Total = dir.Size, Residual = true });
                    count = "{0}" + suffix;
                    break;
            }
            tableColumns.SetTitles(kindTitle, sizeTitle);
            if (!String.IsNullOrEmpty(place.Query)) rows = rows.Where(r => r.Name.IndexOf(place.Query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (place.View != ViewKind.Search) rows.Sort(tableOrder.Rows);
            FillTable(rows, count.Replace("{0}", Format.N(rows.Count) + " 项"));
            if (place.View == ViewKind.List)
            {
                foreach (var b in filterButtons) StyleSelected(b, ((TextBlock)((StackPanel)b.Content).Children[0]).Text == place.Filter);
                filterButtons[1].Visibility = filterButtons[2].Visibility = place.Group == null ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void FillTable(List<TableRow> rows, string count)
        {
            bool old = refreshing; refreshing = true;
            bool pending = waitingForTable || (place.View==ViewKind.Search && found==null);
            bool hadMulti = Multi;
            var keep = !old && hadMulti && !pending && place.View!=ViewKind.Search ? new HashSet<Entry>(SelectedEntries()) : null;
            table.SelectionMode = place.View==ViewKind.Duplicates ? SelectionMode.Single : SelectionMode.Extended;
            visibleRows = rows; table.ItemsSource = rows;
            if (keep != null) ((ReviewList)table).Restore(rows.Where(r=>!r.Residual && keep.Contains(r.Item)));
            else if (place.Select != null && !pending) {
                var match = rows.FirstOrDefault(r => r.Item == place.Select && !r.Residual && r.Duplicate == null);
                if (match != null) { table.SelectedItem = match; table.ScrollIntoView(match); }
                else place.Select = null;
            }
            UpdateBatch();
            if (!old && !Multi && (hadMulti || table.SelectedItem!=null || selection!=null && (selection.Duplicate!=null || selection.Item!=null || selection.Entry!=place.Folder))) {
                var row = table.SelectedItem as TableRow;
                if (row != null) SetSelection(TargetFor(row));
                else if (!pending) SetSelection(null);
                else { selection=null; details.Show(null); }
            }
            refreshing = old;
            tableEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            tableCount.Text = count; tableCount.ToolTip = count;
            if (rows.Count > 0) tableEmpty.Text = "没有符合条件的项目";
        }

        static List<TableRow> DuplicateRows(List<DuplicateGroup> groups, Entry dir)
        {
            return groups.Take(2000).Select(g => new TableRow { Item = g.Copies[0], Duplicate = g, Override = g.Wasted, Total = dir.Size,
                KindText = g.Copies.Count + " 份 · 待核实 " + Format.Bytes(g.Wasted), SubtitleText = String.Join("    ", g.Copies.Take(3).Select(c => c.Parent == null ? "/" : c.Parent.Path)) }).ToList();
        }

        static string DuplicateCount(List<DuplicateGroup> groups)
        {
            return Format.N(groups.Count) + " 组疑似重复" + (groups.Count > 2000 ? "（展示前 2,000 组）" : "") + "，每组扣除一份后共 " + Format.Bytes(groups.Sum(g => g.Wasted)) + "，未核验内容";
        }

        void StartBackground<T>(Place owner, Func<CancellationToken, T> work, Action<T> done)
        {
            if (background != null) background.Cancel();
            var job = new CancellationTokenSource(); background = job;
            var token = job.Token;
            Task.Run(() => work(token), token).ContinueWith(t =>
            {
                if (closed || token.IsCancellationRequested || place != owner || t.IsCanceled) return;
                if (t.IsFaulted) { waitingForTable = false; tableEmpty.Text = "未完成 · " + t.Exception.GetBaseException().Message; Toast(tableEmpty.Text); return; }
                done(t.Result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void BuildTypes()
        {
            typesBody.Children.Clear();
            var dir = place.Folder;
            var tb = dir.TypeBytes ?? new long[FileTypes.Count];
            long total = tb.Sum();
            var head = Theme.Text("按文件类型", 15, Theme.TextColor, FontWeights.SemiBold); head.Margin = new Thickness(0, 4, 0, 4);
            typesBody.Children.Add(head);
            var sub = Theme.Text("按已列文件合计 " + Format.Bytes(total) + " 计算占比" +
                (dir.Exact ? (dir.Size > total ? "，另有 " + Format.Bytes(dir.Size - total) + " 未展开" : "") : "，目录总量未知") +
                "。选择类型可查看最大的 500 个文件。", 12, Theme.Muted);
            sub.TextWrapping = TextWrapping.Wrap;
            sub.Margin = new Thickness(0, 0, 0, 12); typesBody.Children.Add(sub);
            if (total == 0) { typesBody.Children.Add(Theme.Text("这个目录中没有已统计大小的文件。", 13, Theme.Muted)); return; }
            var bar = new Grid { Height = 16, Margin = new Thickness(0, 0, 0, 14) };
            var order = Enumerable.Range(0, FileTypes.Count).Where(k => tb[k] > 0).OrderByDescending(k => tb[k]).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tb[order[i]], GridUnitType.Star) });
                var seg = new Border { Background = Palette.Type(order[i]), Margin = new Thickness(0, 0, i + 1 < order.Count ? 2 : 0, 0), ToolTip = FileTypes.Names[order[i]] + " · " + Format.Bytes(tb[order[i]]) };
                Grid.SetColumn(seg, i); bar.Children.Add(seg);
            }
            typesBody.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = bar });
            var loading = Theme.Text("正在汇总文件数与扩展名…", 12,Theme.Dim);
            typesBody.Children.Add(loading);
            StartBackground(place, token => Analysis.TypeBreakdown(dir,token), result => {
            typesBody.Children.Remove(loading);
            var counts = result.Item1;
            foreach (var k in order)
            {
                int cat = k;
                typesBody.Children.Add(TypeLine(Palette.Type(k), FileTypes.Names[k], Format.N(counts[k]) + " 个文件", tb[k], total, delegate { SetFilter("类型:" + cat.ToString(CultureInfo.InvariantCulture)); }));
            }
            var head2 = Theme.Text("按扩展名（前 40）", 15, Theme.TextColor, FontWeights.SemiBold); head2.Margin = new Thickness(0, 22, 0, 10);
            typesBody.Children.Add(head2);
            foreach (var row in result.Item2)
            {
                string ext = row.Extension;
                typesBody.Children.Add(TypeLine(row.Category<0 ? Palette.Aggregate : Palette.Type(row.Category), ext.Length == 0 ? "（无扩展名）" : "." + ext, Format.N(row.Files) + " 个 · " + (row.Category<0 ? "多种用途" : FileTypes.Names[row.Category]), row.Bytes, total,
                    delegate { SetFilter("扩展:" + ext); }));
            }
            });
        }

        static UIElement TypeLine(Brush color, string name, string meta, long bytes, long total, Action click)
        {
            var g = Theme.GridCols(26, 170, -1, 100, 56);
            g.Margin = new Thickness(0, 0, 0, 0);
            Theme.Put(g, new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = color, HorizontalAlignment = HorizontalAlignment.Left });
            var names = new StackPanel();
            names.Children.Add(Theme.Text(name, 13, Theme.TextColor, FontWeights.Medium));
            names.Children.Add(Theme.Text(meta, 11, Theme.Dim));
            Theme.Put(g, names, 1);
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Appearance.Get("Track"), Margin = new Thickness(8, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            var inner = new Grid();
            double f = total > 0 ? (double)bytes / total : 0;
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(f, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - f, GridUnitType.Star) });
            inner.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = color, MinWidth = 2 });
            track.Child = inner;
            Theme.Put(g, track, 2);
            var size = Theme.Number(Format.Bytes(bytes), 12.5, Theme.TextColor, FontWeights.Medium); size.HorizontalAlignment = HorizontalAlignment.Right;
            Theme.Put(g, size, 3);
            var pct = Theme.Number(Format.Percent(bytes, total), 11.5, Theme.Muted, FontWeights.Normal); pct.HorizontalAlignment = HorizontalAlignment.Right;
            Theme.Put(g, pct, 4);
            var host = new Button { Style = Theme.ButtonStyle, Content = g, Padding = new Thickness(10, 7, 10, 7), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(host, name + " " + meta); host.Click += delegate { click(); };
            return host;
        }

        // ───────────────────────── 右键菜单与外壳操作 ─────────────────────────

        void OpenMenu(Entry e, MapItem item, UIElement anchor)
        {
            if (e == null) return;
            var local = LocalPath(e);
            string noLocal = data.RootPath == null ? "这份快照没有关联本地文件夹（数据源菜单 → 关联本地文件夹…）" : "本地找不到该项目";
            var menu = Theme.Menu();
            if (e.Folder) Theme.Item(menu, "进入", "\uE8A7", delegate { Enter(e, place.View==ViewKind.Rings); }).FontWeight = FontWeights.SemiBold;
            else Theme.Item(menu, "定位到所在目录", "\uE8A7", delegate { Locate(e); }, place.Folder != e.Parent || place.View != ViewKind.Map);
            Theme.Item(menu, "分析此" + (e.Folder ? "目录" : "文件"), "\uEB05", () => Analyze(e)).InputGestureText = "Ctrl+K";
            Theme.Item(menu,"AI 解读", "\uE945", () => ShowAnalysis(e,true)).InputGestureText="Ctrl+Shift+K";
            if (e.Parent!=null) Theme.Item(menu,"整理预演与 AI 建议","\uE8DE",()=>OpenStudio(new[]{e})).InputGestureText="Ctrl+M";
            if (e.Parent != null) Theme.Item(menu, review.Contains(e) ? "移出待整理" : "加入待整理", "\uE73A", () => ToggleReview(e)).InputGestureText = "Ctrl+J";
            Theme.Item(menu, "打开", "\uE8E5", delegate { OpenLocal(e); }, local != null, noLocal);
            Theme.Item(menu, "在资源管理器中显示", "\uE838", delegate { Reveal(e); }, local != null, noLocal);
            Theme.Separator(menu);
            Theme.Item(menu, "复制路径", "\uE8C8", delegate { CopyPath(e); }).InputGestureText = "Ctrl+C";
            Theme.Item(menu, "复制名称", null, delegate { if (Shell.Copy(e.Name)) Toast("已复制名称"); });
            if (e.Folder)
            {
                Theme.Separator(menu);
                Theme.Item(menu, "按类型统计", "\uEB05", delegate { Navigate(new Place { Folder = e, View = ViewKind.Types }); });
                Theme.Item(menu, "查找其中的重复文件", "\uE8C8", delegate { Navigate(new Place { Folder = e, View = ViewKind.Duplicates }); });
                Theme.Item(menu, "其中最大的文件", "\uE8FD", delegate { Navigate(new Place { Folder = e, View = ViewKind.List, Filter = "最大文件" }); });
                Theme.Item(menu, "单独扫描此文件夹", "\uE72C", delegate { ScanHere(e); }, local != null, noLocal);
            }
            if (e.Parent != null && place.View != ViewKind.Review && !Multi && data.Parent==null)
            {
                Theme.Separator(menu);
                var del = Theme.Item(menu, "预演移到回收站…", "\uE74D", delegate { DeleteEntry(e); });
                del.InputGestureText = "Delete";
                del.Foreground = Appearance.Get("Danger");
            }
            menu.PlacementTarget = anchor; menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        void OpenGroupMenu(MapItem item)
        {
            var menu = Theme.Menu();
            Theme.Item(menu, "查看全部成员", "\uE8FD", delegate { OpenGroup(item); }).FontWeight = FontWeights.SemiBold;
            menu.PlacementTarget = rings.IsVisible ? (UIElement)rings : map; menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        void OpenLocal(Entry e)
        {
            var path = LocalPath(e);
            if (path == null) { Toast("本地找不到该项目"); return; }
            if (Shell.NeedsApproval(path, e.Folder, data.LiveScan)) {
                var reason = data.LiveScan ? "打开此项可能运行程序、脚本或关联应用。" :
                    "这份快照关联了本地目录，实际文件可能已经变化。打开此项可能运行关联程序。";
                if (!Confirm("确认打开本机项目", reason + "\n只打开你信任的项目。不确定时，可以在资源管理器中定位。\n\n" +
                    Shell.VisiblePath(path), "确认打开")) return;
            }
            try { Shell.Open(path); } catch (Exception ex) { ShowInfo("无法打开", ex.Message); }
        }

        void Reveal(Entry e)
        {
            var path = LocalPath(e);
            if (path == null) { Toast("本地找不到该项目"); return; }
            try { Shell.Reveal(path); } catch (Exception ex) { ShowInfo("无法打开资源管理器", ex.Message); }
        }

        void CopyPath(Entry e)
        {
            if (e == null) return;
            if (Shell.Copy(DisplayPath(e))) Toast("已复制路径：" + DisplayPath(e));
        }

        void ScanHere(Entry e)
        {
            var path = LocalPath(e);
            if (path == null || !Directory.Exists(path)) { Toast("本地找不到该文件夹"); return; }
            var _ = ScanFolder(path);
        }

        void ShowExportMenu()
        {
            var menu = Theme.Menu();
            bool searchView = place.View == ViewKind.Search;
            bool ok = (!searchView || found != null && found.Count > 0) && (place.View != ViewKind.Review || review.Count > 0);
            if (place.View == ViewKind.Review) {
                Theme.Item(menu,"撤销整理标记","\uE7A7", UndoReview, edits.Count>0).InputGestureText="Ctrl+Z";
                Theme.Item(menu,"保存整理计划…","\uE74E", SavePlan, review.Count > 0);
                Theme.Item(menu,"载入整理计划…","\uE8E5", OpenPlan);
                Theme.Separator(menu);
            }
            string label = searchView ? "全部匹配（" + Format.N(found == null ? 0 : found.Count) + " 项）" : "当前视图";
            Theme.Item(menu, label + " · CSV…", "\uEDE1", delegate { ExportView(false); }, ok);
            Theme.Item(menu, label + " · Markdown…", "\uEDE1", delegate { ExportView(true); }, ok);
            if (searchView && found != null && found.Count > Batch) {
                Theme.Separator(menu);
                Theme.Item(menu, "仅本页 · CSV…", null, delegate { ExportView(false,true); });
                Theme.Item(menu, "仅本页 · Markdown…", null, delegate { ExportView(true,true); });
            }
            menu.PlacementTarget = allExport.IsVisible ? allExport : exportView; menu.Placement = allExport.IsVisible ? PlacementMode.Top : PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        IEnumerable<string[]> ViewRows(bool pageOnly, CancellationToken token)
        {
            if (place.View == ViewKind.Review) {
                yield return new[] {"名称","路径","整理计划","字节数","大小","已含在父项","计入合计的字节数","总量是否确切"};
                foreach (var r in visibleRows) {
                    bool covered = Covered(r.Item);
                    yield return new[] {r.Name,DisplayPath(r.Item), r.Kind, r.Value.ToString(CultureInfo.InvariantCulture),r.Size,
                        covered ? "是" : "否",covered ? "0" : r.Value.ToString(CultureInfo.InvariantCulture),r.Item.Exact ? "是" : "否"};
                }
                yield break;
            }
            if (place.View == ViewKind.Types)
            {
                yield return new[] { "类型", "扩展名", "文件数", "字节数", "大小", "占比" };
                var dir = place.Folder; long total = dir.TypeBytes == null ? 0 : dir.TypeBytes.Sum();
                var breakdown = Analysis.TypeBreakdown(dir, token, 500);
                var counts = breakdown.Item1;
                if (dir.TypeBytes != null)
                    for (int k = 0; k < FileTypes.Count; k++) if (dir.TypeBytes[k] > 0)
                        yield return new[] { FileTypes.Names[k], "", counts[k].ToString(CultureInfo.InvariantCulture), dir.TypeBytes[k].ToString(CultureInfo.InvariantCulture), Format.Bytes(dir.TypeBytes[k]), Format.Percent(dir.TypeBytes[k], total) };
                foreach (var r in breakdown.Item2)
                    yield return new[] { r.Category<0 ? "多种用途" : FileTypes.Names[r.Category], r.Extension, r.Files.ToString(CultureInfo.InvariantCulture), r.Bytes.ToString(CultureInfo.InvariantCulture), Format.Bytes(r.Bytes), Format.Percent(r.Bytes, total) };
                yield break;
            }
            IEnumerable<TableRow> source;
            if (place.View == ViewKind.Map || place.View == ViewKind.Rings)
            {
                source = place.Folder.Ordered.Select(n => new TableRow { Item = n, Total = place.Folder.Size });
                if (place.Folder.Remainder > 0)
                    source = source.Concat(new[] { new TableRow { Item=place.Folder, Total=place.Folder.Size, Residual=true } });
            }
            else if (place.View == ViewKind.Search && !pageOnly) source = found.Select(SearchRow);
            else source = visibleRows;
            yield return new[] { "名称", "路径", place.View == ViewKind.Search || place.View == ViewKind.Folders ? "所在位置" : "类型", "字节数", "大小", "占比" };
            foreach (var r in source)
            {
                if (r.Residual) { yield return new[] { r.Name, "", r.Kind, r.Value.ToString(CultureInfo.InvariantCulture), r.Size, r.Share }; continue; }
                string paths = r.Duplicate != null ? String.Join("; ", r.Duplicate.Copies.Select(c => DisplayPath(c))) : DisplayPath(r.Item);
                yield return new[] { r.Name, paths, r.Kind, r.Value.ToString(CultureInfo.InvariantCulture), r.Size, r.Share };
            }
            yield break;
        }

        List<TableRow> visibleRows = new List<TableRow>();
        async void ExportView(bool markdown, bool pageOnly = false)
        {
            if (data == null || place == null || operation != null) return;
            if (waitingForTable) { Toast("仍在统计，请等结果显示后再导出"); return; }
            bool searchView = place.View == ViewKind.Search;
            if (searchView && (found == null || found.Count == 0)) { Toast("暂无可导出的结果"); return; }
            var invalid = Path.GetInvalidFileNameChars();
            var scope = searchView && !place.Scoped ? data.Root : place.Folder;
            string title = (place.Group != null ? place.GroupTitle : scope.Name) + "-" + (searchView ? "搜索-" + place.Search + (pageOnly ? "-本页" : "-全部") : place.View == ViewKind.Review ? "待整理" : viewNames[(int)place.View]);
            title = new string(title.Take(92).Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            var dlg = new SaveFileDialog { Title = "导出" + (searchView ? pageOnly ? "当前页" : "全部匹配项" : "当前视图"), Filter = markdown ? "Markdown (*.md)|*.md" : "CSV (*.csv)|*.csv", AddExtension = true, OverwritePrompt = true,
                FileName = title + (markdown ? ".md" : ".csv"), InitialDirectory = AppDomain.CurrentDomain.BaseDirectory, RestoreDirectory = true };
            if (dlg.ShowDialog(this) != true) return;
            var filename = dlg.FileName;
            await RunOperation("正在导出清单", title, true, async token => {
                int count = await Task.Run(() => WriteTable(filename,markdown,title,ViewRows(pageOnly, token),token));
                Toast("已导出 " + Format.N(count) + " 行 · " + Path.GetFileName(filename));
            });
        }

        static string CsvCell(string value)
        {
            var s = value ?? "";
            var raw = s.TrimStart();
            if (raw.Length > 0 && "=+-@".IndexOf(raw[0]) >= 0) s = "'" + s;
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        static string MdCell(string value)
        {
            return (value ?? "").Replace("\\","\\\\").Replace("|","\\|").Replace("\r"," ").Replace("\n"," ").Replace("<","&lt;").Replace("[","\\[");
        }

        internal static int WriteTable(string filename, bool markdown, string title, IEnumerable<string[]> rows, CancellationToken token)
        {
            var tmp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(filename)), ".atlas-" + Guid.NewGuid().ToString("N") + ".tmp");
            int lines = 0;
            try {
                using (var stream = new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var writer = new StreamWriter(stream,new UTF8Encoding(!markdown),65536)) {
                    if (markdown) writer.WriteLine("# " + MdCell(title) + "\n");
                    foreach (var row in rows) {
                        token.ThrowIfCancellationRequested();
                        if (markdown) {
                            writer.WriteLine("| " + String.Join(" | ",row.Select(MdCell)) + " |");
                            if (lines == 0) writer.WriteLine("|" + String.Join("|",row.Select((v,i) => i>=3 ? "---:" : "---")) + "|");
                        } else writer.WriteLine(String.Join(",",row.Select(CsvCell)));
                        lines++;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(filename)) File.Replace(tmp,filename,null); else File.Move(tmp,filename);
                return Math.Max(0,lines - 1);
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // ───────────────────────── 对话框与提示 ─────────────────────────

        void Toast(string text)
        {
            toastText.Text = text;
            toast.BeginAnimation(OpacityProperty,null);toast.Opacity=1;
            if(Appearance.Motion)toast.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(150)){FillBehavior=FillBehavior.Stop});
            toastTimer.Stop(); toastTimer.Start();
        }

        Window Dialog(string heading, string message, out StackPanel buttons)
        {
            var dialog = new Window { Title = "盘序 DiskLoom", Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Theme.Panel, Foreground = Theme.TextColor, FontFamily = Theme.Font, Width = Math.Min(535,SystemParameters.WorkArea.Width), MinWidth=Math.Min(390,SystemParameters.WorkArea.Width), SizeToContent = SizeToContent.Height, MaxHeight = Math.Min(690,SystemParameters.WorkArea.Height),
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
            var stack = new Grid { Margin = new Thickness(24, 20, 24, 20) };
            Theme.Rows(stack,0,-1,0);
            var title = Theme.Text(heading, 18, Theme.TextColor, FontWeights.SemiBold); title.TextWrapping = TextWrapping.Wrap; Theme.Put(stack,title);
            var text = new TextBox { Text = message, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                FontSize = 13, FontFamily = Theme.Font, Margin = new Thickness(0, 12, 0, 18), MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Theme.Put(stack,text,0,1);
            buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Theme.Put(stack,buttons,0,2);
            dialog.Content = stack; dialog.SourceInitialized += delegate { Theme.TitleBar(dialog); };
            return dialog;
        }

        void ShowInfo(string heading, string message)
        {
            StackPanel buttons;
            var dialog = Dialog(heading, message, out buttons);
            var done = Theme.Button("关闭", null, true); done.IsCancel = true; done.IsDefault = true; done.MinWidth = 80;
            done.Click += delegate { dialog.Close(); };
            buttons.Children.Add(done);
            dialog.ShowDialog();
        }

        bool Confirm(string heading, string message, string action)
        {
            StackPanel buttons;
            var dialog = Dialog(heading, message, out buttons);
            bool ok = false;
            var yes = Theme.Button(action, null, true, Brushes.White); yes.Background = yes.BorderBrush = Appearance.Get("Danger"); yes.MinWidth = 96; yes.Margin = new Thickness(0, 0, 8, 0);
            yes.Click += delegate { ok = true; dialog.Close(); };
            var no = Theme.Button("取消", null, true); no.IsCancel = true; no.IsDefault = true; no.MinWidth = 80;
            no.Click += delegate { dialog.Close(); };
            buttons.Children.Add(yes); buttons.Children.Add(no);
            dialog.ShowDialog();
            return ok;
        }

        void LoadBounds()
        {
            var area = SystemParameters.WorkArea;
            Width = Math.Min(Math.Max(900,Settings.Number("Width", 1360)), Math.Max(900, area.Width - 32));
            Height = Math.Min(Math.Max(560,Settings.Number("Height", 860)), Math.Max(560, area.Height - 32));
            double left = Settings.Number("Left", double.NaN), top = Settings.Number("Top", double.NaN);
            if (!double.IsNaN(left) && !double.IsNaN(top) && left > SystemParameters.VirtualScreenLeft - 50 && top > SystemParameters.VirtualScreenTop - 20 &&
                left + 200 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && top + 100 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            { WindowStartupLocation = WindowStartupLocation.Manual; Left = left; Top = top; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (Settings.Flag("Maximized", false)) WindowState = WindowState.Maximized;
        }

        void SaveBounds()
        {
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (r.Width > 0 && r.Height > 0)
            {
                Settings.SetNumber("Left", r.Left); Settings.SetNumber("Top", r.Top);
                Settings.SetNumber("Width", r.Width); Settings.SetNumber("Height", r.Height);
            }
            Settings.SetFlag("Maximized", WindowState == WindowState.Maximized);
            if (!sideHidden && sideColumn.ActualWidth >= 200) Settings.SetNumber("SideWidth", sideColumn.ActualWidth);
            if (DetailsOpen) Settings.SetNumber("DetailsWidth", detailsColumn.ActualWidth);
        }

        Entry ActiveEntry()
        {
            if (selection == null || selection.Entry==null) return null;
            if (!listPane.IsVisible) return selection.Entry;
            var row = table.SelectedItem as TableRow;
            return !Multi && row!=null && !row.Residual && row.Duplicate==null && row.Item==selection.Entry ? row.Item : null;
        }

        void Keys(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            if (operation != null)
            {
                if (key == Key.Escape) { CancelOperation(); e.Handled = true; }
                return;
            }
            bool typing = Keyboard.FocusedElement is TextBox;
            if (key==Key.P && mods==ModifierKeys.Control) { Commands(); e.Handled=true; return; }
            if (key==Key.F1) { ShowGuide(); e.Handled=true; return; }
            if (startPage.IsVisible) {
                if (key==Key.Escape && startPage.ClearFilter()) { e.Handled=true; return; }
                if (key==Key.F && mods==ModifierKeys.Control) { startPage.FocusFilter(); e.Handled=true; return; }
            } else if (key==Key.F && mods==(ModifierKeys.Control|ModifierKeys.Shift)) { AdvancedFind(); e.Handled=true; return; }
            if (startPage.IsVisible && data != null && key == Key.Escape) { ShowStart(false); e.Handled = true; return; }
            if (startPage.IsVisible && key != Key.O && key != Key.F && key != Key.D && key != Key.S) return;
            if (mods==ModifierKeys.Control && key==Key.M && data!=null) {StartStudio();e.Handled=true;return;}
            if (!typing && mods==ModifierKeys.Control && key==Key.A && listPane.IsVisible && table.SelectionMode==SelectionMode.Extended)
            {
                table.Focus(); table.SelectAll(); e.Handled=true; return;
            }
            if (!typing && mods==ModifierKeys.Control && key==Key.Z && data!=null) { UndoReview(); e.Handled=true; return; }
            if (Multi && !typing) {
                if (key == Key.Escape) { table.UnselectAll(); e.Handled=true; return; }
                if (key == Key.Delete) { OpenStudio(SelectedEntries(),null,true); e.Handled=true; return; }
                if (mods == ModifierKeys.Control && key==Key.C) { CopyBatch(); e.Handled=true; return; }
            }
            if (mods == ModifierKeys.Control && key == Key.B && data != null) { SideSwitch(); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.J && !typing && data != null) { if (Multi) ChangeBatch(); else ToggleReview(ActiveEntry()); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.R && data != null) { OpenReview(); e.Handled = true; }
            else if (mods == (ModifierKeys.Control|ModifierKeys.Shift) && key == Key.K && data!=null) {AskSelected(); e.Handled=true;}
            else if (mods == ModifierKeys.Control && key == Key.K && data != null) { Analyze(selection != null && selection.Entry != null ? selection.Entry : place.Folder); e.Handled = true; }
            else if (key == Key.Escape && place != null && place.View == ViewKind.Search) { RunSearch(""); FocusContent(); e.Handled = true; }
            else if (key == Key.Escape && map.IsVisible && map.HighlightCategory >= 0) { HighlightType(map.HighlightCategory); e.Handled = true; }
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.O) { ChooseFolder(); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.O) { ChooseFile(); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.S) { ChooseExport(); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.D) { OpenCompare(null); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.I) { ToggleDetails(!DetailsOpen); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.F && data != null) { ShowStart(false); search.Focus(); search.SelectAll(); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key >= Key.D1 && key <= Key.D6 && place != null) { ChangeView((ViewKind)(key - Key.D1)); e.Handled = true; }
            else if (mods == ModifierKeys.Control && key == Key.C && !typing && selection != null && selection.Entry != null) { CopyPath(selection.Entry); e.Handled = true; }
            else if (mods == ModifierKeys.None && key == Key.F5) { Rescan(); e.Handled = true; }
            else if (mods == ModifierKeys.None && key == Key.Delete && !typing && ActiveEntry() != null && ActiveEntry()!=place.Folder) { DeleteEntry(ActiveEntry()); e.Handled = true; }
            else if (mods == ModifierKeys.Alt && key == Key.Left) { GoBack(); e.Handled = true; }
            else if (mods == ModifierKeys.Alt && key == Key.Right) { GoForward(); e.Handled = true; }
            else if (mods == ModifierKeys.Alt && key == Key.Up) { GoUp(); e.Handled = true; }
            else if (key == Key.Back && mods == ModifierKeys.None && !typing) { GoBack(); e.Handled = true; }

        }
    }
}
