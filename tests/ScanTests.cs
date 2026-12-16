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
        static void Check(bool value,string label)
        {
            if (!value) throw new InvalidOperationException(label);
            Console.WriteLine("OK "+label);
        }
        static Snapshot Read(string input)
        {
            return Snapshot.Read(new MemoryStream(Encoding.UTF8.GetBytes(input)),false,true);
        }
        static void Reject(string line)
        {
            try {Read("{\"name\":\"test\"}\n"+line);}
            catch(InvalidDataException) {return;}
            throw new Exception("Invalid row accepted");
        }
        static void Main()
        {
            string root=Path.Combine(Path.GetTempPath(),"loom-scan-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var cases=new Dictionary<string,int>{
                    {"/src/view.ts",5},{"/src/globals.d.ts",5},{"/src/.gitignore",5},{"/src/Dockerfile",5},
                    {"/src/CMakeLists.txt",5},{"/src/README",3},{"/src/tsconfig.json",5},{"/src/.env.test",5},
                    {"/HLS/show.m3u8",0},{"/HLS/part01.ts",0},{"/Photos/logo.PSB",7},{"/Photos/lake.HEIC",1},
                    {"/Photos/IMG_01.CR3",1},{"/Debug/calc.obj",6},{"/Scene/house.obj",7},{"/Scene/house.mtl",7},
                    {"/models/tokenizer.json",5},{"/models/model.bin",9},{"/models/local.safetensors",9},
                    {"/Other/missing.bin",8},{"/Other/unknown",8},{"/下载/book.epub",3},{"/下载/乐谱.pdf.crdownload",10},
                    {"/下载/文字.woff2",11},{"/下载/内容.7z.001",4},{"/下载/图像.tar.zst",4},{"/下载/发行.msixbundle",6},
                    {"/下载/🌕.mp3",2},{"/下载/日记.txt",3},{"/下载/项目.ndjson",9},{"/照片/movie.mkv",0}
                };
                foreach(var pair in cases)
                {
                    var path=Path.Combine(root,pair.Key.Substring(1).Replace('/','\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path,new byte[100+pair.Value]);
                }
                Directory.CreateDirectory(Path.Combine(root,"Empty"));
                var token=CancellationToken.None;
                var reports=new List<ScanProgress>();
                var a=Snapshot.Scan(root,token,reports.Add,1);
                var b=Snapshot.Scan(root,token,null,5);
                Check(a.Index.Keys.SequenceEqual(b.Index.Keys) && a.Root.Size==b.Root.Size && b.Root.FileCount==cases.Count && a.LiveScan,"single/parallel structural parity");
                Check(reports.First().Files==0 && reports.Last().Files==cases.Count && reports.Last().Folders==b.Root.DirCount,"progress totals");
                foreach(var p in cases)
                {
                    var entry=b.Index[p.Key];
                    if(FileTypes.Of(entry)!=p.Value) throw new Exception("wrong type "+p.Key);
                    var info=new FileInfo(Path.Combine(root,p.Key.Substring(1).Replace('/','\\')));
                    if(entry.WriteStamp!=info.LastWriteTimeUtc.ToFileTimeUtc() || entry.CreationStamp!=info.CreationTimeUtc.ToFileTimeUtc()) throw new Exception("timestamp mismatch");
                }
                Check(b.Index["/照片"].Kind=="视频目录","folder tag follows contents");
                Check(b.Index["/Empty"].Exact && b.Index["/Empty"].Size==0,"empty folder");
                var breakdown=Analysis.TypeBreakdown(b.Root,token);
                Check(breakdown.Item2.First(x=>x.Extension=="ts").Category==-1,"mixed extension does not miscount");
                for(int k=0;k<FileTypes.Count;k++) {
                    int count=cases.Values.Count(v=>v==k);
                    if(breakdown.Item1[k]!=count || b.Root.TypeBytes[k]!=count*(100+k) ||
                        SearchIndex.Count(b,b.Root,"类型:"+FileTypes.Names[k],token)!=count)
                        throw new Exception("inconsistent type "+k);
                }
                Check(b.Root.TypeBytes.Sum()==b.Root.Size,"31 fixtures agree in search, chart and statistics");
                var saved=Path.Combine(root,"demo.jsonl.gz");
                b.SaveGzip(saved,token);
                var copy=Snapshot.Open(saved);
                Check(copy.RootPath==null,"physical folder omitted from default export");
                b.SaveGzip(saved,token,true);var tagged=Snapshot.Open(saved);
                Check(tagged.RootPath==b.RootPath && !tagged.LiveScan,"including root metadata cannot authorize execution");
                Check(!copy.LiveScan && copy.Root.TypeBytes.SequenceEqual(b.Root.TypeBytes) && copy.Root.Size==b.Root.Size,"snapshot roundtrip, no execution authority");
                Check(copy.Index.Keys.All(p=>b.Index.ContainsKey(p)),"UTF-8 paths roundtrip");
                var incomplete=Read("{\"name\":\"x\"}\r{\"path\":\"/images\",\"kind\":\"folder\",\"bytes\":5000}\r\n{\"path\":\"/images/f.jpg\",\"kind\":\"file\",\"bytes\":5}");
                Check(incomplete.Index["/images"].Kind=="明细不足" && incomplete.Root.TypeBytes.Sum()==5,"partial folder uncertainty");
                var large=Read("{\"name\":\"x\"}\n"+new String(' ',33000)+"{\"path\":\"/a\\\"b\",\"kind\":\"file\",\"bytes\":5000000000}");
                Check(large.Root.Size==5000000000L && large.Index.ContainsKey("/a\"b"),"escaped, wide and 64-bit rows");
                Reject("{\"path\":\"/../file\",\"kind\":\"file\",\"bytes\":1}");
                Reject("{\"path\":\"/x\",\"kind\":\"file\",\"bytes\":-1}");
                Reject("{\"path\":\"/x\",\"kind\":\"file\",\"bytes\":9223372036854775808}");
                Reject("{\"path\":\"/x\",\"kind\":\"file\",\"bytes\":1}\n{\"path\":\"/x\",\"kind\":\"file\",\"bytes\":1}");
                Reject(new string('a',1048577));
                Check(true,"invalid rows and decompression limits");
                var source=new CancellationTokenSource();
                bool cancelled=false;
                try { Snapshot.Scan(root,source.Token,_=>source.Cancel(),4); } catch(OperationCanceledException){cancelled=true;}
                Check(cancelled,"scan cancels before publishing");
                Console.WriteLine("Auto readers for test volume: "+LocalDirectory.ScanWidth(root));
            }
            finally { Directory.Delete(root,true); }
        }
    }
}
