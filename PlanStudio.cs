using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed class StudioRow
    {
        internal Entry Item;
        internal PlanStep Step;
        internal int Rank;
        internal string Intent;
        public string Name { get {return Item.Name;} }
        public string Path {get {return Item.Parent.Path;} }
        public string Size {get {return Item.SizeLabel;} }
        public Brush Tint {get {return Palette.Branch(Rank,0);} }
        public Brush Ink {get {return Step==null ? Theme.Muted : Step.Action==PlanAction.Move ? Theme.Accent : Appearance.Get("Danger");} }
        public string Action {get {return Step==null ? Intent : (Step.FromAI?"AI  ·  ":"")+Step.Summary;} }
        public string Hint {get {return Item.Path+"\n"+Action+(Step!=null && Step.Reason!=null ? "\n"+Step.Reason:"");} }
    }

    internal sealed partial class PlanStudio : Window
    {
        readonly Snapshot data;
        readonly Func<Entry,string> intent;
        readonly Entry origin;
        internal List<Entry> Items;
        internal List<PlanStep> Steps;
        internal Projection Simulation;
        internal PlanReceipt Receipt;
        sealed class HistoryItem
        {
            internal List<Entry> Items, Selected;
            internal List<PlanStep> Steps;
            internal string Before, After, Target;
        }
        readonly List<HistoryItem> history=new List<HistoryItem>(),future=new List<HistoryItem>();
        internal readonly PlanChart Before=new PlanChart("整理前"),After=new PlanChart("预演后");
        readonly ListBox list=new ListBox();
        readonly TextBox dest=new TextBox();
        readonly CheckBox spotlight=new CheckBox{IsChecked=true,Content="高亮待整理",Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center,Foreground=Theme.TextColor};
        readonly TextBlock heading=Theme.Text("",16,Theme.TextColor,FontWeights.SemiBold);
        readonly TextBlock summary=Theme.Text("",13,Theme.Muted);
        readonly TextBlock status=Theme.Text("",12.5,Theme.Muted);
        readonly TextBlock empty=Theme.Text("单击左图加入项目\n或从主窗口按 Ctrl+J 标记",13,Theme.Muted);
        readonly TextBlock selected=Theme.Text("",12,Theme.Muted);
        Button mapMode,ringMode,undo,redo,go,close,check,stop,move,remove,reset,recycle,auto,assistant,all,save;
        Grid canvas,header,body;
        string beforePath,afterPath;
        bool ring,rendering;
        CancellationTokenSource working;

        internal PlanStudio(Snapshot snapshot, Entry scope, IEnumerable<Entry> queue,IEnumerable<PlanStep> plan,Func<Entry,string> labels,bool rings)
        {
            data=snapshot;origin=scope??data.Root;
            intent=labels??(x=>"待核对");
            Items=queue.Where(x=>x!=null && x.Parent!=null).Distinct().OrderByDescending(e=>e.Size).ThenBy(e=>e.Path,StringComparer.Ordinal).ToList();
            Steps=plan.ToList();
            beforePath=afterPath=origin.Path;
            if(Items.Any(e=>!e.IsUnder(origin))) beforePath=afterPath="/";
            ring=rings;
            Title="整理预演  ·  盘序";
            WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
            Width=Math.Min(SystemParameters.WorkArea.Width,1430);Height=Math.Min(SystemParameters.WorkArea.Height,842);
            MinWidth=880;MinHeight=580;
            FontFamily=Theme.Font;FontSize=13;Background=Theme.Background;Foreground=Theme.TextColor;
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            SourceInitialized+=delegate{Theme.TitleBar(this);};
            canvas=new Grid{Background=Theme.Background};Theme.Rows(canvas,0,-1,0);Content=canvas;
            Theme.Put(canvas,BuildHeader());
            body=Theme.GridCols(316,-1,-1);body.Margin=new Thickness(14,0,14,0);
            Before.Margin=new Thickness(12,0,6,0);After.Margin=new Thickness(6,0,0,0);
            Theme.Put(body,BuildPanel());Theme.Put(body,Before,1);Theme.Put(body,After,2);
            Theme.Put(canvas,body,0,1);
            Theme.Put(canvas,BuildFooter(),0,2);
            Before.Pick=Pick;
            After.Pick=e=> {
                var row=Items.FirstOrDefault(i=>Simulation.AfterPath(i.Path)==e.Path);
                if(row!=null) SelectRows(new[]{row});
                if(e.Folder) {dest.Text=e.Path; Note("已选目标 "+e.Path+"。选择清单项目后点「预演移动」。");}
            };
            Before.EnterFolder=e=>{beforePath=e.Path;afterPath=Simulation.AfterPath(e.Path)??e.Path;RefreshCharts();};
            After.EnterFolder=e=>{afterPath=e.Path;beforePath=OriginalPath(e.Path);RefreshCharts();};
            Before.Up=After.Up=Up;
            VirtualizingPanel.SetScrollUnit(list,ScrollUnit.Pixel);
            list.SelectionChanged+=delegate{if(!rendering) SyncSelection(true);};
            list.MouseDoubleClick+=delegate {
                if (list.SelectedItem==null)return;
                var item=((StudioRow)list.SelectedItem).Item;
                beforePath=item.Parent.Path;
                afterPath=PlanPath.Parent(Simulation.AfterPath(item.Path)??item.Path); RefreshCharts();
            };
            spotlight.Checked+=delegate{RefreshCharts();};spotlight.Unchecked+=delegate{RefreshCharts();};
            PreviewKeyDown+=Keys;
            Closing+=(s,e)=>{if(working!=null){e.Cancel=true;working.Cancel();Note("正在等待当前项目完成…");}};
            SizeChanged+=delegate {body.ColumnDefinitions[0].Width=new GridLength(ActualWidth<1080?268:316);};
            WireDrag();
            Rebuild(Items);
            Note(PlanExecutor.CanApply(data) ? "单击左图加入，双击进入目录。拖至另一目录可预演移动。" : "当前是只读快照。可保存预演，执行前请扫描本机目录。");
        }
        static Button B(string label,Action click,string icon=null,bool primary=false,bool border=false)
        {
            var b=Theme.Button(label,icon,border,primary?Appearance.Get("OnAccent"):Theme.TextColor);
            b.MinHeight=32;b.Padding=new Thickness(10,4,10,4);
            if(primary)b.Background=b.BorderBrush=Theme.Accent;
            b.Click+=delegate{click();};return b;
        }
        UIElement BuildHeader()
        {
            header=Theme.GridCols(0,-1,0);
            header.Margin=new Thickness(19,16,18,14);
            var mark=Theme.Mark();mark.Margin=new Thickness(0,0,12,0);Theme.Put(header,mark);
            var title=new StackPanel();
            var h=Theme.Text("整理预演",21,Theme.TextColor,FontWeights.SemiBold);
            title.Children.Add(h);summary.TextTrimming=TextTrimming.CharacterEllipsis;
            summary.Margin=new Thickness(0,3,12,0);title.Children.Add(summary);
            Theme.Put(header,title,1);
            var tools=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            go=B("全图",delegate{beforePath=afterPath="/";RefreshCharts();},"\uE80F");
            go.ToolTip="回到扫描根目录";
            tools.Children.Add(go);
            var up=B("",Up,"\uE74A");up.ToolTip="上一级（Backspace）";AutomationProperties.SetName(up,"上一级"); tools.Children.Add(up);
            mapMode=B("矩形图",()=>Switch(false)); ringMode=B("环形图",()=>Switch(true));
            var tabs=new StackPanel {Orientation=Orientation.Horizontal};
            tabs.Children.Add(mapMode);tabs.Children.Add(ringMode);
            tools.Children.Add(new Border{CornerRadius=new CornerRadius(10),Background=Theme.Panel,BorderBrush=Theme.Line,BorderThickness=new Thickness(1),Padding=new Thickness(2),Child=tabs});
            Button levels=null;
            levels=B("层级",()=>{
                var menu=Theme.Menu();
                for(int i=1;i<=4;i++) {
                    int count=i;
                    var option=Theme.Item(menu,count+" 层",null,()=>{
                        if(ring)Before.Rings.Depth=After.Rings.Depth=count;
                        else Before.Map.Depth=After.Map.Depth=count;
                        SyncSelection();
                    });
                    option.IsChecked=(ring?Before.Rings.Depth:Before.Map.Depth)==count;
                }
                menu.PlacementTarget=levels;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
            },"\uE81E");
            levels.ToolTip="同时调整整理前后的图表层级";tools.Children.Add(levels);
            spotlight.ToolTip="有颜色的项目已加入待整理，灰色为其他项目。";tools.Children.Add(spotlight);
            Theme.Put(header,tools,2);
            return header;
        }

        UIElement BuildPanel()
        {
            var g=new Grid();Theme.Rows(g,0,-1,0,0,0,0,0,0,0);
            var title=Theme.GridCols(-1,0,0);heading.Margin=new Thickness(4,0,0,0);
            Theme.Put(title,heading);
            all=B("全选",()=>list.SelectAll());Theme.Put(title,all,1);
            remove=B("移出",()=>RemoveSelected(true));remove.ToolTip="从待整理中移出选中项，不改动文件";Theme.Put(title,remove,2);
            Theme.Put(g,title);
            list.Background=Brushes.Transparent;list.Foreground=Theme.TextColor;list.BorderThickness=new Thickness(0);
            list.SelectionMode=SelectionMode.Extended;list.Margin=new Thickness(0,6,0,5);
            list.ItemTemplate=(DataTemplate)Application.Current.FindResource("PlanRowTemplate");
            list.ItemContainerStyle=(Style)Application.Current.FindResource("PlanRowStyle");
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(list,true);VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
            AutomationProperties.SetName(list,"待整理项目与预演操作");
            Theme.Put(g,list,0,1);
            empty.IsHitTestVisible=false;empty.TextWrapping=TextWrapping.Wrap;empty.TextAlignment=TextAlignment.Center;empty.HorizontalAlignment=HorizontalAlignment.Center;
            Theme.Put(g,empty,0,1);
            var select=Theme.GridCols(-1,0);selected.TextTrimming=TextTrimming.CharacterEllipsis;
            Theme.Put(select,selected);
            reset=B("还原操作",()=>RemoveSelected(false));reset.ToolTip="清除选中项的预演操作，保留待整理标记";Theme.Put(select,reset,1);Theme.Put(g,select,0,2);
            var suggest=Theme.GridCols(-1,8,-1);suggest.Margin=new Thickness(0,8,0,0);
            auto=B("按类型整理",SuggestLocal,"\uE8F1",false,true);
            auto.ToolTip="按选中项的类型创建归档预演。没有项目时，先列出本层大项供核对。";
            assistant=B("AI 建议",SuggestAI,"\uE945",false,true);
            assistant.Background=Theme.Active;assistant.BorderBrush=Theme.ActiveLine;
            Theme.Put(suggest,auto);Theme.Put(suggest,assistant,2);Theme.Put(g,suggest,0,3);
            var label=Theme.Text("目标目录",12,Theme.Muted,FontWeights.SemiBold);label.Margin=new Thickness(2,15,0,6);
            Theme.Put(g,label,0,4);
            var target=Theme.GridCols(-1,36);
            dest.Text="/整理归档";dest.FontSize=13;dest.FontFamily=Theme.Font;dest.Background=Brushes.Transparent;
            dest.Foreground=Theme.TextColor;dest.CaretBrush=Theme.Accent;dest.Padding=new Thickness(9,6,2,6);dest.BorderThickness=new Thickness(0);
            dest.VerticalContentAlignment=VerticalAlignment.Center;dest.ToolTip="相对于扫描根目录，可以输入尚不存在的子目录。";
            AutomationProperties.SetName(dest,"移动到目录");
            Theme.Put(target,dest);
            Button browse=null;browse=B("",()=>Folders(browse),Theme.FolderShape);browse.ToolTip="选取图谱中的目录";
            AutomationProperties.SetName(browse,"选择目标目录");
            Theme.Put(target,browse,1);Theme.Put(g,new Border{Child=target,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=Theme.Line,Background=Theme.Background},0,5);
            var actions=Theme.GridCols(-1,8,-1);actions.Margin=new Thickness(0,9,0,0);
            move=B("预演移动",MoveToText,"\uE8DE",true);
            recycle=Theme.Button("预演回收","\uE74D",true,Appearance.Get("Danger"));
            recycle.Click+=delegate{StageRecycle(Selected());};
            recycle.ToolTip="模拟移到 Windows 回收站。不会立即释放磁盘空间。";
            Theme.Put(actions,move);Theme.Put(actions,recycle,2);Theme.Put(g,actions,0,6);
            var hint=Theme.Text("可多选，拖到图中的文件夹也能移动。",11.5,Theme.Dim);
            hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(1,9,0,1);Theme.Put(g,hint,0,7);
            return new Border {Child=g,Background=Theme.Card,BorderBrush=Theme.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(12)};
        }
        UIElement BuildFooter()
        {
            var g=Theme.GridCols(-1,0,0,0,0,0,0);g.Margin=new Thickness(19,12,16,14);
            status.TextWrapping=TextWrapping.Wrap;status.MaxHeight=52;status.Margin=new Thickness(0,0,12,0);
            AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
            Theme.Put(g,status);
            undo=B("撤销",Undo,"\uE7A7");undo.ToolTip="撤销一次预演修改（Ctrl+Z）";
            redo=B("重做",Redo,"\uE7A6");redo.ToolTip="重做刚撤销的预演（Ctrl+Y）";
            save=B("保存计划",Save,"\uE74E");save.ToolTip="保存待整理项目与预演步骤（Ctrl+S）";
            close=B("返回图谱",Close,null,false,true);close.ToolTip="保留这份预演并返回图谱";
            check=B("核对并执行",Execute,"\uE73E",true);check.ToolTip="先逐项预检，再单独确认。本机扫描才能执行。";
            ToolTipService.SetShowOnDisabled(check,true);
            stop=B("停止",delegate{if(working!=null)working.Cancel();});stop.Visibility=Visibility.Collapsed;
            int col=1;foreach(var b in new[]{undo,redo,save,close,check,stop}) {b.Margin=new Thickness(5,0,0,0);Theme.Put(g,b,col++);}
            return g;
        }
    }
}
