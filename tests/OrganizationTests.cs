using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static void Check(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException(label);
            Console.WriteLine("OK "+label);
        }
        static void Block(Action f,string label)
        {
            bool blocked=false;
            try {f();} catch(IOException){blocked=true;} catch(InvalidDataException){blocked=true;} catch(InvalidOperationException){blocked=true;}
            Check(blocked,label);
        }
        static void CheckTree(Entry folder)
        {
            if(folder.Size!=folder.Children.Sum(c=>c.Size)+folder.Remainder ||
                folder.FileCount!=folder.Children.Sum(c=>c.Folder?c.FileCount:1) ||
                folder.DirCount!=folder.Children.Sum(c=>c.Folder?c.DirCount+1:0)) throw new Exception("wrong totals "+folder.Path);
            long[] sum=new long[FileTypes.Count];
            foreach(var e in folder.Children) {
                if(!e.Path.Equals(PlanPath.Join(folder.Path,e.Name),StringComparison.Ordinal)) throw new Exception("wrong child path "+e.Path);
                FileTypes.Accumulate(sum,e);
                if(e.Folder) CheckTree(e);
            }
            if (!sum.SequenceEqual(folder.TypeBytes)) throw new Exception("wrong composition "+folder.Path);
        }

        static void Forecast()
        {
            var data=Snapshot.Open(null);
            var a=data.Index["/影像档案/访谈原片"];
            var b=data.Index["/文献/扫描本.pdf"];
            var c=data.Index["/空文件.txt"];
            var ordered=data.Root.Ordered.ToList();
            long original=data.Root.Size;
            var actions=new[]{new PlanStep(a,PlanAction.Move,"/新建/影片"),new PlanStep(b,PlanAction.Recycle),new PlanStep(c,PlanAction.Move,"/新建/影片")};
            var p=new Projection(data,actions);
            Check(p.Moved==a.Size && p.Removed==b.Size && p.Root.Size==original-b.Size,"moves conserve bytes and removals reduce the logical total once");
            Check(p.Find("/影像档案/访谈原片")==null && p.Find("/新建/影片/访谈原片/上午场.mov").Size==3221225472L && p.Find("/文献/扫描本.pdf")==null,"project moved subtrees lazily");
            Check(p.Find("/新建/影片").FileCount==3 && p.Find("/音频工程").Remainder==536870912L,"zero-byte files and partially listed folders");
            CheckTree(p.Root);
            var order=p.Root.Ordered;
            Check(data.Root.Size==original && ordered.SequenceEqual(data.Root.Ordered) && data.Index[a.Path]==a && a.Parent.Path=="/影像档案","source untouched after expanding projection");
            Check(p.AfterPath(a.Path+"/下午场.mov")=="/新建/影片/访谈原片/下午场.mov" && p.AfterPath(b.Path)==null,"before/after selection mapping");
            Block(()=>PlanExecutor.Prepare(data,actions,CancellationToken.None),"imported/example scans cannot execute");
            Block(()=>new Projection(data,new[]{new PlanStep(a,PlanAction.Move,a.Path+"/child")}),"recursive move");
            Block(()=>new Projection(data,new[]{actions[0],new PlanStep(a.Children[0],PlanAction.Recycle)}),"overlapping parents");
            Block(()=>new Projection(data,new[]{new PlanStep(b,PlanAction.Move,"/空文件.txt")}),"destination is a file");
            Block(()=>new Projection(data,new[]{new PlanStep(b,PlanAction.Move,"/文献")}),"already there");
            Block(()=>new Projection(data,new[]{new PlanStep(b,PlanAction.Recycle,null,"",true)}),"AI cannot recycle");
            Block(()=>new Projection(data,new[]{new PlanStep(data.Root,PlanAction.Move,"/x")}),"root cannot move");
            Block(()=>new Projection(data,new[]{new PlanStep(Snapshot.Open(null).Index[b.Path],PlanAction.Recycle)}),"foreign object");
            foreach(var path in new[]{"/x//y","/x/.","/x/../y","/aux.txt","/COM¹","/PRN","/foo:bar","/test ","//remote","C:\\path","/dir\\child","/abc\u202Etxt","/a/."})
                Block(()=>PlanPath.Validate(path),"blocked path #"+path.Length);
            Check(new RecycleBin.Sink().PreDeleteItem(0,IntPtr.Zero)<0,"reject permanent shell deletion");
        }

        static void Disk(string root)
        {
            var token=CancellationToken.None;
            string a=Path.Combine(root,"A"), b=Path.Combine(root,"B"), c=Path.Combine(root,"C");
            Directory.CreateDirectory(a);Directory.CreateDirectory(b);Directory.CreateDirectory(c);
            var x=Path.Combine(a,"first.txt");
            var y=Path.Combine(a,"second.txt");
            File.WriteAllText(x,"First");File.WriteAllText(y,"Second");
            var data=Snapshot.Scan(root,token,null);
            var s1=new PlanStep(data.Index["/A/first.txt"],PlanAction.Move,"/B");
            var s2=new PlanStep(data.Index["/A/second.txt"],PlanAction.Move,"/C");
            var plan=PlanExecutor.Prepare(data,new[]{s1,s2},token);
            File.WriteAllText(y,"Other!");
            File.SetLastWriteTimeUtc(y,DateTime.UtcNow.AddMinutes(-1));
            var changed=plan.Run(token,null);
            Check(changed.Done.Count==0 && File.Exists(x) && changed.Error!=null,"second file changed at same length blocks entire batch");
            Block(()=>plan.Run(token,null),"preflight ticket is single-use");
            data=Snapshot.Scan(root,token,null);
            var directory=new PlanStep(data.Index["/A"],PlanAction.Move,"/C");
            var nested=PlanExecutor.Prepare(data,new[]{directory},token);
            var t=Path.Combine(a,"extra");
            File.WriteAllText(t,"EXTRA");
            Directory.SetLastWriteTimeUtc(a,DateTime.FromFileTimeUtc(directory.Source.WriteStamp));
            Check(nested.Run(token,null).Done.Count==0 && File.Exists(t),"new nested children veto directory operation");
            File.Delete(t);
            var collision=Path.Combine(b,"FIRST.TXT");
            File.WriteAllText(collision,"Collision");
            Block(()=>PlanExecutor.Prepare(data,new[]{new PlanStep(data.Index["/A/first.txt"],PlanAction.Move,"/B")},token),"live collision not present at scan time");
            Check(File.ReadAllText(collision)=="Collision","target never overwritten");
            data=Snapshot.Scan(root,token,null);
            Block(()=>new Projection(data,new[]{new PlanStep(data.Index["/A/first.txt"],PlanAction.Move,"/B")}),"collision in projection is case-insensitive");
            File.Delete(collision);
            data=Snapshot.Scan(root,token,null);
            s1=new PlanStep(data.Index["/A/first.txt"],PlanAction.Move,"/B");
            s2=new PlanStep(data.Index["/A/second.txt"],PlanAction.Move,"/C");
            plan=PlanExecutor.Prepare(data,new[]{s1,s2},token);
            var stop=new CancellationTokenSource();
            var cancelled=plan.Run(stop.Token,(n,name)=>{if(n==1)stop.Cancel();});
            Check(cancelled.Stopped && cancelled.Done.Count==1 && File.ReadAllText(Path.Combine(b,"first.txt"))=="First" && File.Exists(y),"cancellation between operations, exact receipt");
            data=Snapshot.Scan(root,token,null);
            s1=new PlanStep(data.Index["/B/first.txt"],PlanAction.Move,"/新建/目标");
            s2=new PlanStep(data.Index["/A"],PlanAction.Move,"/C");
            var preview=new Projection(data,new[]{s1,s2});
            CheckTree(preview.Root);
            var result=PlanExecutor.Prepare(data,new[]{s1,s2},token).Run(token,null);
            Check(result.Done.Count==2 && result.Created.Count==2 && result.Error==null && !Directory.Exists(a),"real file and directory moves to new and existing targets");
            var after=Snapshot.Scan(root,token,null);
            Check(after.Root.Size==preview.Root.Size && after.Root.DirCount==preview.Root.DirCount && after.Root.FileCount==preview.Root.FileCount &&
                after.Index.All(kv=>preview.Find(kv.Key).Size==kv.Value.Size),"rescan matches simulation for every path and byte");
            s1=new PlanStep(after.Index["/新建/目标/first.txt"],PlanAction.Move,"/B");
            s2=new PlanStep(after.Index["/C/A/second.txt"],PlanAction.Move,"/B");
            var race=PlanExecutor.Prepare(after,new[]{s1,s2},token);
            string occupied=Path.Combine(b,"second.txt");
            var partial=race.Run(token,(n,name)=>{if(n==1)File.WriteAllText(occupied,"existing");});
            Check(partial.Done.Count==1 && partial.Error!=null && File.ReadAllText(occupied)=="existing" && File.Exists(Path.Combine(c,"A","second.txt")),"late collision reports partial success and preserves both files");
            after.RootPath=a;
            Check(!PlanExecutor.CanApply(after),"relink invalidates execution");
        }

        [STAThread] static void Main()
        {
            Forecast();
            string root=Path.Combine(Path.GetTempPath(),"DiskLoom-safe-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {Disk(root);}
            catch(Exception ex){ Console.WriteLine(ex.GetType().Name+" "+ex.Message); Console.WriteLine(ex.StackTrace); Environment.ExitCode=1; }
            finally {Directory.Delete(root,true);}
        }
    }
}
