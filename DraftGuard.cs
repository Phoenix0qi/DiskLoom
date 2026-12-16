using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        internal bool Unsaved
        {
            get {return Pending(null).Any();}
        }
        IEnumerable<Snapshot> Pending(Snapshot next)
        {
            var held=new HashSet<Snapshot>();
            for(var p=next;p!=null;p=p.Parent)held.Add(p);
            for(var p=data;p!=null && !held.Contains(p);p=p.Parent) {
                PlanBook book;
                HashSet<Entry> marks;
                if(drafts.TryGetValue(p,out book) && book.Dirty && sets.TryGetValue(p,out marks) && marks.Count>0)
                    yield return p;
            }
        }
        static SaveFileDialog PlanPicker()
        {
            return new SaveFileDialog { Title="保存整理计划（含相对路径）", DefaultExt=".atlas-plan", Filter=ReviewPlan.Filter,
                FileName="整理计划-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".atlas-plan", AddExtension=true, OverwritePrompt=true };
        }
        bool LeaveDraft(Snapshot next)
        {
#if !ATLAS_TEST
            if(ending)return true;
            foreach(var p in Pending(next)) {
                var marks=sets.GetOrCreateValue(p);
                var book=drafts.GetOrCreateValue(p);
                var result=MessageBox.Show(this,"「"+p.Name+"」中有 "+Format.N(marks.Count)+" 项待整理，尚未保存。\n\n是否保存标记和预演？选择“否”将放弃未保存的更改。原文件不会变动。",
                    "盘序  ·  保存整理计划",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
                if(result==MessageBoxResult.Cancel)return false;
                if(result!=MessageBoxResult.Yes)continue;
                var picker=PlanPicker();
                if(picker.ShowDialog(this)!=true)return false;
                try {
                    ReviewPlan.Save(picker.FileName,p,marks,Intent,CancellationToken.None,PlanBook.Allowed(book.Steps,marks,Intent));
                    book.Dirty=false;
                } catch(Exception ex) {ShowInfo("无法保存整理计划",ex.Message);return false;}
            }
#endif
            return true;
        }
        void MarkDraftChanged()
        {
            if(data==null)return;
            var book=drafts.GetOrCreateValue(data);
            book.Dirty=true;
            if(book.Steps.Count>0)book.Steps=PlanBook.Allowed(book.Steps,review,Intent).ToList();
        }
    }
}
