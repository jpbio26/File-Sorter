using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

public sealed class CleanupScanResult {
    public List<string> EmptyFolders = new List<string>();
    public List<ScannedFile> LargeFiles = new List<ScannedFile>();
    public List<string> Warnings = new List<string>();
    public int FolderCount, FileCount;
    public int AdditionalWarnings;
    public int TotalWarnings { get { return Warnings.Count + AdditionalWarnings; } }
    public void Warn(string message) {
        // Bound diagnostic memory during scans of inaccessible or damaged folder trees.
        if (Warnings.Count < 200) Warnings.Add(message); else AdditionalWarnings++;
    }
}
public static class CleanupScanner {
    static readonly FileAttributes Skipped = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;
    static readonly StringComparison WindowsPathCompare = StringComparison.OrdinalIgnoreCase;
    static string Canonical(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
    static bool IsInside(string path, string directory) {
        if (String.IsNullOrWhiteSpace(directory)) return false;
        var target = Canonical(path); var parent = Canonical(directory);
        return String.Equals(target,parent,WindowsPathCompare) || target.StartsWith(parent+Path.DirectorySeparatorChar,WindowsPathCompare);
    }
    public static void RequireSafeRoot(string path) {
        if (String.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) throw new IOException("Select a valid directory to scan.");
        string root = Canonical(path);
        if (String.Equals(root, Canonical(Path.GetPathRoot(root)), WindowsPathCompare)) throw new IOException("Choose a folder rather than the entire drive.");
        string[] protectedFolders = {Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppDomain.CurrentDomain.BaseDirectory};
        if (protectedFolders.Any(p => IsInside(root,p))) throw new IOException("Windows, program, application data and application installation directories are excluded from cleanup.");
        FileSafety.CheckPath(root);
    }
    // Physically empty leaf folders only. A parent containing another empty folder becomes
    // eligible after a rescan, never unexpectedly removed with its contents.
    public static CleanupScanResult Scan(string root, long minimumBytes, CancellationToken token) {
        return Scan(root, minimumBytes, token, null);
    }
    // Streaming traversal prevents huge allocations for folders containing tens of thousands of
    // entries. Progress is sampled rather than marshalled to the UI for every file.
    public static CleanupScanResult Scan(string root, long minimumBytes, CancellationToken token, Action<int,int> progress) {
        RequireSafeRoot(root);
        if (minimumBytes < 0) throw new ArgumentOutOfRangeException("minimumBytes");
        var result = new CleanupScanResult();
        var pending = new Stack<DirectoryInfo>(); pending.Push(new DirectoryInfo(root));
        while (pending.Count > 0) {
            token.ThrowIfCancellationRequested();
            DirectoryInfo dir = pending.Pop();
            try {
                if ((dir.Attributes & Skipped) != 0) {result.Warn("Skipped protected folder: " + dir.FullName); continue;}
                bool anyEntry = false, fullyEnumerated = false;
                try {
                    foreach (FileSystemInfo item in dir.EnumerateFileSystemInfos()) {
                        token.ThrowIfCancellationRequested();
                        anyEntry = true;
                        try {
                            FileAttributes attributes = item.Attributes;
                            DirectoryInfo child = item as DirectoryInfo;
                            if (child != null) {
                                if ((attributes & Skipped) == 0) pending.Push(child);
                            } else {
                                FileInfo file = item as FileInfo;
                                if (file != null) {
                                    result.FileCount++;
                                    if ((attributes & Skipped) == 0 && file.Length >= minimumBytes)
                                        result.LargeFiles.Add(new ScannedFile {Path=file.FullName,Length=file.Length,Modified=file.LastWriteTimeUtc});
                                }
                            }
                        } catch (IOException ex) { result.Warn(item.FullName + ": " + ex.Message); }
                          catch (UnauthorizedAccessException ex) { result.Warn(item.FullName + ": " + ex.Message); }
                        if (progress != null && (result.FileCount & 511) == 0 && result.FileCount > 0)
                            progress(result.FolderCount, result.FileCount);
                    }
                    fullyEnumerated = true;
                } catch (IOException ex) { result.Warn(dir.FullName + ": " + ex.Message); }
                  catch (UnauthorizedAccessException ex) { result.Warn(dir.FullName + ": " + ex.Message); }
                result.FolderCount++;
                // A folder is empty only when its complete listing succeeded and it is a leaf.
                if (fullyEnumerated && !anyEntry && !String.Equals(Canonical(dir.FullName),Canonical(root),WindowsPathCompare))
                    result.EmptyFolders.Add(dir.FullName);
                if (progress != null && (result.FolderCount & 127) == 0)
                    progress(result.FolderCount, result.FileCount);
            } catch (IOException ex) { result.Warn(dir.FullName + ": " + ex.Message); }
              catch (UnauthorizedAccessException ex) { result.Warn(dir.FullName + ": " + ex.Message); }
        }
        token.ThrowIfCancellationRequested();
        result.EmptyFolders.Sort(StringComparer.OrdinalIgnoreCase);
        result.LargeFiles.Sort((left,right) => {
            int bySize = right.Length.CompareTo(left.Length);
            return bySize != 0 ? bySize : StringComparer.OrdinalIgnoreCase.Compare(left.Path,right.Path);
        });
        if (progress != null) progress(result.FolderCount,result.FileCount);
        return result;
    }
    public static void ValidateEmptyFolder(string root,string folder) {
        RequireSafeRoot(root);
        string baseFolder=Canonical(root), candidate=Canonical(folder);
        if (!candidate.StartsWith(baseFolder+Path.DirectorySeparatorChar,WindowsPathCompare)) throw new IOException("Only scanned subfolders may be recycled.");
        if (!Directory.Exists(candidate)) throw new IOException("Folder no longer exists. Scan again: "+candidate);
        FileSafety.CheckPath(candidate);
        if (Directory.EnumerateFileSystemEntries(candidate).Any()) throw new IOException("Folder is no longer empty. Scan again: "+candidate);
    }
}
