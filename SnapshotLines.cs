using System;
using System.IO;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    internal sealed partial class Snapshot
    {
        const string LineHead="{\"path\":\"", LineKind="\",\"kind\":\"file\",\"bytes\":";
        // Only the exact shape emitted by SaveGzip is eligible. All escapes, whitespace,
        // optional fields and other key orders go through the general JSON reader.
        bool TryFileLine(string row)
        {
            if (row.Length<LineHead.Length+LineKind.Length+4 || !row.StartsWith(LineHead,StringComparison.Ordinal) ||
                row[row.Length-1]!='}') return false;
            int i=LineHead.Length;
            while (i<row.Length && row[i]!='"')
            {
                if (row[i]=='\\' || row[i]<' ') return false;
                i++;
            }
            int j=i+LineKind.Length;
            if (j>=row.Length-1 || String.CompareOrdinal(row,i,LineKind,0,LineKind.Length)!=0) return false;
            if (row[j]=='0' && j!=row.Length-2) return false;
            long size=0;
            for(;j<row.Length-1;j++) {
                int n=row[j]-'0';
                if (n<0 || n>9) return false;
                if (size>(Int64.MaxValue-n)/10) throw new InvalidDataException("文件大小超出范围。");
                size=size*10+n;
            }
            AddItem(row.Substring(LineHead.Length,i-LineHead.Length),"file",size,null);
            return true;
        }

        static bool PlainPath(string path)
        {
            foreach(char ch in path) if (ch=='\\' || ch=='"' || ch<' ' || Char.IsSurrogate(ch)) return false;
            return true;
        }

        // Bound individual records before allocating an arbitrarily long decompressed string.
        sealed class SnapshotReader
        {
            readonly TextReader source;
            readonly char[] buffer=new char[32768];
            readonly CancellationToken token;
            int start,end;
            bool skipLf;
            public SnapshotReader(TextReader reader,CancellationToken cancel) {source=reader;token=cancel;}
            bool Refill()
            {
                if (start<end) return true;
                token.ThrowIfCancellationRequested();
                start=0; end=source.Read(buffer,0,buffer.Length);
                return end>0;
            }
            void SkipBreak()
            {
                if (skipLf && Refill() && buffer[start]=='\n') start++;
                skipLf=false;
            }
            public string Read(bool line, int limit)
            {
                SkipBreak();
                StringBuilder output=null;
                while (Refill())
                {
                    int at=start;
                    if (line) while(start<end && buffer[start]!='\n' && buffer[start]!='\r') start++;
                    else start=end;
                    int n=start-at;
                    if (n+(output==null ? 0 : output.Length)>limit) throw new InvalidDataException(line ?
                        "清单单行过长，请将大型快照另存为逐行 JSONL。" : "普通 JSON 过大，请改用 JSONL 或 JSONL.GZ。");
                    if (start<end)
                    {
                        skipLf=buffer[start++]=='\r';
                        if (output==null) return new string(buffer,at,n);
                        output.Append(buffer,at,n); return output.ToString();
                    }
                    if(output==null) output=new StringBuilder(n);
                    output.Append(buffer,at,n);
                }
                return output!=null ? output.ToString() : line ? null : "";
            }
            public string ReadLine() { return Read(true,1024*1024); }
            public string ReadToEnd() { return Read(false,128*1024*1024); }
        }
    }
}
