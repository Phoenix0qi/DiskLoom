using System;
using System.IO;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("盘序 · DiskLoom")]
[assembly: AssemblyDescription("本地文件夹扫描与目录快照可视化")]
[assembly: AssemblyProduct("盘序 DiskLoom")]
[assembly: AssemblyVersion("3.0.0.0")]
namespace DirectoryAtlas
{
    internal static class Program
    {
        internal static string DefaultFile(string directory)
        {
            try
            {
                if(!Settings.Flag("DiscoverNearby",true))return null;
                string named=Path.Combine(directory,"默认快照.jsonl.gz");
                return File.Exists(named)?named:null;
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
            catch (IOException) { return null; }
        }
        internal static string CrashLog { get { return Path.Combine(Path.GetTempPath(), "盘序 DiskLoom-错误日志.txt"); } }

        static void Report(Exception ex, bool fatal)
        {
            try { File.AppendAllText(CrashLog, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + (fatal ? " 启动失败\r\n" : " 运行错误\r\n") + ex + "\r\n\r\n"); } catch (Exception) { }
            MessageBox.Show((fatal ? "盘序 DiskLoom无法启动：\n\n" : "盘序 DiskLoom遇到错误，操作未完成：\n\n") + ex.Message + "\n\n详细信息已写入：\n" + CrashLog,
                "盘序 DiskLoom", MessageBoxButton.OK, fatal ? MessageBoxImage.Error : MessageBoxImage.Warning);
        }

        [STAThread] static void Main(string[] args)
        {
            try
            {
                var app=new Application();
                app.DispatcherUnhandledException += (s, e) => { Report(e.Exception, false); e.Handled = true; };
                Theme.Init(app);
                var path=args.Length>0?args[0]:DefaultFile(AppDomain.CurrentDomain.BaseDirectory);
                app.Run(new MainWindow(path));
            }
            catch (Exception ex) { Report(ex, true); }
        }
    }
}
