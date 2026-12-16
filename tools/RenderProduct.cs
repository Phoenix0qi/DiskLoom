using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    internal sealed partial class InsightWindow
    {
        internal async Task ExampleResponse()
        {
            choices=new AgentChoice[]{
                new AgentChoice("codex","Codex").With(false,"未连接","演示"),
                new AgentChoice("claude","Claude").With(false,"未连接","演示"),
                new AgentChoice("dsh","DSH").With(false,"未连接","演示"),
                new AgentChoice("ollama","Ollama"){Ready=true,Models=new[]{"本地模型 · 演示"}}};
            PickAgent(choices[3],choices[3].Models[0]);
            queryBox.Text="请按类型整理下载目录中的大文件，不确定的先留着。";
            AgentBridge.TestLocal=(model,q,context,token)=>
                "{\"moves\":[{\"id\":1,\"to\":2,\"reason\":\"体积最大的压缩文件，建议先核对是否还需保留。\"},"+
                "{\"id\":2,\"to\":1,\"reason\":\"视频文件，可按类别集中归档。\"}]}";
            SubmitQuestion();
            for(int i=0;i<120 && aiBusy;i++)await Task.Delay(25);
            if(answer==null || Suggestions!=null)throw new InvalidDataException("Expected a preview of pending advice.");
        }
    }

    internal sealed partial class MainWindow
    {
        internal async Task ProductImages()
        {
            await Verification.Shot(this,"home");
            OpenTour(false);
            const long gib=1073741824L;
            if(data.Root.Size!=128*gib || data.LiveScan || ActiveSteps().Count()!=4)throw new Exception("Sample mismatch");
            if(Verification.Film)drafts.GetOrCreateValue(data).Steps.Clear();
            toast.BeginAnimation(OpacityProperty,null);toastTimer.Stop();toast.Visibility=Visibility.Collapsed;
            SetDepth(2);
            var sample=data;
            for(int i=0;i<6;i++) {
                UseScheme(i);
                await Verification.Shot(this,"map-"+i);
            }
            if(Verification.Film) {
                UseScheme(0);
                LinkSide(sample.Index["/下载/海岸航拍.mov"]);
                await Verification.Shot(this,"map-linked");
                LinkSide(null);
            }
            UseScheme(3);ChangeView(ViewKind.Rings);
            await Verification.Shot(this,"rings");
            UseScheme(0);await Verification.Shot(this,"rings-light");
            ChangeView(ViewKind.Map);
            Locate(sample.Index["/下载/海岸航拍.mov"]);
            await Verification.Shot(this,"detail");
            ChangeView(ViewKind.Review);await Verification.Shot(this,"queue");
            ChangeView(ViewKind.Types);await Verification.Shot(this,"types");
            var plan=sample.TourPlan();
            if(Verification.Film) {
                var live=new PlanStudio(sample,sample.Root,plan.Select(s=>s.Source),plan.Take(0),x=>"待核对",false){Width=1460,Height=902};
                Verification.Open(live);
                for(int n=0;n<plan.Count;n++) {
                    var action=plan[n];var selected=new[]{action.Source};
                    live.Choose(selected);
                    if(n==0 || n==3)await Verification.Shot(live,"pre-"+n);
                    if(action.Action==PlanAction.Move)live.MoveTo(selected,action.Folder);
                    else live.StageRecycle(selected);
                    if(live.Steps.Count!=n+1 || live.Simulation.Root.Size!=(n<3?128:116)*gib ||
                       live.Simulation.Moved!=new[]{8,12,14,14}[n]*gib) throw new Exception("Unexpected demo change");
                    await Verification.Shot(live,"step-"+(n+1));
                }
                live.Switch(true);await Verification.Shot(live,"done-rings");live.Close();
            }
            var studio=new PlanStudio(sample,sample.Root,plan.Select(s=>s.Source),plan,x=>"待核对",false){Width=1460,Height=902};
            Verification.Open(studio);
            studio.Choose(new[]{plan[0].Source});
            await Verification.Shot(studio,"preview");
            if(studio.Simulation.Root.Size!=116*gib)throw new Exception("Wrong simulated size");
            studio.Switch(true);await Verification.Shot(studio,"preview-rings");studio.Close();
            var insight=new InsightWindow(sample,sample.Root,e=>{}){Width=850,Height=792};
            Verification.Open(insight);await Task.Delay(130);await Verification.Shot(insight,"insight");insight.Close();
            var ai=new InsightWindow(sample,sample.Index["/下载"],e=>{},new PlanRequest(plan.Select(s=>s.Source)))
                {Width=850,Height=904};
            Verification.Open(ai);await ai.ExampleResponse();await Verification.Shot(ai,"advice");ai.Close();
            var temp=Path.Combine(Path.GetTempPath(),"DiskLoom-display-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string path=Path.Combine(temp,"创作空间 · 11 月.jsonl.gz");
            sample.SaveGzip(path,CancellationToken.None);
            var cmp=new CompareWindow(null,Snapshot.Tour(true),null){Width=782};
            Verification.Open(cmp);await Task.Delay(120);await cmp.Load(path);cmp.ByPath=true;await cmp.Run();
            await Verification.Shot(cmp,"changes");cmp.Close();
            File.Delete(path);Directory.Delete(temp);
            Close();
        }
    }

    internal static class Verification
    {
        static string output;
        internal static bool Film;
        static HomeSources DemoHome()
        {
            const long gb=1073741824;
            var source=new HomeSources();
            var titles=new[]{"桌面","下载","文档","图片","视频","音乐"};
            var icons=new[]{"\uE7F4","\uE896",Theme.FileShape,"\uEB9F",Theme.FilmShape,Theme.MusicShape};
            for(int n=0;n<titles.Length;n++)source.Folders.Add(new HomeSources.Shortcut{Name=titles[n],Path=@"D:\"+titles[n],Icon=icons[n]});
            source.Disks.Add(new HomeSources.Disk{Name="系统",Path=@"C:\",Total=512*gb,Free=143*gb});
            source.Disks.Add(new HomeSources.Disk{Name="创作空间",Path=@"D:\",Total=256*gb,Free=96*gb});
            source.Disks.Add(new HomeSources.Disk{Name="外置硬盘",Path=@"E:\",Total=1024*gb,Free=64*gb});
            int i=0;
            foreach(var name in new[]{"创作空间 · 11 月","创作空间 · 10 月","外置硬盘 · 年度存档","家庭相册","音乐与播客","文档备份"}) {
                source.Files.Add(new HomeSources.SnapshotFile {Path=@"D:\快照\"+name+".jsonl.gz",
                    Recent=i<3,Nearby=i>=2,Available=true,Bytes=4146518+(i%3)*2193842,Modified=new DateTime(2026,11,1,10,0,0).AddMonths(-i++)});
            }
            return source;
        }
        internal static void Open(Window w)
        {
            w.ShowInTaskbar=false;w.ShowActivated=false;w.WindowStartupLocation=WindowStartupLocation.Manual;
            w.WindowState=WindowState.Normal;w.Left=-12000;w.Top=-2200;w.Show();
        }
        internal static async Task Shot(Window window,string name)
        {
            await Task.Delay(190);
            var v=(FrameworkElement)window.Content;v.UpdateLayout();
            int width=(int)Math.Round(v.ActualWidth),height=(int)Math.Round(v.ActualHeight);
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            var paper=new DrawingVisual();
            using(var graphics=paper.RenderOpen())graphics.DrawRectangle(window.Background,null,new Rect(0,0,width,height));
            bitmap.Render(paper);bitmap.Render(v);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var f=File.Create(Path.Combine(output,name+".png")))png.Save(f);
            Console.WriteLine("{0} {1}x{2}",name,width,height);
        }
        [STAThread] static void Main(string[] args)
        {
            Film=args.Length>1 && args[1]=="--tour";
            output=args[0];Directory.CreateDirectory(output);
            HomeSources.DemoSources=DemoHome;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Theme.Init(app);Appearance.MotionSetting(false);
            app.Startup+=async delegate{
                try {
                    var w=new MainWindow(null){Width=1520,Height=926};Open(w);
                    await w.ProductImages();
                }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}
            };
            app.Run();
        }
    }
}
