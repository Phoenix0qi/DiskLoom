using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DirectoryAtlas
{
    internal sealed class ReviewList : ListView
    {
        public void Restore(IEnumerable<TableRow> rows) { SetSelectedItems(rows); }
    }
    internal sealed partial class MainWindow
    {
        // Only the entries touched by an action belong in the undo history.
        readonly List<Dictionary<Entry,string>> edits = new List<Dictionary<Entry,string>>();
        void Remember(IEnumerable<Entry> entries)
        {
            var previous = new Dictionary<Entry,string>();
            foreach (var e in entries) previous[e] = review.Contains(e) ? Intent(e) : null;
            if (previous.Count == 0) return;
            if (edits.Count == 20) edits.RemoveAt(0);
            edits.Add(previous);
        }

        void UndoReview()
        {
            if (edits.Count == 0) { Toast("当前没有可以撤销的整理标记"); return; }
            var change = edits.Last();
            edits.RemoveAt(edits.Count-1);
            foreach (var pair in change) {
                intentions.Remove(pair.Key);
                if (pair.Value == null) review.Remove(pair.Key);
                else { review.Add(pair.Key); intentions.Add(pair.Key,pair.Value); }
            }
            MarkDraftChanged();UpdateReviewButton();
            if (place.View == ViewKind.Review) { place.Select = null; Refresh(); }
            else if (Multi) UpdateBatch();
            else details.Refresh();
            Toast("已撤销最近一次整理标记  ·  " + Format.N(change.Count) + " 项");
        }

        bool Multi { get { return listPane != null && listPane.IsVisible && table.SelectedItems.Count > 1; } }
        Border batchBar;
        TextBlock batchLabel;
        Button batchAction, batchIntent;
        Border BuildBatchBar()
        {
            var g = Theme.GridCols(-1,0,0,0,0);
            batchLabel = Theme.Text("",12.5,Theme.TextColor,FontWeights.SemiBold);
            batchLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            Theme.Put(g,batchLabel);
            batchAction = Theme.Button("加入待整理",null,true,Theme.Accent);
            batchAction.Click += delegate { ChangeBatch(); };
            batchIntent = Theme.Button("标记计划 ▾",null,true,Theme.Accent);
            batchIntent.Click += delegate { BatchMenu(batchIntent); };
            int i = 1;
            foreach (var b in new[] { batchIntent, batchAction, IconButton("\uE8C8","复制所选路径（Ctrl+C）", CopyBatch),
                IconButton("\uE711","取消多选（Esc）", () => table.UnselectAll()) }) {
                b.MinHeight = 27; b.Margin = new Thickness(4,0,0,0);
                b.Padding = new Thickness(7,2,7,2); Theme.Put(g,b,i++);
            }
            return batchBar = new Border { Background = Theme.Active, Padding = new Thickness(10,4,5,4),
                Margin = new Thickness(0,1,0,5), CornerRadius = new CornerRadius(7), Child = g, Visibility = Visibility.Collapsed };
        }

        List<Entry> SelectedEntries()
        {
            return table.SelectedItems.Cast<TableRow>().Where(r=>!r.Residual && r.Duplicate==null && r.Item!=null && r.Item.Parent!=null)
                .Select(r=>r.Item).Distinct().ToList();
        }

        void UpdateBatch()
        {
            batchBar.Visibility = Multi ? Visibility.Visible : Visibility.Collapsed;
            intentButton.Visibility = !Multi && place != null && place.View == ViewKind.Review ? Visibility.Visible : Visibility.Collapsed;
            if (!Multi) return;
            var items = SelectedEntries();
            var set = new HashSet<Entry>(items);
            var counted = items.Where(x=> {
                for (var p=x.Parent;p!=null;p=p.Parent) if(set.Contains(p)) return false;
                return true;
            }).ToList();
            string total = (counted.Any(x=>!x.Exact) ? "至少 " : "") + Format.Bytes(counted.Sum(x=>x.Size));
            bool inPlan = place.View==ViewKind.Review;
            int added = items.Count(e=>review.Contains(e));
            batchLabel.Text = "已选 " + Format.N(items.Count) + " 项  ·  " + total;
            int skipped = table.SelectedItems.Count - items.Count;
            batchLabel.ToolTip = batchLabel.Text + "（去除父子重叠，文件夹按整棵子树统计）" + (skipped==0?"":"，跳过根目录或未展开明细 " + skipped + " 项");
            batchIntent.Visibility = inPlan ? Visibility.Visible : Visibility.Collapsed;
            batchAction.IsEnabled = inPlan || added < items.Count;
            batchAction.Content = Theme.Text(inPlan ? "移出清单" : (items.Count==added ? "已加入" : "加入待整理"),12.5,Theme.Accent,FontWeights.Medium);
            batchAction.ToolTip = "Ctrl+J  ·  " + (inPlan ? "从待整理中移出所选项目" : "只加入未标记的项目，保留已有标记");
            System.Windows.Automation.AutomationProperties.SetName(batchAction, ((TextBlock)batchAction.Content).Text);
            SetSelection(null);
            details.ShowBatch(items, counted, total, added, skipped);
        }

        void ChangeBatch()
        {
            if (!Multi) return;
            bool remove = place.View == ViewKind.Review;
            var items = SelectedEntries().Where(e=>review.Contains(e)==remove).ToList();
            if (items.Count==0) { Toast("没有可变更的项目"); return; }
            Remember(items);
            foreach (var e in items)
                if (remove) { review.Remove(e); intentions.Remove(e); } else review.Add(e);
            MarkDraftChanged();UpdateReviewButton();
            if (remove) Refresh(); else UpdateBatch();
            Toast(Format.N(items.Count) + (remove ? " 项已移出清单" : " 项已加入待整理") + "  ·  Ctrl+Z 撤销");
        }

        void CopyBatch()
        {
            var items = SelectedEntries();
            if (items.Count>0 && Shell.Copy(String.Join(Environment.NewLine,items.Select(DisplayPath)))) Toast("已复制 " + Format.N(items.Count) + " 条路径");
        }

        void MarkBatch(string label)
        {
            if (!Multi || place.View!=ViewKind.Review) return;
            var entries = SelectedEntries().Where(e=>review.Contains(e) && Intent(e)!=label).ToList();
            if (entries.Count==0) { Toast("已是“" + label + "”"); return; }
            Remember(entries);
            foreach (var e in entries) { intentions.Remove(e); intentions.Add(e,label); }
            MarkDraftChanged();RefreshTable(); Toast(Format.N(entries.Count) + " 项已标记为“" + label + "”  ·  Ctrl+Z 撤销");
        }

        void BatchMenu(FrameworkElement at)
        {
            var m = Theme.Menu();
            bool plan = place.View == ViewKind.Review;
            if (plan) {
                foreach (var name in ReviewPlan.Labels) Theme.Item(m,name,null,()=>MarkBatch(name));
                Theme.Separator(m);
            }
            Theme.Item(m,plan ? "移出清单" : "加入待整理",null,ChangeBatch,batchAction.IsEnabled).InputGestureText="Ctrl+J";
            Theme.Item(m,"复制所选路径",null,CopyBatch).InputGestureText="Ctrl+C";
            Theme.Item(m,"取消多选",null,()=>table.UnselectAll()).InputGestureText="Esc";
            m.PlacementTarget=at; m.Placement=at==table?PlacementMode.MousePoint:PlacementMode.Bottom; m.IsOpen=true;
        }
    }

    internal sealed partial class DetailsPanel
    {
        public void ShowBatch(List<Entry> items,List<Entry> outer,string total,int added,int skipped)
        {
            stack.Children.Clear();
            var folders = items.Count(x=>x.Folder);
            Title(Theme.Active, Theme.FolderShape, "已选 " + Format.N(items.Count) + " 项",Format.N(folders)+" 个目录  ·  "+Format.N(items.Count-folders)+" 个文件");
            Big(total);
            var hint = Theme.Text("按完整子树汇总，已去除 " + Format.N(items.Count-outer.Count) + " 个重叠子项。" +
                (skipped==0 ? "" : "已跳过 " + skipped + " 项根目录或未展开明细。"),12,Theme.Muted);
            hint.TextWrapping=TextWrapping.Wrap; hint.Margin=new Thickness(0,6,0,0); stack.Children.Add(hint);
            ShareLine("已在待整理中  ·  " + Format.N(added) + " 项",added,items.Count,Theme.Accent);
            Section("占用最大的项目");
            long sum = outer.Sum(e=>e.Size);
            foreach (var e in outer.OrderByDescending(x=>x.Size).Take(6)) {
                var line=Theme.GridCols(-1,0);
                var title=Theme.Text(e.Name,12.5,Theme.TextColor);
                title.TextTrimming=TextTrimming.CharacterEllipsis; title.ToolTip=e.Path;
                Theme.Put(line,title);
                Theme.Put(line,Theme.Text(e.SizeLabel,12,Theme.Muted),1);
                line.Margin=new Thickness(0,10,0,0); stack.Children.Add(line);
                stack.Children.Add(Bar(sum>0?(double)e.Size/sum:0,Theme.Accent,4));
            }
            Section("多选操作");
            var advice=Theme.Text("Ctrl + 单击  增选或取消一项\nShift + 单击  连续选择\nCtrl+A  全选当前表格或当前页\nCtrl+Z  撤销一次整理标记",12,Theme.Muted);
            advice.LineHeight=22; advice.TextWrapping=TextWrapping.Wrap; stack.Children.Add(advice);
        }
    }
}
