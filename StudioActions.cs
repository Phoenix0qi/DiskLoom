using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    internal sealed partial class PlanStudio
    {
        void Note(string text,bool error=false)
        {
            status.Text=text;status.ToolTip=text;
            status.Foreground=error?Appearance.Get("Danger"):Theme.Muted;
        }

        List<Entry> Selected()
        {
            return list.SelectedItems.Cast<StudioRow>().Select(r=>r.Item).ToList();
        }
        void SelectRows(IEnumerable<Entry> entries)
        {
            var set=new HashSet<Entry>(entries);
            rendering=true;
            try {
                list.UnselectAll();
                if(set.Count==list.Items.Count) list.SelectAll();
                else foreach(StudioRow row in list.Items) if(set.Contains(row.Item)) list.SelectedItems.Add(row);
                if(list.SelectedItems.Count==1) list.ScrollIntoView(list.SelectedItem);
            } finally {rendering=false;}
            SyncSelection(true);
        }
        void SyncSelection(bool reflectTarget=false)
        {
            var choices=Selected();
            var counted=PlanBook.Outer(choices);
            string total=(counted.Any(e=>!e.Exact)?"至少 ":"")+Format.Bytes(counted.Sum(e=>e.Size));
            selected.Text=choices.Count==0 ? "先选择要整理的项目" : "已选 "+Format.N(choices.Count)+" 项  ·  "+total;
            selected.ToolTip=selected.Text+"。父子重叠只计算外层。";
            move.IsEnabled=recycle.IsEnabled=remove.IsEnabled=choices.Count>0;
            reset.IsEnabled=list.SelectedItems.Cast<StudioRow>().Any(r=>r.Step!=null);
            auto.IsEnabled=assistant.IsEnabled=choices.Count>0 || Items.Count==0;
            all.IsEnabled=save.IsEnabled=Items.Count>0;
            check.IsEnabled=Steps.Count>0 && PlanExecutor.CanApply(data) && working==null;
            check.ToolTip=!PlanExecutor.CanApply(data)?"此图谱仅可预演。请先扫描本机目录，再载入计划。":
                Steps.Count==0?"请先预演至少一项移动或回收。":"先逐项预检，再核对确认单。";
            undo.IsEnabled=history.Count>0 && working==null;
            redo.IsEnabled=future.Count>0 && working==null;
            Entry single=choices.Count==1?choices[0]:null;
            if(reflectTarget && single!=null && !dest.IsKeyboardFocusWithin) {
                var chosen=(StudioRow)list.SelectedItem;
                if(chosen.Step!=null && chosen.Step.Folder!=null)dest.Text=chosen.Step.Folder;
            }
            Before.Highlight(single);
            string target=single==null?null:Simulation.AfterPath(single.Path);
            After.Highlight(target==null?null:Simulation.Find(target));
        }

        void Rebuild(IEnumerable<Entry> chosen)
        {
            Simulation=new Projection(data,Steps);
            var map=Steps.ToDictionary(s=>s.Source);
            rendering=true;
            list.ItemsSource=Items.Select((e,i)=>{
                PlanStep s;map.TryGetValue(e,out s);
                return new StudioRow{Item=e,Rank=i,Step=s,Intent=intent(e)};
            }).ToList();
            rendering=false;
            heading.Text="待整理  "+Format.N(Items.Count);
            empty.Visibility=Items.Count==0?Visibility.Visible:Visibility.Collapsed;
            string prefix=Simulation.Partial?"至少 ":"";
            summary.Text=Steps.Count==0?"先试着移动或回收，原文件保持不变":
                "移动 "+Format.N(Simulation.MoveCount)+" 项  "+prefix+Format.Bytes(Simulation.Moved)+
                "     ·     回收 "+Format.N(Simulation.RecycleCount)+" 项  "+prefix+Format.Bytes(Simulation.Removed);
            summary.ToolTip=summary.Text+"。按逻辑大小统计，移到回收站不会立即释放空间。";
            RefreshCharts();
            SelectRows(chosen);
        }

        string OriginalPath(string path)
        {
            foreach(var p in Simulation.Moves)
                if(PlanPath.Within(path,p.Value)) return p.Key+path.Substring(p.Value.Length);
            return path;
        }
        internal void Switch(bool useRing) { ring=useRing;RefreshCharts(); }

        void RefreshCharts()
        {
            if(Simulation==null) return;
            Entry a;
            data.Index.TryGetValue(beforePath,out a);
            var b=Simulation.Find(afterPath);
            if(a!=null && !a.Folder)a=null;
            if(b!=null && !b.Folder)b=null;
            if(a==null && b==null) {beforePath=afterPath="/";a=data.Root;b=Simulation.Root;}
            bool focus=spotlight.IsChecked==true && Items.Count>0;
            Before.Render(a,beforePath,ring,focus?new ReviewLens(Items,null):null);
            After.Render(b,afterPath,ring,focus?new ReviewLens(Items,Simulation):null);
            mapMode.Background=ring?System.Windows.Media.Brushes.Transparent:Theme.Active;
            ringMode.Background=ring?Theme.Active:System.Windows.Media.Brushes.Transparent;
            SyncSelection();
            Motion.Reveal(After);
        }
        void Up()
        {
            beforePath=PlanPath.Parent(beforePath);afterPath=PlanPath.Parent(afterPath);
            if(beforePath!="/" && !data.Index.ContainsKey(beforePath)) beforePath=OriginalPath(afterPath);
            RefreshCharts();
        }
        HistoryItem CaptureHistory()
        {
            return new HistoryItem{
                Items=new List<Entry>(Items),Steps=new List<PlanStep>(Steps),Selected=Selected(),
                Before=beforePath,After=afterPath,Target=dest.Text
            };
        }
        void Remember()
        {
            Saved=false;future.Clear();
            if(history.Count>=20)history.RemoveAt(0);
            history.Add(CaptureHistory());
        }
        void RestoreHistory(List<HistoryItem> from,List<HistoryItem> to,string note)
        {
            if(working!=null || from.Count==0)return;
            Saved=false;
            var state=from.Last();from.RemoveAt(from.Count-1);to.Add(CaptureHistory());
            Items=state.Items;Steps=state.Steps;
            beforePath=state.Before;afterPath=state.After;
            Rebuild(state.Selected);
            dest.Text=state.Target;
            Note(note);
        }
        internal void Undo() { RestoreHistory(history,future,"已撤销上一步预演。"); }
        internal void Redo() { RestoreHistory(future,history,"已重做上一步预演。"); }

        internal void Pick(Entry item)
        {
            if(item==null || item.Parent==null || working!=null)return;
            if(!Items.Contains(item)) {
                Remember();Items.Insert(0,item);Rebuild(new[]{item});
                Note("已加入待整理  ·  "+item.Name);
            } else SelectRows(new[]{item});
        }
        internal void RemoveSelected(bool drop)
        {
            var set=new HashSet<Entry>(Selected());
            if(set.Count==0)return;
            Remember();
            Steps.RemoveAll(s=>set.Contains(s.Source));
            int next=Math.Max(0,list.SelectedIndex);
            if(drop) Items.RemoveAll(e=>set.Contains(e));
            // Removing a few entries should never silently select every remaining item.
            Rebuild(drop?Items.Skip(Math.Max(0,Math.Min(next,Items.Count-1))).Take(1):set.AsEnumerable());
            Note(drop?"已移出待整理。原文件未改动。":"选中项目已还原到整理前的位置。");
        }
        internal bool Stage(IEnumerable<PlanStep> proposals)
        {
            try {
                var add=proposals.ToList();
                var selectedItems=new HashSet<Entry>(add.Select(s=>s.Source));
                if(add.Count==0) {Note("请先选中至少一项。",true);return false;}
                var merged=Steps.Where(s=>!selectedItems.Contains(s.Source)).Concat(add).ToList();
                foreach(var keep in Items.Where(e=>intent(e)=="保留"))
                    if(merged.Any(s=>keep.IsUnder(s.Source) || s.Source.IsUnder(keep)))
                        throw new InvalidDataException("「"+keep.Name+"」已标为保留。请先在待整理清单调整标记。");
                PlanBook.Validate(data,merged);
                Remember();
                Steps=merged;
                var existing=new HashSet<Entry>(Items);
                foreach(var s in add) if(existing.Add(s.Source))Items.Add(s.Source);
                beforePath=afterPath="/";
                Rebuild(selectedItems);
                Note("已更新 "+add.Count+" 项预演。尚未改动任何文件。");
                return true;
            } catch(InvalidDataException ex) {Note(ex.Message,true);return false;}
        }

        void MoveToText()
        {
            try {MoveTo(Selected(),PlanPath.Normalize(dest.Text));}
            catch(InvalidDataException ex){Note(ex.Message,true);}
        }
        internal void MoveTo(IEnumerable<Entry> selectedItems,string path)
        {
            var items=PlanBook.Outer(selectedItems);
            if(Stage(items.Select(e=>new PlanStep(e,PlanAction.Move,path))))dest.Text=path;
        }
        internal void StageRecycle(IEnumerable<Entry> selectedItems)
        {
            if(Stage(PlanBook.Outer(selectedItems).Select(e=>new PlanStep(e,PlanAction.Recycle))))
                Note("预演已移出所选项目。移到回收站不会立即释放磁盘空间。");
        }

        List<Entry> Candidates()
        {
            if(Items.Count!=0) return PlanBook.Outer(Selected());
            var candidates=origin.Top(40).Where(e=>e.Exact && e.Size>0 && e.Name!="整理归档").Take(8).ToList();
            if(candidates.Count==0){Note("本层没有完整的大项。可以单击左图选择，或在清单中标记。",true);return candidates;}
            Remember();Items.AddRange(candidates);Rebuild(candidates);
            return candidates;
        }
        internal void SuggestLocal()
        {
            var chosen=Candidates();
            if(chosen.Count==0)return;
            var basePath=chosen.All(e=>e!=origin && e.IsUnder(origin))?origin.Path:"/";
            var suggestions=chosen.Where(e=>e.Exact && intent(e)!="保留" && !PlanPath.Within(e.Path,PlanPath.Join(basePath,"整理归档")))
                .Select(e=>PlanRequest.Local(e,basePath)).ToList();
            if(suggestions.Count==0) {Note("已跳过标记保留、明细不全或已归档的项目。");return;}
            if(Stage(suggestions))Note("已按类型预演 "+suggestions.Count+" 项。跳过 "+(chosen.Count-suggestions.Count)+" 项，可逐条调整。");
        }
        internal void SuggestAI()
        {
            try {
                var chosen=Candidates().Where(e=>intent(e)!="保留").ToList();
                if(chosen.Count>PlanRequest.Limit) {Note("每次最多分析 "+PlanRequest.Limit+" 项，请分批选择。",true);return;}
                var request=new PlanRequest(chosen,dest.Text,chosen.All(e=>e!=origin && e.IsUnder(origin))?origin.Path:"/");
                var dialog=new InsightWindow(data,origin,Pick,request){Owner=this};
                dialog.ShowDialog();
                if(dialog.Suggestions!=null)Stage(dialog.Suggestions);
            } catch(InvalidDataException ex){Note(ex.Message,true);}
        }

        void Folders(Button anchor)
        {
            var menu=Theme.Menu();
            var items=new[]{"/",origin.Path,beforePath,afterPath,"/整理归档"}
                .Concat(data.Root.Children.Where(c=>c.Folder).Take(32).Select(c=>c.Path))
                .Concat(Steps.Where(s=>s.Folder!=null).Select(s=>s.Folder)).Distinct().Take(60);
            foreach(var p in items) {
                string path=p;
                Theme.Item(menu,p=="/"?"/    根目录":p,"\uE838",()=>dest.Text=path);
            }
            menu.PlacementTarget=anchor;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
        }

        void Keys(object sender,KeyEventArgs e)
        {
            if(working!=null) {if(e.Key==Key.Escape){working.Cancel();e.Handled=true;}return;}
            if(e.Key==Key.Escape) {Close();e.Handled=true;return;}
            if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control) {Save();e.Handled=true;return;}
            if(Keyboard.FocusedElement is TextBox) { if(e.Key==Key.Enter) {MoveToText();e.Handled=true;}return;}
            if(Keyboard.Modifiers==ModifierKeys.Control) {
                if(e.Key==Key.Z)Undo();
                else if(e.Key==Key.Y)Redo();
                else if(e.Key==Key.A)list.SelectAll();
                else if(e.Key==Key.D1 || e.Key==Key.D6)Switch(e.Key==Key.D6);
                else return;
                e.Handled=true;
            } else if(Keyboard.Modifiers==ModifierKeys.None && e.Key==Key.Back) { Up();e.Handled=true; }
            else if(Keyboard.Modifiers==ModifierKeys.None && e.Key==Key.Delete) { StageRecycle(Selected());e.Handled=true; }
        }

        internal bool Saved;
        async void Save()
        {
            if(working!=null || Items.Count==0)return;
            var picker=new SaveFileDialog{Title="保存整理预演与标记",Filter=ReviewPlan.Filter,DefaultExt=".atlas-plan",
                FileName="盘序整理计划-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".atlas-plan",AddExtension=true,OverwritePrompt=true};
            if(picker.ShowDialog(this)!=true)return;
            var target=picker.FileName;
            StartWork("正在保存计划…");
            try {
                var token=working.Token;
                await Task.Run(()=>ReviewPlan.Save(target,data,Items,intent,token,Steps));
                Saved=true;Note("计划已保存，包含相对路径，不含文件正文。");
            }
            catch(OperationCanceledException){Note("保存已取消。");}
            catch(Exception ex){Note("无法保存计划。"+ex.Message,true);}
            finally{EndWork();}
        }
    }
}
