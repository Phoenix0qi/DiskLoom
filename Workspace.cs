using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        readonly ConditionalWeakTable<Snapshot, HashSet<Entry>> sets = new ConditionalWeakTable<Snapshot, HashSet<Entry>>();
        HashSet<Entry> review = new HashSet<Entry>();
        readonly ConditionalWeakTable<Entry, string> intentions = new ConditionalWeakTable<Entry, string>();
        Button intentButton;
        string Intent(Entry entry)
        {
            string value;
            return intentions.TryGetValue(entry, out value) ? value : "待核对";
        }

        void IntentMenu()
        {
            var entry = place.Select;
            if (entry == null || !review.Contains(entry)) { Toast("先选中一项"); return; }
            var m = Theme.Menu();
            foreach (string label in ReviewPlan.Labels)
            {
                var choice = label;
                Theme.Item(m, choice, null, () => SetIntent(entry,choice)).IsChecked = Intent(entry) == choice;
            }
            Theme.Separator(m);
            Theme.Item(m, "移出清单", null, () => ToggleReview(entry));
            m.PlacementTarget = intentButton; m.Placement = PlacementMode.Top; m.IsOpen = true;
        }

        void SetIntent(Entry entry, string label)
        {
            if (Intent(entry)==label) return;
            Remember(new[]{entry});
            intentions.Remove(entry); intentions.Add(entry,label); MarkDraftChanged();
            RefreshTable(); Toast("已标记为“" + label + "”，原文件保持不变");
        }
        Button reviewButton, prevPage, nextPage, scopeButton, allExport, compactTools, toggleSide;
        StackPanel paging;
        TextBlock pageLabel;
        List<Entry> found;
        const int Batch = 500;
        bool syncing, sideHidden, narrowLayout, manualSide;
        Border quickFilter;
        Grid sidebar;
        GridSplitter leftGrip, rightGrip;

        void Analyze(Entry entry) { ShowAnalysis(entry,false); }
        void AskSelected()
        {
            if (data==null || place==null || startPage.IsVisible) return;
            var target = selection!=null && selection.Entry!=null ? selection.Entry : place.Folder;
            ShowAnalysis(target,true);
        }
        void ShowAnalysis(Entry entry,bool ai)
        {
            if (entry == null || data == null || operation != null) return;
            new InsightWindow(data, entry, e => { Locate(e); if (!DetailsOpen) ToggleDetails(true); }) { Owner = this, OpenAiPage = ai, OpenPlanEditor=items=>OpenStudio(items), ToggleReview = ToggleReview, InReview = e => review.Contains(e) }.ShowDialog();
        }

        void SwitchReview(Snapshot next)
        {
            edits.Clear(); review = sets.GetOrCreateValue(next);
            UpdateReviewButton();
        }

        void UpdateReviewButton()
        {
            var label = (TextBlock)((StackPanel)reviewButton.Content).Children[1];
            label.Text = "待整理" + (review.Count == 0 ? "" : "  " + Format.N(review.Count));
            AutomationProperties.SetName(reviewButton, label.Text);
            StyleSelected(reviewButton, place != null && place.View == ViewKind.Review);
        }

        void ToggleReview(Entry entry)
        {
            if (entry == null || entry.Parent == null || data == null) { Toast("先选中一个文件或子目录"); return; }
            Remember(new[]{entry});
            bool add = review.Add(entry);
            if (!add) { review.Remove(entry); intentions.Remove(entry); }
            MarkDraftChanged();
            UpdateReviewButton();
            if (place.View == ViewKind.Review) { place.Select = null; Refresh(); }
            else if (Multi) UpdateBatch();
            else details.Refresh();
            Toast((add ? "已加入待整理  ·  " : "已移出待整理  ·  ") + entry.Name);
        }

        void OpenReview()
        {
            if (place == null) return;
            if (place.View == ViewKind.Review) { GoBack(); return; }
            Navigate(new Place { Folder = data.Root, View = ViewKind.Review });
        }

        bool Covered(Entry e)
        {
            for (var p = e.Parent; p != null; p = p.Parent) if (review.Contains(p)) return true;
            return false;
        }

        List<TableRow> ReviewRows(out string count)
        {
            var active=ActiveSteps().ToDictionary(s=>s.Source,s=>s.Summary);
            var distinct = review.Where(e => !Covered(e)).ToList();
            var bytes = distinct.Sum(e => e.Size);
            var total = (distinct.Any(e => !e.Exact) ? "至少 " : "") + Format.Bytes(bytes);
            count = Format.N(review.Count) + " 项  ·  去除父子重叠后 " + total + "  ·  双击回到图中";
            tableEmpty.Text = "选中文件或目录，按 Ctrl+J 加入待整理";
            return review.Select(e => new TableRow {
                Item = e, Total = data.Root.Size, KindText = active.ContainsKey(e)?active[e]:Intent(e), SubtitleText = (Covered(e) ? "已含在父项  ·  " : "") + e.Parent.Path
            }).ToList();
        }

        void SyncSearchBox()
        {
            syncing = true;
            try { searchTimer.Stop(); search.Text = place.View == ViewKind.Search ? place.Search : ""; }
            finally { syncing = false; }
            UpdateReviewButton();
            paging.Visibility = Visibility.Collapsed;
            bool results = place.View == ViewKind.Search;
            scopeButton.Visibility = results && place.Folder.Parent != null ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)((StackPanel)scopeButton.Content).Children[0]).Text = place.Scoped ? "当前目录" : "整个快照";
            intentButton.Visibility = place.View == ViewKind.Review ? Visibility.Visible : Visibility.Collapsed;
            allExport.Visibility = results || place.View == ViewKind.Review ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)((StackPanel)allExport.Content).Children[1]).Text = results ? "导出全部" : "计划文件";
            allExport.ToolTip = "载入、保存整理计划或导出表格";
            allExport.IsEnabled = !results;
        }

        void ShowPage(int index)
        {
            if (place.View != ViewKind.Search || found == null) return;
            var n = found.Count;
            int pages = Math.Max(1, (n + Batch - 1) / Batch);
            index = Math.Max(0, Math.Min(index, pages - 1));
            var rows = found.Skip(index * Batch).Take(Batch).Select(e => SearchRow(e)).ToList();
            if (index != place.Page) { place.Select = null; SetSelection(new DetailTarget { Entry = place.Scoped ? place.Folder : data.Root, Context = data.Root }); }
            place.Page = index;
            FillTable(rows, "共 " + Format.N(n) + " 项" + (n > Batch ? "  ·  " + Format.N(index*Batch + 1) + "–" + Format.N(index*Batch + rows.Count) : ""));
            if (n == 0) tableEmpty.Text = "没有匹配项，试试 *.mp4 或 >100MB";
            if (rows.Count > 0 && table.SelectedItem == null) table.ScrollIntoView(rows[0]);
            paging.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            pageLabel.Text = (index + 1) + " / " + pages;
            prevPage.IsEnabled = index > 0; nextPage.IsEnabled = index + 1 < pages;
            allExport.IsEnabled = n > 0;
            allExport.ToolTip = "导出全部 " + Format.N(n) + " 个匹配项";
        }

        TableRow SearchRow(Entry e)
        {
            return new TableRow { Item = e, Total = place.Scoped ? place.Folder.Size : data.Root.Size, KindText = e.Parent.Path };
        }

        void FitPanels()
        {
            double width = body.ActualWidth;
            if (width < 300) return;
            bool narrow = width < 1060 && DetailsOpen;
            if (narrowLayout != narrow) { narrowLayout = narrow; manualSide = false; }
            if (!manualSide) sideHidden = narrow;
            double spaceLeft = Math.Max(0, width - 420 - 14);
            double minRight = DetailsOpen ? 268 : 0;
            if (minRight + 200 > spaceLeft) sideHidden = true;
            sidebar.Visibility = leftGrip.Visibility = sideHidden ? Visibility.Collapsed : Visibility.Visible;
            sideColumn.MinWidth = sideHidden ? 0 : 200;
            sideColumn.MaxWidth = sideHidden ? 0 : Math.Min(520, spaceLeft - minRight);
            body.ColumnDefinitions[1].Width = new GridLength(sideHidden ? 0 : 6);
            double sideWidth = sideHidden ? 0 : Math.Min(sideColumn.MaxWidth, Math.Max(200, sideColumn.Width.Value));
            detailsColumn.MinWidth = minRight;
            detailsColumn.MaxWidth = DetailsOpen ? Math.Max(minRight, Math.Min(560, spaceLeft - sideWidth)) : 0;
            rightGrip.Visibility = DetailsOpen ? Visibility.Visible : Visibility.Collapsed;
            toggleSide.ToolTip = sideHidden ? "展开目录栏（Ctrl+B）" : "收起目录栏（Ctrl+B）";
            StyleSelected(toggleSide, !sideHidden);
            body.Margin = new Thickness(sideHidden ? 8 : 0,0,8,8);
        }

        void SideSwitch()
        {
            if (DetailsOpen && sideHidden && body.ActualWidth < 910) { ToggleDetails(false); return; }
            manualSide = true; sideHidden = sidebar.Visibility == Visibility.Visible;
            FitPanels();
        }

        void FitTools()
        {
            if (place == null) return;
            double w = mainCard.ActualWidth;
            bool condensed = w < (place.View == ViewKind.List ? 950 : 875);
            bool iconOnly = w < 455;
            bool mapView = place.View == ViewKind.Map, listView = place.View == ViewKind.List;
            foreach (var b in viewButtons)
            {
                var parts = (StackPanel)b.Content;
                parts.Children[0].Visibility = condensed && !iconOnly ? Visibility.Collapsed : Visibility.Visible;
                parts.Children[1].Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
                ((FrameworkElement)parts.Children[0]).Margin = new Thickness(0,0,iconOnly ? 0 : 6,0);
                b.Padding = new Thickness(condensed ? 8 : 10,2,condensed ? 8 : 10,2);
            }
            ringTools.Visibility = place.View==ViewKind.Rings && w >= 585 ? Visibility.Visible : Visibility.Collapsed;
            mapTools.Visibility = mapView && w >= 703 ? Visibility.Visible : Visibility.Collapsed;
            compactTools.Visibility = place.View==ViewKind.Rings && w<585 || mapView && w < 703 || listView && w < 787 ? Visibility.Visible : Visibility.Collapsed;
            listTools.Visibility = listView && w >= 787 ? Visibility.Visible : Visibility.Collapsed;
            quickFilter.Width = w < 887 ? 118 : 158;
            legendText.MaxWidth = Math.Max(100, w - 182 - (missingLink.Visibility == Visibility.Visible ? 122 : 0));
            UpdateLegend();
        }

        void ToolMenu()
        {
            var m = Theme.Menu();
            if (place.View==ViewKind.Rings) {
                foreach (int d in new[]{1,2,3,4}) Theme.Item(m, "显示 " + d + " 圈", null, () => SetRingDepth(d)).IsChecked = rings.Depth == d;
            }
            else if (place.View == ViewKind.Map)
            {
                Theme.Item(m, "按目录分支着色", null, () => SetColorMode(ColorMode.Branch)).IsChecked = map.Colors == ColorMode.Branch;
                Theme.Item(m, "按文件类型着色", null, () => SetColorMode(ColorMode.Type)).IsChecked = map.Colors == ColorMode.Type;
                Theme.Separator(m);
                foreach (int d in new[]{1,2,3}) Theme.Item(m, "显示 " + d + " 层", null, () => SetDepth(d)).IsChecked = map.Depth == d;
            }
            else
            {
                foreach (string f in new[]{"全部","最大文件","未统计"})
                    if (place.Group == null || f == "全部") Theme.Item(m, f, null, () => SetFilter(f)).IsChecked = f == place.Filter;
                Theme.Item(m, "筛选当前清单…", null, delegate {
                    var popup = new Popup { StaysOpen = false, PlacementTarget = compactTools, Placement = PlacementMode.Bottom };
                    var text = new TextBox { FontSize = 14, Padding = new Thickness(9), Width = 220, Text = tableSearch.Text, Background = Theme.Panel, Foreground = Theme.TextColor, BorderBrush = Theme.ActiveLine };
                    text.TextChanged += delegate { tableSearch.Text = text.Text; };
                    text.PreviewKeyDown += (s,e) => { if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Escape) popup.IsOpen = false; };
                    popup.Child = text; popup.IsOpen = true; text.Focus(); text.SelectAll();
                });
            }
            m.PlacementTarget = compactTools; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }

        void QuickSearch(Button anchor)
        {
            var menu = Theme.Menu();
            Theme.Item(menu,"组合搜索…","\uE721",AdvancedFind).InputGestureText="Ctrl+Shift+F";
            var current = search.Text.Trim(); var pinned = Pins();
            Theme.Item(menu,pinned.Contains(current) ? "取消收藏当前条件" : "收藏当前条件到本机","\uE734",()=>Pin(current),current.Length>0);
            foreach (string q in pinned) {
                var b=Theme.Item(menu,"★  "+(q.Length>34?q.Substring(0,34)+"…":q),null,()=>RunSearch(q));
                b.ToolTip=q+"（再次运行后可以取消收藏）";
            }
            Theme.Separator(menu);
            Action<string,string> add = (label,query) => {
                var item = Theme.Item(menu,label,null, () => {
                    search.Text = query; searchTimer.Stop(); RunSearch(query);
                    search.Focus(); search.CaretIndex = query.Length;
                });
                item.InputGestureText = query;
            };
            add("至少 1 GiB 的大文件",">=1GB");
            add("大于 100 MiB 的视频","类型:视频 >100MB");
            add("压缩包与镜像","类型:压缩包");
            add("所有图片","类型:图片");
            add("文档与表格","类型:文档");
            add("空文件","=0B");
            Theme.Separator(menu);
            Theme.Item(menu,"打开交互手册", "\uE897", ShowGuide);
            menu.PlacementTarget=anchor; menu.Placement=PlacementMode.Bottom; menu.IsOpen=true;
        }

        void HighlightType(int type)
        {
            map.HighlightCategory = map.HighlightCategory == type ? -1 : type;
            UpdateLegend();
        }

        void TypeLegend()
        {
            var tb = place.Folder.TypeBytes;
            var ids = Enumerable.Range(0, FileTypes.Count).Where(k => tb[k] > 0).OrderByDescending(k => tb[k]).ToList();
            double room = mainCard.ActualWidth - (missingLink.Visibility == Visibility.Visible ? 315 : 194);
            int shown = 0;
            foreach (int k in ids)
            {
                bool selected = map.HighlightCategory == k;
                var name = FileTypes.Names[k];
                double need = 31 + 12 * name.Length;
                if (room < need + (k == ids.Last() ? 0 : 58)) break;
                room -= need; shown++;
                var chip = new StackPanel { Orientation = Orientation.Horizontal };
                chip.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = Palette.Type(k), VerticalAlignment = VerticalAlignment.Center });
                var t = Theme.Text(name, 11.5, selected ? Theme.Accent : Theme.Muted); t.Margin = new Thickness(5, 0, 0, 0);
                chip.Children.Add(t);
                var b = new Button { Style = Theme.ButtonStyle, Padding = new Thickness(5,2,5,2), Content = chip, ToolTip = "高亮包含" + name + "的图块 · " + Format.Bytes(tb[k]) };
                AutomationProperties.SetName(b,"高亮" + name); StyleSelected(b,selected);
                b.Click += delegate { HighlightType(k); }; legendChips.Children.Add(b);
            }
            if (shown < ids.Count)
            {
                var more = Theme.Button("+" + (ids.Count - shown) + " ▾"); more.Padding = new Thickness(5,1,5,1); more.MinHeight = 24;
                more.ToolTip = "全部类型与大小"; more.Click += delegate {
                    var menu = Theme.Menu();
                    foreach (int k in ids)
                    {
                        var item = Theme.Item(menu, FileTypes.Names[k], null, () => HighlightType(k));
                        item.InputGestureText = Format.Bytes(tb[k]); item.IsChecked = map.HighlightCategory == k;
                    }
                    menu.PlacementTarget = more; menu.Placement = PlacementMode.Top; menu.IsOpen = true;
                };
                legendChips.Children.Add(more);
            }
            if (map.HighlightCategory >= 0)
            {
                var off = Theme.Button("","\uE711"); off.ToolTip = "取消高亮（Esc）"; off.Padding = new Thickness(4,0,4,0);off.MinHeight=22;
                off.Click += delegate { HighlightType(map.HighlightCategory); };legendChips.Children.Add(off);
            }
            ShowReadout(null);
        }
    }
}
