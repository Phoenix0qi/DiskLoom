using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static T Get<T>(object obj,string name) {return (T)obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(obj);}
        static object Do(object obj,string name,params object[] args){return obj.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(obj,args);}
        static void Check(bool ok,string desc) {if(!ok)throw new Exception(desc);Console.WriteLine("OK "+desc);}
        static void Invalid(PlanRequest request,string answer)
        {
            try {request.Parse(answer);}catch(InvalidDataException){return;}
            throw new Exception("Accepted unexpected AI instruction");
        }
        static string dir=Path.Combine(Path.GetTempPath(),"DiskLoom-studio-"+Guid.NewGuid().ToString("N"));
        static async Task Shot(Window w,string name)
        {
            await Task.Delay(230);
            var v=(FrameworkElement)w.Content;v.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(v);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var f=File.Create(Path.Combine(dir,name+".png")))png.Save(f);
        }
        static void Show(Window w)
        {
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-12300;w.Top=-2340;
            w.ShowActivated=false;w.ShowInTaskbar=false;w.Show();
        }
        static async Task Run()
        {
            Directory.CreateDirectory(dir);Console.WriteLine(dir);
            var data=Snapshot.Open(null);
            var a=data.Index["/影像档案/访谈原片/上午场.mov"];
            var b=data.Index["/文献/扫描本.pdf"];
            var c=data.Index["/音频工程/现场录音.wav"];
            var items=new[]{a,b,c};
            var request=new PlanRequest(items,"/归档");
            var prompt=request.Prompt(false,"整理",null);
            Check(!prompt.Preview.Contains("上午场") && !prompt.Preview.Contains("工作室") && !prompt.Preview.Contains("/归档") &&
                request.Prompt(true,"整理",null).Preview.Contains("上午场"),"name sharing is opt-in, physical paths omitted");
            const string answer="{\"moves\":[{\"id\":1,\"to\":1,\"reason\":\"视频原片集中归档\"}]}";
            var exchange=new ExchangePlan(request,"整理");
            Check(!exchange.Prompt.Text.Contains("上午场") && exchange.Prompt.Text.Contains(request.Batch),"manual AI transfer omits filenames and carries a batch ID");
            exchange.Response.Text=answer;Check(!exchange.ValidateAnswer(),"untagged replies cannot be pasted");
            exchange.Response.Text=answer.Replace("{\"moves\"", "{\"batch\":\""+request.Batch+"\",\"moves\"");
            Check(exchange.ValidateAnswer() && request.Parse(exchange.Answer).Single().Source==a,"pasted recommendation passes the same allowlist");
            var wrong=new ExchangePlan(new PlanRequest(items),"整理");wrong.Response.Text=exchange.Response.Text;
            Check(!wrong.ValidateAnswer(),"reject a valid reply for a different batch");
            wrong.Close();exchange.Close();
            var steps=request.Parse(answer);
            Check(steps[0].Source==a && steps[0].FromAI && steps[0].Target=="/整理归档/视频/上午场.mov","model numbers resolved locally");
            foreach(var bad in new[]{"not json","null",answer.Replace("\"id\":1","\"id\":9"),answer.Replace("\"to\":1","\"to\":6"),
                answer.Replace("\"id\":1","\"id\":true"),answer.Replace("\"to\":1","\"to\":\"../\""),answer.Replace("\"to\":1","\"delete\":1"),
                answer.Replace("\"id\":1","\"id\":1,\"shell\":\"test\""),"{\"moves\":[{\"id\":1,\"to\":1,\"reason\":\"a\"},{\"id\":1,\"to\":2,\"reason\":\"b\"}]}"}) Invalid(request,bad);
            Check(true,"malformed suggestions, commands, raw paths, duplicates rejected");
            var studio=new PlanStudio(data,data.Root,items,new PlanStep[0],x=>"待核对",false){Width=1370,Height=808};
            Show(studio);
            await Shot(studio,"before");
            Check(studio.Before.Map.TileCount>0 && studio.After.Map.TileCount>0,"both maps rendered");
            Check(studio.Before.Map.Lens.Fill(new MapItem{Node=data.Index["/素材库"]},0)==Palette.Neutral &&
                studio.Before.Map.Lens.Fill(new MapItem{Node=a.Parent},0)!=Palette.Neutral,"gray outside review, ancestors colored");
            studio.Stage(steps);
            studio.StageRecycle(new[]{b});
            studio.MoveTo(new[]{c},"/整理归档/音频");
            await Shot(studio,"comparison");
            Check(studio.Simulation.RecycleCount==1 && studio.Simulation.MoveCount==2 && !Get<Button>(studio,"check").IsEnabled,"mixed plan, execution disabled for sample");
            string plan=Path.Combine(dir,"v2.atlas-plan");
            ReviewPlan.Save(plan,data,items,x=>"待核对",CancellationToken.None,studio.Steps);
            var opened=ReviewPlan.Load(plan,data,CancellationToken.None);
            Check(opened.Steps.Count==3 && opened.Steps[0].FromAI && opened.Steps[1].Action==PlanAction.Recycle,"plan version 2 includes destinations and provenance");
            studio.Switch(true);await Shot(studio,"rings");
            Check(studio.After.Rings.Segments.Count>0 && studio.Before.Rings.Segments.Count>0,"paired rings");
            studio.Undo();
            Check(studio.Steps.Count==2,"one-step undo");
            studio.Redo();
            Check(studio.Steps.Count==3 && Get<ListBox>(studio,"list").SelectedItems.Count==1,"redo restores just the edited selection");
            Get<TextBox>(studio,"dest").Text="/自定义目录";
            studio.Switch(false);studio.Switch(true);
            Check(Get<TextBox>(studio,"dest").Text=="/自定义目录","switching charts preserves an unsubmitted destination");
            studio.Undo();
            studio.Choose(new[]{a});
            studio.RemoveSelected(true);
            Check(Get<ListBox>(studio,"list").SelectedItems.Count==1 && studio.Items.Count==2 &&
                !Get<Button>(studio,"redo").IsEnabled,"removal never selects every other entry and new edits clear redo");
            studio.Undo();
            Check(studio.Items.Count==3 && ((StudioRow)Get<ListBox>(studio,"list").SelectedItem).Item==a,"undo restores selection");
            studio.Width=900;studio.Height=610;await Shot(studio,"narrow");studio.Close();
            var dialog=new InsightWindow(data,data.Root,e=>{},request);
            Show(dialog);
            Do(dialog,"PickAgent",new AgentChoice("ollama","Ollama"){Ready=true,Models=new[]{"fixture"}},"fixture");
            AgentBridge.TestLocal=(model,q,context,token)=>answer;
            Do(dialog,"SubmitQuestion");
            for(int i=0;i<120 && Get<bool>(dialog,"aiBusy");i++)await Task.Delay(30);
            await Shot(dialog,"advice");
            Check(Get<string>(dialog,"answer")==answer && dialog.Suggestions==null,"mock answer cannot stage without user acceptance");
            var panel=Get<StackPanel>(dialog,"resultPanel");
            var button=panel.Children.OfType<Button>().Single();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(dialog.Suggestions.Count==1 && dialog.Suggestions[0].Source==a,"selected advice returns only checked item");
            var pinned=new PlanStudio(data,data.Root,new[]{a},new PlanStep[0],e=>"保留",false);
            Check(!pinned.Stage(steps),"keep tag blocks accidental suggestion");
            pinned.Close();
        }
        [STAThread] static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown}; Theme.Init(app);
            app.Startup+=async delegate{
                try{await Run();}catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}};
            app.Run();
        }
    }
}
