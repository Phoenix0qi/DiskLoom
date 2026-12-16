using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        const string ProjectHome="https://github.com/Phoenix0qi/DiskLoom";
        static string BuildNumber {get{return typeof(Program).Assembly.GetName().Version.ToString(3);}}

        // Intentionally independent of the open snapshot, account names, agent configuration,
        // paths and hardware identifiers. Only this visible text can be copied by the button.
        internal static string SupportText()
        {
            return "盘序 DiskLoom  "+BuildNumber+
                "\nWindows  "+Environment.OSVersion.Version.ToString(3)+"  ·  "+(Environment.Is64BitProcess?"64":"32")+" 位进程"+
                "\n外观  "+Appearance.Selected.Name+"  ·  应用缩放 "+UiScale.Percent+"%"+
                "\n动画  "+(Appearance.Motion?"开启":"关闭")+"  ·  Mica "+(Appearance.Mica?"开启":"关闭")+
                "  ·  高对比度 "+(SystemParameters.HighContrast?"开启":"关闭");
        }

        static string SourceText(Snapshot source)
        {
            var dir=source.Root;
            long known=dir.TypeBytes==null?0:dir.TypeBytes.Sum();
            var text=new StringBuilder();
            text.AppendLine("已列出  "+Format.N(dir.FileCount)+" 个文件  ·  "+Format.N(dir.DirCount)+" 个目录");
            text.AppendLine("逻辑大小  "+dir.SizeLabel+"  ·  跳过 "+Format.N(source.Skipped)+" 项");
            if(source.ScanWorkers>0) {
                text.AppendLine("耗时  "+Math.Max(.001,source.ElapsedMs/1000.0).ToString("0.###",CultureInfo.InvariantCulture)+
                    " 秒  ·  并发上限 "+source.ScanWorkers);
            }
            if(dir.Size>known)text.AppendLine("其中 "+Format.Bytes(dir.Size-known)+" 没有逐个文件的明细。");
            if(!dir.Exact || source.Skipped>0)
                text.AppendLine("\n有项目无法统计。请先查看访问权限和跳过原因，再决定是否需要重新扫描。");
            if(source.SkipExamples.Count>0) {
                text.AppendLine("\n本次跳过示例（最多 12 项）");
                foreach(string sample in source.SkipExamples)text.AppendLine(sample);
            }
            text.AppendLine("\n这里只统计文件的逻辑大小。系统保留空间、稀疏文件、压缩、云占位符和硬链接可能造成差异。");
            if(!PlanExecutor.CanApply(source))text.AppendLine("\n本图谱仅供查看和预演。要执行计划，请先扫描本机固定磁盘上的文件夹。");
            return text.ToString().TrimEnd();
        }

        void SourceInfo()
        {
            if(data!=null)ShowInfo("统计范围与扫描报告",SourceText(data));
        }

        void About()
        {
            var area=SystemParameters.WorkArea;
            var w=new Window{Title="关于盘序",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
                Background=Theme.Panel,Foreground=Theme.TextColor,FontFamily=Theme.Font,
                MinWidth=Math.Min(408,area.Width),Width=Math.Min(540,area.Width),Height=Math.Min(502,area.Height),MinHeight=Math.Min(350,area.Height)};
            w.SourceInitialized+=delegate{Theme.TitleBar(w);};
            var grid=new Grid();Theme.Rows(grid,-1,0);w.Content=grid;
            var body=new StackPanel{Margin=new Thickness(26,25,26,8)};
            Theme.Put(grid,new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            var logo=Theme.Mark();logo.Margin=new Thickness(0,0,11,0);
            row.Children.Add(logo);row.Children.Add(Theme.Text("盘序 DiskLoom",22,Theme.TextColor,FontWeights.Bold));body.Children.Add(row);
            Action<string> line=value=>{
                var text=Theme.Text(value,13,Theme.Muted);text.TextWrapping=TextWrapping.Wrap;text.LineHeight=21;
                text.Margin=new Thickness(0,9,0,12);body.Children.Add(text);
            };
            line("磁盘可视化与文件整理预演   ·   MIT 开源许可");
            var info=SupportText();
            var report=Theme.Text(info,13.5,Theme.TextColor);
            report.LineHeight=24;report.TextWrapping=TextWrapping.Wrap;
            var pad=new StackPanel();pad.Children.Add(report);
            var copy=Theme.Button("复制环境信息","\uE8C8",true,Theme.Accent);
            copy.Margin=new Thickness(0,12,0,0);copy.HorizontalAlignment=HorizontalAlignment.Left;
            AutomationProperties.SetName(copy,"复制上方环境信息，不含文件名和路径");
            copy.Click+=delegate{copy.Content=Theme.Text(Shell.Copy(info)?"已复制环境信息":"复制失败，请重试",13,Theme.Accent);};
            pad.Children.Add(copy);
            body.Children.Add(new Border{BorderBrush=Theme.Line,BorderThickness=new Thickness(1),Background=Theme.Background,
                CornerRadius=new CornerRadius(12),Padding=new Thickness(16,12,16,15),Child=pad});
            line("反馈前请遮盖截图中的路径与文件名。点击下方链接会在浏览器中打开 GitHub，盘序不会自动上传环境信息。");
            var links=new WrapPanel();
            Action<string,string> link=(name,suffix)=>{
                var button=Theme.Button(name,"\uE8A7",false,Theme.Accent);
                button.Margin=new Thickness(0,0,6,5);button.ToolTip=ProjectHome+suffix;
                button.Click+=delegate{try{Shell.Open(ProjectHome+suffix);}catch(Exception){MessageBox.Show(w,ProjectHome+suffix,"请在浏览器中打开");}};
                links.Children.Add(button);
            };
            link("版本下载","/releases");link("查看源码","");link("反馈问题","/issues");
            body.Children.Add(links);
            var done=Theme.Button("关闭",null,true);
            done.IsDefault=done.IsCancel=true;done.HorizontalAlignment=HorizontalAlignment.Right;done.MinWidth=84;
            done.Margin=new Thickness(12,8,24,18);done.Click+=delegate{w.Close();};
            Theme.Put(grid,done,0,1);
            w.ShowDialog();
        }
    }
}
