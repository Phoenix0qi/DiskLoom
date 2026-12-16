using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    // .\build.ps1 -TestSource "$PWD\tests\RingTests.cs" -Destination "$env:TEMP\AtlasRingTests.exe"
    internal static class Verification
    {
        static readonly string output = Path.Combine(Path.GetTempPath(),"atlas-ring-"+Guid.NewGuid().ToString("N"));
        static void Check(bool value,string reason)
        {
            if(!value)throw new Exception(reason);
            Console.WriteLine("OK "+reason);
        }
        static void Render(RingView view,string name,double width=765,double height=610,int dpi=96)
        {
            var host = new Grid {Background=Theme.Panel};
            host.Children.Add(view);
            host.Measure(new Size(width,height));
            host.Arrange(new Rect(0,0,width,height));
            host.UpdateLayout();
            var target=new RenderTargetBitmap((int)(width*dpi/96),(int)(height*dpi/96),dpi,dpi,PixelFormats.Pbgra32);
            target.Render(host);
            var enc=new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(target));
            using(var file=File.Create(Path.Combine(output,name+".png")))enc.Save(file);
            host.Children.Clear();
        }

        [STAThread] public static int Main()
        {
            try {
                var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Theme.Init(app); Appearance.Apply(false);
                Directory.CreateDirectory(output);
                Console.WriteLine(output);
                var data=Snapshot.Open(null);
                var view=new RingView();
                var audio=data.Index["/音频工程"];
                var films=data.Index["/影像档案"];
                view.SetFolder(data.Root);
                Render(view,"root");
                var roots=view.Segments.Where(x=>x.Parent==null).ToList();
                Check(roots.Sum(x=>x.Item.Size)==data.Root.Size && Math.Abs(roots.Sum(x=>x.Span)-2*Math.PI)<1e-8,"root weights");
                Check(view.Segments.Max(x=>x.Layer)==2 && view.Segments.All(s=>s.Children.Count==0 || Math.Abs(s.Children.Sum(c=>c.Span)-s.Span)<1e-8),"nested weights");
                Check(view.Segments.Where(x=>x.Span>.001).All(x=> {
                    var r=(x.Outer+x.Inner)*.5;
                    return view.Hit(view.Center+new Vector(r*Math.Sin(x.Mid),-r*Math.Cos(x.Mid)))==x;
                }) && view.Hit(view.Center)==null,"polar hit testing");
                Check(roots.Where(x=>!x.Key.IsEmpty).All(x=>view.Hit(x.Key.TopLeft+new Vector(3,3))==x),"legend hit testing");
                Entry picked=null, activated=null;
                MapItem other=null;
                view.Selected=e=>picked=e;view.Activated=e=>activated=e;view.SelectedSpecial=x=>other=x;
                view.Choose(roots.First(x=>x.Item.Node==audio),false);
                Check(picked==audio && activated==null && view.Chosen.Item.Node==audio,"single click");
                Render(view,"selected",960,680);
                view.Choose(roots.First(x=>x.Item.Node==films),true);
                Check(picked==films && activated==films,"double click");
                var unlisted=view.Segments.Single(x=>x.Item.IsRemainder);
                view.Choose(unlisted,false);
                Check(other.RemainderOf==audio && other.Size==536870912,"unlisted details");
                view.ActivatedSpecial=x=>activated=x.RemainderOf;
                view.Choose(unlisted,true);
                Check(activated==audio,"open unlisted details");
                view.ActivatedSpecial=null;
                Appearance.Apply(true);
                view.Redraw();
                Check(view.SelectedItem.RemainderOf==audio,"preserve selection on redraw");
                view.Select(data.Index["/影像档案/访谈原片/上午场.mov"]);
                Check(view.Chosen.Layer==2,"selection from other view");
                Render(view,"dark",900,603,144);
                view.Depth=1;
                Check(view.Segments.All(x=>x.Layer==0) && view.SelectedItem.Node==films,"collapse to selected ancestor");
                view.Depth=3;
                Check(view.Chosen.Layer==2,"recover deep selection");
                Appearance.Apply(false); view.Redraw();
                Render(view,"compact",420,560);
                Render(view,"small",24,510);
                view.SetFolder(data.Index["/文献"]);
                Render(view,"circle",840,430);
                Check(view.Segments.Count==1 && view.Segments[0].Shape.FillContains(view.Center+new Vector(view.Segments[0].Outer-5,0)),"single full ring");
                view.SetFolder(data.Index["/旧盘归档"]);
                Render(view,"empty");
                Check(view.Segments.Count==0 && view.Hit(view.Center)==null,"unknown sizes have no angle");
                var many=new Entry("/","密集目录",null,true){Exact=true,Size=50000,FileCount=50000};
                for(int i=0;i<many.FileCount;i++){
                    string file=i+(i%5==0?".png":".txt");
                    many.Children.Add(new Entry("/"+file,file,many,false){Exact=true,Size=1});
                }
                view.SetFolder(many,many.Children.Last());
                Render(view,"dense");
                Check(view.Segments.Count==2 && view.Segments.Sum(x=>x.Item.Size)==many.Size && view.Chosen.Item.Members.Contains(many.Children.Last()),"50000 entries grouped without loss");
                int opened=0;
                view.OpenGroup=(list,title)=>opened=list.Count;
                view.Choose(view.Chosen,true);
                Check(opened==40000,"open group");
                var top=new Entry("/","项目归档",null,true){Exact=true,Size=15000};
                var current=top;
                for(int i=1;i<=4;i++){
                    var child=new Entry(current.Path+"示例/","示例 "+i,current,true){Exact=true,Size=current.Size-1000};
                    current.Children.Add(child);
                    current.Children.Add(new Entry(current.Path+"旧版","旧版",current,false){Exact=true,Size=1000});
                    current=child;
                }
                view.Depth=5;
                view.SetFolder(top,current);
                Render(view,"four",920,620);
                Check(view.Depth==4 && view.Chosen.Layer==3,"four levels");
                view.SetFolder(null);
                Check(view.Chosen==null && view.Segments.Count==0,"reset");
                return 0;
            } catch(Exception ex) { Console.Error.WriteLine(ex);return 1; }
        }
    }
}
