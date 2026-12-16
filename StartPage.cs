using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed class StartPage : Grid
    {
        public Action<string> OpenFile, ScanFolder;
        public Action ChooseFolder, ChooseFile, OpenExample, TryStudio, Back;
        public Action Help { get; set; }

        readonly StackPanel body = new StackPanel { MaxWidth=1080, Margin=new Thickness(26,16,26,30) };
        readonly StackPanel disks = new StackPanel(), rows = new StackPanel();
        readonly UniformGrid shortcuts = new UniformGrid { Rows=1, Columns=6, Margin=new Thickness(0,10,22,10) };
        readonly Border shortcutRow;
        readonly Button back;
        readonly ScrollViewer scroll;
        readonly TextBox filter;
        readonly TextBlock notice;
        readonly List<Button> tabs = new List<Button>();
        HomeSources data;
        int generation, scope, limit;
        const int PageSize = 20;
        const string SearchLabel = "搜索快照名或路径";

        readonly SampleMap art=new SampleMap { Width=328, Height=166 };
        internal void UpdateArt() { art.InvalidateVisual(); }
        public StartPage()
        {
            Background = Theme.Chrome;
            scroll = new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
            Children.Add(scroll);
            back = Theme.Button("", "\uE72B", false, Theme.Accent);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0,0,0,8);
            body.Children.Add(back);
            back.Visibility = Visibility.Collapsed;
            back.Click += delegate { if (Back != null) Back(); };

            var hero = new StackPanel();
            var banner = Theme.GridCols(-1,-1);
            banner.ColumnDefinitions[0].MinWidth=420;
            var intro = new StackPanel { Margin=new Thickness(30,18,0,18), VerticalAlignment=VerticalAlignment.Center };
            intro.Children.Add(Theme.Text("DISKLOOM    /    3.0",13,Theme.Accent,FontWeights.SemiBold));
            var title = Theme.Text("先看清空间，再决定怎么整理。",29,Theme.TextColor,FontWeights.SemiBold);
            title.FontFamily=Theme.TitleFont;title.TextWrapping=TextWrapping.Wrap;title.FontSize=26;
            title.Margin=new Thickness(0,5,0,18);
            intro.Children.Add(title);
            var actions = new WrapPanel();
            var scan = Theme.Button("扫描文件夹",Theme.FolderShape,true,Appearance.Get("OnAccent"));
            scan.Background=scan.BorderBrush=Theme.Accent;
            scan.Click += delegate { if (ChooseFolder != null) ChooseFolder(); };
            var open = Theme.Button("导入快照",Theme.StackShape,true);
            open.Click += delegate { if (ChooseFile != null) ChooseFile(); };
            var tour=Theme.Button("体验整理预演","\uE8DE",true,Theme.Accent);
            tour.Background=Theme.Active;tour.BorderBrush=Theme.ActiveLine;
            tour.ToolTip=Theme.Tip("不用扫描，先试一试","打开预置的演示计划，比较移动与回收后的占用。");
            tour.Click+=delegate{if(TryStudio!=null)TryStudio();};
            var help = Theme.Button("使用手册  F1","\uE897",false,Theme.Muted);
            help.Click += delegate { if (Help != null) Help(); };
            foreach (var b in new[] {scan,open,tour})
            {
                b.MinHeight=40;
                b.Padding = b==help ? new Thickness(8,4,8,4) : new Thickness(16,4,16,4);
                b.Margin=new Thickness(0,0,8,0);
                if (b!=help) ((TextBlock)((StackPanel)b.Content).Children[1]).FontSize=14;
                actions.Children.Add(b);
            }
            intro.Children.Add(actions);
            var hint = Theme.Text("拖入文件夹可扫描，拖入两份快照可对比。",12,Theme.Muted);
            hint.TextWrapping=TextWrapping.Wrap;
            var note=new WrapPanel{Margin=new Thickness(0,9,0,0)};
            hint.VerticalAlignment=VerticalAlignment.Center;hint.Margin=new Thickness(0,0,8,0);
            note.Children.Add(hint);note.Children.Add(help);
            intro.Children.Add(note);
            Theme.Put(banner,intro);
            var demo = Theme.Button("打开内置示例");
            demo.ToolTip=Theme.Tip("创作空间","打开包含 128 GiB 模拟数据的图谱，体验四项预演。");
            demo.Margin=new Thickness(0,8,8,8);
            demo.Padding=new Thickness(0);
            var visual=new StackPanel();
            visual.Children.Add(art);
            var link=Theme.Text("探索示例图谱   ↗",13,Theme.Accent,FontWeights.SemiBold);
            link.HorizontalAlignment=HorizontalAlignment.Center;
            link.Margin=new Thickness(0,0,0,6);
            visual.Children.Add(link);
            demo.Content=visual;
            demo.Click += delegate { if (OpenExample != null) OpenExample(); };
            Theme.Put(banner,demo,1);
            hero.Children.Add(banner);
            var strip=Theme.GridCols(138,-1);
            var quick=Theme.Text("快速扫描",13,Theme.Muted,FontWeights.Medium);
            quick.Margin=new Thickness(30,0,0,0);
            Theme.Put(strip,quick);
            Theme.Put(strip,new Border {BorderBrush=Theme.Line,BorderThickness=new Thickness(1,0,0,0),Height=18,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,18,0)});
            Theme.Put(strip,shortcuts,1);
            shortcutRow=new Border {Child=strip,BorderBrush=Theme.Line,BorderThickness=new Thickness(0,1,0,0),Visibility=Visibility.Collapsed};
            hero.Children.Add(shortcutRow);
            body.Children.Add(new Border {Child=hero,Background=Theme.Card,BorderBrush=Theme.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)});

            var work=Theme.GridCols(284,24,-1);
            work.Margin=new Thickness(0,22,0,0);
            var left=new StackPanel();
            Theme.Put(work,left);
            var header=Header("本机磁盘");
            Theme.Put(header,Theme.Text("点击扫描",12,Theme.Dim),1);
            left.Children.Add(header);
            left.Children.Add(disks);
            var right=new StackPanel();
            Theme.Put(work,right,2);
            var bar=Header("目录快照");
            var tools=new StackPanel {Orientation=Orientation.Horizontal};
            foreach (var label in new[] {"全部","最近","程序目录"})
            {
                int index=tabs.Count;
                var tab=Theme.Button(label);
                tab.Padding=new Thickness(9,4,9,4);
                if (index==2) tab.ToolTip="程序所在文件夹和前 20 个直接子文件夹内的快照";
                tab.Click += delegate { scope=index; RenderFiles(); };
                tabs.Add(tab); tools.Children.Add(tab);
            }
            var search=Theme.GridCols(24,-1,27);
            Theme.Put(search,Theme.Icon("\uE721",13,Theme.Muted));
            var placeholder=Theme.Text("搜索快照  Ctrl+F",12,Theme.Dim);
            placeholder.IsHitTestVisible=false;
            Theme.Put(search,placeholder,1);
            filter=new TextBox {BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Theme.TextColor,
                CaretBrush=Theme.TextColor,FontSize=13,FontFamily=Theme.Font,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=SearchLabel+"  Ctrl+F"};
            AutomationProperties.SetName(filter,SearchLabel);
            Theme.Put(search,filter,1);
            var clear=Theme.Button("","\uE711",false,Theme.Muted);
            clear.Padding=new Thickness(0);
            clear.ToolTip="清空搜索  Esc";
            AutomationProperties.SetName(clear,"清空搜索");
            clear.Visibility=Visibility.Collapsed;
            clear.Click += delegate { ClearFilter(); FocusFilter(); };
            Theme.Put(search,clear,2);
            var box=new Border {Child=search,Width=172,Padding=new Thickness(9,0,1,0),Margin=new Thickness(10,0,0,0),
                Background=Theme.Card,BorderThickness=new Thickness(1),BorderBrush=Theme.Line,CornerRadius=new CornerRadius(8)};
            box.MouseLeftButtonDown += delegate { filter.Focus(); };
            filter.IsKeyboardFocusedChanged += delegate { box.BorderBrush=filter.IsKeyboardFocused ? Theme.Accent : Theme.Line; };
            filter.TextChanged += delegate {
                bool hasText=filter.Text.Length!=0;
                placeholder.Visibility=hasText ? Visibility.Collapsed : Visibility.Visible;
                clear.Visibility=hasText ? Visibility.Visible : Visibility.Collapsed;
                RenderFiles();
            };
            tools.Children.Add(box);
            Theme.Put(bar,tools,1);
            right.Children.Add(bar);
            notice=Theme.Text("",12,Theme.Accent);
            notice.Margin=new Thickness(0,0,0,9);
            notice.Visibility=Visibility.Collapsed;
            right.Children.Add(notice);
            right.Children.Add(new Border {Child=rows,CornerRadius=new CornerRadius(10),Background=Theme.Card,BorderBrush=Theme.Line,BorderThickness=new Thickness(1)});
            body.Children.Add(work);
        }

        static Grid Header(string title)
        {
            var head=Theme.GridCols(-1,0);
            head.Height=32; head.Margin=new Thickness(1,0,1,12);
            Theme.Put(head,Theme.Text(title,17,Theme.TextColor,FontWeights.SemiBold));
            return head;
        }

        internal void FocusFilter() { filter.BringIntoView(); filter.Focus(); filter.SelectAll(); }
        public bool ClearFilter()
        {
            if (filter.Text.Length==0) return false;
            filter.Clear(); return true;
        }

        public async void Refresh(string currentName)
        {
            int version=++generation;
            back.Visibility=currentName==null ? Visibility.Collapsed : Visibility.Visible;
            if (currentName!=null)
            {
                var content=Theme.GridCols(24,-1);
                Theme.Put(content,Theme.Icon("\uE72B",14,Theme.Accent));
                var label=Theme.Text("返回  "+currentName,13,Theme.Accent);
                label.MaxWidth=510; label.TextTrimming=TextTrimming.CharacterEllipsis;
                Theme.Put(content,label,1);
                back.Content=content; back.ToolTip=currentName;
                AutomationProperties.SetName(back,label.Text);
            }
            scroll.ScrollToTop();
            data=null;
            shortcutRow.Visibility=Visibility.Collapsed;
            shortcuts.Children.Clear(); disks.Children.Clear();
            RenderFiles();
            var recent=Settings.Recent().ToArray();
            HomeSources sources;
            try
            {
                sources=await Task.Run(()=>HomeSources.Read(recent));
            }
            catch (Exception ex)
            {
                if (version!=generation) return;
                Present(new HomeSources());
                notice.Text="部分本机位置无法读取，请手动选择文件夹或快照。";
                notice.ToolTip=ex.Message; notice.Visibility=Visibility.Visible;
                return;
            }
            if (version==generation) Present(sources);
        }

        internal void Present(HomeSources sources)
        {
            data=sources;
            shortcuts.Children.Clear(); disks.Children.Clear();
            shortcutRow.Visibility=data.Folders.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var folder in data.Folders)
            {
                var btn=Theme.Button(folder.Name,folder.Icon);
                btn.Margin=new Thickness(5,0,5,0);
                btn.MinHeight=36; btn.Padding=new Thickness(4,4,4,4);
                btn.Background=Appearance.Get("Quiet");
                btn.ToolTip=Theme.Tip("扫描"+folder.Name,folder.Path);
                btn.Click += delegate { if (ScanFolder!=null) ScanFolder(folder.Path); };
                shortcuts.Children.Add(btn);
            }
            foreach (var d in data.Disks) disks.Children.Add(DriveCard(d));
            if (data.Disks.Count==0) disks.Children.Add(Theme.Text("未找到可用的磁盘",13,Theme.Muted));
            RenderFiles();
        }
        // 首页示例入口。等轴投影的每块图形独立绘制，按屏幕 DPI 缩放。
        sealed class SampleMap : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)
            {
                dc.PushTransform(new TranslateTransform(16,0));
                var guide=new Pen(Theme.Line,1);
                for (int i=0;i<=6;i++) {
                    double dx=i*22;
                    dc.DrawLine(guide,new Point(148+dx,35+dx*.48),new Point(16+dx,98.36+dx*.48));
                    dc.DrawLine(guide,new Point(148-dx,35+dx*.48),new Point(280-dx,98.36+dx*.48));
                }
                Action<string,string> face = (points,fill) => dc.DrawGeometry(Theme.Brush(fill),null,Geometry.Parse(points));
                Action<double,double,double,double,double,string,string,string> block = (x,y,w,h,l,top,left,right) => {
                    Func<double,double,double,string> p = (a,b,z) => (148+a-b).ToString(System.Globalization.CultureInfo.InvariantCulture)+","+(55+(a+b)*.48-z).ToString(System.Globalization.CultureInfo.InvariantCulture)+" ";
                    face("M"+p(x,y+h,l)+"L"+p(x+w,y+h,l)+p(x+w,y+h,0)+p(x,y+h,0)+"Z",left);
                    face("M"+p(x+w,y,l)+"L"+p(x+w,y+h,l)+p(x+w,y+h,0)+p(x+w,y,0)+"Z",right);
                    face("M"+p(x,y,l)+"L"+p(x+w,y,l)+p(x+w,y+h,l)+p(x,y+h,l)+"Z",top);
                };
                Func<int,string> hue=i=>"#"+Appearance.Selected.Colors[i];
                Func<int,double,string> tone=(i,a)=>Palette.Mix(Theme.Brush(hue(i)).Color,Color.FromRgb(26,32,59),a).ToString();
                block(-5,-5,126,120,5,hue(8),tone(8,.16),tone(8,.26));
                block(0,0,59,106,41,hue(0),tone(0,.20),tone(0,.35));
                block(64,0,51,54,27,hue(1),tone(1,.22),tone(1,.38));
                block(64,59,29,47,19,hue(3),tone(3,.21),tone(3,.33));
                block(98,59,17,29,11,hue(2),tone(2,.21),tone(2,.34));
                block(98,92,17,14,10,hue(4),tone(4,.16),tone(4,.33));
                var outline = new Pen(Theme.Brush("#FFFFFF"),1.6);
                dc.DrawGeometry(null,outline,Geometry.Parse("M108,52 L124,44 131,47 132,50 141,54 122,63 108,56 Z M108,52 L122,59 141,50"));
                Action<string,double,double,double,double> note=(label,x,y,x2,y2)=>{
                    var font=new FormattedText(label,System.Globalization.CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight,new Typeface(Theme.Font,FontStyles.Normal,FontWeights.Medium,FontStretches.Normal),12,Theme.Muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    var pen=new Pen(Theme.Dim,1);
                    var end=new Point(x2,y2);
                    var join=new Point(x2>x?x+font.Width+6:x-6,y+font.Height*.55);
                    dc.DrawLine(pen,join,new Point(x2,join.Y));
                    dc.DrawLine(pen,new Point(x2,join.Y),end);
                    dc.DrawEllipse(Theme.Card,pen,end,3,3);
                    dc.DrawText(font,new Point(x,y));
                };
                note("影像  40 GiB",2,14,94,57);
                note("下载  26 GiB",230,30,207,78);
                dc.Pop();
            }
        }


        UIElement DriveCard(HomeSources.Disk d)
        {
            var card=Theme.Button("",null,true);
            card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            card.Padding=new Thickness(15,12,15,12);
            card.Margin=new Thickness(0,0,0,10);
            card.Background=Theme.Card;
            var stack=new StackPanel();
            var line=Theme.GridCols(28,-1,0);
            var drive=Theme.Outline(Theme.DriveShape,19,Theme.Accent);
            drive.HorizontalAlignment=HorizontalAlignment.Left;
            Theme.Put(line,drive);
            string name=d.Path.TrimEnd('\\')+"   "+d.Name;
            var title=Theme.Text(name,14,Theme.TextColor,FontWeights.SemiBold);
            title.TextTrimming=TextTrimming.CharacterEllipsis;
            title.Margin=new Thickness(0,0,6,0);
            Theme.Put(line,title,1);
            stack.Children.Add(line);
            if (d.Total>0)
            {
                double used=Math.Min(1,Math.Max(0,1.0-(double)d.Free/d.Total));
                var tint=used>=.95 ? Appearance.Get("Danger") : Theme.Accent;
                var percent=Theme.Number(used.ToString("0%"),13,tint,FontWeights.SemiBold);
                percent.ToolTip="已用空间占比";
                Theme.Put(line,percent,2);
                var bar=new Grid();
                bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(used,GridUnitType.Star)});
                bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1-used,GridUnitType.Star)});
                bar.Children.Add(new Border {CornerRadius=new CornerRadius(3),Background=tint});
                stack.Children.Add(new Border {Child=bar,Height=6,CornerRadius=new CornerRadius(3),Background=Appearance.Get("Track"),Margin=new Thickness(0,10,0,7)});
            }
            var info=Theme.Text(d.Total>0 ? Format.Bytes(d.Free)+" 可用，共 "+Format.Bytes(d.Total) : "容量未知",12,Theme.Muted);
            info.TextTrimming=TextTrimming.CharacterEllipsis;
            stack.Children.Add(info);
            card.Content=stack;
            card.ToolTip="扫描 "+name;
            AutomationProperties.SetName(card,card.ToolTip.ToString()+"，"+info.Text);
            card.Click += delegate { if (ScanFolder!=null) ScanFolder(d.Path); };
            return card;
        }

        internal static IEnumerable<string> KnownSnapshots()
        {
            return HomeSources.Snapshots(Settings.Recent(),AppDomain.CurrentDomain.BaseDirectory)
                .Where(f=>f.Available).OrderByDescending(f=>f.Recent ? DateTime.MaxValue : f.Modified)
                .Take(30).Select(f=>f.Path);
        }

        void RenderFiles(bool expand=false)
        {
            notice.Visibility=Visibility.Collapsed;
            rows.Children.Clear();
            for (int i=0;i<tabs.Count;i++)
            {
                tabs[i].Background=i==scope ? Theme.Active : Brushes.Transparent;
                var label=(TextBlock)((StackPanel)tabs[i].Content).Children[0];
                label.Foreground=i==scope ? Theme.Accent : Theme.Muted;
                label.FontWeight=i==scope ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(tabs[i],i==scope ? "已选中" : "");
            }
            string query=filter.Text.Trim();
            if (data==null)
            {
                var loading=Theme.Text("正在查找本机磁盘和快照…",13,Theme.Muted);
                loading.Margin=new Thickness(20);
                rows.Children.Add(loading);
                return;
            }
            var matches=data.Files.Where(f=> (scope==0 || (scope==1 ? f.Recent : f.Nearby)) &&
                f.Path.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                .OrderByDescending(f=>scope!=2 && f.Recent ? DateTime.MaxValue : f.Modified).ToList();
            if (matches.Count==0)
            {
                var empty=new StackPanel {Margin=new Thickness(20,18,20,18)};
                string message=query!="" ? "没有匹配的快照" : scope==1 ? "还没有最近打开的快照" :
                    scope==2 ? "程序目录中没有快照" : "暂未找到快照";
                empty.Children.Add(Theme.Text(message,14,Theme.TextColor,FontWeights.SemiBold));
                var line=Theme.Text(query!="" ? "试试文件名中的其他词，或输入所在文件夹的路径。" :
                    "扫描后选择“存快照”，下次可直接打开或比较变化。",13,Theme.Muted);
                line.TextWrapping=TextWrapping.Wrap; line.Margin=new Thickness(0,6,0,14);
                empty.Children.Add(line);
                var action=query!="" ? Theme.Button("清空搜索","\uE711",true) : Theme.Button("选择快照文件","\uE8E5",true);
                action.HorizontalAlignment=HorizontalAlignment.Left;
                action.Click += delegate { if (query!="") { ClearFilter(); FocusFilter(); } else if (ChooseFile!=null) ChooseFile(); };
                empty.Children.Add(action);
                rows.Children.Add(empty);
                return;
            }
            limit=expand ? limit+PageSize : PageSize;
            foreach (var file in matches.Take(limit))
            {
                if (rows.Children.Count>0) rows.Children.Add(new Border {Height=1,Background=Theme.Line,Margin=new Thickness(14,0,14,0)});
                rows.Children.Add(FileCard(file));
            }
            if (matches.Count>limit)
            {
                var more=Theme.Button("继续显示  ·  还有 "+Format.N(matches.Count-limit)+" 份","\uE70D",false,Theme.Accent);
                more.Click += delegate { RenderFiles(true); };
                rows.Children.Add(more);
            }
        }

        void Forget(HomeSources.SnapshotFile file)
        {
            Settings.RemoveRecent(file.Path);
            if (Settings.Recent().Contains(file.Path,StringComparer.OrdinalIgnoreCase))
            {
                notice.Text="无法更新最近记录。";
            }
            else
            {
                file.Recent=false;
                if (!file.Nearby) data.Files.Remove(file);
                RenderFiles();
                notice.Text=file.Nearby ? "已移出最近记录，仍可在“程序目录”中打开。" : "已移出最近记录，原文件保留。";
            }
            notice.Visibility=Visibility.Visible;
        }

        UIElement FileCard(HomeSources.SnapshotFile file)
        {
            var row=Theme.GridCols(-1,38);
            row.Margin=new Thickness(3);
            var open=Theme.Button("");
            open.Padding=new Thickness(11,9,6,9);
            open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var line=Theme.GridCols(46,-1,124);
            var icon=new Border {Width=34,Height=34,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(8),
                Background=file.Recent ? Theme.Active : Appearance.Get("Quiet"),
                Child=Theme.Outline(Theme.StackShape,18,file.Recent ? Theme.Accent : Theme.Muted)};
            Theme.Put(line,icon);
            var names=new StackPanel();
            var title=Theme.Text(file.Title,14,Theme.TextColor,FontWeights.SemiBold);
            title.TextTrimming=TextTrimming.CharacterEllipsis;
            names.Children.Add(title);
            var path=Theme.Text(Path.GetDirectoryName(file.Path),12,Theme.Muted);
            path.Margin=new Thickness(0,3,0,0); path.TextTrimming=TextTrimming.CharacterEllipsis;
            names.Children.Add(path);
            Theme.Put(line,names,1);
            var meta=new StackPanel {HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            meta.Children.Add(Theme.Text(file.Available ? file.Modified.ToString("yyyy-MM-dd HH:mm") : "文件不可用",12,Theme.Muted));
            var size=Theme.Text(file.Available ? Format.Bytes(file.Bytes) : "可移出记录",12,Theme.Dim);
            size.Margin=new Thickness(0,3,0,0); size.HorizontalAlignment=HorizontalAlignment.Right;
            meta.Children.Add(size); Theme.Put(line,meta,2);
            open.Content=line;
            open.ToolTip=Theme.Tip(file.Title,file.Path);
            open.IsEnabled=file.Available;
            ToolTipService.SetShowOnDisabled(open,true);
            open.Click += delegate { if (OpenFile!=null) OpenFile(file.Path); };
            AutomationProperties.SetName(open,file.Title+"，"+file.Path);
            Theme.Put(row,open);

            var menu=Theme.Menu();
            if (file.Available)
            {
                Theme.Item(menu,"打开","\uE8E5",()=>OpenFile(file.Path));
                Theme.Item(menu,"在资源管理器中显示","\uE838",()=>Shell.Reveal(file.Path));
            }
            if (file.Recent) Theme.Item(menu,"从最近记录移除","\uE711",()=>Forget(file));
            row.ContextMenu=menu;
            var more=Theme.Button("","\uE712",false,Theme.Muted);
            more.ToolTip="更多操作";
            AutomationProperties.SetName(more,"更多操作  "+file.Title);
            more.Padding=new Thickness(0); more.Width=30;
            more.VerticalAlignment=VerticalAlignment.Center;
            more.Click += delegate { menu.PlacementTarget=more; menu.Placement=PlacementMode.Bottom; menu.IsOpen=true; };
            Theme.Put(row,more,1);
            return row;
        }
    }
}
