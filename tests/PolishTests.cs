using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        static void InspectScroll(DependencyObject view)
        {
            var b=view as System.Windows.Controls.Primitives.ScrollBar;
            if(b!=null && b.IsVisible && b.TemplatedParent is ScrollViewer &&
                !Object.Equals(b.Style,Application.Current.FindResource("AtlasScrollBar")))
                throw new Exception("Unthemed scroll bar");
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(view);i++) InspectScroll(VisualTreeHelper.GetChild(view,i));
        }
        internal async Task PolishCheck(string temp)
        {
            Action<bool,string> check=(ok,title)=>{if(!ok)throw new Exception(title);Console.WriteLine("OK "+title);};
            await LoadFile(null);
            UpdateLayout();await Task.Delay(120);
            var a=data.Index["/影像档案/访谈原片/上午场.mov"];
            var b=data.Index["/音频工程/现场录音.wav"];
            var support=SupportText();
            check(support.Contains("DiskLoom") && !support.Contains(data.Name) && !support.Contains(a.Name) && !support.Contains(a.Path),"support text omits user file information");
            var coverage=SourceText(data);
            check(coverage.Contains("逻辑大小") && coverage.Contains("预演") && coverage.Contains("没有逐个文件的明细"),"scan report distinguishes partial data");
            var item=side.SelectedItem;
            map.PreviewChanged(new MapItem{Node=a,Size=a.Size});
            check(linkedRow!=null && linkedRow.Item==a.Parent.Parent && linkedRow.Linked && item==side.SelectedItem,"hover reveals nearest visible parent without changing selection");
            var highlighted=linkedRow;
            map.PreviewChanged(null);
            check(!highlighted.Linked && linkedRow==null,"map exit clears linked state");
            expanded.Add(a.Parent.Parent);RefreshSide();
            map.PreviewChanged(new MapItem{Node=a,Size=a.Size});
            check(linkedRow.Item==a.Parent,"deep link when parent expanded");
            ChangeView(ViewKind.Rings);
            rings.PreviewChanged(new MapItem{Node=b,Size=b.Size});
            check(linkedRow.Item==b.Parent,"ring hover links to folders");
            rings.PreviewChanged(null);
            check(linkedRow==null,"ring exit clears linked state");
            LinkSide(a.Parent.Parent);LinkSide(b);check(linkedRow.Item==b.Parent && navigationRows.Values.Count(x=>x.Linked)==1,"at most one linked row");
            LinkSide(null);
            check(SchemeMenu().Items.OfType<MenuItem>().Count(x=>x.IsChecked)==1 && Appearance.Schemes.Count(s=>s.Dark)==3 && Appearance.Schemes.Count(s=>!s.Dark)==3,"six swatches with one checkmark");
            for(int i=0;i<6;i++){
                UseScheme(i);UpdateLayout();
                double min=100;
                foreach(var text in new[]{"Ink","Muted","Dim","Accent"})foreach(var bg in new[]{"Chrome","Canvas","Panel"})
                    min=Math.Min(min,Palette.Contrast(Appearance.Get(text).Color,Appearance.Get(bg).Color));
                min=Math.Min(min,Palette.Contrast(Theme.Accent.Color,Appearance.Get("OnAccent").Color));
                for(int j=0;j<FileTypes.Count;j++)for(int d=0;d<5;d++)
                    foreach(var c in new[]{Palette.Type(j,d),Palette.Branch(j,d,2),Palette.Darker(Palette.Branch(j,d),.24)})
                        min=Math.Min(min,Palette.Contrast(c.Color,Palette.TextOn(c.Color).Color));
                check(Appearance.Current==i && min>=4.49,"palette "+Appearance.Selected.Name+" minimum contrast "+min.ToString("0.00"));
            }
            check(UiScale.Next(100,Key.OemPlus)==110 && UiScale.Next(110,Key.Subtract)==100 && UiScale.Next(80,Key.D0)==100 &&
                UiScale.Next(150,Key.Add)==150 && UiScale.Next(80,Key.OemMinus)==80 && UiScale.Next(120,Key.NumPad0)==100,"keyboard zoom +, -, 0 and bounds");
            UseScheme(3);ChangeView(ViewKind.Map);
            Width=900;Height=570;UiScale.Set(150);UpdateLayout();await Task.Delay(180);
            var root=(FrameworkElement)Content;
            check(root.LayoutTransform.Value.M11>1 && root.ActualWidth>=799,"autosize for larger type");
            InspectScroll(root);Console.WriteLine("OK themed scroll indicators in late-loaded panes");
            var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(Path.Combine(temp,"zoom.png")))png.Save(f);
            UiScale.Set(100);UpdateLayout();
            check(root.LayoutTransform.Value.M11==1 && Settings.Number("ScalePercent",-1)==100,"zoom reset and persisted");
            check(!Appearance.Motion,"reduced motion preference");
            check(WheelMotion.Destination(20,120,3,120,100)==0 && WheelMotion.Destination(90,-120,3,160,100)==100 &&
                WheelMotion.Destination(0,-120,3,300,600)==69,"wheel range and system lines");
            Settings.Set("x","NaN");check(Settings.Number("x",9)==9,"invalid stored coordinates");
            check(!ShouldPark(),"regular close by default");
            Settings.SetFlag("TrayOnClose",true);
            Close();check(!IsVisible && !closed,"close to tray when enabled");
            RestoreWindow();check(IsVisible,"tray restore");
            ToggleReview(a);
            check(Unsaved,"dirty on changing queue");
            drafts.GetOrCreateValue(data).Steps.Add(new PlanStep(a,PlanAction.Recycle));
            ToggleReview(a);
            ToggleReview(a);
            check(!ActiveSteps().Any(),"removing and adding an item cannot resurrect a recycle step");
            drafts.GetOrCreateValue(data).Steps.Add(new PlanStep(a,PlanAction.Recycle));
            ToggleReview(a.Parent);OpenReview();SetIntent(a.Parent,"保留");
            check(!ActiveSteps().Any(),"retaining ancestor clears conflicting action");
            check(ParkWindow(),"manual minimize to tray");
            QuitFromTray();check(closed,"tray exit actually closes");
        }
    }

    internal static class Verification
    {
        [STAThread] static void Main()
        {
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Theme.Init(app);Appearance.MotionSetting(false);
            app.Startup+=async delegate{
                try{
                    var temp=Path.Combine(Path.GetTempPath(),"DiskLoom-style-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);Console.WriteLine(temp);
                    var f=Path.Combine(temp,"Private.jsonl.gz");File.WriteAllText(f,"");
                    if(Program.DefaultFile(temp)!=null)throw new Exception("unexpected file opened");
                    var named=Path.Combine(temp,"默认快照.jsonl.gz");File.Move(f,named);
                    if(Program.DefaultFile(temp)!=named)throw new Exception("named file ignored");
                    Console.WriteLine("OK no unexpected opening of neighboring snapshots");
                    var w=new MainWindow(null){WindowStartupLocation=WindowStartupLocation.Manual,Left=-12000,Top=-5000,Width=1370,Height=812,
                        ShowActivated=false,ShowInTaskbar=false,WindowState=WindowState.Normal};
                    w.Show();await w.PolishCheck(temp);
                }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}
            };
            app.Run();
        }
    }
}
