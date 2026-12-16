using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static void Check(bool value,string title) {
            if(!value)throw new Exception(title);
            Console.WriteLine("OK "+title);
        }
        static bool Rejected(byte[] bytes) {
            try {Snapshot.Read(new MemoryStream(bytes),true,true);}
            catch(InvalidDataException){return true;}
            catch(IOException){return true;}
            catch(DecoderFallbackException){return true;}
            return false;
        }
        static byte[] Zip(string text)
        {
            using(var stream=new MemoryStream()) {
                using(var z=new GZipStream(stream,CompressionMode.Compress,true)) {
                    byte[] bytes=Encoding.UTF8.GetBytes(text);
                    z.Write(bytes,0,bytes.Length);
                }
                return stream.ToArray();
            }
        }
        static void Gzip(string root)
        {
            string sample=Path.Combine(root,"演示.jsonl.gz");
            Snapshot.Tour().SaveGzip(sample,CancellationToken.None);
            byte[] valid=File.ReadAllBytes(sample);
            var first=Snapshot.Read(new MemoryStream(valid),true,true);
            Check(first.Root.Size==128L*1073741824L && first.Root.FileCount==961,"full gzip snapshot");
            byte[] corrupt=(byte[])valid.Clone();
            corrupt[valid.Length-8]^=43;
            bool crc=Rejected(corrupt);
            corrupt=(byte[])valid.Clone();corrupt[valid.Length-2]^=10;
            bool length=Rejected(corrupt);
            var accepted=new List<int>();
            for(int cut=1;cut<=16;cut++) if(!Rejected(valid.Take(valid.Length-cut).ToArray()))accepted.Add(cut);
            Console.WriteLine("Trailer diagnostics   CRC="+crc+" size="+length+" accepted cuts="+String.Join(",",accepted));
            Check(crc && length && accepted.Count==0,"corruption and 16 truncated endings never produce a complete-looking chart");
            var pretty=Path.Combine(root,"pretty.gz");
            File.WriteAllBytes(pretty,Zip("{\r\n \"name\":\"📷 影像\", \"complete\":true,\r\n \"entries\":[{\"path\":\"/a.bin\",\"kind\":\"file\",\"bytes\":1}]\r\n}"));
            Check(Snapshot.Open(pretty).Root.Size==1,"generic .gz pretty-printed JSON detection");
            File.WriteAllBytes(pretty,Zip("{\"name\":\"only-header\",\"complete\":true}\r\n"));
            Check(Snapshot.Open(pretty).Root.FileCount==0,"valid empty gzip snapshot");
            var cancel=new CancellationTokenSource();cancel.Cancel();
            try { first.SaveGzip(pretty,cancel.Token);throw new Exception("Ignored cancellation"); }
            catch(OperationCanceledException) {}
            Check(Snapshot.Open(pretty).Name=="only-header","cancelled export keeps the previous file");
        }
        static void Text(string root)
        {
            const string title="{\"name\":\"Unicode\",\"complete\":true}";
            var sb=new StringBuilder(title);
            for(int i=0;i<6000;i++) {
                string line="{\"path\":\"/sub/影像_"+i+".mp4\",\"kind\":\"file\",\"bytes\":"+(i*10000L+3)+"}";
                sb.Append(i%3==0?"\r\n":i%3==1?"\r":"\n").Append(line);
            }
            var strict=Snapshot.Read(new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString())),false,true);
            var generic=Snapshot.Read(new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString().Replace(",\"kind\"",", \"kind\""))),false,true);
            Check(strict.Index.Count==6002 && strict.Root.TypeBytes.SequenceEqual(generic.Root.TypeBytes) &&
                strict.Index.All(p=>generic.Index[p.Key].Size==p.Value.Size),"6,000 canonical and general JSON rows agree across mixed line endings");
            var line2="{\"path\":\"/a\",\"kind\":\"file\",\"bytes\":10}";
            foreach(int i in new[]{32767,32768,32769,65535,65536,65537}) {
                var s=title.PadRight(i,' ')+"\r\n"+line2;
                if(Snapshot.Read(new MemoryStream(Encoding.UTF8.GetBytes(s)),false,true).Root.Size!=10)throw new InvalidDataException();
            }
            Check(true,"line endings at decoder buffer boundaries");
            var table=Path.Combine(root,"rows.csv");
            var content=new[]{new[]{"name"},new[]{" =sum(1,2)"},new[]{"+1"},new[]{"@item"},new[]{"-item"},new[]{"abc\"def"}};
            MainWindow.WriteTable(table,false,"safe",content,CancellationToken.None);
            var rows=File.ReadAllLines(table);
            Check(rows[1].StartsWith("\"' ") && rows.Skip(2).Take(3).All(x=>x.StartsWith("'")) && rows[5]=="\"abc\"\"def\"","CSV export quotes formulas, separators and embedded quotes");
        }
        [STAThread] static void Main()
        {
            string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"DiskLoom-archive-"+Guid.NewGuid().ToString("N"))).FullName;
            try { Text(dir);Gzip(dir); }
            catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
            finally {Directory.Delete(dir,true);}
        }
    }
}
