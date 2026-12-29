using System;
using System.IO;
using System.Runtime.InteropServices;

// Windows 8+ recycle-only operation. No DeleteFile/SHFileOperation fallback.
public static class RecycleService {
    public static void CheckSupported(string path) { CheckSupported(path, null); }
    // verifiedDrives: drive roots already confirmed during this delete operation. The file itself is
    // always checked; only the (slow) Recycle Bin query is done once per drive.
    public static void CheckSupported(string path, System.Collections.Generic.HashSet<string> verifiedDrives) {
        if (Environment.OSVersion.Version.Major < 6 || (Environment.OSVersion.Version.Major == 6 && Environment.OSVersion.Version.Minor < 2)) throw new IOException("Recycle-only deletion requires Windows 8 or newer.");
        FileSafety.CheckPath(path);
        var drive = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path)));
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed) throw new IOException("Recycle-only deletion is available on local fixed drives only. This file will not be deleted: " + path);
        string root = drive.RootDirectory.FullName;
        if (verifiedDrives != null) lock (verifiedDrives) if (verifiedDrives.Contains(root)) return;
        var info = new BinInfo {Size = Marshal.SizeOf(typeof(BinInfo))};
        int hr = SHQueryRecycleBin(root, ref info);
        if (hr < 0) throw new IOException("Recycle Bin is unavailable for: " + path, Marshal.GetExceptionForHR(hr));
        if (verifiedDrives != null) lock (verifiedDrives) verifiedDrives.Add(root);
    }
    public static void Send(ScannedFile file, IntPtr owner) { Send(file, owner, null); }
    public static void Send(ScannedFile file, IntPtr owner, System.Collections.Generic.HashSet<string> verifiedDrives) {
        CheckSupported(file.Path, verifiedDrives);
        DuplicateEngine.VerifyForDeletion(new ScannedFile[] {file});
        IFileOperation operation = null; IShellItem item = null;
        try {
            operation = (IFileOperation)new FileOperation();
            operation.SetOwnerWindow(owner);
            // RECYCLEONDELETE, EARLYFAILURE, NOERRORUI, SILENT, NOCONFIRMATION, ADDUNDORECORD.
            operation.SetOperationFlags(0x00080000 | 0x00100000 | 0x0400 | 0x0004 | 0x0010 | 0x20000000);
            Guid iid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(file.Path, IntPtr.Zero, ref iid, out item));
            operation.DeleteItem(item, IntPtr.Zero);
            operation.PerformOperations();
            bool aborted; operation.GetAnyOperationsAborted(out aborted);
            if (aborted || File.Exists(file.Path)) throw new IOException("Recycling was canceled or unavailable. The file was not reported as recycled.");
        } finally {
            if (item != null) Marshal.ReleaseComObject(item);
            if (operation != null) Marshal.ReleaseComObject(operation);
        }
    }
    // Only physically empty selected folders are supported; do not fall back to permanent deletion.
    public static void SendEmptyFolder(string root, string folder, IntPtr owner, System.Collections.Generic.HashSet<string> drives) {
        CleanupScanner.ValidateEmptyFolder(root, folder);
        CheckSupported(folder, drives);
        CleanupScanner.ValidateEmptyFolder(root, folder); // re-check immediately before requesting shell operation
        IFileOperation operation = null; IShellItem item = null;
        try {
            operation=(IFileOperation)new FileOperation(); operation.SetOwnerWindow(owner);
            operation.SetOperationFlags(0x00080000 | 0x00100000 | 0x0400 | 0x0004 | 0x0010 | 0x20000000);
            Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(folder,IntPtr.Zero,ref iid,out item));
            CleanupScanner.ValidateEmptyFolder(root, folder);
            operation.DeleteItem(item,IntPtr.Zero); operation.PerformOperations();
            bool aborted; operation.GetAnyOperationsAborted(out aborted);
            if (aborted || Directory.Exists(folder)) throw new IOException("Folder recycling did not complete: "+folder);
        } finally {
            if (item != null) Marshal.ReleaseComObject(item);
            if (operation != null) Marshal.ReleaseComObject(operation);
        }
    }
    [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BinInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IShellItem item);
    // Typed IShellItem so DeleteItem receives an IShellItem pointer. Passing it as a plain object
    // handed Windows a different interface pointer and crashed the process (access violation).
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem {
        void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }
    [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")] class FileOperation { }
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFileOperation {
        void Advise(IntPtr sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem([MarshalAs(UnmanagedType.Interface)] object item);
        void ApplyPropertiesToItems([MarshalAs(UnmanagedType.Interface)] object items);
        void RenameItem([MarshalAs(UnmanagedType.Interface)] object item, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        void RenameItems([MarshalAs(UnmanagedType.Interface)] object items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem([MarshalAs(UnmanagedType.Interface)] object item, [MarshalAs(UnmanagedType.Interface)] object destination, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        void MoveItems([MarshalAs(UnmanagedType.Interface)] object items, [MarshalAs(UnmanagedType.Interface)] object destination);
        void CopyItem([MarshalAs(UnmanagedType.Interface)] object item, [MarshalAs(UnmanagedType.Interface)] object destination, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        void CopyItems([MarshalAs(UnmanagedType.Interface)] object items, [MarshalAs(UnmanagedType.Interface)] object destination);
        void DeleteItem(IShellItem item, IntPtr sink);
        void DeleteItems([MarshalAs(UnmanagedType.Interface)] object items);
        void NewItem([MarshalAs(UnmanagedType.Interface)] object destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
}
