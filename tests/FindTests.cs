using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static void Check(bool success, string label)
        {
            if (!success) throw new Exception(label);
        }

        static void Equal(Snapshot data, string query, int expected)
        {
            int actual = SearchIndex.Count(data,data.Root,query,CancellationToken.None);
            Check(actual==expected,query+" got "+actual);
            var found = SearchIndex.Find(data,data.Root,query,SortField.Name,false,CancellationToken.None);
            Check(found.Count==expected,query+" (list)");
            var win = new FindWindow(query,data,data.Root);
            var again = SearchIndex.Find(data,data.Root,win.Query,SortField.Name,false,CancellationToken.None);
            Check(found.SequenceEqual(again),query+" -> "+win.Query);
            win.Close();
        }

        static void Add(Snapshot data, string file, long size)
        {
            string key = "/"+file;
            data.Index.Add(key,new Entry(key,file,data.Root,false){Size=size});
        }

        static void Queries()
        {
            var data = Snapshot.Open(null);
            Equal(data,"路径:影像档案 ext:mov;Mp4 >=500MiB <=4GiB -下午场",2);
            Equal(data,"*.MOV size:>=1.5GB <3072MiB",1);
            Equal(data,"*.mov >1G <4G",2);
            Equal(data,"类型:视 >=3g",1);
            Equal(data,"path:影像档案 folder:",2);
            Equal(data,"folder: *.mov",0);
            Equal(data,@"影像档案\访谈 -下午场 文件:",1);
            Equal(data,"目录： 访谈",1);
            Equal(data,"文件夹: 访谈",1);
            Equal(data,"ext:mp4，mov !*.mp4",2);
            Equal(data,"后缀：mov、mp4 -路径:访谈",1);
            Equal(data,"MOV 场 !上午",1);
            Equal(data,"?午场.*",2);
            Equal(data,"*午*.*o?",2);
            Equal(data,"路径:*/访谈* 目录:",1);
            Equal(data,"路径:影像档案 -文件:",2);
            Equal(data,"*.mov =3072MB",1);
            var folder = data.Index["/影像档案/访谈原片"];
            Check(SearchIndex.Count(data,folder,"*",CancellationToken.None)==2,"scope includes only descendants");
            data = new Snapshot { Root = new Entry("/","样本",null,true) };
            Add(data,"一：测试.A+B.txt",0);
            Add(data,"工作 草稿 2026.TXT",4);
            Add(data,"草稿 工作.txt",4);
            Add(data,"-总结.TXT",4);
            Add(data,"file.new.tar.gz",40);
            Equal(data,"一：测试",1);
            Equal(data,"=0B *.txt",1);
            Equal(data,"\"工作 草稿\"",1);
            Equal(data,"工作 草稿",2);
            Equal(data,"\"-总结\"",1);
            Equal(data,"ext:txt -\"工作 草稿\"",3);
            Equal(data,"路径:\"工作 草稿\" *.txt",1);
            Equal(data,"*.tar.gz",1);
            Equal(data,"*a+b.txt",1);
            Equal(data,"ext:txt ext:txt <5B >0B",3);
            Equal(data,"size:>=999999999999999999999999999TiB",0);
            try { SearchIndex.Count(data,data.Root,"*.mov",new CancellationToken(true)); throw new Exception("did not cancel"); }
            catch (OperationCanceledException) { }
            var synthetic = new Snapshot();
            synthetic.Root = new Entry("/","合成数据",null,true);
            for (int i=0;i<200000;i++) Add(synthetic,"视频_"+i+(i%2==0?".MOV":".mp4"),i);
            var timer = Stopwatch.StartNew();
            Check(SearchIndex.Count(synthetic,synthetic.Root,"ext:mov;mp4 >=100000B -视频_15*",CancellationToken.None)==90000,"count");
            Console.WriteLine("200,000 entries / 90,000 matches: "+timer.ElapsedMilliseconds+" ms");
        }

        static System.Collections.Generic.IEnumerable<T> All<T>(DependencyObject parent) where T:DependencyObject
        {
            if (parent is T) yield return (T)parent;
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach (T e in All<T>(VisualTreeHelper.GetChild(parent,i))) yield return e;
        }

        static void Preview(bool dark,string output)
        {
            Appearance.Apply(dark);
            var data = Snapshot.Open(null);
            var win = new FindWindow("文件: 路径:影像档案 类型:视频 ext:mov;mp4 >=500MiB <=4GiB -下午场",data,data.Root)
            {
                Left = -12000, Top = -7000, WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false, ShowInTaskbar = false
            };
            if (dark) win.Width = 450;
            win.Show();
            var elem = (Grid)win.Content;
            win.UpdateLayout();
            var inputs = All<TextBox>(elem).ToDictionary(x=>AutomationProperties.GetName(x));
            var buttons = All<Button>(elem).Where(x=>AutomationProperties.GetName(x)!="").ToDictionary(x=>AutomationProperties.GetName(x));
            Action<string> click = label=>buttons[label].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            inputs["大小上限"].Text = "0";
            Check(!buttons["搜索"].IsEnabled,"inverted limits");
            inputs["大小上限"].Text = "NaN";
            Check(!buttons["搜索"].IsEnabled,"invalid upper bound");
            click("文件夹");
            Check(!inputs["大小上限"].IsEnabled && !win.Query.Contains("ext:"),"folder-only");
            click("文件");
            inputs["大小上限"].Text = "4";
            Check(buttons["搜索"].IsEnabled && win.Query.Contains("<=4GiB"),"toggle restored");
            for (int i=0;i<65 && !All<TextBlock>(elem).Any(x=>x.Text=="匹配 2 项");i++)
            {
                Thread.Sleep(20);
                win.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            }
            Check(All<TextBlock>(elem).Any(x=>x.Text=="匹配 2 项"),"live count");
            if (output!=null)
            {
                win.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)elem.ActualWidth,(int)elem.ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render(elem);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream=File.Create(Path.Combine(output,dark?"find-dark.png":"find.png"))) encoder.Save(stream);
            }
            click("清空条件");
            Check(win.Query=="" && !buttons["搜索"].IsEnabled,"clear");
            inputs["扩展名"].Text = " .jpg，*.png jpg ";
            Check(win.Query=="ext:jpg;png","normalize");
            inputs["名称关键词"].Text = "完整 短语";
            var literal = All<CheckBox>(elem).Single();
            literal.IsChecked = true;
            Check(win.Query=="\"完整 短语\" ext:jpg;png","literal");
            literal.IsChecked = false;
            Check(win.Query=="完整 短语 ext:jpg;png","split words");
            inputs["名称关键词"].Text = "\"";
            Check(!buttons["搜索"].IsEnabled,"invalid quote");
            win.Close();
        }

        [STAThread]
        static int Main(string[] args)
        {
            try {
                var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                Theme.Init(app);
                Queries();
                Preview(false,args.FirstOrDefault());
                Preview(true,args.FirstOrDefault());
                Console.WriteLine("PASS search, round-trip, preview, invalid input, clear, cancellation, themes");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
