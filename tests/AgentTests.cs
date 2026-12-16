// Test doubles are required for all model requests. --detect also checks the
// installed CLIs locally (version, help and auth status only, no model calls).
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static readonly List<string> prompts=new List<string>();
        static readonly List<string> calls=new List<string>();
        static volatile bool failure, slow, stopped, unavailable;
        static string dir;
        static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);Console.WriteLine("OK "+reason);}
        static T Get<T>(object o,string key){return (T)o.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
        static void Press(Button b){Check(b.IsEnabled,"enabled "+AutomationProperties.GetName(b));b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static void Press(InsightWindow w,string key){Press(Get<Button>(w,key));}
        static void Tile(InsightWindow w,int i){Press((Button)Get<Grid>(w,"agentGrid").Children[i]);}
        static IEnumerable<Button> Buttons(DependencyObject o){
            if(o is Button)yield return (Button)o;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++)
                foreach(var b in Buttons(VisualTreeHelper.GetChild(o,i)))yield return b;
        }
        static void Click(InsightWindow w,string title){
            w.UpdateLayout(); Press(Buttons(w.Content as Grid).First(b=>AutomationProperties.GetName(b)==title));
        }
        static void SetQuestion(InsightWindow w,string text){Get<TextBox>(w,"queryBox").Text=text;}
        static async Task Wait(InsightWindow w){
            for(int i=0;i<600;i++){
                if(Get<WrapPanel>(w,"tabs").IsEnabled && !Get<bool>(w,"aiBusy")){await Task.Delay(80);return;}
                await Task.Delay(40);
            }
            throw new TimeoutException();
        }
        static async Task Capture(InsightWindow w,string name){
            if(dir==null)return;
            await Task.Delay(90);var g=(Grid)w.Content;g.UpdateLayout();
            var r=new RenderTargetBitmap((int)g.ActualWidth,(int)g.ActualHeight,96,96,PixelFormats.Pbgra32);r.Render(g);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(r));
            using(var f=File.Create(Path.Combine(dir,name+".png")))enc.Save(f);
        }
        static InsightWindow WindowFor(Snapshot snap,Entry item,Action<Entry> jump){
            var w=new InsightWindow(snap,item,jump){ OpenAiPage=true,ShowInTaskbar=false,ShowActivated=false,
                WindowStartupLocation=WindowStartupLocation.Manual, Left=-10350,Top=-5000 };
            w.Show();return w;
        }
        static AgentResult Stub(string id,string flags,string input,CancellationToken token){
            var r=new AgentResult { Output="",Error="" };
            if(input==null){
                if(flags=="--version")r.Output="2.7.5";
                if(flags.Contains("--help"))r.Output="--sandbox --ephemeral --ignore-user-config --skip-git-repo-check --permission-mode --approval-policy stdin --safe-mode --strict-mcp-config --no-session-persistence --permission-prompts --disable-slash-commands --tools --disallowedTools";
                if(flags.Contains("features list")) r.Output=String.Join("\n","shell_tool multi_agent plugins hooks memories apps computer_use in_app_browser image_generation".Split(' ').Select(x=>x+" stable false"));
                if(flags.Contains("auth status")) r.Output=unavailable?"{\"loggedIn\":false}":"{\"loggedIn\":true}";
                if(flags=="login status")r.Error="Logged in using a test account";
                return r;
            }
            calls.Add(id+":"+flags);prompts.Add(input);
            if(slow){
                token.WaitHandle.WaitOne(3000);
                stopped=token.IsCancellationRequested;
                token.ThrowIfCancellationRequested();
            }
            if(failure){r.ExitCode=5;r.Error="bad API key SAMPLE_PRIVATE_KEY";return r;}
            r.Output="模拟回答 · 文件 1 占影像类统计的 60%。建议先核对文件 1 的备份，再检查文件 2。";return r;
        }
        static async Task Run(string[] args){
            dir=args.Length>0 && Directory.Exists(args[0]) ? args[0] : null;
            Check(AgentBridge.DisplayAnswer(new String('x',120000)).Length<32100, "bound long answer layout");
            var snap=Snapshot.Open(null);var unit=snap.Index["/影像档案"];
            var facts=InsightFacts.Collect(unit,CancellationToken.None);
            var plain=new AgentPrompt(facts,false,false,"空间？",null,null);
            Check(!plain.Preview.Contains("上午场") && !plain.Preview.Contains("影像档案") && !plain.Preview.Contains("访谈原片"),"preview anonymous");
            var names=new AgentPrompt(facts,false,true,"空间？",null,null);
            Check(names.Preview.Contains("上午场.mov") && !names.Preview.Contains("工作室资料") && !names.Preview.Contains("/影像档案"),"relative names opt in");
            Check(AgentBridge.Policy.Split('\n').Count(x=>x.StartsWith("- id:"))==34,"DSH temporary tool policy");
            var prev=new AgentPrompt(facts,true,false,"还有呢？","上一问",new string('x',6000));
            Check(prev.Preview.Count(c=>c=='x')==3000 && prev.Context.Contains("仅统计对比结果"),"context bounded and subset caveat");
            if(args.Contains("--detect")){
                var live=WindowFor(snap,unit,e=>{}); await Wait(live);
                Press(live,"detect");await Wait(live);
                var list=Get<AgentChoice[]>(live,"choices");
                foreach(var a in list)Console.WriteLine(a.Id+" "+a.Version+" "+a.State);
                Check(list.Take(3).All(a=>a.Ready) && list[0].State=="已登录" && list[1].State=="已登录","installed CLI probes, local only");
                Tile(live,0);await Capture(live,"agent-live");live.Close();
            }
            AgentBridge.TestRun=Stub;
            AgentBridge.TestModels=t=>new[]{"only-local"};
            AgentBridge.TestLocal=(m,q,c,t)=>m=="only-local"?"模拟本地回答":"错误";
            Entry chosen=null;
            var w=WindowFor(snap,unit,e=>chosen=e);await Wait(w);
            Check(Get<AgentChoice[]>(w,"choices")==null && !Get<Button>(w,"submit").IsEnabled,"initial no agent or automatic sending");
            await Capture(w,"agent-first");
            Press(w,"detect");await Wait(w);
            Check(prompts.Count==0 && !Get<Button>(w,"submit").IsEnabled,"detection does not ask");
            Tile(w,0);
            var custom="分析 1 & echo 未执行 | %PATH%\n“中文”";
            SetQuestion(w,custom);Press(w,"previewButton");
            string preview=Get<TextBox>(w,"previewBox").Text;
            Press(w,"submit");await Wait(w);
            Check(calls[0].StartsWith("codex:") && !calls[0].Contains("echo") && calls[0].Contains("read-only") && calls[0].Contains("--ephemeral"),"codex fixed flags, no prompt in arguments");
            Check(prompts[0].Trim().Replace("\r","")==preview.Replace("\r","") && !prompts[0].Contains("上午场"),"exact prompt preview");
            await Capture(w,"agent-result");
            Click(w,"继续追问"); SetQuestion(w,"下一步？"); Press(w,"submit");await Wait(w);
            Check(prompts[1].Contains("模拟回答")&&prompts[1].Contains("echo")&&prompts[1].Contains("下一步？"),"explicit follow up");
            Press(w,"namesButton");Check(Get<string>(w,"answer")==null && Get<bool>(w,"previewOpen"),"clear context on changing scope");
            SetQuestion(w,"整理命名");Press(w,"submit");await Wait(w);
            Check(prompts.Last().Contains("上午场.mov") && !prompts.Last().Contains("模拟回答"),"opt-in names");
            Tile(w,1);
            Check(Get<string>(w,"answer")==null && !Get<bool>(w,"includeNames"),"no cross agent context");
            Press(w,"submit");await Wait(w);
            Check(calls.Last().StartsWith("claude:") && calls.Last().Contains("--tools \"\"") && !prompts.Last().Contains("上午场"),"Claude Code tools disabled");
            Tile(w,2);failure=true;Press(w,"submit");await Wait(w);
            Check(calls.Last().Contains("dsh:headless") && calls.Last().Contains("--permission-mode read-only") && !Get<string>(w,"warning").Contains("SAMPLE_PRIVATE_KEY") && Get<TextBox>(w,"queryBox").Text.Length>0,"DSH failure sanitized, draft kept");
            failure=false;slow=true;Press(w,"submit");await Task.Delay(90);Click(w,"停止");await Task.Delay(180);
            Check(stopped && Get<string>(w,"answer")==null && !Get<bool>(w,"aiBusy"),"cancel suppresses late answer");
            slow=false; Press(w,"submit");await Wait(w);
            Check(Get<string>(w,"answer").Contains("模拟回答"),"DSH retry");
            int count=calls.Count;
            Tile(w,3); Press(w,"submit");await Wait(w);
            Check(calls.Count==count&&Get<string>(w,"answer")=="模拟本地回答","Ollama independent route");
            unavailable=true;
            AgentBridge.TestModels=t=>{throw new IOException("offline");};
            Press(w,"detect");await Wait(w);
            var ready=Get<AgentChoice[]>(w,"choices");
            Check(ready[0].Ready&&!ready[1].Ready&&ready[2].Ready&&!ready[3].Ready&&!Get<Button>(w,"submit").IsEnabled,"offline and logged out do not block others");
            Tile(w,0);SetQuestion(w,"请给我一个优先顺序。");Press(w,"submit");await Wait(w);
            Click(w,"文件 1");Check(chosen==facts.Largest[0],"trusted file jump");
            Appearance.Apply(true);
            var dark=WindowFor(snap,unit,e=>{});dark.Width=608;dark.Height=590;await Wait(dark);
            Press(dark,"detect");await Wait(dark);Tile(dark,2);
            await Capture(dark,"agent-dark");
            Press(dark,"namesButton");await Capture(dark,"agent-names");
            dark.Close();
            var single=WindowFor(snap,facts.Largest[0],e=>{});await Wait(single);
            Check(Get<Button>(single,"detect")!=null,"AI shortcut for single file");
            single.Close();
        }
        [STAThread] public static void Main(string[] args){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Theme.Init(app);Appearance.Apply(false);
            app.Startup+=async delegate{try{await Run(args);}catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}};
            app.Run();
        }
    }
}
