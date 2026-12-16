using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        internal static string GuideFile(string folder)
        {
            var assembly = typeof(MainWindow).Assembly;
            var title = "盘序 DiskLoom " + assembly.GetName().Version.ToString(3) + " 交互手册.html";
            byte[] page;
            using (var stream = assembly.GetManifestResourceStream("guide.html"))
            using (var bytes = new MemoryStream()) { stream.CopyTo(bytes); page = bytes.ToArray(); }
            // Prefer the portable copy only when it matches our embedded manual.
            var adjacent = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,title);
            try {
                if (File.Exists(adjacent) && new FileInfo(adjacent).Length==page.Length && File.ReadAllBytes(adjacent).SequenceEqual(page)) return adjacent;
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
            Directory.CreateDirectory(folder);
            var target=Path.Combine(folder,title);
            if (File.Exists(target)) {
                if (new FileInfo(target).Length==page.Length && File.ReadAllBytes(target).SequenceEqual(page)) return target;
                target=Path.Combine(folder,Guid.NewGuid().ToString("N")+".html");
            }
            using (var f = new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)) f.Write(page,0,page.Length);
            return target;
        }
        void ShowGuide()
        {
            try {
                var path = GuideFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DirectoryAtlas","Help"));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute=true });
            } catch (Exception e) { ShowInfo("无法打开手册","可直接在浏览器中打开便携包内的交互手册。\n\n"+e.Message); }
        }

        void AdvancedFind()
        {
            if (place==null || data==null) return;
            searchTimer.Stop();
            var form = new FindWindow(search.Text, data, place.View==ViewKind.Search && place.Scoped ? place.Folder : data.Root) { Owner=this };
            if (form.ShowDialog()==true) { RunSearch(form.Query); FocusContent(); }
            else if (search.Text!=(place.View==ViewKind.Search ? place.Search : "")) searchTimer.Start();
        }
        string[] Pins()
        {
            return Settings.Get("SearchPins","").Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Take(10).ToArray();
        }
        void Pin(string text)
        {
            string q = text.Trim().Replace("\n"," ").Replace("\r"," ");
            if (q.Length==0) return;
            var list = Pins().ToList();
            bool remove = list.Remove(q);
            if (!remove && list.Count>=10) { Toast("最多收藏 10 组条件，请先取消一个收藏"); return; }
            if (!remove) list.Insert(0,q);
            Settings.Set("SearchPins",String.Join("\n",list));
            Toast(remove ? "已取消收藏" : "搜索条件已收藏在此设备  ·  点击漏斗再次使用");
        }
    }
}
