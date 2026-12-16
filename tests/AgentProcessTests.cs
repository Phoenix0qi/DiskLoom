using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DirectoryAtlas
{
    // This executable doubles as the child. No model, login, shell or network is used.
    internal static class Verification
    {
        static string Host { get { return typeof(Verification).Assembly.Location; } }
        static string Here { get { return Environment.CurrentDirectory; } }
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        static int Child(string mode)
        {
            Console.OutputEncoding = Utf8;
            switch (mode)
            {
                case "--echo":
                    using (var input = new StreamReader(Console.OpenStandardInput(), Utf8, false))
                        Console.Write(input.ReadToEnd());
                    Console.Error.Write("错误输出");
                    return 17;
                case "--env":
                    Console.Write((Environment.GetEnvironmentVariable("ELECTRON_RUN_AS_NODE") ?? "-")
                                  + "|" + (Environment.GetEnvironmentVariable("CODEX_THREAD_ID") ?? "-")
                                  + "|" + (Environment.GetEnvironmentVariable("CLAUDECODE") ?? "-")
                                  + "|" + (Environment.GetEnvironmentVariable("AGENT_PROCESS_MARK") ?? "-"));
                    return 0;
                case "--both":
                    Console.Out.Write(new String('a', 200000));
                    Console.Error.Write(new String('b', 200000));
                    using (var reader = new StreamReader(Console.OpenStandardInput(), Utf8, false))
                        Console.Out.Write(reader.ReadToEnd().Length);
                    return 0;
                case "--flood":
                    for (int i=0;i<300;i++) Console.Out.Write(new String('x', 65536));
                    Thread.Sleep(15000);
                    return 0;
                case "--busy":
                    Thread.Sleep(15000);
                    return 0;
                case "--detach":
                case "--tree":
                    using (var child = Process.Start(new ProcessStartInfo(Host,"--busy") {
                        UseShellExecute=false, WorkingDirectory=Here, CreateNoWindow=true
                    })) File.WriteAllText("child.id", child.Id.ToString());
                    if (mode=="--tree") Thread.Sleep(15000);
                    return 0;
                default: return 2;
            }
        }

        static void Check(bool condition, string test)
        {
            if (!condition) throw new Exception(test);
            Console.WriteLine("OK " + test);
        }

        static bool ChildGone(string folder)
        {
            int id = Int32.Parse(File.ReadAllText(Path.Combine(folder, "child.id")));
            try { using(var p=Process.GetProcessById(id)) return p.WaitForExit(1500); }
            catch (ArgumentException) { return true; }
        }

        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0].StartsWith("--")) return Child(args[0]);
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"目录图谱 执行器 "+Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var token=CancellationToken.None;
                var msg="中文札记 🐕\n\" & | < > %%% ' &\r\n本地测试";
                var result=AgentProcess.Run(Host, "--echo", msg, folder, 5000, token);
                Check(result.Output==msg && result.Error=="错误输出" && result.ExitCode==17,"UTF-8 without BOM, literal stdin, exit status, stderr");
                Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE","2");
                Environment.SetEnvironmentVariable("CLAUDECODE","1");
                Environment.SetEnvironmentVariable("CODEX_THREAD_ID","fake");
                Environment.SetEnvironmentVariable("AGENT_PROCESS_MARK","中文");
                Check(AgentProcess.Run(Host, "--env", "", folder, 5000, token).Output=="-|-|-|中文","clean inherited agent context");
                Check(AgentProcess.Run(Host, "--env", null, folder, 5000, token,true).Output=="1|-|-|中文","Electron opt-in only");
                var work=Enumerable.Range(1,4).Select(n=>Task.Run(()=>AgentProcess.Run(Host,"--both",new string('一',n*120000),folder,8000,token))).ToArray();
                Task.WaitAll(work);
                Check(work.Select((t,i)=>t.Result.Output==new String('a',200000)+((i+1)*120000)
                                        && t.Result.Error==new String('b',200000)).All(x=>x),"concurrent stdin/stdout/stderr with large buffers");
                bool fault=false;
                try { AgentProcess.Run(Host, "--flood","",folder,6000,token); }
                catch (IOException e) { fault=e.Message.Contains("过长"); }
                Check(fault,"bounded output abort");
                var start=Stopwatch.StartNew();
                fault=false;
                try { AgentProcess.Run(Host,"--busy",new string('x',200000),folder,250,token); }
                catch (IOException e) { fault=e.Message.Contains("超时"); }
                Check(fault && start.ElapsedMilliseconds<2500,"timeout with blocked stdin");
                using (var cancel=new CancellationTokenSource())
                {
                    var job=Task.Run(()=>AgentProcess.Run(Host,"--tree",null,folder,9000,cancel.Token));
                    var path=Path.Combine(folder,"child.id");
                    Check(SpinWait.SpinUntil(()=>File.Exists(path) && new FileInfo(path).Length>0,5000),"child launched");
                    cancel.Cancel();
                    fault=false;
                    try { job.GetAwaiter().GetResult(); } catch(OperationCanceledException) { fault=true; }
                    Check(fault && ChildGone(folder),"cancel kills process tree");
                    File.Delete(path);
                }
                Check(AgentProcess.Run(Host,"--detach",null,folder,5000,token).ExitCode==0 && ChildGone(folder),"normal exit cleans detached helpers");
                fault=false;
                try { AgentProcess.Run(Path.Combine(folder,"private-token.exe"),"--echo","secret",folder,5000,token); }
                catch(IOException e) {fault=!e.ToString().Contains("private-token") && !e.ToString().Contains("secret");}
                Check(fault,"startup failure does not disclose path or input");
                return 0;
            }
            catch(Exception e) {Console.Error.WriteLine(e); return 1;}
            finally
            {
                var path=Path.Combine(folder, "child.id");
                if(File.Exists(path)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }
}
