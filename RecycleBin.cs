using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DirectoryAtlas
{
    // IFileOperation requests recycling explicitly. The pre-delete callback vetoes operations
    // that Windows has converted to permanent deletion. There is no recursive-delete fallback.
    internal static class RecycleBin
    {
        const int Abort=unchecked((int)0x80004004);
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IntPtr observer,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr hwnd);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr observer);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr observer);
            void MoveItems(IntPtr items,IntPtr folder);
            void CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr observer);
            void CopyItems(IntPtr items,IntPtr folder);
            void DeleteItem(IntPtr item,[MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder,uint attributes,IntPtr name,IntPtr templateName,IntPtr observer);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }

        [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags,IntPtr item,IntPtr name);
            [PreserveSig] int PostRenameItem(uint flags,IntPtr item,IntPtr name,int hr,IntPtr next);
            [PreserveSig] int PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            [PreserveSig] int PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int hr,IntPtr next);
            [PreserveSig] int PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            [PreserveSig] int PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int hr,IntPtr next);
            [PreserveSig] int PreDeleteItem(uint flags,IntPtr item);
            [PreserveSig] int PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr next);
            [PreserveSig] int PreNewItem(uint flags,IntPtr folder,IntPtr name);
            [PreserveSig] int PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attributes,int hr,IntPtr next);
            [PreserveSig] int UpdateProgress(uint total,uint complete);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }

        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class Sink : IProgressSink
        {
            internal bool Refused,Completed;
            internal int Result;
            public int StartOperations() {return 0;}
            public int FinishOperations(int hr) {return 0;}
            public int PreRenameItem(uint f,IntPtr i,IntPtr n) {return Abort;}
            public int PostRenameItem(uint f,IntPtr i,IntPtr n,int hr,IntPtr next) {return 0;}
            public int PreMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n) {return Abort;}
            public int PostMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n,int hr,IntPtr next) {return 0;}
            public int PreCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n) {return Abort;}
            public int PostCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n,int hr,IntPtr next) {return 0;}
            public int PreDeleteItem(uint flags,IntPtr item)
            {
                if((flags&0x80)!=0) return 0; // TSF_DELETE_RECYCLE_IF_POSSIBLE
                Refused=true; return Abort;
            }
            public int PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr next)
            {
                Result=hr;Completed=hr>=0 && !Refused;return 0;
            }
            public int PreNewItem(uint f,IntPtr d,IntPtr n) {return Abort;}
            public int PostNewItem(uint f,IntPtr d,IntPtr n,IntPtr t,uint a,int hr,IntPtr next) {return 0;}
            public int UpdateProgress(uint t,uint c) {return 0;}
            public int ResetTimer(){return 0;}
            public int PauseTimer(){return 0;}
            public int ResumeTimer(){return 0;}
        }

        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
        internal static bool Request(string path)
        {
            if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA) throw new InvalidOperationException("回收站操作需要 STA 线程。");
            if(!File.Exists(path) && !Directory.Exists(path)) throw new IOException("项目已不存在，请重新扫描。");
            var type=Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"),true);
            var operation=(IFileOperation)Activator.CreateInstance(type);
            IntPtr item=IntPtr.Zero;
            var sink=new Sink();
            try {
                Guid shellItem=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                SHCreateItemFromParsingName(path,IntPtr.Zero,ref shellItem,out item);
                // RECYCLEONDELETE | ADDUNDORECORD | EARLYFAILURE | NOERRORUI |
                // WANTNUKEWARNING | SILENT | ALLOWUNDO | NOCONFIRMATION
                operation.SetOperationFlags(0x00080000|0x20000000|0x00100000|0x0400|0x4000|0x0004|0x0040|0x0010);
                operation.DeleteItem(item,sink);
                bool aborted;
                try { operation.PerformOperations(); }
                catch(COMException) { if (!sink.Refused) throw; }
                if(sink.Refused) throw new IOException("Windows 无法确认使用回收站，操作已拦截。");
                operation.GetAnyOperationsAborted(out aborted);
                if(sink.Result<0) Marshal.ThrowExceptionForHR(sink.Result);
                if(!sink.Completed || aborted || Directory.Exists(path) || File.Exists(path))
                    throw new IOException("Windows 未确认回收操作。请核对原位置和回收站。");
                return true;
            } finally {
                if(item!=IntPtr.Zero) Marshal.Release(item);
                Marshal.FinalReleaseComObject(operation);
                GC.KeepAlive(sink);
            }
        }
    }
}
