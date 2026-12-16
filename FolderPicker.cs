using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DirectoryAtlas
{
    internal static class FolderPicker
    {
        private const int Cancelled = unchecked((int)0x800704C7);
        private const uint FileSystemPath = 0x80058000; // SIGDN_FILESYSPATH

        [Flags]
        private enum Options : uint
        {
            NoChangeDirectory = 0x8,
            PickFolders = 0x20,
            ForceFileSystem = 0x40,
            PathMustExist = 0x800
        }

        public static string Choose(Window owner)
        {
            var dialog = (IFileDialog)new FileOpenDialog();
            IShellItem selection = null;
            IntPtr path = IntPtr.Zero;
            try
            {
                Options options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options | Options.PickFolders | Options.ForceFileSystem |
                    Options.PathMustExist | Options.NoChangeDirectory);
                dialog.SetTitle("选择要扫描的文件夹");
                dialog.SetOkButtonLabel("扫描此文件夹");
                int status = dialog.Show(new WindowInteropHelper(owner).EnsureHandle());
                if (status == Cancelled) return null;
                Marshal.ThrowExceptionForHR(status);

                dialog.GetResult(out selection);
                selection.GetDisplayName(FileSystemPath, out path);
                return Marshal.PtrToStringUni(path);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
                if (selection != null) Marshal.ReleaseComObject(selection);
                Marshal.ReleaseComObject(dialog);
            }
        }

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialog { }

        // The declarations follow the native vtable order up through GetResult.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(Options options);
            void GetOptions(out Options options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint format, out IntPtr name);
        }
    }
}
