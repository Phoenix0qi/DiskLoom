using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        void Privacy()
        {
            var w=new Window {Title="隐私与本机记录  ·  盘序",Owner=this,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=Theme.Panel,Foreground=Theme.TextColor,FontFamily=Theme.Font,Width=Math.Min(568,SystemParameters.WorkArea.Width),
                Height=Math.Min(564,SystemParameters.WorkArea.Height),MinWidth=436,MinHeight=385};
            w.SourceInitialized+=delegate{Theme.TitleBar(w);};
            var grid=new Grid();Theme.Rows(grid,-1,0);w.Content=grid;
            var content=new StackPanel{Margin=new Thickness(26,22,26,10)};
            Theme.Put(grid,new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Action<string,string> block=(heading,body)=>{
                var title=Theme.Text(heading,15,Theme.TextColor,FontWeights.SemiBold);title.Margin=new Thickness(0,0,0,6);
                var text=Theme.Text(body,13,Theme.Muted);text.Margin=new Thickness(0,0,0,18);
                text.TextWrapping=TextWrapping.Wrap;text.LineHeight=21;
                content.Children.Add(title);content.Children.Add(text);
            };
            block("这台电脑上的记录","最近的快照路径、搜索收藏和界面偏好存在当前 Windows 用户的注册表中。关闭记录会隐藏历史，勾选清除选项可一并移除。");
            Func<string,bool,CheckBox> mark=(text,enabled)=>{
                var box=new CheckBox{IsChecked=enabled,Content=Theme.Text(text,13,Theme.TextColor),VerticalContentAlignment=VerticalAlignment.Center,
                    Margin=new Thickness(1,0,0,13)};
                content.Children.Add(box);return box;
            };
            var recent=mark("记录最近打开或保存的快照",Settings.Flag("RememberRecent",true));
            var nearby=mark("从程序目录查找快照，并允许打开默认快照",Settings.Flag("DiscoverNearby",true));
            var clear=mark("保存时清除最近记录和搜索收藏，保留原文件",false);
            clear.Margin=new Thickness(1,0,0,22);
            block("扫描和导出","扫描使用文件名、目录、大小和时间。核对重复内容和查找原文才会读取文件内容。新快照默认省略本机根路径，仍含名称和相对路径。导出表格可能包含本机路径。");
            block("可选 AI","点击发送才会把问题及所选信息交给相应服务。默认仅附统计，勾选名称可能泄露个人信息。请先查看发送内容，核对服务的联网、留存和收费政策。");
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(18,8,24,20)};
            var cancel=Theme.Button("取消");cancel.IsCancel=true;actions.Children.Add(cancel);
            var apply=Theme.Button("保存设置","\uE73E",true,Appearance.Get("OnAccent"));
            apply.Background=apply.BorderBrush=Theme.Accent;apply.Margin=new Thickness(10,0,0,0);
            apply.Click+=delegate{w.DialogResult=true;};actions.Children.Add(apply);Theme.Put(grid,actions,0,1);
            if(w.ShowDialog()!=true)return;
            Settings.SetFlag("RememberRecent",recent.IsChecked==true);
            Settings.SetFlag("DiscoverNearby",nearby.IsChecked==true);
            if(clear.IsChecked==true){Settings.Set("Recent",null);Settings.Set("SearchPins",null);}
            if(startPage.IsVisible) startPage.Refresh(data==null?null:data.Name);
            bool updated=Settings.Flag("RememberRecent",true)==recent.IsChecked && Settings.Flag("DiscoverNearby",true)==nearby.IsChecked &&
                (clear.IsChecked!=true || (Settings.Get("Recent")==null && Settings.Get("SearchPins")==null));
            Toast(updated?"隐私设置已保存":"部分设置未能保存，请检查当前账户的写入权限。");
        }
    }
}
