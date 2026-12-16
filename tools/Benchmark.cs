using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Text;
using System.Globalization;

namespace DirectoryAtlas
{
    // Identical generated inputs for release-to-release comparisons. Never records real paths.
    internal static class Verification
    {
        static string root;
        static void Prepare()
        {
            var small = Path.Combine(root, "fanout");
            for (int i = 0; i < 2048; i++) {
                var folder = Path.Combine(small, (i / 64).ToString(), i.ToString());
                Directory.CreateDirectory(folder);
                for (int j = 0; j < 16; j++) {
                    var f = Path.Combine(folder, j + (j % 2 == 0 ? ".txt" : ".png"));
                    if (!File.Exists(f)) using (File.Create(f)) {}
                }
            }
            var wide = Path.Combine(root, "wide");
            Directory.CreateDirectory(wide);
            for (int j = 0; j < 8192; j++) {
                var f = Path.Combine(wide, "screenshot_" + j + ".png");
                if (!File.Exists(f)) using (File.Create(f)) {}
            }
            using (var f = new StreamWriter(Path.Combine(root, "fixture.jsonl"),false,new UTF8Encoding(false))) {
                f.WriteLine("{\"version\":1,\"name\":\"Fixture\",\"complete\":true}");
                for (int i = 0; i < 120000; i++)
                    f.WriteLine("{\"path\":\"/Studio/Folder-" + (i / 96) + "/镜头_" + i + (i % 5 == 0 ? ".mov" : ".webp") + "\",\"kind\":\"file\",\"bytes\":" + (4321L * i + 7) + "}");
            }
        }
        static void Measure(string label, int n, Func<Snapshot> work)
        {
            var samples = new long[n]; long size = 0, managed = 0; int files = 0, dirs = 0;
            for (int i=-1; i<n; i++) {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                var start = GC.GetTotalMemory(false);
                var clock = Stopwatch.StartNew();
                var data = work();
                clock.Stop();
                size=data.Root.Size; files=data.Root.FileCount; dirs=data.Root.DirCount;
                if (i>=0) samples[i] = clock.ElapsedMilliseconds;
                managed = GC.GetTotalMemory(false)-start;
                GC.KeepAlive(data); data = null;
            }
            Array.Sort(samples);
            Console.WriteLine("{0}: median {1}ms [{2}], {3} dirs {4} files {5} bytes, heap delta {6} KiB",
                label,samples[n/2],String.Join(",",samples),dirs,files,size,managed/1024);
        }
        static void Main(string[] args) {
            if (args.Length == 1 && args[0]=="prepare") {
                root=Path.Combine(Path.GetTempPath(),"DiskLoom-benchmark-"+Guid.NewGuid().ToString("N"));
                if(Directory.Exists(root))throw new IOException("Please retry with a fresh directory.");
                Prepare();
                File.WriteAllText(Path.Combine(root,"fixture.id"),"DiskLoom-v3");
                Console.WriteLine(root);
                return;
            }
            if (args.Length<1 || !Directory.Exists(args[0])) throw new Exception("Run prepare first, then pass its output directory.");
            root=Path.GetFullPath(args[0]);
            if (File.ReadAllText(Path.Combine(root,"fixture.id"))!="DiskLoom-v3") throw new InvalidDataException("Expected a generated fixture.");
            var token=CancellationToken.None;
            Measure("fanout",7,()=>Snapshot.Scan(Path.Combine(root,"fanout"),token,_=>{}));
            Measure("wide",7,()=>Snapshot.Scan(Path.Combine(root,"wide"),token,_=>{}));
            if (args.Length > 1 && args[1]=="scan") return;
            Measure("JSONL",3,()=>Snapshot.Open(Path.Combine(root,"fixture.jsonl"),token));
            var current=Snapshot.Open(Path.Combine(root,"fixture.jsonl"),token);
            string temp=Path.Combine(root,"export-"+Guid.NewGuid().ToString("N")+".jsonl.gz");
            Measure("GZip save",3,()=>{current.SaveGzip(temp,token);return current;});
            Measure("GZip load",3,()=>Snapshot.Open(temp,token));
            if (args.Length>1 && File.Exists(args[1])) Measure("External metadata",1,()=>Snapshot.Open(args[1],token));
        }
    }
}
