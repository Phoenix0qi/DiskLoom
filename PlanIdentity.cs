using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DirectoryAtlas
{
    // Compare plan candidates across scans, even when a replacement kept the original size.
    // This is a metadata check. It deliberately never reads the contents of a user's files.
    internal static class PlanIdentity
    {
        // The automatic rescan must not recreate a pending or reverse operation for a
        // replaced tree simply because the outer folder kept its name and byte total.
        static bool SameItem(Entry a,Entry b)
        {
            return a.Name==b.Name && a.Folder==b.Folder && a.Exact && b.Exact &&
                a.CreationStamp!=0 && a.CreationStamp==b.CreationStamp && a.Size==b.Size &&
                (a.Folder ? a.ListedComplete==true && b.ListedComplete==true &&
                    a.Remainder==0 && b.Remainder==0 && a.Children.Count==b.Children.Count :
                    a.WriteStamp!=0 && a.WriteStamp==b.WriteStamp);
        }

        internal static bool SameAfterRefresh(Entry before,Snapshot fresh,string at,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Entry after;
            if(!fresh.Index.TryGetValue(at,out after) || !SameItem(before,after))return false;
            if(!before.Folder)return true;
            var pending=new Stack<KeyValuePair<Entry,Entry>>();
            pending.Push(new KeyValuePair<Entry,Entry>(before,after));
            while(pending.Count>0) {
                var pair=pending.Pop();
                foreach(var child in pair.Key.Children) {
                    token.ThrowIfCancellationRequested();
                    Entry next;
                    if(!fresh.Index.TryGetValue(PlanPath.Join(pair.Value.Path,child.Name),out next) ||
                        next.Parent!=pair.Value || !SameItem(child,next))return false;
                    if(child.Folder)pending.Push(new KeyValuePair<Entry,Entry>(child,next));
                }
            }
            return true;
        }

        internal static string Describe(Entry source,bool times,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string mode=times?"T1-":"L1-";
            if(!source.Folder) {
                if(!times)return null;
                return mode+source.CreationStamp.ToString("X16",CultureInfo.InvariantCulture)+
                    source.WriteStamp.ToString("X16",CultureInfo.InvariantCulture);
            }
            // A recursive directory walk could exhaust the call stack on deep imported trees.
            var queue=new Stack<Entry>();
            queue.Push(source);
            using(var hash=SHA256.Create())
            using(var sink=new CryptoStream(Stream.Null,hash,CryptoStreamMode.Write))
            using(var buffer=new BufferedStream(sink,32768))
            using(var writer=new BinaryWriter(buffer,new UTF8Encoding(false,true),true))
            {
                while(queue.Count!=0) {
                    token.ThrowIfCancellationRequested();
                    var item=queue.Pop();
                    writer.Write(item.Name);
                    writer.Write(item.Folder);
                    writer.Write(item.Exact);
                    writer.Write(item.Size);
                    if(times) {
                        writer.Write(item.CreationStamp);
                        if(!item.Folder) writer.Write(item.WriteStamp);
                    }
                    if(!item.Folder)continue;
                    writer.Write(item.Children.Count);
                    // Reuse the chart's deterministic order. Enumeration order differs between volumes.
                    foreach(var child in item.Ordered)queue.Push(child);
                }
                writer.Flush();sink.FlushFinalBlock();
                return mode+Convert.ToBase64String(hash.Hash);
            }
        }

        internal static bool Matches(Entry item,string fingerprint,CancellationToken token)
        {
            if(fingerprint==null)return true; // v1 and early, layout-only plans
            bool times=fingerprint.StartsWith("T1-",StringComparison.Ordinal);
            if(times && (item.CreationStamp==0 || item.WriteStamp==0))return false;
            return String.Equals(Describe(item,times,token),fingerprint,StringComparison.Ordinal);
        }
    }
}
