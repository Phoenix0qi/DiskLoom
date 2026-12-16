using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace DirectoryAtlas
{
    // 首页只读取入口与快照文件属性，不枚举个人目录的内容。
    internal sealed class HomeSources
    {
        internal sealed class Disk
        {
            public string Name, Path;
            public long Total, Free;
        }
        internal sealed class Shortcut
        {
            public string Name, Path, Icon;
        }
        internal sealed class SnapshotFile
        {
            public string Path;
            public DateTime Modified;
            public long Bytes;
            public bool Recent, Nearby, Available;
            public string Title
            {
                get
                {
                    string name = System.IO.Path.GetFileName(Path);
                    foreach (var ext in new[] { ".gz", ".jsonl", ".json", ".ndjson" })
                        if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - ext.Length);
                    return String.IsNullOrWhiteSpace(name) ? System.IO.Path.GetFileName(Path) : name;
                }
            }
        }

        public readonly List<Disk> Disks = new List<Disk>();
        public readonly List<Shortcut> Folders = new List<Shortcut>();
        public readonly List<SnapshotFile> Files = new List<SnapshotFile>();

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

        static string Downloads()
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(ref id, 0x4000, IntPtr.Zero, out ptr) == 0)
                    return Marshal.PtrToStringUni(ptr);
            }
            finally { if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr); }
            return null;
        }

#if ATLAS_TEST
        internal static Func<HomeSources> DemoSources {get;set;}
#endif
        internal static HomeSources Read(string[] recent)
        {
#if ATLAS_TEST
            if(DemoSources!=null)return DemoSources();
#endif
            var data = new HomeSources();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string,string,string> add = (name,path,icon) => {
                if (Directory.Exists(path) && seen.Add(path))
                    data.Folders.Add(new Shortcut { Name=name, Path=path, Icon=icon });
            };
            add("桌面",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"\uE7F4");
            add("下载",Downloads(),"\uE896");
            add("文档",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Theme.FileShape);
            add("图片",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"\uEB9F");
            add("视频",Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),Theme.FilmShape);
            add("音乐",Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Theme.MusicShape);

            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        bool removable = drive.DriveType == DriveType.Removable;
                        if ((!removable && drive.DriveType != DriveType.Fixed) || !drive.IsReady) continue;
                        var disk = new Disk { Path=drive.Name, Name=removable ? "可移动磁盘" : "本地磁盘" };
                        data.Disks.Add(disk);
                        if (!String.IsNullOrWhiteSpace(drive.VolumeLabel)) disk.Name = drive.VolumeLabel;
                        var total = drive.TotalSize; disk.Free = drive.TotalFreeSpace; disk.Total = total;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            data.Files.AddRange(Snapshots(recent,AppDomain.CurrentDomain.BaseDirectory));
            return data;
        }

        static readonly string[] extensions={ ".jsonl.gz", ".json.gz", ".ndjson.gz", ".jsonl", ".ndjson" };

        static bool Supported(string file)
        {
            foreach (var ext in extensions) if (file.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static List<SnapshotFile> Snapshots(IEnumerable<string> recent, string directory)
        {
            var byPath = new Dictionary<string,SnapshotFile>(StringComparer.OrdinalIgnoreCase);
            var list = new List<SnapshotFile>();
            Action<string,bool> add = (path,fromRecent) => {
                try
                {
                    var info = new FileInfo(path);
                    SnapshotFile row;
                    if (!byPath.TryGetValue(info.FullName,out row))
                    {
                        row = new SnapshotFile {Path=info.FullName};
                        if (info.Exists) { row.Modified = info.LastWriteTime; row.Bytes=info.Length; row.Available=true; }
                        else if (!fromRecent) return;
                        list.Add(row);
                        byPath.Add(row.Path,row);
                    }
                    if (fromRecent) row.Recent=true;
                    else row.Nearby=true;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (NotSupportedException) { }
                catch (ArgumentException) { }
                catch (System.Security.SecurityException) { }
            };
            foreach (var path in recent) add(path,true);
            if(!Settings.Flag("DiscoverNearby",true))return list;
            var folders = new List<string> { directory };
            try { folders.AddRange(Directory.EnumerateDirectories(directory).Take(20)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (var folder in folders)
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(folder).Where(Supported)) add(file,false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return list;
        }
    }
}
