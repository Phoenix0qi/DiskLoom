using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace DirectoryAtlas
{
    // 与 Windows 外壳交互：打开、在资源管理器中定位、复制、删除到回收站。
    internal static class Shell
    {
        public static void Open(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        public static void Reveal(string path)
        {
            if (Directory.Exists(path) && path.Length <= 3) { Process.Start("explorer.exe", "\"" + path + "\""); return; }
            Process.Start("explorer.exe", "/select,\"" + path + "\"");
        }

        public static bool Copy(string text)
        {
            for (int i = 0; i < 5; i++)
            {
                try { Clipboard.SetText(text); return true; }
                catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(40); }
            }
            return false;
        }

        public static bool Recycle(string path) { return RecycleBin.Request(path); }
    }
}
