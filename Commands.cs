using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        void Commands()
        {
            if (operation!=null) return;
            var p=MakeCommands();
            if (p.ShowDialog()==true && p.Chosen!=null) p.Chosen();
        }
        CommandWindow MakeCommands()
        {
            var p = new CommandWindow { Owner=this };
            p.Add("关于盘序","","版本 更新 下载 环境信息 反馈 GitHub",About);
            if(data!=null && !startPage.IsVisible)p.Add("统计范围与扫描报告","","跳过 完整 耗时 速度 并发",SourceInfo);
            p.Add("隐私与本机记录","","最近文件 清除 收藏 数据 隐私",Privacy);
            if (startPage.IsVisible) {
                if (data!=null) p.Add("返回正在浏览的目录","Esc","继续 工作区",()=>ShowStart(false));
                p.Add("体验整理预演","","移动 回收 试用 演示",()=>OpenTour(true));
                p.Add("打开内置示例","","学习 试用 演示",()=>OpenTour(false));
                p.Add("部分统计示例","","缺失 未展开 下限",async ()=>await LoadExample());
                p.Add("筛选首页快照","Ctrl+F","搜索 最近",()=>startPage.FocusFilter());
            } else {
                p.Add("整理预演与 AI 建议","Ctrl+M","移动 归档 删除 回收站 计划 执行",StartStudio);
                p.Add("组合搜索","Ctrl+Shift+F","找文件 扩展名 类型 大小 筛选 路径 排除",AdvancedFind);
                p.Add("查看最大的文件","","清单 排序 空间 占用 大文件",()=>{ ChangeView(ViewKind.List); SetFilter("最大文件"); });
                p.Add("AI 解读所选项目","Ctrl+Shift+K","本机 智能体 检测 模型 询问 Codex Claude DSH DeepSeek Ollama 提问",AskSelected);
                p.Add("分析所选项目","Ctrl+K","目录 摘要 内容 正文 空间",()=>Analyze(selection!=null && selection.Entry!=null ? selection.Entry : place.Folder));
                p.Add(place.View==ViewKind.Review ? "返回上个视图" : "查看待整理清单","Ctrl+R","返回 收集 计划 整理",OpenReview);
                if (Multi) p.Add(place.View==ViewKind.Review?"移出清单":"批量加入待整理","Ctrl+J","标记 多选",ChangeBatch);
                else if (place.Select!=null && ActiveEntry()!=null) p.Add(review.Contains(place.Select)?"移出待整理":"加入待整理","Ctrl+J","标记 清单",()=>ToggleReview(place.Select));
                if (edits.Count>0) p.Add("撤销整理标记","Ctrl+Z","还原",UndoReview);
                if (review.Count>0) p.Add("保存整理计划","","进度 备份 导出",SavePlan);
                p.Add("载入整理计划","","进度 恢复 导入",OpenPlan);
                string[] terms={"面积 色块 树图","列表 文件","格式 后缀 分类","直属 排名","查重 去重 核对 哈希 SHA-256","同心圆 圆环 层级 旭日图"};
                foreach (int i in new[]{0,5,1,2,3,4}) {
                    var kind=(ViewKind)i;
                    p.Add("切换到"+viewNames[i],"Ctrl+"+(i+1),"视图 "+terms[i],()=>ChangeView(kind));
                }
                p.Add("查看未统计目录","","缺口 不完整",()=>{ChangeView(ViewKind.List); SetFilter("未统计");});
                p.Add("对比快照","Ctrl+D","比较 差异 变化 备份",()=>OpenCompare(null));
                p.Add("保存完整快照","Ctrl+S","导出 数据源 备份",ChooseExport);
                p.Add("导出 CSV 表格","","Excel 清单",()=>ExportView(false));
                p.Add("导出 Markdown 文档","","md 清单",()=>ExportView(true));
                if (data.Parent==null) p.Add("关联本地文件夹","","路径 更换 绑定",AssociateFolder);
                p.Add("切换目录栏","Ctrl+B","侧栏 树 展开 收起",SideSwitch);
                p.Add("切换详情面板","Ctrl+I","信息 侧栏 展开 收起",()=>ToggleDetails(!DetailsOpen));
                p.Add("回到首页","","主页 磁盘 最近",()=>ShowStart(true));
            }
            p.Add("扫描文件夹","Ctrl+Shift+O","本机 磁盘",ChooseFolder);
            p.Add("导入快照","Ctrl+O","打开 清单 json gzip",ChooseFile);
            p.Add(Appearance.IsDark?"切换到浅色":"切换到深色","","外观 模式 主题 黑 暗色 夜间 白",()=>SetAppearance(!Appearance.IsDark,true));
            p.Add("打开交互使用手册","F1","操作 帮助 教程 说明 练习",ShowGuide);
            p.Add("查看快捷键","","键盘 操作 帮助",ShowHelp);
            p.HelpCommand=ShowGuide; p.Filter();
            return p;
        }
    }
    internal sealed class CommandWindow : Window
    {
        readonly TextBox query;
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock count = Theme.Text("",12,Theme.Muted);
        readonly List<Button> choices=new List<Button>();
        readonly List<Button> matches=new List<Button>();
        int active;
        public Action Chosen, HelpCommand;
        public CommandWindow()
        {
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            ShowInTaskbar=false; Title="查找命令"; FontFamily=Theme.Font;
            Width=540; Height=Math.Min(480,SystemParameters.WorkArea.Height-40);
            ResizeMode=ResizeMode.NoResize; Background=Theme.Panel; SourceInitialized+=delegate {Theme.TitleBar(this);};
            var layout=Theme.GridCols(-1); layout.Background=Theme.Panel; Theme.Rows(layout,0,-1,0);
            var top=Theme.GridCols(33,-1,0); top.Margin=new Thickness(14,13,20,13);
            Theme.Put(top,Theme.Icon("\uE721",16,Theme.Accent));
            var overlay=new Grid();
            var hint=Theme.Text("想做什么？试试“大文件”或“查重”",15,Theme.Dim);
            hint.IsHitTestVisible=false; overlay.Children.Add(hint);
            query = new TextBox { FontFamily=Theme.Font, FontSize=16, VerticalContentAlignment=VerticalAlignment.Center,
                Background=Brushes.Transparent, Height=36, BorderThickness=new Thickness(0), Foreground=Theme.TextColor, CaretBrush=Theme.Accent };
            AutomationProperties.SetName(query,"按功能、关键词或快捷键查找命令");
            overlay.Children.Add(query);
            Theme.Put(top,overlay,1); Theme.Put(top,count,2); Theme.Put(layout,top);
            query.TextChanged+=delegate { hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed; Filter(); };
            var scroller=new ScrollViewer { Content=rows,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            Theme.Put(layout,Theme.Edge(scroller,Theme.Card,new Thickness(0,1,0,1),new Thickness(10,8,10,8)),0,1);
            var foot=Theme.Text("↑ ↓ 选择      Enter 执行      Esc 关闭",12,Theme.Muted);
            foot.Margin=new Thickness(20,11,20,12); Theme.Put(layout,foot,0,2);
            Content=layout; Loaded+=delegate { query.Focus(); };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.F1 && HelpCommand!=null) { Chosen=HelpCommand; DialogResult=true; e.Handled=true; }
                else if(e.Key==Key.Escape) { DialogResult=false;e.Handled=true; }
                else if(matches.Count>0 && (e.Key==Key.Down || e.Key==Key.Up || e.Key==Key.Enter)) {
                    if(e.Key==Key.Enter) matches[active].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    else Select((active+(e.Key==Key.Down?1:-1)+matches.Count)%matches.Count);
                    e.Handled=true;
                }
            };
        }

        public void Add(string title,string key,string tags,Action run)
        {
            var row=Theme.GridCols(-1,0); Theme.Put(row,Theme.Text(title,14,Theme.TextColor,FontWeights.Medium));
            Theme.Put(row,Theme.Text(key,12.5,Theme.Muted),1);
            var b = new Button { Style=Theme.ButtonStyle, Tag=title+" "+key+" "+tags,Content=row,Focusable=false,
                Padding=new Thickness(14,8,14,8),HorizontalContentAlignment=HorizontalAlignment.Stretch,MinHeight=42 };
            AutomationProperties.SetName(b,title);
            b.Click+=delegate {Chosen=run; DialogResult=true;};
            choices.Add(b);
        }

        internal void Filter()
        {
            string[] terms=query.Text.Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries);
            rows.Children.Clear(); matches.Clear();
            foreach(var b in choices) if(terms.All(t=>b.Tag.ToString().IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)) {
                matches.Add(b); rows.Children.Add(b);
            }
            count.Text=matches.Count+" 条命令";
            if(matches.Count==0) {
                var msg=Theme.Text("未找到命令。可换个关键词，或按 F1 查看手册。",13,Theme.Muted);
                msg.Margin=new Thickness(18,32,18,0);rows.Children.Add(msg);
            } else Select(0);
        }
        void Select(int index)
        {
            active=index;
            for (int i=0;i<matches.Count;i++) matches[i].Background=i==index?Theme.Active:Brushes.Transparent;
            matches[index].BringIntoView();
        }
    }
}
