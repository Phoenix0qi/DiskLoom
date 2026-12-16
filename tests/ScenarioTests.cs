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
        const long GiB=1073741824L;
        static readonly CancellationToken token=CancellationToken.None;
        static void Check(bool value,string description) {
            if(!value)throw new Exception(description);
            Console.WriteLine("OK "+description);
        }
        static void Invalid(Action action,string description) {
            try { action(); }
            catch(IOException) {Check(true,description);return;}
            catch(InvalidDataException) {Check(true,description);return;}
            throw new Exception("Should have rejected "+description);
        }
        static void Tour()
        {
            var sample=Snapshot.Tour();
            var earlier=Snapshot.Tour(true);
            Check(sample.Root.Size==128*GiB && sample.Root.FileCount==961 && sample.Root.DirCount==19 &&
                  earlier.Root.Size==110*GiB && earlier.Root.FileCount==959 && !PlanExecutor.CanApply(sample),"demo data matches the user guide");
            var plan=sample.TourPlan();
            for(int bitmap=0;bitmap<16;bitmap++) {
                var subset=plan.Where((s,n)=>(bitmap & (1<<n))!=0).ToList();
                var projected=new Projection(sample,subset);
                long moved=new[]{8,4,2}.Where((s,n)=>(bitmap & (1<<n))!=0).Sum()*GiB;
                long removed=(bitmap&8)==0?0:12*GiB;
                if(projected.Root.Size!=128*GiB-removed || projected.Moved!=moved || projected.Removed!=removed ||
                    projected.Root.FileCount!=(removed>0?960:961) || projected.Root.TypeBytes.Sum()!=projected.Root.Size ||
                    projected.Find("/下载").Size!=26*GiB-moved-removed || sample.Root.Size!=128*GiB)throw new Exception("Invalid prediction");
                foreach(var item in projected.Root.Children)
                    if(item.Size!=item.Children.Sum(c=>c.Size))throw new Exception("Directory changed twice");
            }
            Check(true,"16 permutations of the public rehearsal match file counts, types and sizes");
            var a=sample.Index["/下载/海岸航拍.mov"];
            var b=sample.Index["/下载/配乐合集.zip"];
            string deep="/"+String.Join("/",Enumerable.Repeat("x",220));
            var branched=new Projection(sample,new[]{new PlanStep(a,PlanAction.Move,deep),new PlanStep(b,PlanAction.Move,deep+"/z")});
            Check(branched.Root.DirCount==sample.Root.DirCount+221 && branched.Find("/x").DirCount==220 &&
                branched.Find(deep).Size==12*GiB && branched.Find(deep+"/z").Size==4*GiB,"deep destination creation and shared parent totals");
            Invalid(()=>PlanPath.Normalize("/归档 "),"ambiguous trailing space");
            Invalid(()=>PlanPath.Validate("/"+String.Join("/",Enumerable.Repeat("x",1200))),"extreme destination depth");
        }
        static void Many()
        {
            var root=new Entry("/","Wide",null,true){Exact=true};
            var r=new Random(845);
            for(int i=0;i<30000;i++){
                var entry=new Entry("/item"+i,"Item"+i+(i%2==0?".docx":".mp4"),root,i%47==0) {Size=r.Next(100), Exact=true};
                if(i==26728)entry.Size=450000;
                root.Children.Add(entry);root.Size+=entry.Size;
            }
            var top=root.Top(10).ToArray();
            var seven=root.Top(7).ToArray();
            var dirs=root.Top(29,true).ToArray();
            var window=root.Top(72).ToArray();
            foreach(var area in new[]{10,50000,2000000}){
                var tiles=Partition.Items(root,area,18,220);
                var total=tiles.Sum(x=>x.Size);
                var listed=tiles.SelectMany(x=>x.Members==null?new[]{x.Node}.AsEnumerable():x.Members).ToList();
                if(total!=root.Size || listed.Distinct().Count()!=root.Children.Count(e=>e.Size>0) || listed.Count!=listed.Distinct().Count())throw new Exception("Missing or double-counted tiles");
                var boxes=Partition.Layout(tiles,525,380);
                if(boxes.Count!=tiles.Count || Math.Abs(boxes.Sum(b=>b.Width*b.Height)-525*380)>1)throw new Exception("Layout coverage");
            }
            Check(true,"wide directory view preserves membership, total size and area");
            Check(top.SequenceEqual(root.Ordered.Take(10)) && seven.SequenceEqual(root.Ordered.Take(7)) &&
                dirs.SequenceEqual(root.Ordered.Where(e=>e.Folder).Take(29)) && window.SequenceEqual(root.Ordered.Take(72)),
                "bounded ranking matches complete sorting across 30,000 ties and outliers");
        }
        static void Privacy(string dir)
        {
            Check(!Shell.NeedsApproval("自然风景.JpG",false,true) && !Shell.NeedsApproval("目录",true,true) &&
                  Shell.NeedsApproval("自然风景.jpg.exe",false,true) && Shell.NeedsApproval("链接.Lnk",false,true) &&
                  Shell.NeedsApproval("宏.xlsm",false,true) && Shell.NeedsApproval("照片.jpg",false,false),
                  "opening unknown associations and mapped snapshots requires confirmation");
            Check(Shell.NeedsApproval("photo\u202Eexe.jpg",false,true) && Shell.VisiblePath("photo\u202Eexe.jpg")=="photo[U+202E]exe.jpg",
                  "direction overrides cannot disguise the confirmation path");
            var recent=Path.Combine(dir,"my-file.jsonl.gz");
            var named=Path.Combine(dir,"默认快照.jsonl.gz");
            File.WriteAllText(recent,"example");
            Settings.AddRecent(recent);
            Check(Program.DefaultFile(dir)==null && Settings.Recent().Single()==recent,"arbitrary neighbouring snapshots do not auto-open");
            File.WriteAllText(named,"example");
            Check(Program.DefaultFile(dir)==named,"named snapshot explicitly opts into opening");
            Settings.SetFlag("DiscoverNearby",false);
            Check(Program.DefaultFile(dir)==null && HomeSources.Snapshots(Settings.Recent(),dir).Count==1,"discovery switch filters both startup and home");
            Settings.SetFlag("RememberRecent",false);
            Settings.AddRecent(named);
            Check(Settings.Recent().Count==0 && !HomeSources.Snapshots(Settings.Recent(),dir).Any() && Settings.Get("Recent")==recent,
                "disabled history is hidden and ignores new paths");
            Settings.Set("Recent",null);
            Settings.SetFlag("RememberRecent",true);
            Check(Settings.Recent().Count==0 && File.Exists(recent) && File.Exists(named),"clear history preserves files");
        }
        static void Local(string dir)
        {
            string root=Directory.CreateDirectory(Path.Combine(dir,"workspace")).FullName;
            string src=Directory.CreateDirectory(Path.Combine(root,"draft")).FullName;
            string dst=Directory.CreateDirectory(Path.Combine(root,"archive")).FullName;
            var a=Path.Combine(src,"a.txt");
            var b=Path.Combine(root,"b.txt");
            var c=Path.Combine(root,"c.txt");
            var saved=Path.Combine(dir,"time.atlas-plan");
            File.WriteAllText(a,"aaaa");File.WriteAllText(b,"bbbb");File.WriteAllText(c,"cccc");
            var scan=Snapshot.Scan(root,token,null);
            var first=scan.Index["/draft"];
            var second=scan.Index["/b.txt"];
            var third=scan.Index["/c.txt"];
            var steps=new[]{new PlanStep(first,PlanAction.Move,"/archive"),new PlanStep(second,PlanAction.Recycle)};
            ReviewPlan.Save(saved,scan,new[]{first,second},x=>"待核对",token,steps);
            var reopened=ReviewPlan.Load(saved,Snapshot.Scan(root,token,null),token);
            Check(reopened.Steps.Count==2 && !File.ReadAllText(saved).Contains(root),"timestamps and subtree fingerprints round trip without a machine path");
            File.WriteAllText(a,"AAAA");File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddHours(-3));
            File.WriteAllText(b,"BBBB");File.SetLastWriteTimeUtc(b,DateTime.UtcNow.AddHours(-4));
            reopened=ReviewPlan.Load(saved,Snapshot.Scan(root,token,null),token);
            Check(reopened.ChangedActions==2 && reopened.Valid.Count==2 && reopened.Steps.Count==0,
                "same-size replacements keep review marks but never restore file or folder actions");
            var late=PlanExecutor.Prepare(scan,new[]{new PlanStep(third,PlanAction.Move,"/unexpected")},token);
            Directory.CreateDirectory(Path.Combine(root,"unexpected"));
            var result=late.Run(token,null);
            Check(result.Error!=null && result.Done.Count==0 && result.Created.Count==0 && File.Exists(c),"new directory appearing during confirmation stops execution");
            var toExisting=PlanExecutor.Prepare(scan,new[]{new PlanStep(third,PlanAction.Move,"/archive")},token);
            Directory.SetCreationTimeUtc(dst,DateTime.UtcNow.AddDays(-8));
            result=toExisting.Run(token,null);
            Check(result.Error!=null && result.Done.Count==0 && File.Exists(c),"replaced destination requires a fresh scan");
            scan=Snapshot.Scan(root,token,null);
            var select=new[]{scan.Index["/b.txt"],scan.Index["/c.txt"]};
            var approved=PlanExecutor.Prepare(scan,select.Select(e=>new PlanStep(e,PlanAction.Move,"/shared/deeper","fixture",true)),token);
            result=approved.Run(token,null);
            Check(result.Error==null && result.Done.Count==2 && result.Created.Count==2,"approved AI-originated moves can share new destinations");
            var after=Snapshot.Scan(root,token,null);
            var back=result.Done.Select(s=>new PlanStep(after.Index[s.Target],PlanAction.Move,s.Source.Parent.Path)).ToArray();
            var reverse=PlanExecutor.Prepare(after,back,token).Run(token,null);
            Check(reverse.Done.Count==2 && File.ReadAllText(b)=="BBBB" && File.ReadAllText(c)=="cccc","rehearsed reverse operation restores exact original files");
            var start=Snapshot.Scan(root,token,null);
            var before=start.Index["/draft"];
            var relocate=new PlanStep(before,PlanAction.Move,"/archive");
            var changed=PlanExecutor.Prepare(start,new[]{relocate},token).Run(token,null);
            var refreshed=Snapshot.Scan(root,token,null);
            Check(changed.Done.Count==1 && PlanIdentity.SameAfterRefresh(before,refreshed,relocate.Target,token),
                "unchanged moved tree is eligible for reverse rehearsal");
            string replaced=Path.Combine(dst,"draft","a.txt");
            File.WriteAllText(replaced,"BBBB");
            File.SetLastWriteTimeUtc(replaced,DateTime.UtcNow.AddDays(-2));
            var replacedTree=Snapshot.Scan(root,token,null);
            Check(!PlanIdentity.SameAfterRefresh(before,replacedTree,relocate.Target,token) &&
                  !PlanIdentity.SameAfterRefresh(refreshed.Index[relocate.Target],replacedTree,relocate.Target,token),
                "equal-size descendant changes veto both reverse and pending moves");
            bool cancelled=false;
            try{PlanIdentity.SameAfterRefresh(before,refreshed,relocate.Target,new CancellationToken(true));}
            catch(OperationCanceledException){cancelled=true;}
            Check(cancelled,"cancellation during post-execution verification");
            var stamp=after.Root.CreationStamp;after.Root.CreationStamp=stamp+1;
            Invalid(()=>PlanExecutor.Prepare(after,back,token),"changed scan root blocked");
        }
        [STAThread]static void Main()
        {
            string root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"DiskLoom-scenarios-"+Guid.NewGuid().ToString("N"))).FullName;
            try {Tour();Many();Privacy(root);Local(root);}
            catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
            finally {Directory.Delete(root,true);}
        }
    }
}
