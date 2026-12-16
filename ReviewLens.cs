using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DirectoryAtlas
{
    // Use paths here so the same selection can be painted on both sides of a move.
    internal sealed class ReviewLens
    {
        readonly Dictionary<string,int> exact=new Dictionary<string,int>(StringComparer.Ordinal);
        readonly Dictionary<string,int> branch=new Dictionary<string,int>(StringComparer.Ordinal);
        internal ReviewLens(IEnumerable<Entry> items,Projection after)
        {
            int n=0;
            foreach(var e in items) {
                int color=n++%10;
                string path=after==null?e.Path:after.AfterPath(e.Path);
                if(path==null) continue;
                exact[path]=color;
                foreach(var ancestor in PlanPath.Lineage(path))
                    if(!branch.ContainsKey(ancestor)) branch.Add(ancestor,color);
            }
        }
        int Rank(Entry e)
        {
            int rank;
            if(e==null) return -1;
            if (branch.TryGetValue(e.Path,out rank)) return rank;
            for(var p=e.Parent;p!=null;p=p.Parent)
                if(exact.TryGetValue(p.Path,out rank)) return rank;
            return -1;
        }
        internal SolidColorBrush Fill(MapItem item,int depth)
        {
            int color=Rank(item.Node);
            if(item.Members!=null) foreach(var member in item.Members) {
                color=Rank(member);
                if(color>=0) break;
            }
            return color<0 ? Palette.Neutral : Palette.Branch(color,depth);
        }
    }

    internal sealed class PlanChart : Border
    {
        internal readonly MapView Map=new MapView {Depth=2};
        internal readonly RingView Rings=new RingView {Depth=3};
        readonly TextBlock bytes,location,empty,tip;
        readonly string heading;
        Entry shown;
        internal Action<Entry> Pick,EnterFolder;
        internal Action Up;

        internal PlanChart(string label)
        {
            heading=label;
            Background=Theme.Card; CornerRadius=new CornerRadius(14);
            BorderBrush=Theme.Line;BorderThickness=new Thickness(1);Padding=new Thickness(10);
            var g=new Grid(); Child=g;
            Theme.Rows(g,0,0,-1,28);
            var title=Theme.GridCols(-1,0);
            title.Margin=new Thickness(5,4,5,0);
            Theme.Put(title,Theme.Text(label,15,Theme.TextColor,FontWeights.SemiBold));
            bytes=Theme.Number("",17,Theme.Accent,FontWeights.SemiBold); Theme.Put(title,bytes,1);
            Theme.Put(g,title);
            location=Theme.Text("",12,Theme.Muted);location.Margin=new Thickness(5,4,5,10);location.TextTrimming=TextTrimming.CharacterEllipsis;
            Theme.Put(g,location,0,1);
            var clip=new Grid {ClipToBounds=true};
            clip.Children.Add(Map);clip.Children.Add(Rings);
            empty=Theme.Text("",13,Theme.Muted);empty.HorizontalAlignment=HorizontalAlignment.Center;
            empty.IsHitTestVisible=false;clip.Children.Add(empty);Theme.Put(g,clip,0,2);
            tip=Theme.Text("",12,Theme.Muted);tip.Margin=new Thickness(5,5,2,0);tip.TextTrimming=TextTrimming.CharacterEllipsis;
            Theme.Put(g,tip,0,3);
            Map.PreviewChanged=Rings.PreviewChanged=Preview;
            Map.Selected=i=>Select(i==null?null:i.Node);
            Rings.Selected=Select;
            Map.Activated=i=>Enter(i==null?null:i.Node);
            Rings.Activated=Enter;
            Map.UpRequested=Rings.UpRequested=delegate { if(Up!=null)Up(); };
            System.Windows.Automation.AutomationProperties.SetName(Map,label+"矩形图");
            System.Windows.Automation.AutomationProperties.SetName(Rings,label+"环形图");
        }
        void Preview(MapItem item)
        {
            tip.Text=item!=null ? item.Name+"   "+item.Label : shown==null ? "" :
                Format.N(shown.DirCount)+" 个目录  ·  "+Format.N(shown.FileCount)+" 个文件";
            tip.ToolTip=tip.Text;
        }
        void Select(Entry e) { if(e!=null && Pick!=null) Pick(e); }
        void Enter(Entry e) { if(e!=null && e.Folder && EnterFolder!=null)EnterFolder(e); }
        internal void Highlight(Entry e)
        {
            if(Map.Visibility==Visibility.Visible) Map.Highlight(e);
            else Rings.Highlight(e);
        }
        internal void Render(Entry folder,string path,bool ring,ReviewLens lens)
        {
            shown=folder;
            bytes.Text=folder==null ? "—" : folder.SizeLabel;
            location.Text=path;location.ToolTip=path;
            bool visible=folder!=null && folder.Size>0;
            empty.Visibility=visible?Visibility.Collapsed:Visibility.Visible;
            empty.Text=folder==null ? heading+"没有这个目录" : !folder.Exact ? "暂无文件大小明细" : "没有占用空间的项目";
            Map.Lens=Rings.Lens=lens;
            Map.Visibility=!ring && visible?Visibility.Visible:Visibility.Collapsed;
            Rings.Visibility=ring && visible?Visibility.Visible:Visibility.Collapsed;
            Map.SetFolder(!ring && visible?folder:null);
            Rings.SetFolder(ring && visible?folder:null);
            Preview(null);
        }
    }
}
