using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal enum SortField { Name, Kind, Size, Share }

    internal sealed class BrowseOrder
    {
        static readonly CompareInfo names = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
        public SortField Field { get; private set; }
        public bool Descending { get; private set; }

        public BrowseOrder() { Field = SortField.Size; Descending = true; }

        public void Select(SortField field)
        {
            Descending = field == Field ? !Descending : field == SortField.Size || field == SortField.Share;
            Field = field;
        }

        static int ByName(string a, string b) { return names.Compare(a, b, CompareOptions.IgnoreCase); }

        int Compare(Entry a, bool remainderA, Entry b, bool remainderB)
        {
            string nameA = remainderA ? TableRow.RemainderName : a.Name;
            string nameB = remainderB ? TableRow.RemainderName : b.Name;
            int result;
            if (Field == SortField.Size || Field == SortField.Share)
            {
                bool unknownA = !remainderA && !a.Exact && a.Size == 0;
                bool unknownB = !remainderB && !b.Exact && b.Size == 0;
                if (unknownA != unknownB) return unknownA ? 1 : -1;
                long sizeA = remainderA ? a.Remainder : a.Size;
                long sizeB = remainderB ? b.Remainder : b.Size;
                result = sizeA.CompareTo(sizeB);
            }
            else if (Field == SortField.Kind)
                result = ByName(remainderA ? TableRow.RemainderKind : a.Kind, remainderB ? TableRow.RemainderKind : b.Kind);
            else result = ByName(nameA, nameB);
            if (result != 0) return Descending ? -result : result;
            result = ByName(nameA, nameB);
            return result != 0 ? result : String.CompareOrdinal(a.Path, b.Path);
        }

        public int Entries(Entry a, Entry b) { return Compare(a, false, b, false); }
        public int Rows(TableRow a, TableRow b)
        {
            int result;
            if (Field == SortField.Size || Field == SortField.Share)
            {
                if (a.Unknown != b.Unknown) return a.Unknown ? 1 : -1;
                result = a.Value.CompareTo(b.Value);
            }
            else if (Field == SortField.Kind) result = ByName(a.Kind, b.Kind);
            else result = ByName(a.Name, b.Name);
            if (result != 0) return Descending ? -result : result;
            result = ByName(a.Name, b.Name);
            return result != 0 ? result : String.CompareOrdinal(a.Item == null ? "" : a.Item.Path, b.Item == null ? "" : b.Item.Path);
        }
    }

    // The framework's PART_HeaderGripper loads a cursor through a temporary file.
    // Our grip uses the Windows SizeWE cursor and works with a read-only WPF temp directory.
    internal sealed class BrowseColumnHeader : GridViewColumnHeader
    {
        Thumb grip;
        public override void OnApplyTemplate()
        {
            if (grip != null) { grip.DragDelta -= Resize; grip.MouseDoubleClick -= ResetWidth; }
            base.OnApplyTemplate();
            grip = GetTemplateChild("AtlasColumnGrip") as Thumb;
            if (grip != null) { grip.DragDelta += Resize; grip.MouseDoubleClick += ResetWidth; }
        }

        void Resize(object sender, DragDeltaEventArgs e)
        {
            if (Column != null) Column.Width = Math.Max(0, Column.ActualWidth + e.HorizontalChange);
            e.Handled = true;
        }

        void ResetWidth(object sender, MouseButtonEventArgs e)
        {
            if (Column != null && e.ChangedButton == MouseButton.Left) Column.Width = Double.NaN;
            e.Handled = true;
        }
    }

    // GridView shares each column between the header and every virtualized row.
    internal sealed class BrowseColumns
    {
        readonly BrowseOrder order;
        readonly GridView view = new GridView { AllowsColumnReorder = false };
        readonly Dictionary<SortField, GridViewColumnHeader> headers = new Dictionary<SortField, GridViewColumnHeader>();
        readonly Action refresh;
        readonly bool navigation;
        static readonly string[] titles = { "名称", "类型", "占用大小", "占比" };
        string kindTitle, sizeTitle;
        public void SetTitles(string kind, string size) { kindTitle = kind; sizeTitle = size; UpdateHeaders(); }

        public BrowseColumns(ListView list, BrowseOrder order, bool navigation, Action refresh)
        {
            this.order = order; this.refresh = refresh; this.navigation = navigation;
            view.ColumnHeaderContainerStyle = (Style)Application.Current.FindResource("BrowseHeader");
            list.View = view;
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0);
            list.ItemContainerStyle = (Style)Application.Current.FindResource("BrowseRow");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(list, true);
            VirtualizingPanel.SetIsVirtualizing(list, true);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
            Add(SortField.Name, navigation ? "SideName" : "FileName", navigation ? 155 : 330);
            if (navigation)
            {
                Add(SortField.Size, "NavigationUsageCell", 92);
                AddNavigationSortMenu();
            }
            else
            {
                Add(SortField.Kind, "KindCell", 150);
                Add(SortField.Size, "SizeCell", 130);
                Add(SortField.Share, "ShareCell", 90);
            }
            var minimum = navigation ? new double[] { 92, 80 } : new double[] { 110, 65, 82, 56 };
            new ColumnLayout(list, view.Columns.ToArray(), minimum);
            UpdateHeaders();
        }

        void Add(SortField field, string template, double width)
        {
            string title = titles[(int)field];
            var header = new BrowseColumnHeader { HorizontalContentAlignment =
                field == SortField.Size || field == SortField.Share ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            AutomationProperties.SetName(header, (navigation ? "目录导航" : "清单") + "按" + title + "排序");
            if (navigation && field == SortField.Size)
            {
                header.ContentTemplate = (DataTemplate)Application.Current.FindResource("NavigationUsageHeader");
                header.ToolTip = "占比按父目录已统计的大小计算。点击按占用排序，右键可选择排序方式。";
            }
            else if (field == SortField.Share) header.ToolTip = "点击按占比排序，拖动左边界调整列宽";
            else header.ToolTip = "点击按" + title + "排序，拖动右边界调整列宽" + (navigation ? "，右键可选择排序方式" : "");
            header.Click += delegate { Sort(field); };
            var column = new GridViewColumn { Header = header, Width = width, CellTemplate =
                (DataTemplate)Application.Current.FindResource(template) };
            headers[field] = header; view.Columns.Add(column);
        }

        void Sort(SortField field) { order.Select(field); UpdateHeaders(); refresh(); }

        void AddNavigationSortMenu()
        {
            var menu = new ContextMenu { Background = Theme.Panel, Foreground = Theme.TextColor, BorderBrush = Theme.Line };
            foreach (var field in new[] { SortField.Name, SortField.Kind, SortField.Size })
            {
                var selected = field;
                var item = new MenuItem { Tag = field };
                item.Click += delegate { Sort(selected); };
                menu.Items.Add(item);
            }
            menu.Opened += delegate {
                foreach (MenuItem item in menu.Items)
                {
                    var field = (SortField)item.Tag;
                    item.IsChecked = field == order.Field;
                    item.Header = "按" + titles[(int)field] + "排序" + (item.IsChecked ? (order.Descending ? " ↓" : " ↑") : "");
                }
            };
            foreach (var header in headers.Values) header.ContextMenu = menu;
        }

        void UpdateHeaders()
        {
            foreach (var pair in headers)
            {
                bool active = pair.Key == order.Field;
                string label = navigation && pair.Key == SortField.Size ? "大小 / 占比" :
                    pair.Key == SortField.Kind && kindTitle != null ? kindTitle : pair.Key == SortField.Size && sizeTitle != null ? sizeTitle : titles[(int)pair.Key];
                pair.Value.Content = label + (active ? (order.Descending ? " ↓" : " ↑") : "");
                pair.Value.Foreground = active ? Theme.Accent : Theme.Muted;
                AutomationProperties.SetItemStatus(pair.Value, active ? (order.Descending ? "降序" : "升序") : "");
            }
        }
    }

    internal sealed class ColumnLayout
    {
        readonly GridViewColumn[] columns;
        readonly double[] minimum, defaults, preferred, widths;
        readonly double minimumTotal;
        double viewport;
        bool fitting;

        public ColumnLayout(ListView list, GridViewColumn[] columns, double[] minimum)
        {
            this.columns = columns; this.minimum = minimum; minimumTotal = minimum.Sum();
            defaults = columns.Select(c => c.Width).ToArray();
            preferred = (double[])defaults.Clone();
            widths = new double[columns.Length];
            ((GridViewColumnHeader)columns.Last().Header).Tag = "FixedRightEdge";
            var header = (GridViewColumnHeader)columns[0].Header;
            header.Loaded += delegate {
                var row = VisualTreeHelper.GetParent(header) as GridViewHeaderRowPresenter;
                if (row != null) row.Margin = new Thickness(0);
            };
            // The outer viewer reports the real width left after its vertical scrollbar.
            // GridView also has a nested viewer which only scrolls the column headers.
            list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s,e) =>
            {
                var viewer = e.OriginalSource as ScrollViewer;
                if (viewer == null || viewer.TemplatedParent != list || viewer.ViewportWidth <= 0) return;
                if (Math.Abs(viewport - viewer.ViewportWidth) < .001) return;
                viewport = viewer.ViewportWidth;
                Fit();
            }));
            foreach (var column in columns) ((INotifyPropertyChanged)column).PropertyChanged += WidthChanged;
        }

        double MinimumScale { get { return Math.Min(1, viewport / minimumTotal); } }

        void WidthChanged(object sender, PropertyChangedEventArgs e)
        {
            if (fitting || e.PropertyName != "Width" || viewport <= 0) return;
            var column = (GridViewColumn)sender;
            if (Double.IsNaN(column.Width)) Array.Copy(defaults, preferred, columns.Length);
            else
            {
                int i = Array.IndexOf(columns, column);
                int other = i + 1 < columns.Length ? i + 1 : i - 1;
                double combined = widths[i] + widths[other], scale = MinimumScale;
                Array.Copy(widths, preferred, columns.Length);
                preferred[i] = Math.Max(minimum[i] * scale, Math.Min(combined - minimum[other] * scale, column.Width));
                preferred[other] = combined - preferred[i];
            }
            Fit();
        }

        void Fit()
        {
            // Keep the user's widths for the detail columns when there is room. The name
            // absorbs the rest. Shrink detail columns together if the pane gets narrower.
            double scale = MinimumScale, extra = 0;
            for (int i = 1; i < columns.Length; i++) extra += Math.Max(0, preferred[i] - minimum[i] * scale);
            double budget = Math.Max(0, viewport - minimumTotal * scale);
            double fraction = extra > budget ? budget / extra : 1;
            double left = viewport;
            for (int i = 1; i < columns.Length; i++)
            {
                double min = minimum[i] * scale;
                widths[i] = min + Math.Max(0, preferred[i] - min) * fraction;
                left -= widths[i];
            }
            widths[0] = Math.Max(0, left);
            fitting = true;
            try
            {
                for (int i = 0; i < columns.Length; i++) columns[i].Width = widths[i];
            }
            finally { fitting = false; }
        }
    }
}
