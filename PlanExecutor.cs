using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    internal sealed class PlanReceipt
    {
        internal readonly List<PlanStep> Done=new List<PlanStep>();
        internal readonly List<string> Created=new List<string>();
        internal readonly Dictionary<string,long> CreatedAt=new Dictionary<string,long>(PlanPath.Comparer);
        internal string Error;
        internal bool Stopped;
        internal int Total;
        internal string Summary
        {
            get {
                string headline=Stopped ? "已停止" : Error!=null ? "操作中断" : "执行完成";
                return headline+"  ·  成功 "+Done.Count+" / "+Total+" 项"+
                    (Error==null ? "" : "\n"+Error);
            }
        }
        internal string Details()
        {
            var text=new StringBuilder(Summary);
            foreach(var step in Done) text.Append("\n").Append(step.Source.Path).Append("  →  ").Append(step.Target??"Windows 回收站");
            if(Created.Count>0) text.Append("\n新建目录  ").Append(String.Join("、",Created));
            return text.ToString();
        }
    }

    // A snapshot, file name, prompt or saved draft cannot initiate disk I/O. Only ConfirmedPlan
    // objects prepared for the original local scan are accepted, and they are single-use.
    internal sealed class ConfirmedPlan
    {
        readonly PlanStep[] steps;
        readonly string root;
        readonly Snapshot snapshot;
        int consumed;
        internal int Count { get { return steps.Length; } }
        internal int BinCount { get { return steps.Count(x=>x.Action==PlanAction.Recycle); } }
        internal string Root { get { return root; } }
        internal IEnumerable<PlanStep> Steps { get { return steps.Select(x=>x); } }
        internal ConfirmedPlan(Snapshot data,string root,PlanStep[] steps) {snapshot=data;this.root=root;this.steps=steps;}
        internal PlanReceipt Run(CancellationToken token,Action<int,string> progress)
        {
            if(Interlocked.Exchange(ref consumed,1)!=0) throw new InvalidOperationException("计划已经执行，请重新核对。");
            var receipt=new PlanReceipt{Total=steps.Length};
            try
            {
                // Validate the whole batch again after the human has read the preview.
                PlanExecutor.Check(snapshot,steps,token);
                foreach(var step in steps)
                {
                    token.ThrowIfCancellationRequested();
                    if(progress!=null) progress(receipt.Done.Count,step.Source.Name);
                    token.ThrowIfCancellationRequested();
                    PlanExecutor.VerifyRoot(snapshot,root);
                    string from=PlanExecutor.PathAt(root,step.Source.Path);
                    if(step.Action==PlanAction.Move) {
                        PlanExecutor.CheckDestination(snapshot,root,step,receipt);
                        PlanExecutor.MakeFolders(root,step.Folder,receipt,token);
                        string to=PlanExecutor.PathAt(root,step.Target);
                        PlanExecutor.VerifySource(root,step.Source,token);
                        PlanExecutor.CheckDestination(snapshot,root,step,receipt);
                        token.ThrowIfCancellationRequested();
                        PlanExecutor.Move(from,to);
                    } else {
                        PlanExecutor.VerifySource(root,step.Source,token);
                        token.ThrowIfCancellationRequested();
                        if (!Shell.Recycle(from)) throw new OperationCanceledException();
                    }
                    receipt.Done.Add(step);
                }
            }
            catch(OperationCanceledException) {receipt.Stopped=true;}
            catch(Exception ex) {receipt.Error=ex.Message;}
            return receipt;
        }
    }

    internal static class PlanExecutor
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool MoveFileEx(string existing,string next,uint flags);

        // No copy fallback. Never replace an existing file, including after a racing change.
        internal static void Move(string from,string to)
        {
            if (!MoveFileEx(from,to,0)) throw new IOException("无法移动 "+Path.GetFileName(from)+"。"+new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        internal static bool CanApply(Snapshot data)
        {
            return data!=null && data.Parent==null && data.LiveScan && !String.IsNullOrWhiteSpace(data.ScannedRoot) &&
                String.Equals(data.ScannedRoot,data.RootPath,StringComparison.Ordinal);
        }
        static bool Under(string path,string parent)
        {
            if (String.IsNullOrWhiteSpace(parent)) return false;
            string prefix=parent.TrimEnd('\\');
            return PlanPath.Comparer.Equals(path.TrimEnd('\\'),prefix) || path.StartsWith(prefix+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static readonly string[] Protected={
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetEnvironmentVariable("ProgramW6432")
        };
        internal static string PathAt(string root,string path)
        {
            PlanPath.Validate(path);
            if(path=="/") return root;
            var full=Path.GetFullPath(Path.Combine(root,path.Substring(1).Replace('/','\\')));
            if(!Under(full,root) || PlanPath.Comparer.Equals(full,root) || full.Length>=248)
                throw new IOException("目标超出范围或路径太长，请使用更短的本机目录。");
            foreach(var p in Protected) if(Under(full,p)) throw new IOException("操作涉及系统或应用目录，已阻止。"+full);
            string drive=Path.GetPathRoot(full);
            foreach(string name in new[]{"$Recycle.Bin","System Volume Information","Recovery","Boot","EFI","WindowsApps"})
                if (Under(full,Path.Combine(drive,name))) throw new IOException("不能整理受保护的系统目录。");
            return full;
        }

        static bool Attributes(string path,out FileAttributes attrs)
        {
            try {attrs=File.GetAttributes(path);return true;}
            catch(FileNotFoundException){attrs=0;return false;}
            catch(DirectoryNotFoundException){attrs=0;return false;}
        }

        internal static void RequireOrdinary(string path,FileAttributes attrs,bool folder)
        {
            const FileAttributes remote=FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x440000;
            if ((attrs&remote)!=0) throw new IOException("跳过链接、占位符或云目录。"+path);
            if((attrs&FileAttributes.System)!=0 && !PlanPath.Comparer.Equals(path,Path.GetPathRoot(path)))
                throw new IOException("跳过系统项目。"+path);
            if (((attrs&FileAttributes.Directory)!=0)!=folder) throw new IOException("项目种类已变化。"+path);
        }
        static string RootOf(Snapshot data)
        {
            if(!CanApply(data)) throw new InvalidOperationException("仅本次本机扫描允许执行。请先扫描真实目录，再载入或新建计划。");
            string path=Path.GetFullPath(data.ScannedRoot);
            if(path.Length<3 || path[1]!=':' || new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed)
                throw new IOException("只能在本机固定磁盘的扫描范围内执行。");
            string drive=Path.GetPathRoot(path);
            if(path.Length>3) path=path.TrimEnd('\\');
            foreach(string p in Protected) if (Under(path,p)) throw new IOException("请选择个人数据目录，不能直接整理系统或应用目录。");
            VerifyRoot(data,path);
            RequireOrdinary(drive,File.GetAttributes(drive),true);
            string current=drive;
            foreach(string part in path.Substring(drive.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries)) {
                current=Path.Combine(current,part);
                RequireOrdinary(current,File.GetAttributes(current),true);
            }
            return path;
        }
        internal static void VerifyRoot(Snapshot data,string root)
        {
            if(!CanApply(data) || data.Root.CreationStamp==0 ||
               Directory.GetCreationTimeUtc(root).ToFileTimeUtc()!=data.Root.CreationStamp)
                throw new IOException("扫描位置已变化或无法验证。请重新扫描。");
        }

        static void CheckParents(string root,string folder,bool mayCreate)
        {
            RequireOrdinary(root,File.GetAttributes(root),true);
            if(folder=="/") return;
            string path="/";
            foreach(var name in folder.Substring(1).Split('/')) {
                path=PlanPath.Join(path,name);
                string full=PathAt(root,path);FileAttributes attrs;
                if (!Attributes(full,out attrs)) {
                    if (mayCreate) return;
                    throw new DirectoryNotFoundException("上级目录已变化。"+path);
                }
                RequireOrdinary(full,attrs,true);
            }
        }

        internal static void CheckDestination(Snapshot data,string root,PlanStep step,PlanReceipt receipt)
        {
            CheckParents(root,step.Folder,true);
            foreach(string path in PlanPath.Lineage(step.Folder)) {
                if(path=="/")break;
                string full=PathAt(root,path);
                Entry seen;
                long created;
                if(data.Index.TryGetValue(path,out seen))created=seen.CreationStamp;
                else if(receipt==null || !receipt.CreatedAt.TryGetValue(path,out created)) {
                    FileAttributes attrs;
                    if(Attributes(full,out attrs))
                        throw new IOException("扫描后出现了新的目标目录，请重新扫描。"+path);
                    continue;
                }
                if(created==0 || !Directory.Exists(full) || Directory.GetCreationTimeUtc(full).ToFileTimeUtc()!=created)
                    throw new IOException("目标目录已变化，请重新扫描。"+path);
            }
            string to=PathAt(root,step.Target); FileAttributes a;
            if(Attributes(to,out a)) throw new IOException("目标已存在，不会覆盖。"+to);
        }

        internal static void MakeFolders(string root,string folder,PlanReceipt receipt,CancellationToken token)
        {
            if(folder=="/") return;
            string path="/";
            foreach(string component in folder.Substring(1).Split('/'))
            {
                token.ThrowIfCancellationRequested();
                path=PlanPath.Join(path,component);
                string dest=PathAt(root,path);FileAttributes a;
                if(!Attributes(dest,out a)) {
                    Directory.CreateDirectory(dest);
                    receipt.Created.Add(path);
                    receipt.CreatedAt[path]=Directory.GetCreationTimeUtc(dest).ToFileTimeUtc();
                    a=File.GetAttributes(dest);
                }
                RequireOrdinary(dest,a,true);
            }
        }

        static IOException Changed(Entry e) {return new IOException("项目或目录内容已变化，请重新扫描。"+e.Path);}
        internal static void VerifySource(string root,Entry source,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string full=PathAt(root,source.Path);
            if(source.Parent==null || !source.Exact || source.WriteStamp==0) throw Changed(source);
            CheckParents(root,source.Parent.Path,false);
            RequireOrdinary(full,File.GetAttributes(full),source.Folder);
            if (Under(typeof(PlanExecutor).Assembly.Location,full) || Under(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),full))
                throw new IOException("不能移动正在运行的程序或整个用户目录。");
            FileSystemInfo info=source.Folder ? (FileSystemInfo)new DirectoryInfo(full) : new FileInfo(full);
            info.Refresh();
            // NTFS parent directory indexes may lag a directory's own last-write time.
            // For folders use creation time and re-enumerate the complete subtree instead.
            if(!info.Exists || (!source.Folder && info.LastWriteTimeUtc.ToFileTimeUtc()!=source.WriteStamp) || info.CreationTimeUtc.ToFileTimeUtc()!=source.CreationStamp ||
                (!source.Folder && ((FileInfo)info).Length!=source.Size)) throw Changed(source);
            if(!source.Folder) return;
            var queue=new Stack<Entry>(); queue.Push(source);
            while(queue.Count>0) {
                var dir=queue.Pop();
                if(!dir.Exact || dir.Remainder!=0 || dir.ListedComplete!=true) throw Changed(dir);
                var left=new Dictionary<string,Entry>(StringComparer.Ordinal);
                foreach(var c in dir.Children) {token.ThrowIfCancellationRequested();left.Add(c.Name,c);}
                string native=LocalDirectory.FullPath(PathAt(root,dir.Path));
                foreach(var record in LocalDirectory.Entries(native)) {
                    token.ThrowIfCancellationRequested();
                    Entry entry;
                    if(!left.TryGetValue(record.Name,out entry)) throw Changed(dir);
                    left.Remove(record.Name);
                    RequireOrdinary(entry.Path,record.Attributes,entry.Folder);
                    if((!entry.Folder && entry.WriteStamp!=record.WriteStamp) || entry.CreationStamp!=record.CreationStamp ||
                        (!entry.Folder && entry.Size!=record.Size)) throw Changed(entry);
                    if(entry.Folder) queue.Push(entry);
                }
                if(left.Count!=0) throw Changed(dir);
            }
        }

        internal static string Check(Snapshot source,PlanStep[] steps,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string root=RootOf(source);
            if(steps.Length==0) throw new InvalidOperationException("预演中没有可执行的操作。");
            PlanBook.Validate(source,steps);
            foreach(var step in steps)
            {
                VerifySource(root,step.Source,token);
                if(step.Action==PlanAction.Move) {
                    CheckDestination(source,root,step,null);
                }
            }
            return root;
        }

        internal static ConfirmedPlan Prepare(Snapshot source,IEnumerable<PlanStep> steps,CancellationToken token)
        {
            var list=steps.OrderBy(x=>x.Action==PlanAction.Move?0:1).ToArray();
            string root=Check(source,list,token);
            return new ConfirmedPlan(source,root,list);
        }
    }
}
