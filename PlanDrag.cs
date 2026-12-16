using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DirectoryAtlas
{
    // Internal drags carry no shell file-drop paths. The random token is scoped to one window
    // and a drag gesture. Ignore external data objects, including serialized object payloads.
    internal sealed class PlanDrag
    {
        readonly string format="DiskLoom.Preview."+Guid.NewGuid().ToString("N");
        List<Entry> active;
        internal void Source(FrameworkElement control,Func<Point,IEnumerable<Entry>> pick)
        {
            Point? start=null;
            List<Entry> pending=null;
            control.PreviewMouseLeftButtonDown+=(s,e)=>{
                start=null;pending=null;
                if(e.ClickCount!=1)return;
                var point=e.GetPosition(control);
                var entries=pick(point);
                if(entries==null)return;
                pending=entries.Where(x=>x!=null && x.Parent!=null).Distinct().ToList();
                if(pending.Count!=0) start=point;
            };
            control.PreviewMouseLeftButtonUp+=delegate{start=null;pending=null;};
            control.PreviewMouseMove+=(s,e)=>{
                if(active!=null || !start.HasValue || pending==null)return;
                if(e.LeftButton!=MouseButtonState.Pressed) {start=null;pending=null;return;}
                Point now=e.GetPosition(control);
                if(Math.Abs(now.X-start.Value.X)<SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(now.Y-start.Value.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                start=null;active=pending;pending=null;e.Handled=true;
                try {
                    var data=new DataObject();data.SetData(format,"preview",false);
                    DragDrop.DoDragDrop(control,data,DragDropEffects.Move);
                } catch(System.Runtime.InteropServices.COMException) {}
                finally{active=null;}
            };
        }
        internal void Receiver(FrameworkElement control,Func<Point,string> target,Action<List<Entry>,string> drop,Action<string> hint=null)
        {
            control.AllowDrop=true;
            DragEventHandler update=(s,e)=>{
                if(active==null || !e.Data.GetDataPresent(format,false))return;
                string path=target(e.GetPosition(control));
                e.Effects=path==null ? DragDropEffects.None : DragDropEffects.Move;
                e.Handled=true;
                if(hint!=null)hint(path);
            };
            control.PreviewDragEnter+=update;control.PreviewDragOver+=update;
            control.PreviewDragLeave+=delegate{if(active!=null && hint!=null)hint(null);};
            control.PreviewDrop+=(s,e)=>{
                if(active==null || !e.Data.GetDataPresent(format,false))return;
                string path=target(e.GetPosition(control));
                var entries=active;
                e.Handled=true;e.Effects=path==null?DragDropEffects.None:DragDropEffects.Move;
                if(hint!=null)hint(null);
                if(path!=null) control.Dispatcher.BeginInvoke(new Action(()=>drop(entries,path)));
            };
        }

        internal static void Charts(PlanDrag manager,MapView map,RingView rings,bool source,Action<List<Entry>,string> move,Action<string> hint)
        {
            Func<Point,Entry> atMap=p=>{var i=map.ItemAt(p);return i==null?null:i.Node;};
            Func<Point,Entry> atRing=p=>{var i=rings.Hit(p);return i==null?null:i.Item.Node;};
            if(source) {
                manager.Source(map,p=>new[]{atMap(p)});
                manager.Source(rings,p=>new[]{atRing(p)});
            }
            Func<Entry,string> folder=e=>e==null?null:e.Folder?e.Path:e.Parent!=null && e.Parent.Parent!=null?e.Parent.Path:null;
            manager.Receiver(map,p=>folder(atMap(p)),move,hint);
            manager.Receiver(rings,p=>folder(atRing(p)),move,hint);
        }
    }

    internal sealed partial class PlanStudio
    {
        void WireDrag()
        {
            var drag=new PlanDrag();
            Action<string> hint=p=>Note(p==null?"拖到目标文件夹或「预演回收」。":"松开后预演移至  "+p);
            Action<List<Entry>,string> moveTo=(entries,path)=>MoveTo(entries,path);
            PlanDrag.Charts(drag,Before.Map,Before.Rings,true,moveTo,hint);
            PlanDrag.Charts(drag,After.Map,After.Rings,false,moveTo,hint);
            drag.Source(list,p=>{
                var hit=list.InputHitTest(p) as DependencyObject;
                var container=hit==null?null:ItemsControl.ContainerFromElement(list,hit) as ListBoxItem;
                var row=container==null?null:container.DataContext as StudioRow;
                if(row==null)return null;
                if(container.IsSelected)return Selected();
                return new List<Entry>{row.Item};
            });
            drag.Receiver(recycle,p=>"bin",(items,path)=>StageRecycle(items),p=>Note(p==null?"移动已取消。":"松开后加入回收预演。"));
            drag.Receiver(dest,p=>dest.Text,(entries,path)=>{
                try {MoveTo(entries,PlanPath.Normalize(path));}
                catch(System.IO.InvalidDataException ex){Note(ex.Message,true);}
            });
        }
    }

    internal sealed partial class MainWindow
    {
        void WirePlanDrag()
        {
            var drag=new PlanDrag();
            Action<string> hint=p=>{
                if(p==null){ShowReadout(null);return;}
                Entry folder;if(data!=null && data.Index.TryGetValue(p,out folder))LinkSide(folder);
                readout.Text="松开后预演移至  "+p+"   ·   不会立即移动文件";
                readout.Foreground=Theme.Accent;
            };
            Action<List<Entry>,string> drop=(items,path)=>OpenStudio(items,path);
            PlanDrag.Charts(drag,map,rings,true,drop,hint);
            drag.Source(table,p=>{
                var row=RowAt<TableRow>(table,table.InputHitTest(p) as DependencyObject);
                if(row==null || row.Residual || row.Duplicate!=null || row.Item==null)return null;
                if(Multi && table.SelectedItems.Contains(row))return SelectedEntries();
                return new List<Entry>{row.Item};
            });
            drag.Receiver(side,p=>{
                var row=RowAt<SideRow>(side,side.InputHitTest(p) as DependencyObject);
                return row!=null && row.More==0 ? row.Item.Path : null;
            },drop,hint);
            drag.Receiver(reviewButton,p=>"review",(items,path)=>{
                var add=items.Where(e=>!review.Contains(e)).ToList();
                Remember(add);foreach(var e in add)review.Add(e);
                if(add.Count>0)MarkDraftChanged();UpdateReviewButton();Refresh();Toast("加入待整理  ·  "+add.Count+" 项");
            });
            drag.Receiver(studioButton,p=>"studio",(items,path)=>OpenStudio(items));
        }
    }
}
