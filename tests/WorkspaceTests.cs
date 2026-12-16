using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    // build.ps1 -TestSource .\tests\WorkspaceTests.cs -Destination "$env:TEMP\AtlasTests.exe"
    // 传入可选快照路径，可额外验证该快照的 *.mp4 搜索与导出。仅输出计数。
    internal static class Verification
    {
        static readonly string dir = Path.Combine(Path.GetTempPath(),"atlas-tests-"+Guid.NewGuid().ToString("N"));
        static T Get<T>(object w,string key) { return (T)w.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(w); }
        static object Do(object w,string key,params object[] args) { return w.GetType().GetMethod(key,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(w,args); }
        static void Check(bool ok,string why) { if(!ok) throw new Exception(why); Console.WriteLine("OK " + why); }
        static async Task Shot(Window w,string name)
        {
            await Task.Delay(350);
            var v=(FrameworkElement)w.Content; v.UpdateLayout();
            var r=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);
            r.Render(v);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(r));
            using(var f=File.Create(Path.Combine(dir,"new"+name+".png")))enc.Save(f);
        }

        static async Task<List<Entry>> Search(MainWindow w, string query)
        {
            Do(w,"RunSearch",query);
            for(int i=0;i<500 && Get<List<Entry>>(w,"found")==null;i++)await Task.Delay(30);
            return Get<List<Entry>>(w,"found");
        }

        static string Demo()
        {
            var file=Path.Combine(dir,"demo.jsonl");
            using(var f=File.CreateText(file)) {
                f.WriteLine(@"{""version"":1,""name"":""旅拍素材库"",""complete"":true}");
                var films=new[]{"日落延时","古城晨光","海边访谈","长街航拍","海岸线","城市夜景","山间公路"};
                var subs=new[]{"丽江","大理","厦门","泉州","青岛","重庆","阿坝"};
                for(int i=0;i<1107;i++)
                    f.WriteLine("{\"kind\":\"file\",\"path\":\"/拍摄素材/"+subs[i%7]+"/"+films[i%7]+"_"+(i+1).ToString("0000")+".mp4\",\"bytes\":" + ((1107L-i)*1659238) + "}");
                f.WriteLine(@"{""kind"":""file"",""path"":""/资料/录音.wav"",""bytes"":1234567890}");
                f.WriteLine(@"{""kind"":""file"",""path"":""/资料/空文件.txt"",""bytes"":0}");
                f.WriteLine(@"{""kind"":""file"",""path"":""/备份/录音.wav"",""bytes"":1234567890}");
            }
            return file;
        }

        static async Task Run(string[] args)
        {
            Directory.CreateDirectory(dir);
            Console.WriteLine(dir);
            string demo=Demo();
            var w=new MainWindow(null) { WindowState=WindowState.Normal, ShowInTaskbar=false, ShowActivated=false,
                WindowStartupLocation=WindowStartupLocation.Manual, Left=-12300, Top=-2200, Width=1360, Height=820 };
            ((Grid)w.Content).Background=Theme.Chrome;
            w.Show();
            await Shot(w,"start");
            await w.LoadFile(null);
            var audio=w.Data.Index["/音频工程"];
            Do(w,"Locate",audio); await Shot(w,"map");
            w.ChangeView(ViewKind.List);
            var list=Get<ListView>(w,"table");
            Check(((TableRow)list.SelectedItem).Item==audio,"map to list");await Shot(w,"list");
            w.ChangeView(ViewKind.Map);
            Check(Get<DetailTarget>(w,"selection").Entry==audio,"list to map");
            w.ChangeView(ViewKind.Rings);
            var ring = Get<RingView>(w,"rings");
            Check(ring.IsVisible && Get<DetailTarget>(w,"selection").Entry==audio,"map to rings");
            Do(w,"SetRingDepth",4); Check(ring.Depth==4,"ring settings"); Do(w,"SetRingDepth",3);
            await Shot(w,"ring");
            var cmd=(CommandWindow)Do(w,"MakeCommands");
            cmd.ShowInTaskbar=false;cmd.ShowActivated=false;
            cmd.WindowStartupLocation=WindowStartupLocation.Manual;cmd.Left=-12000;cmd.Top=-2100;
            cmd.Show();
            Get<TextBox>(cmd,"query").Text="查重";
            Check(Get<List<Button>>(cmd,"matches").Count==1,"command aliases");
            Get<TextBox>(cmd,"query").Text="";await Shot(cmd,"commands");cmd.Close();
            Check(((IEnumerable<string[]>)Do(w,"ViewRows",false,CancellationToken.None)).Count()==w.Data.Root.Children.Count+1,"ring export");
            ring.Activated(audio); Check(w.Current==audio && ring.IsVisible,"ring drill");
            ring.UpRequested(); Check(w.Current==w.Data.Root && ring.IsVisible,"ring up");
            w.ChangeView(ViewKind.List);
            list.UnselectAll(); list.SelectAll();
            Check(Get<Border>(w,"batchBar").IsVisible && Get<TextBlock>(w,"batchLabel").Text.Contains("8.5 GiB"),"multi summary");
            Do(w,"ChangeBatch");
            Check(Get<HashSet<Entry>>(w,"review").Count==7,"batch 7 entries");
            Do(w,"ChangeBatch"); Do(w,"UndoReview");
            Check(Get<HashSet<Entry>>(w,"review").Count==0,"one undo for whole batch, additive");
            list.UnselectAll(); list.SelectedIndex=1;
            Do(w,"Pin","ext:mp4;mov");Check(((string[])Do(w,"Pins")).Length==1,"favorite");
            Do(w,"Pin","ext:mp4;mov");Check(((string[])Do(w,"Pins")).Length==0,"unpin");
            var guide=MainWindow.GuideFile(dir);
            Check(File.Exists(guide) && File.ReadAllText(guide).Contains("目录图谱") && File.ReadAllText(guide).Contains("showChart()") && MainWindow.GuideFile(dir)==guide,"single exe offline manual");
            using (var resource=typeof(MainWindow).Assembly.GetManifestResourceStream("guide.html"))
            using (var copy=new MemoryStream()) { resource.CopyTo(copy); Check(copy.ToArray().SequenceEqual(File.ReadAllBytes(guide)),"embedded manual byte match"); }
            w.ChangeView(ViewKind.Map);
            await Task.Delay(2600);
            w.Map.Colors=ColorMode.Type;Do(w,"UpdateTools");Do(w,"UpdateLegend");
            w.Width=900;w.Height=620;await Shot(w,"small");
            Check(!Get<Grid>(w,"sidebar").IsVisible && Get<DetailsPanel>(w,"details").ActualWidth>=268,"narrow details");
            Do(w,"SideSwitch"); await Task.Delay(75);
            Check(Get<Grid>(w,"sidebar").IsVisible,"toggle side at 900");
            Do(w,"ToggleDetails",true);
            Do(w,"HighlightType",2); Check(w.Map.HighlightCategory==2,"legend click");
            w.Width=1360;w.Height=820;w.SetAppearance(true,false);await Shot(w,"dark"); w.SetAppearance(false,false);
            Do(w,"HighlightType",2);
            Do(w,"ToggleReview",audio); Do(w,"ToggleReview",w.Data.Index["/音频工程/现场录音.wav"]);
            Do(w,"ToggleReview",w.Data.Index["/影像档案/访谈原片/上午场.mov"]);Do(w,"ToggleReview",w.Data.Index["/文献/扫描本.pdf"]);
            Do(w,"OpenReview");
            Check(list.Items.Count==4 && Get<TextBlock>(w,"tableCount").Text.Contains("6 GiB"),"review nested items counted once");
            Do(w,"SetIntent",audio,"归档");
            Do(w,"SetIntent",w.Data.Index["/文献/扫描本.pdf"],"保留");
            var plan = (IEnumerable<string[]>)Do(w,"ViewRows",false,CancellationToken.None);
            Check(plan.Skip(1).Sum(r=>Int64.Parse(r[6]))==6442450944L && plan.Any(r=>r[2]=="归档"), "plan export");
            var planPath=Path.Combine(dir,"review.atlas-plan");
            ReviewPlan.Save(planPath,w.Data,Get<HashSet<Entry>>(w,"review"),e=>(string)Do(w,"Intent",e),CancellationToken.None);
            var reopened=Snapshot.Open(null);
            var restored=ReviewPlan.Load(planPath,reopened,CancellationToken.None);
            Check(restored.Valid.Count==4 && restored.Valid[reopened.Index["/音频工程"]]=="归档","plan roundtrip");
            reopened.Index["/音频工程"].Size++;
            reopened.Index.Remove("/文献/扫描本.pdf");
            Check(ReviewPlan.Load(planPath,reopened,CancellationToken.None).Skipped==2,"skip changed or missing entries");
            reopened.Name="other";
            bool refused=false;
            try { ReviewPlan.Load(planPath,reopened,CancellationToken.None); }catch(InvalidDataException){refused=true;}
            Check(refused,"reject unrelated plan");
            list.SelectAll();
            Check(Get<TextBlock>(w,"batchLabel").Text.Contains("6 GiB"),"multi skip nested");
            Do(w,"MarkBatch","迁移");
            w.SetAppearance(true,false);w.SetAppearance(false,false);
            Check(list.SelectedItems.Count==4 && Get<Border>(w,"batchBar").IsVisible,"batch selection after label");
            Check((string)Do(w,"Intent",audio)=="迁移","batch label");
            Do(w,"UndoReview"); Check((string)Do(w,"Intent",audio)=="归档","undo label");
            list.SelectAll(); Do(w,"ChangeBatch"); Check(list.Items.Count==0,"remove batch");
            Do(w,"UndoReview"); Check(list.Items.Count==4 && (string)Do(w,"Intent",audio)=="归档","undo removal");
            list.SelectAll(); await Task.Delay(2800); await Shot(w,"batch");
            list.UnselectAll(); list.SelectedIndex=0;
            await Task.Delay(350);await Shot(w,"review");
            Do(w,"OpenReview");
            Check(w.Current==w.Data.Root,"back from review");
            w.Enter(w.Data.Index["/影像档案"]);
            w.ChangeView(ViewKind.List);
            Get<TextBox>(w,"tableSearch").Text="no-match";
            Check(list.Items.Count==0 && Do(w,"ActiveEntry")==null,"empty table does not target parent");
            Do(w,"OpenReview");list.SelectedIndex=0;
            var removed=((TableRow)list.SelectedItem).Item;
            Do(w,"Locate",removed);Do(w,"ToggleReview",removed);Do(w,"GoBack");
            Check(Do(w,"ActiveEntry")==null && list.SelectedIndex==-1 && Get<Place>(w,"place").Select==null,"history excludes removed entry");
            Do(w,"UndoReview");Do(w,"OpenReview");
            w.ChangeView(ViewKind.Map);
            var hits=await Search(w,"*.mov >=1.5GB");
            Check(hits.Count==2,"extension and size filter");
            hits=await Search(w,"类型:视频 >1GB");
            Check(hits.Count==2,"category filter");
            hits=await Search(w,"*.wav");
            Check(hits.Count==1,"global from subfolder");
            Get<Button>(w,"scopeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(250);
            Check(Get<List<Entry>>(w,"found").Count==0,"current folder only");
            Do(w,"RunSearch","");Check(w.Current.Name=="影像档案","recover search origin");
            w.ChangeView(ViewKind.Types); await Task.Delay(200); await Shot(w,"types");
            Check(Get<StackPanel>(w,"typesBody").Children.Count>=6,"type table");
            w.ChangeView(ViewKind.Folders);await Task.Delay(250);await Shot(w,"folders"); Check(list.Items.Count==2 && list.Items.Cast<TableRow>().Sum(r=>r.Value)==5368709120L,"direct folder ranking");
            Do(w,"SetFilter","最大文件");await Task.Delay(250);Check(list.Items.Count==3,"largest files");
            await w.LoadFile(demo);
            Do(w,"UndoReview");
            Check(Get<HashSet<Entry>>(w,"review").Count==0,"isolate review");
            hits=await Search(w,"=0B"); Check(hits.Count==1,"zero bytes");
            hits=await Search(w,"*.mp4");Check(hits.Count==1107 && list.Items.Count==500,"pagination 1");
            list.SelectAll(); Do(w,"ChangeBatch"); Check(Get<HashSet<Entry>>(w,"review").Count==500,"only current page");
            Do(w,"ShowPage",2);Check(list.Items.Count==107 && !Get<Border>(w,"batchBar").IsVisible,"pagination 3");
            Do(w,"UndoReview");
            Do(w,"ShowPage",0);
            await Shot(w,"search");
            var table=Get<BrowseColumns>(w,"tableColumns");
            Do(table,"Sort",SortField.Size);await Task.Delay(250);
            Check(((TableRow)list.Items[0]).Item.Size==1659238,"sort before pagination");
            string csv=Path.Combine(dir,"results.csv");
            Func<bool,IEnumerable<string[]>> rows = onePage => (IEnumerable<string[]>)Do(w,"ViewRows",onePage,CancellationToken.None);
            Check(await Task.Run(()=>MainWindow.WriteTable(csv,false,"Search",rows(false),CancellationToken.None))==1107,"full csv");
            Check(rows(true).Count()==501,"page only");
            bool canceled=false;
            try{MainWindow.WriteTable(csv,false,"Search",rows(false),new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}
            Check(canceled && File.ReadAllLines(csv).Length==1108,"cancel keeps previous export");
            Check(MainWindow.WriteTable(Path.Combine(dir,"results.md"),true,"Search",rows(false),CancellationToken.None)==1107,"markdown");
            w.ChangeView(ViewKind.Duplicates);await Task.Delay(300);
            Check(list.Items.Count==1 && ((TableRow)list.Items[0]).Duplicate.Copies.Count==2,"duplicate group");
            list.SelectedIndex=0;await Shot(w,"duplicates");
            await w.ScanFolder(dir);
            Check(w.Data.Root.FileCount>=5 && w.Data.Index.ContainsKey("/demo.jsonl"),"local scan");
            var gz=Path.Combine(dir,"snapshot.jsonl.gz");await w.ExportSnapshot(gz);
            Check(Snapshot.Open(gz).Root.FileCount == w.Data.Root.FileCount,"gzip roundtrip");
            if(args.Length>0) {
                var snap=Snapshot.Open(args[0]); Do(w,"ShowSnapshot",snap,"测试",null);
                hits=await Search(w,"*.mp4");
                int expected=snap.Index.Values.Count(x=>!x.Folder && x.Name.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase));
                Check(hits.Count==expected && rows(false).Skip(1).Count()==expected, "real snapshot all MP4 = "+expected);
            }
            w.Close();
        }

        [STAThread] public static void Main(string[] args)
        {
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};Theme.Init(app); Appearance.Apply(false);
            app.Startup+=async delegate { try{ await Run(args); }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();} };
            app.Run();
        }
    }
}
