using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    // .\build.ps1 -TestSource "$PWD\tests\HomeTests.cs" -Destination "$env:TEMP\AtlasHomeTests.exe"
    // 仅使用合成示例，截图不含本机文件名或个人目录。
    internal static class Verification
    {
        static readonly string dir=Path.Combine(Path.GetTempPath(),"atlas-home-tests-"+Guid.NewGuid().ToString("N"));

        static void Check(bool value,string what)
        {
            if (!value) throw new Exception(what);
            Console.WriteLine("OK "+what);
        }

        static void Render(StartPage page,string name,int w,int h,int dpi=96)
        {
            page.Measure(new Size(w,h)); page.Arrange(new Rect(0,0,w,h)); page.UpdateLayout();
            var result=new RenderTargetBitmap(w*dpi/96,h*dpi/96,dpi,dpi,PixelFormats.Pbgra32);
            result.Render(page);
            var enc=new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(result));
            using (var f=File.Create(Path.Combine(dir,name+".png"))) enc.Save(f);
        }

        static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject
        {
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            {
                var child=VisualTreeHelper.GetChild(parent,i);
                if (child is T) yield return (T)child;
                foreach (var item in Find<T>(child)) yield return item;
            }
        }

        static void Click(StartPage page,string name)
        {
            var button=Find<Button>(page).First(x=>AutomationProperties.GetName(x)==name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            page.UpdateLayout();
        }

        static HomeSources Demo()
        {
            const long gb=1073741824;
            var data=new HomeSources();
            var folders=new[] {"桌面","下载","文档","图片","视频","音乐"};
            var icons=new[] {"\uE7F4","\uE896",Theme.FileShape,"\uEB9F",Theme.FilmShape,Theme.MusicShape};
            for (int i=0;i<folders.Length;i++)
                data.Folders.Add(new HomeSources.Shortcut {Name=folders[i],Path=@"D:\"+folders[i],Icon=icons[i]});
            data.Disks.Add(new HomeSources.Disk {Name="系统",Path=@"C:\",Total=480*gb,Free=147*gb});
            data.Disks.Add(new HomeSources.Disk {Name="工作资料",Path=@"D:\",Total=1920*gb,Free=1020*gb});
            data.Disks.Add(new HomeSources.Disk {Name="移动硬盘",Path=@"E:\",Total=960*gb,Free=38*gb});
            var titles=new[] {"工作室资料 · 年末盘点","旅行影像库","设计项目 · 素材归档","音乐与播客","家庭相册"};
            for (int i=0;i<titles.Length;i++)
                data.Files.Add(new HomeSources.SnapshotFile {Path=(i<2 ? @"D:\快照\" : @"D:\目录图谱\存档\")+titles[i]+".jsonl.gz",
                    Recent=i<3,Nearby=i>=2,Available=true,Bytes=4146518+(i%3)*2193842,Modified=new DateTime(2026,12,11,17,35,0).AddMinutes(-i*2892)});
            return data;
        }

        [STAThread] public static int Main()
        {
            try
            {
                var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Theme.Init(app); Appearance.Apply(false);
                Directory.CreateDirectory(dir);
                Console.WriteLine(dir);
                var sample=Path.Combine(dir,"Archive.JSONL.GZ");
                File.WriteAllText(sample,"synthetic");
                string missing=Path.Combine(dir,"Missing.jsonl");
                var list=HomeSources.Snapshots(new[]{missing,sample,sample},dir);
                Check(list.Count==2 && !list[0].Available && list[1].Title=="Archive" && list[1].Recent && list[1].Nearby,"merged sources, missing recent, extension");
                var data=Demo(); var page=new StartPage();
                string opened=null,scanned=null;
                int help=0,example=0;
                page.OpenFile=path=>opened=path;
                page.ScanFolder=path=>scanned=path;
                page.Help=()=>help++; page.OpenExample=()=>example++;
                page.Present(data);
                Render(page,"home",1240,740);
                Check(opened==null && scanned==null,"no scan on startup");
                Click(page,data.Files[0].Title+"，"+data.Files[0].Path);
                Check(opened==data.Files[0].Path,"open snapshot from list");
                Click(page,"下载"); Click(page,"打开内置示例"); Click(page,"使用手册  F1");
                Check(scanned==@"D:\下载" && example==1 && help==1,"shortcut, example and help");
                Appearance.Apply(true);
                Render(page,"home-dark",1240,740);
                data.Files[0].Path=@"D:\快照\"+new string('长',90)+".jsonl";
                data.Disks[0].Name=new string('长',80);
                page.Present(data);
                Render(page,"home-narrow",888,502,144);
                Click(page,"最近");
                Func<int> count=()=>Find<Grid>(page).Count(g=>g.ContextMenu!=null);
                Check(count()==3,"recent filter");
                Click(page,"程序目录"); Check(count()==3,"nearby filter");
                var filter=Find<TextBox>(page).Single();
                filter.Text="存档\\设计";
                page.UpdateLayout(); Check(count()==1,"filter by path and name");
                filter.Text="unmatched"; page.UpdateLayout(); Check(count()==0 && page.ClearFilter() && !page.ClearFilter(),"clear empty result");
                Appearance.Apply(false);
                Settings.AddRecent(sample); Settings.AddRecent(missing);
                var merged=new HomeSources(); merged.Files.AddRange(list);
                page.Present(merged); Click(page,"最近");
                Action forget=()=>{
                    var row=Find<Grid>(page).First(g=>g.ContextMenu!=null);
                    var item=row.ContextMenu.Items.Cast<MenuItem>().Single(m=>m.Header.ToString().Contains("移除"));
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); page.UpdateLayout();
                };
                forget(); Check(count()==1 && !Settings.Recent().Contains(missing),"remove missing");
                forget(); Check(count()==0 && Settings.Recent().Count==0 && File.Exists(sample),"forget recent without deleting file");
                Click(page,"程序目录"); Check(count()==1,"nearby remains accessible");
                page.Present(new HomeSources()); Click(page,"全部"); Render(page,"home-empty",900,508);
                for (int i=0;i<17;i++) data.Files.Add(new HomeSources.SnapshotFile {Path=@"D:\备份\"+i+".jsonl",Nearby=true,Available=true});
                page.Present(data); page.UpdateLayout();
                Check(count()==20,"limit initial rows");
                Click(page,"继续显示  ·  还有 2 份");
                Check(count()==22,"expand list");
                app.Shutdown();
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
