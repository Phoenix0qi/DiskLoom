using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed partial class PlanStudio
    {
        void StartWork(string label)
        {
            working=new CancellationTokenSource();
            header.IsEnabled=body.IsEnabled=check.IsEnabled=close.IsEnabled=save.IsEnabled=undo.IsEnabled=redo.IsEnabled=false;
            stop.Visibility=Visibility.Visible;Note(label);
        }
        void EndWork()
        {
            working.Dispose();working=null;
            header.IsEnabled=body.IsEnabled=close.IsEnabled=true;
            stop.Visibility=Visibility.Collapsed;SyncSelection();
        }
        internal static Task<PlanReceipt> Perform(ConfirmedPlan plan,CancellationToken token,IProgress<string> progress)
        {
            var task=new TaskCompletionSource<PlanReceipt>();
            var thread=new Thread(delegate() {
                try {
                    task.SetResult(plan.Run(token,(n,name)=>{
                        if(progress!=null) progress.Report("执行中   "+Format.N(n+1)+" / "+Format.N(plan.Count)+"    "+name);
                    }));
                } catch(Exception e) {task.SetException(e);}
            });
            thread.SetApartmentState(ApartmentState.STA);thread.Name="DiskLoom organizer";thread.Start();
            return task.Task;
        }

        async void Execute()
        {
            if(working!=null || !PlanExecutor.CanApply(data) || Steps.Count==0)return;
            StartWork("正在核对原件、目录内容和目标位置…");
            bool finished=false;
            try
            {
                var token=working.Token;
                var plan=await Task.Run(()=>PlanExecutor.Prepare(data,Steps,token));
                token.ThrowIfCancellationRequested();
                if(!ExecutionSheet.Confirm(this,plan)) {Note("已取消。没有更改任何文件。");return;}
                Note("正在再次核对文件…");
                var progress=new Progress<string>(text=>{if(working!=null)Note(text);});
                var result=await Perform(plan,token,progress);
                if(result.Done.Count>0 || result.Created.Count>0) {
                    Receipt=result;finished=true;
                    ExecutionSheet.Report(this,result);
                } else Note(result.Summary,result.Error!=null);
            }
            catch(OperationCanceledException){Note("本次操作已取消。");}
            catch(Exception ex){Note("无法执行。"+ex.Message,true);}
            finally{EndWork();}
            if(finished) Close();
        }
    }

    // Keep a small text receipt. Holding a PlanStep would keep its entire source scan alive.
    internal sealed class OperationNote
    {
        internal readonly string Heading,Detail,Help;
        internal OperationNote(PlanReceipt receipt)
        {
            Heading=receipt.Stopped?"已停止":receipt.Error!=null?"部分完成":"操作完成";
            Detail=receipt.Details();
            Help=receipt.Done.Any(x=>x.Action==PlanAction.Recycle)?"如需恢复回收的项目，请打开 Windows 回收站，找到原路径后选择还原。":"移动不会改变磁盘总占用。请在新图谱中核对目标目录。";
        }
    }

    internal static class ExecutionSheet
    {
        internal static bool Confirm(Window owner,ConfirmedPlan plan)
        {
            string head=Format.N(plan.Count-plan.BinCount)+" 项移动  ·  "+Format.N(plan.BinCount)+" 项移到回收站";
            var text=new StringBuilder();
            foreach(var s in plan.Steps) {
                text.Append(s.FromAI?"[AI 建议]  ":"").Append(s.Source.Folder?"[整个目录]  ":"").AppendLine(s.Source.Path);
                text.Append("    ").Append(s.Source.SizeLabel);
                if(s.Source.Folder)text.Append("  ·  含 "+Format.N(s.Source.FileCount)+" 个文件");
                text.Append("   →   ").AppendLine(s.Target??"Windows 回收站").AppendLine();
            }
            return Show(owner,"确认实际操作",head,Shell.VisiblePath(plan.Root),text.ToString(),plan.BinCount>0 ?
                "回收站空间受 Windows 设置影响。同步目录的更改可能传播到其他设备，请先备份。":"只在本次扫描范围内移动，遇到冲突会停止。同步目录的更改可能传播到其他设备。",
                true,plan.BinCount>0);
        }
        internal static void Report(Window owner,PlanReceipt receipt) { Report(owner,new OperationNote(receipt),true); }
        internal static void Report(Window owner,OperationNote note,bool fresh=false)
        {
            Show(owner,"操作记录",note.Heading,fresh?"关闭后将重新扫描。记录只在本次会话保留。":"最近一次执行的结果。需要留档时请复制记录。",
                note.Detail,note.Help,false,false);
        }
        static bool Show(Window owner,string title,string heading,string root,string content,string note,bool confirming,bool danger)
        {
            var modal=new Window{Title=title+"  ·  盘序",Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=Theme.Panel,Foreground=Theme.TextColor,FontFamily=Theme.Font,Width=Math.Min(670,SystemParameters.WorkArea.Width),
                Height=Math.Min(595,SystemParameters.WorkArea.Height),MinWidth=470,MinHeight=420,ShowInTaskbar=false};
            modal.SourceInitialized+=delegate{Theme.TitleBar(modal);};
            var g=new Grid{Margin=new Thickness(24)};Theme.Rows(g,0,0,-1,0,0,0);modal.Content=g;
            Theme.Put(g,Theme.Text(heading,20,Theme.TextColor,FontWeights.SemiBold));
            var path=Theme.Text(root,13,Theme.Muted);path.TextWrapping=TextWrapping.Wrap;path.Margin=new Thickness(0,7,0,13);Theme.Put(g,path,0,1);
            var detail=new TextBox{Text=content,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,AcceptsReturn=true,FontSize=13,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=Theme.Font,Foreground=Theme.TextColor,
                Background=Theme.Background,BorderBrush=Theme.Line,Padding=new Thickness(12)};
            AutomationProperties.SetName(detail,title+"明细");Theme.Put(g,detail,0,2);
            var caution=Theme.Text(note,13,danger?Appearance.Get("Danger"):Theme.Muted);caution.TextWrapping=TextWrapping.Wrap;caution.Margin=new Thickness(0,12,0,9);
            Theme.Put(g,caution,0,3);
            var agree=new CheckBox{Content=danger?"我已核对全部路径，确认移动和回收所列项目":"我已核对源位置和目标目录",FontSize=13,Foreground=Theme.TextColor,
                Margin=new Thickness(0,6,0,10),Visibility=confirming?Visibility.Visible:Visibility.Collapsed};
            Theme.Put(g,agree,0,4);
            var buttons=Theme.GridCols(-1,0,0,0);
            var copy=Theme.Button("复制记录","\uE8C8");copy.Click+=delegate{copy.Content=Theme.Text(Shell.Copy(content)?"已复制":"复制失败",12,Theme.Muted);};
            copy.HorizontalAlignment=HorizontalAlignment.Left;Theme.Put(buttons,copy);
            var cancel=Theme.Button(confirming?"取消":"关闭",null,true);cancel.IsDefault=cancel.IsCancel=true;
            cancel.MinWidth=88;cancel.Click+=delegate{modal.Close();};Theme.Put(buttons,cancel,1);
            var run=Theme.Button(danger?"确认移动与回收":"确认移动",null,true,danger?Brushes.White:Appearance.Get("OnAccent"));
            if(danger && Appearance.IsDark)run.Background=run.BorderBrush=Theme.Brush("#AF303B");
            else run.Background=run.BorderBrush=danger?Appearance.Get("Danger"):Theme.Accent;
            run.Visibility=confirming?Visibility.Visible:Visibility.Collapsed;run.IsEnabled=false;run.Margin=new Thickness(8,0,0,0);
            run.Click+=delegate{if(agree.IsChecked==true)modal.DialogResult=true;};
            agree.Checked+=delegate{run.IsEnabled=true;};agree.Unchecked+=delegate{run.IsEnabled=false;};
            Theme.Put(buttons,run,2);Theme.Put(g,buttons,0,5);
            return modal.ShowDialog()==true;
        }
    }
}
