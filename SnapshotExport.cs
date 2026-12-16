using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    internal sealed partial class Snapshot
    {
        public void SaveGzip(string file, CancellationToken token,bool includeRoot=false)
        {
            token.ThrowIfCancellationRequested();
            string target = Path.GetFullPath(file);
            string temporary = Path.Combine(Path.GetDirectoryName(target), ".atlas-" + Guid.NewGuid().ToString("N") + ".tmp");
            var serializer = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
            var header = new Dictionary<string, object> { { "version", 1 }, { "name", Name }, { "complete", Root.ListedComplete } };
            if (CapturedAt != null) header.Add("capturedAt", CapturedAt);
            if (includeRoot && RootPath != null) header.Add("root", RootPath);
            if (Used.HasValue) header.Add("usedBytes", Used.Value);
            if (Capacity.HasValue) header.Add("capacityBytes", Capacity.Value);
            if (Root.Declared.HasValue) header.Add("bytes", Root.Declared.Value);
            if (Skipped > 0) header.Add("skippedEntries", Skipped);

            // Write next to the destination so the completed snapshot can be renamed
            // on the same volume. A cancelled or failed write leaves the target intact.
            bool temporaryCreated = false;
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    temporaryCreated = true;
                    using (var gzip = new GZipStream(output, CompressionMode.Compress))
                    using (var writer = new StreamWriter(gzip, new UTF8Encoding(false), 65536))
                    {
                        writer.WriteLine(serializer.Serialize(header));
                        foreach (var item in Index.Values)
                        {
                            token.ThrowIfCancellationRequested();
                            if (item.Parent == null || !item.Defined) continue;
                            if (!item.Folder && PlainPath(item.Path)) {
                                writer.Write(LineHead); writer.Write(item.Path); writer.Write(LineKind);
                                writer.Write(item.Size.ToString(CultureInfo.InvariantCulture)); writer.WriteLine('}');
                                continue;
                            }
                            var record = new Dictionary<string, object> { { "path", item.Path }, { "kind", item.Folder ? "folder" : "file" } };
                            if (item.Declared.HasValue) record.Add("bytes", item.Declared.Value);
                            if (item.Folder && item.ListedComplete != item.Parent.ListedComplete)
                                record.Add("complete", item.ListedComplete);
                            writer.WriteLine(serializer.Serialize(record));
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
                temporaryCreated = false;
            }
            finally
            {
                if (temporaryCreated) File.Delete(temporary);
            }
        }
    }
}
