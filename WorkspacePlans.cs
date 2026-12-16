using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        readonly ConditionalWeakTable<Snapshot,PlanBook> drafts=new ConditionalWeakTable<Snapshot,PlanBook>();
        Button studioButton;
        OperationNote recentOperation;
        List<PlanStep> reverseMoves;
        Snapshot reverseSource;
        internal IEnumerable<PlanStep> ActiveSteps()
        {
            if(data==null)return Enumerable.Empty<PlanStep>();
            return PlanBook.Allowed(drafts.GetOrCreateValue(data).Steps,review,Intent);
        }

        void StartStudio()
        {
            if(place==null || startPage.IsVisible)return;
            if(Multi) OpenStudio(SelectedEntries());
            else if(review.Count==0 && place.Select!=null) OpenStudio(new[]{place.Select});
            else OpenStudio(null);
        }

        async void OpenStudio(IEnumerable<Entry> requested,string folder=null,bool recycle=false)
        {
            if(operation!=null || data==null || place==null)return;
            var original=data;
            var picked=(requested??Enumerable.Empty<Entry>()).Where(e=>e!=null && e.Parent!=null &&
                data.Index.ContainsKey(e.Path) && data.Index[e.Path]==e).Distinct().ToList();
            var session=drafts.GetOrCreateValue(original);
            var before=ActiveSteps().ToList();
            var editor=new PlanStudio(original,place.Folder,review.Concat(picked),before,Intent,place.View==ViewKind.Rings){Owner=this};
            if(picked.Count>0) {
                editor.Choose(picked);
                if(folder!=null)editor.MoveTo(picked,folder);
                else if(recycle)editor.StageRecycle(picked);
            }
            editor.ShowDialog();
            if(data!=original || closed)return;
            var wanted=new HashSet<Entry>(editor.Items);
            var changed=review.Except(wanted).Concat(wanted.Except(review)).ToList();
            Remember(changed);
            foreach(var item in changed) if(!wanted.Contains(item)) {review.Remove(item);intentions.Remove(item);} else review.Add(item);
            session.Steps=editor.Steps;
            session.Dirty=editor.Saved?false:session.Dirty || changed.Count>0 || !before.SequenceEqual(editor.Steps);
            UpdateReviewButton();
            if(editor.Receipt==null) {
                if(place.View==ViewKind.Review)Refresh();
                else if(Multi)UpdateBatch();
                else details.Refresh();
                if(editor.Steps.Count>0)Toast("已保留 "+editor.Steps.Count+" 项预演，按 Ctrl+M 继续");
                return;
            }
            var result=editor.Receipt;recentOperation=new OperationNote(result);
            var path=original.ScannedRoot;
            original.InvalidateScan();
            var remaining=session.Steps.Except(result.Done).ToDictionary(s=>s.Source);
            session.Steps=remaining.Values.ToList();session.Dirty=false;
            var done=new HashSet<Entry>(result.Done.Select(s=>s.Source));
            var preserve=review.Where(e=>{
                for(var p=e;p!=null;p=p.Parent)if(done.Contains(p))return false;
                return true;
            }).ToDictionary(e=>e,Intent);
            review.RemoveWhere(e=>!preserve.ContainsKey(e));edits.Clear();UpdateReviewButton();
            // Never leave a stale, executable scan behind if the refresh is cancelled or fails.
            // Compare on the scan worker. Deep folder checks must not stall input.
            var identical=new HashSet<PlanStep>();
            var movedSteps=result.Done.Where(s=>s.Action==PlanAction.Move).ToList();
            await ScanFolder(path,(fresh,token)=>{
                foreach(var s in remaining.Values)
                    if(PlanIdentity.SameAfterRefresh(s.Source,fresh,s.Source.Path,token)) identical.Add(s);
                foreach(var s in movedSteps)
                    if(PlanIdentity.SameAfterRefresh(s.Source,fresh,s.Target,token)) identical.Add(s);
            });
            if(data==original || !PlanExecutor.CanApply(data)) {
                session.Dirty=preserve.Count>0;
                if(!closed) {Refresh();ShowInfo("需要重新扫描","文件已变动，原图已转为只读。请按 F5 刷新。");}
                return;
            }
            var pending=new List<PlanStep>();
            foreach(var record in preserve) {
                Entry match;
                if(data.Index.TryGetValue(record.Key.Path,out match) && match.Folder==record.Key.Folder &&
                    match.Size==record.Key.Size && match.CreationStamp==record.Key.CreationStamp &&
                    (match.Folder || match.WriteStamp==record.Key.WriteStamp)) {
                    review.Add(match);intentions.Remove(match);intentions.Add(match,record.Value);
                    PlanStep step;
                    if(remaining.TryGetValue(record.Key,out step) && identical.Contains(step))
                        pending.Add(new PlanStep(match,step.Action,step.Folder,step.Reason,step.FromAI));
                }
            }
            var draft=drafts.GetOrCreateValue(data);
            draft.Dirty=review.Count>0;
            try {PlanBook.Validate(data,pending);draft.Steps=pending;}
            catch(InvalidDataException) {pending.Clear();}
            if(preserve.Count!=review.Count || remaining.Count!=pending.Count)
                ShowInfo("已重新核对未完成的项目","保留 "+review.Count+" 项标记和 "+pending.Count+" 条预演。已跳过变化或冲突的项目。");
            reverseSource=data;
            reverseMoves=new List<PlanStep>();
            foreach(var s in movedSteps) {
                if(identical.Contains(s))
                    reverseMoves.Add(new PlanStep(data.Index[s.Target],PlanAction.Move,s.Source.Parent.Path,"移回最近一次操作前的位置"));
            }
            UpdateReviewButton();Refresh();
            if(movedSteps.Count!=reverseMoves.Count)
                ShowInfo("移回前需要核对","有 "+(movedSteps.Count-reverseMoves.Count)+" 项在移动后发生变化或无法验证，已从移回预演中跳过。请在「更多 → 最近一次操作记录」查看原路径。");
            Toast("已重新扫描  ·  「更多」可查看操作记录"+(reverseMoves.Count>0?"或预演移回":""));
        }

        void ReverseRecent()
        {
            if(data!=reverseSource || reverseMoves==null || reverseMoves.Count==0)return;
            if(ActiveSteps().Any()){ShowInfo("已有预演","请先保存并清除进行中的预演，再尝试移回。");return;}
            try {PlanBook.Validate(data,reverseMoves);}
            catch(InvalidDataException ex) {ShowInfo("无法移回",ex.Message);return;}
            foreach(var step in reverseMoves) review.Add(step.Source);
            drafts.GetOrCreateValue(data).Steps=reverseMoves.ToList();MarkDraftChanged();
            OpenStudio(reverseMoves.Select(s=>s.Source));
        }
        void MergeDraft(ReviewPlan plan)
        {
            var updates=ActiveSteps().ToList();
            var have=new HashSet<Entry>(updates.Select(s=>s.Source));
            var additions=plan.Steps.Where(s=>!have.Contains(s.Source) && Intent(s.Source)!="保留").ToList();
            updates.AddRange(additions);
            try {PlanBook.Validate(data,updates);drafts.GetOrCreateValue(data).Steps=updates;}
            catch(InvalidDataException) {plan.DroppedActions+=additions.Count;}
        }

        // Studio list selection is independent of the source browser.
        void DeleteEntry(Entry e)
        {
            if (e==null || e.Parent==null || data==null)return;
            OpenStudio(new[]{e},null,true);
        }
    }

    internal sealed partial class PlanStudio
    {
        internal void Choose(IEnumerable<Entry> choices) {SelectRows(choices);}
    }
    internal sealed partial class Snapshot
    {
        internal void InvalidateScan() { LiveScan=false; }
    }
}
