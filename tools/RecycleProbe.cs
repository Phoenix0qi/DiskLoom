using System;
using System.IO;
using System.Threading;
namespace DirectoryAtlas
{
    // Explicitly opt in. Only a new test file created inside a new system-temp directory is recycled.
    internal static class Verification
    {
        [STAThread] static void Main(string[] args)
        {
            if(args.Length!=1 || args[0]!="--test-file") throw new ArgumentException("Pass --test-file");
            string dir=Path.Combine(Path.GetTempPath(),"DiskLoom-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"DiskLoom 回收站测试 "+Guid.NewGuid().ToString("N").Substring(0,8)+".txt");
            File.WriteAllText(file,"Generated DiskLoom test file. No user data.");
            try {
                var data=Snapshot.Scan(dir,CancellationToken.None,null);
                var action=new PlanStep(data.Root.Children[0],PlanAction.Recycle);
                var confirmed=PlanExecutor.Prepare(data,new[]{action},CancellationToken.None);
                var receipt=confirmed.Run(CancellationToken.None,null);
                Console.WriteLine(receipt.Details());
                if(File.Exists(file) || receipt.Done.Count!=1 || receipt.Error!=null) Environment.ExitCode=2;
                else Console.WriteLine("OK shell confirmed recycle");
            } finally {
                if (File.Exists(file)) File.Delete(file);
                Directory.Delete(dir,false);
            }
        }
    }
}
