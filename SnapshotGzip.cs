using System;
using System.IO;
using System.IO.Compression;

namespace DirectoryAtlas
{
    // GZipStream on .NET Framework verifies CRC32 if it sees a complete trailer, but
    // can signal EOF successfully when it is given only part of the last block.
    // Keep the final four compressed bytes (RFC 1952 ISIZE) during the same pass.
    internal sealed class SnapshotGzip : GZipStream
    {
        sealed class CompressedInput : Stream
        {
            readonly Stream input;
            long length;
            uint trailer;
            public CompressedInput(Stream input) { this.input=input; }
            public override int Read(byte[] buffer,int offset,int count)
            {
                int n=input.Read(buffer,offset,count);
                if(n>=4)trailer=BitConverter.ToUInt32(buffer,offset+n-4);
                else for(int i=0;i<n;i++)trailer=(trailer>>8)|((uint)buffer[offset+i]<<24);
                length+=n;
                return n;
            }
            internal void Check(uint decoded)
            {
                if(length<18 || trailer!=decoded || (input.CanSeek && input.Position!=input.Length))
                    throw new InvalidDataException("压缩快照不完整或包含多段数据。请检查是否下载完整，或从原数据重新导出一份快照。");
            }
            public override bool CanRead {get{return true;}}
            public override bool CanSeek {get{return false;}}
            public override bool CanWrite {get{return false;}}
            public override long Length {get{throw new NotSupportedException();}}
            public override long Position {get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
            public override void Flush(){}
            public override void Write(byte[] b,int o,int n){throw new NotSupportedException();}
            public override void SetLength(long n){throw new NotSupportedException();}
            public override long Seek(long p,SeekOrigin s){throw new NotSupportedException();}
        }
        readonly CompressedInput compressed;
        uint decoded;
        public SnapshotGzip(Stream stream):this(new CompressedInput(stream)) {}
        SnapshotGzip(CompressedInput source):base(source,CompressionMode.Decompress,false) {compressed=source;}
        public override int Read(byte[] buffer,int offset,int count)
        {
            int n=base.Read(buffer,offset,count);
            decoded=unchecked(decoded+(uint)n); // stored modulo 2^32, including files over 4 GiB
            if(n==0 && count!=0)compressed.Check(decoded);
            return n;
        }
    }
}
