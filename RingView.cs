using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    // 扇区的角度表示占用字节数，半径只表示深度。使用一份坐标同时处理图形、选中与命中测试。
    internal sealed class RingView : FrameworkElement
    {
        internal sealed class Segment
        {
            internal MapItem Item;
            internal string SizeLabel;
            internal int Layer, Branch;
            internal double Start, Span, Inner, Outer;
            internal Segment Parent;
            internal List<Segment> Children = new List<Segment>();
            internal Brush Fill;
            internal Geometry Shape;
            internal Rect Key = Rect.Empty;
            internal double Mid { get { return Start + Span / 2; } }
        }

        const double Circle = Math.PI * 2;
        readonly List<Segment> all = new List<Segment>();
        readonly List<Segment> roots = new List<Segment>();
        readonly DrawingVisual chart = new DrawingVisual(), above = new DrawingVisual();
        readonly VisualCollection visuals;
        Entry root, selection, external;
        Segment selected, hovered, highlighted;
        Point center;
        double hole, radius, band;
        bool inside, vertical;
        int levels, unknown, zeros, depth = 3;
        Rect legend;

        public Action<Entry> Selected, Activated, ContextRequested;
        internal ReviewLens Lens;
        public Action<MapItem> SelectedSpecial, PreviewChanged, ActivatedSpecial, ContextSpecial;
        public Action<List<Entry>,string> OpenGroup;
        public Action UpRequested;
        public Entry Folder { get { return root; } }
        public MapItem SelectedItem { get { return selected == null ? null : selected.Item; } }
        public int Depth
        {
            get { return depth; }
            set {
                int n=Math.Max(1,Math.Min(4,value));
                if(depth!=n){ depth=n; Redraw(); }
            }
        }
        internal IList<Segment> Segments { get { return all; } }
        internal Point Center { get { return center; } }
        internal Segment Chosen { get { return selected; } }
        protected override int VisualChildrenCount { get { return visuals.Count; } }
        protected override Visual GetVisualChild(int index) { return visuals[index]; }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

        public RingView()
        {
            visuals = new VisualCollection(this) { chart, above };
            Focusable = true; FocusVisualStyle = null; ClipToBounds = true;
            AutomationProperties.SetName(this, "空间占用环形图");
            AutomationProperties.SetHelpText(this, "左右切换同层项目，上下切换层级，按回车打开。");
            SizeChanged += delegate { ArrangeChart(); };
            IsVisibleChanged += delegate { if (!IsVisible) { hovered = null; inside = false; ToolTip = null; } };
            MouseLeave += delegate { Hover(null,false); };
            GotKeyboardFocus += delegate { DrawState(); };
            LostKeyboardFocus += delegate { DrawState(); };
        }

        public void SetFolder(Entry dir, Entry selection = null)
        {
            root = dir; this.selection = selection; hovered = highlighted = null; external = null; inside = false;
            ToolTip = null; Cursor = Cursors.Arrow;
            all.Clear(); roots.Clear(); unknown = zeros = levels = 0;
            if (root != null && root.Folder)
            {
                foreach (var item in root.Children) if (item.Size == 0) {
                    if (item.Exact) zeros++; else unknown++;
                }
                if (root.Size > 0) Build(root,null,roots,0,0,Circle);
            }
            selected = Find(selection);
            ArrangeChart();
            if(PreviewChanged!=null)PreviewChanged(null);
        }

        protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi,newDpi);
            ArrangeChart();
        }

        public void Redraw()
        {
            var old=SelectedItem;
            SetFolder(root,selection);
            if(old==null || old.Node!=null || selection!=null)return;
            selected=old.IsRemainder
                ? all.FirstOrDefault(s=>s.Item.IsRemainder && s.Item.RemainderOf==old.RemainderOf)
                : all.FirstOrDefault(s=>s.Item.Members!=null && s.Item.Members[0]==old.Members[0]);
            DrawState();
        }

        public void Select(Entry entry)
        {
            selection = entry; selected = Find(entry); DrawState();
        }

        public void Highlight(Entry e)
        {
            if (external == e) return;
            external = e; highlighted = Find(e); DrawState();
        }

        Segment Find(Entry e)
        {
            if (e == null || e == root) return null;
            for (var p = e; p != null && p != root; p = p.Parent)
            {
                var hit = all.FirstOrDefault(x => x.Item.Node == p);
                if (hit != null) return hit;
                if (p.Size > 0)
                {
                    // 逐层聚合时，可能为同一父目录按类别分组。
                    var group = all.FirstOrDefault(x => x.Item.Members != null && x.Item.Members[0].Parent == p.Parent && x.Item.Members.Contains(p));
                    if (group != null) return group;
                }
            }
            return null;
        }

        // 数千个文件以上只线性遍历一次，避免为每层全量排序。小于角度阈值的项目合并，
        // 极密的同级目录再按文件类别区分；聚合始终保留成员，双击可以回到清单。
        static List<MapItem> Parts(Entry dir, double span)
        {
            int max = Math.Max(1, Math.Min(96,(int)(span * 31)));
            if (dir.Children.Count <= 2048)
                return Partition.Items(dir, span * 10000, max, 300);
            var large = new List<MapItem>();
            var tail = new List<Entry>();
            foreach (var e in dir.Children)
            {
                if (e.Size <= 0) continue;
                if ((double)e.Size / dir.Size * span >= .055) large.Add(new MapItem { Node = e, Size = e.Size });
                else tail.Add(e);
            }
            large = large.OrderByDescending(i => i.Size).ThenByDescending(i => i.Node.Folder)
                .ThenBy(i => i.Node.Name,StringComparer.OrdinalIgnoreCase).ToList();
            if (large.Count > max) {
                tail.AddRange(large.Skip(max).Select(x => x.Node));
                large.RemoveRange(max,large.Count - max);
            }
            Action<List<Entry>,string> add = (members,title) => {
                if (members.Count == 1) large.Add(new MapItem {Node=members[0],Size=members[0].Size});
                else if (members.Count > 1) large.Add(new MapItem {Members=members, GroupTitle=title, Size=members.Sum(x=>x.Size)});
            };
            if (large.Count == 0 && span > .55 && tail.Count > 100)
                foreach (var g in tail.GroupBy(e => e.Folder ? -1 : FileTypes.Of(e))) add(g.ToList(),g.Key < 0 ? "子目录" : FileTypes.Names[g.Key]);
            else add(tail,null);
            if (dir.Remainder > 0) large.Add(new MapItem {IsRemainder=true, RemainderOf=dir, Size=dir.Remainder});
            return large.OrderByDescending(x=>x.Size).ToList();
        }

        void Build(Entry dir, Segment parent, List<Segment> output, int layer, double start, double span)
        {
            var parts = Parts(dir,span);
            double pos = start;
            int branch = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var item = parts[i];
                double sweep = span * item.Size / dir.Size;
                var s = new Segment { Item=item, SizeLabel=item.Label, Start=pos, Span=sweep, Layer=layer, Parent=parent,
                    Branch=parent == null ? branch : parent.Branch };
                if (item.IsRemainder) s.Fill = Palette.Unexpanded;
                else if (Lens!=null) s.Fill=Lens.Fill(item,layer);
                else if (item.Members != null && item.GroupTitle == null && layer == 0 && parts.Count > 1) s.Fill = Palette.Aggregate;
                else { s.Fill = Palette.Branch(s.Branch,layer,i); branch++; }
                all.Add(s); output.Add(s); levels = Math.Max(levels,layer+1);
                if (layer + 1 < depth && item.Node != null && item.Node.Folder && sweep > .042)
                    Build(item.Node,s,s.Children,layer+1,pos,sweep);
                pos += sweep;
            }
        }

        void ArrangeChart()
        {
            double width=ActualWidth, height=ActualHeight;
            if (width <= 0 || height <= 0) {
                using(chart.RenderOpen()) {} using(above.RenderOpen()) {}
                return;
            }
            double w = width, h = height;
            legend = Rect.Empty; vertical = false;
            if (all.Count > 0 && width >= 575 && height >= 108 && width >= height * 1.12)
            {
                vertical = true;
                double side = Math.Max(176, Math.Min(270,width*.27));
                w = width - side - 14;
                int count = Math.Min(8,Math.Min(roots.Count, Math.Max(1,(int)((height-68)/49))));
                double block = 30+count*49+24;
                double start = w*.5 + Math.Min(w,height)*.5;
                legend = new Rect((start + width - side)/2,Math.Max(4,(height-block)/2),side-8,block);
            }
            else if (all.Count > 0 && width >= 342 && height >= 490 && height >= width * 1.02)
            {
                h = Math.Min(height-112,width+30);
                legend = new Rect(14,h+4,width-28,height-h-4);
            }
            center = new Point(w*.5,h*.5);
            radius = Math.Max(1,Math.Min(w,h)*.5 - Math.Min(22,Math.Min(w,h)*.042));
            double fraction = levels == 1 ? .55 : levels == 2 ? .425 : levels == 3 ? .335 : .30;
            hole = Math.Min(radius*.55,Math.Max(61,radius*fraction));
            band = (radius-hole)/Math.Max(1,levels);
            foreach (var s in all)
            {
                s.Key = Rect.Empty;
                s.Inner = hole + band * s.Layer;
                s.Outer = s.Inner + band;
                s.Shape = Sector(s);
            }
            DrawChart();
            DrawState();
        }

        Point Polar(double r, double angle)
        {
            return new Point(center.X+r*Math.Sin(angle),center.Y-r*Math.Cos(angle));
        }

        Geometry Sector(Segment s)
        {
            double pad = Math.Min(1.65,band*.035);
            double a = s.Inner+pad, b = s.Outer-pad;
            if (b <= a || a <= 0 || b*s.Span < .4) return Geometry.Empty;
            if (s.Span >= Circle-1e-8)
                return new CombinedGeometry(GeometryCombineMode.Exclude,new EllipseGeometry(center,b,b),new EllipseGeometry(center,a,a));
            double gap = Math.Min(pad/a,s.Span*.16);
            double begin=s.Start+gap, end=s.Start+s.Span-gap;
            var shape = new StreamGeometry();
            using (var g=shape.Open())
            {
                g.BeginFigure(Polar(a,begin),true,true);
                g.LineTo(Polar(b,begin),true,false);
                g.ArcTo(Polar(b,end),new Size(b,b),0,end-begin>Math.PI,SweepDirection.Clockwise,true,true);
                g.LineTo(Polar(a,end),true,false);
                g.ArcTo(Polar(a,begin),new Size(a,a),0,end-begin>Math.PI,SweepDirection.Counterclockwise,true,true);
            }
            shape.Freeze(); return shape;
        }

        FormattedText Line(string value, double width, double size, Brush ink, bool bold)
        {
            var ft = new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(Theme.Font,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),
                size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ft.MaxTextWidth = Math.Max(1,width);
            ft.MaxLineCount=1; ft.Trimming=TextTrimming.CharacterEllipsis;
            return ft;
        }

        void Centered(DrawingContext dc, string label, Point at, double width, double size, Brush brush, bool bold = false)
        {
            var text=Line(label,width,size,brush,bold);
            dc.DrawText(text,new Point(at.X-text.Width/2,at.Y-text.Height/2));
        }

        void DrawChart()
        {
            using(var dc=chart.RenderOpen())
            {
                if(root==null)return;
                if (all.Count == 0)
                {
                    double y=ActualHeight*.5;
                    dc.DrawEllipse(null,new Pen(Theme.Line,9),new Point(center.X,y-58),28,28);
                    Centered(dc,!root.Exact ? "目录大小尚未统计" : root.Children.Count==0 ? "这个目录为空" : "所有已列项目均为 0 B",
                        new Point(center.X,y+4),ActualWidth-24,17,Theme.TextColor,true);
                    Centered(dc,"切到清单查看项目，或按 Alt + ↑ 返回上一级",new Point(center.X,y+34),ActualWidth-24,12,Theme.Muted);
                    return;
                }
                var guide = new Pen(Theme.Line,1) { DashStyle = new DashStyle(new double[]{ 2.5,5 },0) };
                for(int i=1;i<=levels;i++) {
                    double r=hole+band*i-1.7;
                    dc.DrawEllipse(null,guide,center,r,r);
                }
                foreach(var s in all) dc.DrawGeometry(s.Fill,null,s.Shape);
                foreach(var s in all) DrawLabel(dc,s);
                if(!legend.IsEmpty) DrawKeys(dc);
            }
        }

        bool Fits(Segment s,Point place,double width,double height,double rotation)
        {
            double a=rotation*Math.PI/180,cs=Math.Cos(a),sn=Math.Sin(a);
            for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j+=2) {
                    double x=i*width/2,y=j*height/2;
                    if(!s.Shape.FillContains(new Point(place.X+x*cs-y*sn,place.Y+x*sn+y*cs)))return false;
                }
            return true;
        }

        void DrawLabel(DrawingContext dc,Segment s)
        {
            double r=(s.Outer+s.Inner)/2;
            if(s.Span*r<42 || band<24) return;
            var place=Polar(r,s.Mid);
            double font = s.Layer==0 ? (band>70?14:band>57?12.5:11.5) : (band>65?12.5:11.5);
            var fill=s.Fill as SolidColorBrush;
            var ink=fill==null ? Theme.TextColor : Palette.TileInk(fill);
            // 优先保持横排。窄扇区沿切线排版，底部的文字翻转以保持正向。
            double angle = s.Mid*180/Math.PI;
            if(angle>270)angle-=360; else if(angle>90)angle-=180;
            string heading=s.Item.IsRemainder?"未展开":s.Item.Members==null?s.Item.Name:s.Item.GroupTitle??"较小项目";
            double want=Math.Min(176,Line(heading,210,font,ink,true).Width+3);
            double available=want,rotation=0;
            if(!Fits(s,place,want,20,0))
            {
                if(Fits(s,place,want,20,angle)) rotation=angle;
                else {
                    int dot=heading.LastIndexOf('.');
                    if(s.Item.Node!=null && !s.Item.Node.Folder && dot>0)
                    {
                        heading=heading.Substring(0,dot);
                        available=Math.Min(available,Line(heading,210,font,ink,true).Width+3);
                    }
                    while(available>=32 && !Fits(s,place,available,20,0) && !Fits(s,place,available,20,angle))available-=5;
                    if(available<32 || (available<44 && Line(heading,210,font,ink,true).Width>available))return;
                    if(!Fits(s,place,available,20,0))rotation=angle;
                }
            }
            bool showValue=false;
            if(band>49 && s.Span*r>80)
            {
                double required=Math.Max(available,Line(s.SizeLabel,180,11.5,ink,false).Width+4);
                showValue=Fits(s,place,required,38,rotation);
                if(showValue)available=required;
            }
            dc.PushTransform(new RotateTransform(rotation,place.X,place.Y));
            Centered(dc,heading,new Point(place.X,place.Y-(showValue?9:0)),available,font,ink,true);
            if(showValue) Centered(dc,s.SizeLabel,new Point(place.X,place.Y+10),available,11.5,ink);
            dc.Pop();
        }

        void DrawKeys(DrawingContext dc)
        {
            double x=legend.X,y=legend.Y;
            int count = vertical ? (int)((legend.Height-54)/49) : Math.Min(roots.Count,4);
            if(vertical)
            {
                dc.DrawText(Line("当前层",legend.Width-80,13,Theme.TextColor,true),new Point(x+9,y));
                var basis=Line(root.Exact?"占目录总量":"占已统计",80,11.5,Theme.Muted,false);
                dc.DrawText(basis,new Point(legend.Right-basis.Width-9,y+1)); y+=28;
            }
            double col=vertical ? legend.Width : legend.Width/2;
            for(int i=0;i<count;i++)
            {
                var s=roots[i];
                int row=vertical?i:i/2;
                s.Key=new Rect(x+(vertical?0:(i%2)*col),y+row*49,col,48);
                KeyRow(dc,s,false);
            }
            if(vertical) {
                var extra = new List<string>();
                if(roots.Count>count)extra.Add("另有 "+Format.N(roots.Count-count)+" 个扇区");
                if(unknown>0)extra.Add("未统计 "+Format.N(unknown)+" 项");
                if(zeros>0)extra.Add("0 B "+Format.N(zeros)+" 项");
                if(extra.Count==0)extra.Add("从内向外 · "+levels+" 层");
                dc.DrawText(Line(String.Join("  ·  ",extra),legend.Width-14,11.5,Theme.Dim,false),new Point(x+9,y+count*49+6));
            }
        }

        void KeyRow(DrawingContext dc,Segment s,bool active)
        {
            var rect=s.Key;
            double x=rect.Left+9, y=rect.Top+4;
            if(active)dc.DrawRoundedRectangle(Theme.Active,null,rect,6,6);
            dc.DrawRoundedRectangle(s.Fill,null,new Rect(x,y+5,11,11),3,3);
            var pct=Line(Format.Percent(s.Item.Size,root.Size),64,12,Theme.TextColor,true);
            dc.DrawText(pct,new Point(rect.Right-pct.Width-10,y+1));
            dc.DrawText(Line(s.Item.Name,rect.Width-pct.Width-44,13,active?Theme.Accent:Theme.TextColor,true),new Point(x+18,y));
            dc.DrawText(Line(s.SizeLabel,rect.Width-38,12,Theme.Muted,false),new Point(x+18,y+19));
        }

        void DrawState()
        {
            using(var dc=above.RenderOpen())
            {
                if(root==null || ActualWidth<32 || ActualHeight<32)return;
                if(IsKeyboardFocused)dc.DrawRoundedRectangle(null,new Pen(Theme.ActiveLine,1.5),new Rect(1,1,ActualWidth-2,ActualHeight-2),8,8);
                if(all.Count==0 || hole<10)return;
                var focus=hovered ?? highlighted ?? selected;
                if(selected!=null && selected.Shape!=null)
                    dc.DrawGeometry(null,new Pen(Theme.TextColor,2.2){LineJoin=PenLineJoin.Round},selected.Shape);
                if(focus!=null && focus.Shape!=null)
                {
                    for(var a=focus;a!=null;a=a.Parent) {
                        if(a!=selected)dc.DrawGeometry(a==focus?Appearance.Get("TileHover"):null,new Pen(Theme.TextColor,a==focus?1.8:1.1) {LineJoin=PenLineJoin.Round},a.Shape);
                        if(!a.Key.IsEmpty)KeyRow(dc,a,true);
                    }
                }
                if(inside && root.Parent!=null)dc.DrawEllipse(Theme.Active,null,center,hole-3,hole-3);
                string name=focus==null?root.Name:focus.Item.Name;
                string size=focus==null?root.SizeLabel:focus.SizeLabel;
                string sub=focus==null?"已列 "+Format.N(root.FileCount)+" 个文件":(root.Exact?"占目录 ":"占已统计 ")+Format.Percent(focus.Item.Size,root.Size);
                if(inside && root.Parent!=null) { name="↑  返回上一级";size=root.Parent.Name;sub=root.Parent.SizeLabel; }
                double w=hole*1.64, top=hole>76?28:22;
                if(hole>=48)Centered(dc,name,new Point(center.X,center.Y-top),w,13,Theme.Muted,true);
                Centered(dc,size,center,hole*1.85,hole>88?23:hole>70?20:16,Theme.TextColor,true);
                if(hole>=48)Centered(dc,sub,new Point(center.X,center.Y+top),w,11.5,Theme.Muted);
            }
        }

        internal Segment Hit(Point p)
        {
            foreach(var item in roots) if(item.Key.Contains(p))return item;
            double x=p.X-center.X, y=p.Y-center.Y;
            double r=Math.Sqrt(x*x+y*y);
            if(r<hole || r>radius)return null;
            double angle=Math.Atan2(x,-y);
            if(angle<0)angle+=Circle;
            foreach(var s in all)if(s.Inner<=r && r<s.Outer && s.Start<=angle && angle<s.Start+s.Span)return s;
            return null;
        }

        bool InCenter(Point p) { return all.Count>0 && (p-center).Length<hole; }

        void Hover(Segment s,bool inCenter)
        {
            if(s==hovered && inside==inCenter)return;
            hovered=s; inside=inCenter;
            Cursor=(s!=null || inside && root.Parent!=null)?Cursors.Hand:Cursors.Arrow;
            if(s==null)ToolTip=null;
            else {
                var item=s.Item;
                string path=item.Node!=null?item.Node.Path:item.IsRemainder?item.RemainderOf.Path+"  ·  仅有汇总，缺少文件明细":"双击查看该组成员";
                ToolTip=Theme.Tip(item.Name+"  ·  "+s.SizeLabel,path);
            }
            if(PreviewChanged!=null)PreviewChanged(s==null?null:s.Item);
            DrawState();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p=e.GetPosition(this);Hover(Hit(p),InCenter(p));
        }

        internal void Choose(Segment s,bool activate)
        {
            selected=s; selection=s.Item.Node;
            if(selection!=null) { if(Selected!=null)Selected(selection); }
            else if(SelectedSpecial!=null)SelectedSpecial(s.Item);
            DrawState();
            if(!activate)return;
            if(s.Item.Node!=null && Activated!=null)Activated(s.Item.Node);
            else if(s.Item.Node==null && ActivatedSpecial!=null)ActivatedSpecial(s.Item);
            else if(s.Item.Members!=null && OpenGroup!=null)OpenGroup(s.Item.Members,s.Item.GroupTitle??"较小项目");
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            var p=e.GetPosition(this);
            if(e.ChangedButton==MouseButton.Middle || (e.ChangedButton==MouseButton.Left && InCenter(p)))
            {
                if(root!=null && root.Parent!=null && e.ClickCount==1 && UpRequested!=null)UpRequested();
                e.Handled=true; return;
            }
            var s=Hit(p); if(s==null)return;
            Focus();
            if(e.ChangedButton==MouseButton.Left){Choose(s,e.ClickCount==2);e.Handled=true;}
            else if(e.ChangedButton==MouseButton.Right)
            {
                Choose(s,false);
                if(s.Item.Node!=null && ContextRequested!=null) ContextRequested(s.Item.Node);
                else if(s.Item.Node==null && ContextSpecial!=null) ContextSpecial(s.Item);
                e.Handled=true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if(all.Count==0 || Keyboard.Modifiers!=ModifierKeys.None)return;
            var s=selected;
            if(e.Key==Key.Apps && s!=null && s.Item.Node!=null && ContextRequested!=null) {
                ContextRequested(s.Item.Node); e.Handled=true; return;
            }
            if(e.Key==Key.Apps && s!=null && s.Item.Node==null && ContextSpecial!=null) {
                ContextSpecial(s.Item); e.Handled=true; return;
            }
            if(e.Key!=Key.Left && e.Key!=Key.Right && e.Key!=Key.Up && e.Key!=Key.Down && e.Key!=Key.Enter && e.Key!=Key.Space)return;
            Hover(null,false); external=null; highlighted=null;
            if(s==null)s=roots[0];
            else if(e.Key==Key.Left || e.Key==Key.Right) {
                var siblings=s.Parent==null?roots:s.Parent.Children;
                int ix=(siblings.IndexOf(s)+(e.Key==Key.Left?-1:1)+siblings.Count)%siblings.Count;
                s=siblings[ix];
            }
            else if(e.Key==Key.Up && s.Parent!=null)s=s.Parent;
            else if(e.Key==Key.Down && s.Children.Count>0)s=s.Children[0];
            Choose(s,e.Key==Key.Enter);e.Handled=true;
        }
    }
}
