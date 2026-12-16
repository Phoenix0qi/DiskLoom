using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.IO;
using System.Windows;

namespace DirectoryAtlas
{
    // 与 Windows 外壳交互：打开、在资源管理器中定位、复制、删除到回收站。
    internal static class Shell
    {
        // Unknown file associations may execute code. A freshly scanned common media or
        // document type can use the normal OS handler. Mapped snapshots always ask first.
        static readonly HashSet<string> common = new HashSet<string>((
            ".txt .md .log .rtf .pdf .docx .pptx .xlsx .odt .ods .odp .csv .json .xml " +
            ".jpg .jpeg .jfif .png .gif .bmp .tif .tiff .webp .avif .heif .heic " +
            ".mp4 .mov .mkv .avi .m4v .webm .wav .mp3 .flac .aac .ogg .m4a .wma .wmv")
            .Split(' '), StringComparer.OrdinalIgnoreCase);

        internal static string VisiblePath(string value)
        {
            var result = new StringBuilder(value.Length);
            foreach (char c in value)
                if (Char.IsControl(c) || Char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                    result.Append("[U+").Append(((int)c).ToString("X4")).Append(']');
                else result.Append(c);
            return result.ToString();
        }

        internal static bool NeedsApproval(string path, bool folder, bool live)
        {
            return !live || VisiblePath(path) != path || (!folder && !common.Contains(Path.GetExtension(path)));
        }

        public static void Open(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        public static void Reveal(string path)
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var option = Directory.Exists(path) && path.Length <= 3 ? "" : "/select,";
            Process.Start(new ProcessStartInfo(explorer, option + "\"" + path + "\"") { UseShellExecute = false });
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
