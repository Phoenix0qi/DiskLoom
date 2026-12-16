using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace DirectoryAtlas
{
    internal sealed class ScanProgress
    {
        public readonly int Files, Folders, Skipped;
        public readonly string Path;
        public ScanProgress(int files, int folders, int skipped, string path)
        { Files = files; Folders = folders; Skipped = skipped; Path = path; }
    }

    internal sealed partial class Snapshot
    {
        public int ScanWorkers;
        internal string ScannedRoot { get; private set; }
        public long ElapsedMs;
        public readonly List<string> SkipExamples = new List<string>();
        public static Snapshot Scan(string directory, CancellationToken token, Action<ScanProgress> progress)
        { return Scan(directory,token,progress,0); }

        // Parallelize independent directories only. Children have exactly one writer.
        // Index insertion and progress callbacks stay serialized and deterministic.
        internal static Snapshot Scan(string directory, CancellationToken token, Action<ScanProgress> progress, int workers)
        {
            token.ThrowIfCancellationRequested();
            var elapsed=Stopwatch.StartNew();
            var nativeRoot = LocalDirectory.FullPath(directory).TrimEnd('\\');
            var name = nativeRoot.Substring(nativeRoot.LastIndexOf('\\') + 1);
            if (name.Length == 2 && name[1] == ':') name = name[0] + " 盘";
            if (String.IsNullOrWhiteSpace(name)) name = "本地文件夹";
            var display = nativeRoot.StartsWith(@"\\?\UNC\",StringComparison.Ordinal) ? @"\\" + nativeRoot.Substring(8) : nativeRoot.StartsWith(@"\\?\",StringComparison.Ordinal) ? nativeRoot.Substring(4) : nativeRoot;
            if (display.Length == 2 && display[1] == ':') display += "\\";
            var result = new Snapshot { Name = name, RootPath = display, ScannedRoot = display, LiveScan = true, CapturedAt = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture) };
            result.Root = new Entry("/", name, null, true) { ListedComplete = true };
            // Capture the scan root once for live plan validation. Extended paths may
            // exceed the managed API's limits and remain available for visualization.
            try { result.Root.CreationStamp=Directory.GetCreationTimeUtc(display).ToFileTimeUtc(); }
            catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
            catch(NotSupportedException) {} catch(System.Security.SecurityException) {}
            var state = new Scanner(result,nativeRoot,progress,token);
            if (progress!=null) progress(new ScanProgress(0,0,0,"/"));
            if (workers<=0) workers=LocalDirectory.ScanWidth(display);
            result.ScanWorkers = Math.Min(8,workers);
            var options=new ParallelOptions{MaxDegreeOfParallelism=result.ScanWorkers,CancellationToken=token};
            var dirs=new List<Entry>{result.Root};
            int index=0;
            while(index<dirs.Count)
            {
                token.ThrowIfCancellationRequested();
                int end=dirs.Count;
                if (result.ScanWorkers==1 || end-index<3)
                    for (int i=index;i<end;i++) state.Read(dirs[i]);
                else
                {
                    try { Parallel.For(index,end,options,i=>state.Read(dirs[i])); }
                    catch(AggregateException ex) {
                        token.ThrowIfCancellationRequested();
                        throw new IOException("扫描中断，未使用不完整的结果。",ex.Flatten().InnerException);
                    }
                }
                for(;index<end;index++) {
                    token.ThrowIfCancellationRequested();
                    foreach (var child in dirs[index].Children)
                        if (child.Folder && child.ListedComplete==true) dirs.Add(child);
                }
            }
            token.ThrowIfCancellationRequested();
            result.Index=new Dictionary<string,Entry>(checked(state.Files+state.Folders+1),StringComparer.Ordinal);
            result.Index.Add("/",result.Root);
            result.Finish(token,true);
            result.ElapsedMs=elapsed.ElapsedMilliseconds;
            if(progress!=null) progress(new ScanProgress(state.Files,state.Folders,result.Skipped,"/"));
            return result;
        }

        sealed class Scanner
        {
            readonly Snapshot result;
            readonly string root;
            readonly CancellationToken token;
            readonly Action<ScanProgress> progress;
            readonly Stopwatch since=Stopwatch.StartNew();
            readonly object gate=new object();
            public int Files,Folders;

            public Scanner(Snapshot result,string root,Action<ScanProgress> progress,CancellationToken token)
            { this.result=result; this.root=root; this.progress=progress; this.token=token; }

            void Update(string path,int files,int folders)
            {
                lock(gate)
                {
                    Files+=files; Folders+=folders;
                    if (progress==null || since.ElapsedMilliseconds<130) return;
                    since.Restart();
                    progress(new ScanProgress(Files,Folders,result.Skipped,path));
                }
            }
            void Skip(string path,string reason)
            {
                lock(gate) {
                    result.Skipped++;
                    if (result.SkipExamples.Count<12) result.SkipExamples.Add(reason+"  ·  "+path);
                }
            }

            public void Read(Entry parent)
            {
                token.ThrowIfCancellationRequested();
                var prefix=parent.Parent==null ? "/" : parent.Path+"/";
                string path=root+(parent.Parent==null ? "" : parent.Path.Replace('/','\\'));
                int files=0,folders=0,step=0;
                try
                {
                    foreach(var r in LocalDirectory.Entries(path))
                    {
                        if ((step++ & 255)==0) token.ThrowIfCancellationRequested();
                        if ((step & 2047)==0) { Update(parent.Path,files,folders); files=folders=0; }
                        bool folder=(r.Attributes & FileAttributes.Directory)!=0;
                        // Cloud metadata is still useful. Never descend into name-surrogate links.
                        bool link=(r.Attributes&FileAttributes.ReparsePoint)!=0 && (r.ReparseTag&0x20000000)!=0;
                        string relative=prefix+r.Name;
                        if (link) {
                            Skip(relative,"跳过链接");
                            if (!folder) { parent.ListedComplete=false; continue; }
                        }
                        var child=new Entry(relative,r.Name,parent,folder) { Defined=true, WriteStamp=r.WriteStamp, CreationStamp=r.CreationStamp };
                        parent.Children.Add(child);
                        if(folder) { folders++; child.ListedComplete=!link; }
                        else { files++; child.Size=r.Size; child.Declared=child.Size; child.Exact=true; }
                    }
                }
                catch (Win32Exception ex)
                {
                    if (parent.Parent==null && parent.Children.Count==0) throw new IOException("无法扫描所选文件夹："+ex.Message,ex);
                    parent.ListedComplete=false;
                    Skip(parent.Path,ex.Message);
                }
                Update(parent.Path,files,folders);
            }
        }
    }

    // Enumerate names, sizes, timestamps and reparse tags without opening file bodies.
    internal static class LocalDirectory
    {
        internal struct Record
        {
            public FileAttributes Attributes;
            public uint ReparseTag;
            public long Size,WriteStamp,CreationStamp;
            public string Name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode,Pack=4)]
        unsafe struct NativeRecord
        {
            public FileAttributes Attributes;
            public long Created,Accessed,Written;
            public uint SizeHigh,SizeLow,ReparseTag,Reserved;
            public fixed char Name[260];
            fixed char alternateName[14];
            public string FileName()
            {
                fixed (char* name=Name)
                {
                    if (name[0]=='.' && (name[1]=='\0' || name[1]=='.' && name[2]=='\0')) return null;
                    int n=0;
                    while(n<260 && name[n]!='\0') n++;
                    if (n==0 || n==260) throw new Win32Exception(123);
                    return new string(name,0,n);
                }
            }
        }

        private sealed class FindHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private FindHandle() : base(true) { }
            protected override bool ReleaseHandle() { return FindClose(handle); }
        }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern uint GetFullPathName(string name,uint length,StringBuilder buffer,IntPtr unused);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern FindHandle FindFirstFileEx(string pattern,int infoLevel,out NativeRecord record,int search,IntPtr filter,int flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool FindNextFile(FindHandle handle,out NativeRecord record);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr security,int disposition,int flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] query,int len,[Out]byte[] output,int outputLen,out int written,IntPtr asyncResult);

        // StorageDeviceSeekPenaltyProperty. Ask for device properties only (no raw data access).
        // Unknown, remote and rotational devices keep a single reader to avoid seek thrashing.
        public static int ScanWidth(string path)
        {
            if (Environment.ProcessorCount<3 || path.Length<3 || path[1]!=':') return 1;
            try
            {
                if (new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed) return 1;
                using(var h=CreateFile(@"\\.\"+path.Substring(0,2),0,7,IntPtr.Zero,3,0,IntPtr.Zero))
                {
                    if (h.IsInvalid) return 1;
                    var query=new byte[12];query[0]=7;
                    var descriptor=new byte[12];int written;
                    if (DeviceIoControl(h,0x002D1400,query,query.Length,descriptor,descriptor.Length,out written,IntPtr.Zero)
                        && written>=9 && descriptor[8]==0) return Math.Min(6,Math.Max(2,Environment.ProcessorCount/2));
                }
            }
            catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(System.Security.SecurityException) {}
            return 1;
        }

        public static string FullPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("请选择本地文件夹。");
            var buffer = new StringBuilder(32768);
            uint length = GetFullPathName(path,(uint)buffer.Capacity,buffer,IntPtr.Zero);
            if (length==0) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (length>=buffer.Capacity) throw new PathTooLongException();
            var full=buffer.ToString();
            if (full.StartsWith(@"\\?\",StringComparison.Ordinal)) return full;
            if (full.StartsWith(@"\\",StringComparison.Ordinal)) return @"\\?\UNC\"+full.Substring(2);
            return @"\\?\"+full;
        }

        public static IEnumerable<Record> Entries(string path)
        {
            NativeRecord native;
            var pattern=path+@"\*";
            // Basic omits unused 8.3 names. Network providers benefit from LARGE_FETCH.
            int flags=path.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            var handle=FindFirstFileEx(pattern,1,out native,0,IntPtr.Zero,flags);
            int error=Marshal.GetLastWin32Error();
            if(handle.IsInvalid && (error==87 || error==50 || error==1)) {
                handle.Dispose();
                handle=FindFirstFileEx(pattern,0,out native,0,IntPtr.Zero,0);
                error=Marshal.GetLastWin32Error();
            }
            using(handle) {
                if (handle.IsInvalid) {
                    if (error==2) yield break;
                    throw new Win32Exception(error);
                }
                do {
                    string name=native.FileName();
                    if(name!=null) yield return new Record { Name=name,Attributes=native.Attributes,ReparseTag=native.ReparseTag,
                        Size=((long)native.SizeHigh<<32)|native.SizeLow,WriteStamp=native.Written,CreationStamp=native.Created };
                } while(FindNextFile(handle,out native));
                int lastError=Marshal.GetLastWin32Error();
                if (lastError!=18) throw new Win32Exception(lastError);
            }
        }
    }
}
