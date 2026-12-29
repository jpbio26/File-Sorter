// File Sorter FAC (File Automation & Cleanup)
// Created by John Paul Bio. Copyright (c) 2026 John Paul Bio.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("File Sorter FAC")]
[assembly: System.Reflection.AssemblyProduct("File Sorter FAC (File Automation & Cleanup)")]
[assembly: System.Reflection.AssemblyCompany("John Paul Bio")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 John Paul Bio")]
[assembly: System.Reflection.AssemblyVersion("2.8.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.8.0.0")]

public static class AppInfo { public const string Version = "2.8.0"; public const string Name = "File Sorter FAC"; public const string Author = "John Paul Bio"; }

public class MovePlan {
    public string Source, Target;
    public long Length;
    public DateTime Modified;
}

public static class SortEngine {
    static readonly Dictionary<string,string> Groups = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static SortEngine() {
        string[] groups = {
            "Images|jpg jpeg png gif webp bmp svg heic tif tiff ico",
            "Videos|mp4 mkv mov avi webm m4v wmv", "Audio|mp3 wav flac aac ogg m4a",
            "Documents|pdf doc docx txt rtf odt md", "Spreadsheets|xls xlsx csv ods",
            "Presentations|ppt pptx odp", "Archives|zip rar 7z tar gz bz2 xz",
            "Code|py js ts tsx jsx html css json java c cpp cs sql sh ps1",
            "Installers|exe msi msix apk deb rpm"
        };
        foreach (string group in groups) {
            string[] parts = group.Split('|');
            foreach (string ext in parts[1].Split(' ')) Groups[ext] = parts[0];
        }
    }
    static string Full(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; }
    public static string OutputFolder(string source, string selectedOutput, bool groupInsideSorted) {
        string parent = String.IsNullOrWhiteSpace(selectedOutput) ? source : selectedOutput;
        if (groupInsideSorted && IsSortedFolder(parent)) return parent;
        return groupInsideSorted ? Path.Combine(parent, "Sorted") : parent;
    }
    static bool IsSortedFolder(string folder) {
        return String.Equals(Path.GetFileName(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "Sorted", StringComparison.OrdinalIgnoreCase);
    }
    public static bool SuggestGrouping(string parent) {
        if (String.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)) return true;
        if (IsSortedFolder(parent)) return true;
        if (Groups.Values.Concat(new string[] {"Others"}).Distinct().Any(name => Directory.Exists(Path.Combine(parent, name)))) return false;
        foreach (string folder in Directory.EnumerateDirectories(parent)) {
            DateTime date;
            if (DateTime.TryParseExact(Path.GetFileName(folder), new string[] {"yyyy-MM-dd", "yyyy-MM", "yyyy"}, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) return false;
        }
        return true;
    }
    public static List<MovePlan> Plan(string folder, string output, int mode, int dateField, int granularity, bool allowSourceOutput = false, Dictionary<string,string> names = null) {
        if (String.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) throw new IOException("Choose an existing source folder.");
        string source = Full(folder), dest = Full(output);
        bool sameFolder = String.Equals(source, dest, StringComparison.OrdinalIgnoreCase);
        if ((sameFolder && !allowSourceOutput) || (!sameFolder && source.StartsWith(dest, StringComparison.OrdinalIgnoreCase))) throw new IOException("Output cannot be a parent of the source. To sort directly in the source, turn off Group inside a Sorted folder.");
        var checkedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var listings = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        CheckParents(dest, checkedFolders);
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plans = new List<MovePlan>();
        string exe = Application.ExecutablePath;
        // One directory listing supplies attributes, sizes and dates for every file.
        var infos = new DirectoryInfo(source).GetFiles();
        Array.Sort(infos, (x, y) => StringComparer.OrdinalIgnoreCase.Compare(x.FullName, y.FullName));
        foreach (var info in infos) {
            string file = info.FullName;
            if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0 || info.Name.StartsWith(".") || String.Equals(file, exe, StringComparison.OrdinalIgnoreCase)) continue;
            string parent = dest;
            if (mode != 1) {
                string group;
                if (!Groups.TryGetValue(info.Extension.TrimStart('.'), out group)) group = "Others";
                parent = Path.Combine(parent, group);
            }
            if (mode != 0) {
                DateTime date = dateField == 0 ? info.CreationTime : info.LastWriteTime;
                parent = Path.Combine(parent, date.ToString(new string[] {"yyyy-MM-dd", "yyyy-MM", "yyyy"}[granularity]));
            }
            CheckParents(parent, checkedFolders);
            string filename = info.Name, custom;
            if (names != null && names.TryGetValue(file, out custom)) filename = custom;
            RenameEngine.ValidateName(Path.GetFileNameWithoutExtension(filename), info.Extension);
            string target = Path.Combine(parent, filename);
            var existing = Listing(parent, listings);
            int n = 1;
            while (Exists(target, existing) || reserved.Contains(target)) {
                target = Path.Combine(parent, Path.GetFileNameWithoutExtension(filename) + " (" + n++ + ")" + info.Extension);
            }
            reserved.Add(target);
            plans.Add(new MovePlan {Source = file, Target = target, Length = info.Length, Modified = info.LastWriteTimeUtc});
        }
        return plans;
    }
    static void CheckParents(string path) { CheckParents(path, null); }
    // `checkedFolders` remembers folders already validated during one planning pass, so each
    // destination folder chain is inspected once instead of once per file.
    static void CheckParents(string path, HashSet<string> checkedFolders) {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent) {
            if (checkedFolders != null && checkedFolders.Contains(dir.FullName)) return;
            if (File.Exists(dir.FullName)) throw new IOException("A file is using a required folder name: " + dir.FullName + ". Rename that file, then preview again.");
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked output folders are not supported: " + dir.FullName);
            if (checkedFolders != null) checkedFolders.Add(dir.FullName);
        }
    }
    static HashSet<string> Listing(string folder, Dictionary<string, HashSet<string>> cache) {
        HashSet<string> names;
        if (cache.TryGetValue(folder, out names)) return names;
        names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(folder)) foreach (string entry in Directory.EnumerateFileSystemEntries(folder)) names.Add(Path.GetFileName(entry));
        return cache[folder] = names;
    }
    static bool Exists(string target, HashSet<string> listing) {
        if (listing.Contains(Path.GetFileName(target))) return true;
        // Names containing '~' could match a Windows 8.3 short-name alias; ask the file system directly.
        return target.IndexOf('~') >= 0 && (File.Exists(target) || Directory.Exists(target));
    }
    public static void Move(MovePlan plan) {
        FileSafety.Verify(plan);
        var info = new FileInfo(plan.Source);
        if (!info.Exists || info.Length != plan.Length || info.LastWriteTimeUtc != plan.Modified || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("File changed since preview. Preview again.");
        string parent = Path.GetDirectoryName(plan.Target);
        CheckParents(parent);
        Directory.CreateDirectory(parent);
        DateTime created = info.CreationTimeUtc;
        bool createdTarget = false;
        try {
            using (var reader = new FileStream(plan.Source, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var writer = new FileStream(plan.Target, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                createdTarget = true;
                reader.CopyTo(writer);
                writer.Flush(true);
            }
            File.SetCreationTimeUtc(plan.Target, created);
            File.SetLastWriteTimeUtc(plan.Target, plan.Modified);
        } catch {
            if (createdTarget) File.Delete(plan.Target);
            throw;
        }
        File.Delete(plan.Source);
    }
}

static class Program {
    [STAThread] static int Main(string[] args) {
        if (args.Length > 0 && args[0] == "--apply-update") return ReleaseClient.RunHelper(args);
        if (args.Length > 0 && args[0] == "--self-test") return SelfTest(args.Length > 1 ? args[1] : "self-test.txt");
        if (args.Length > 0 && args[0] == "--feature-test") return FeatureTests.Run(args.Length > 1 ? args[1] : "feature-test.txt");
        if (args.Length > 1 && args[0] == "--render-check") return FeatureTests.Render(args[1]);
        if (args.Length > 1 && args[0] == "--recycle-check") return FeatureTests.RecycleCheck(args[1]);
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new SorterWindow()); return 0;
    }
    static int SelfTest(string report) {
        string root = Path.Combine(Path.GetTempPath(), "SorterTest-" + Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "a.JPG"), "new");
            Directory.CreateDirectory(Path.Combine(root, "Sorted", "Images")); File.WriteAllText(Path.Combine(root, "Sorted", "Images", "a.JPG"), "old");
            File.WriteAllText(Path.Combine(root, "b.pdf"), "document"); Directory.CreateDirectory(Path.Combine(root, "Keep")); File.WriteAllText(Path.Combine(root, "Keep", "stay.txt"), "stay");
            var plans = SortEngine.Plan(root, Path.Combine(root, "Sorted"), 0, 0, 1);
            Require(plans.Count == 2 && File.Exists(Path.Combine(root, "a.JPG")), "preview leaves files untouched");
            foreach (var plan in plans) SortEngine.Move(plan);
            Require(File.ReadAllText(Path.Combine(root, "Sorted", "Images", "a (1).JPG")) == "new", "duplicate gets numbered");
            Require(File.ReadAllText(Path.Combine(root, "Sorted", "Images", "a.JPG")) == "old", "existing file preserved");
            Require(File.Exists(Path.Combine(root, "Keep", "stay.txt")), "subfolder unchanged");
            string dated = Path.Combine(root, "date.txt"); File.WriteAllText(dated, "date"); File.SetLastWriteTime(dated, new DateTime(2020, 2, 3, 12, 0, 0));
            var datePlan = SortEngine.Plan(root, Path.Combine(root, "Sorted"), 2, 1, 0);
            Require(datePlan[0].Target.EndsWith(Path.Combine("Documents", "2020-02-03", "date.txt")), "modified date grouping");
            var creation = SortEngine.Plan(root, Path.Combine(root, "Sorted"), 1, 0, 1);
            Require(creation[0].Target.Contains(File.GetCreationTime(dated).ToString("yyyy-MM")), "creation date grouping");
            File.AppendAllText(dated, "changed"); bool rejected = false; try { SortEngine.Move(datePlan[0]); } catch (IOException) { rejected = true; }
            Require(rejected && File.Exists(dated), "changed source rejected");
            bool invalid = false; try { SortEngine.Plan(root, root, 0, 0, 1); } catch (IOException) { invalid = true; }
            Require(invalid, "same source output rejected");
            var collision = SortEngine.Plan(root, Path.Combine(root, "Sorted"), 0, 0, 1)[0]; File.WriteAllText(collision.Target, "existing");
            bool preserved = false; try { SortEngine.Move(collision); } catch (IOException) { preserved = true; }
            Require(preserved && File.ReadAllText(collision.Target) == "existing" && File.Exists(dated), "new destination collision preserved");
            foreach (bool grouped in new bool[] {true, false}) {
                foreach (bool custom in new bool[] {true, false}) {
                    string caseRoot = Path.Combine(root, "case-" + grouped + "-" + custom);
                    string src = Path.Combine(caseRoot, "input"); Directory.CreateDirectory(src);
                    string outputParent = custom ? Path.Combine(caseRoot, "output") : src;
                    File.WriteAllText(Path.Combine(src, "photo.jpg"), "photo-content");
                    string targetRoot = SortEngine.OutputFolder(src, custom ? outputParent : "", grouped);
                    var casePlans = SortEngine.Plan(src, targetRoot, 0, 0, 1, !grouped);
                    Require(casePlans.Count == 1 && File.Exists(Path.Combine(src, "photo.jpg")), "grouping preview is read-only");
                    foreach (var plan in casePlans) SortEngine.Move(plan);
                    string expected = grouped ? Path.Combine(outputParent, "Sorted", "Images", "photo.jpg") : Path.Combine(outputParent, "Images", "photo.jpg");
                    Require(File.ReadAllText(expected) == "photo-content" && !File.Exists(Path.Combine(src, "photo.jpg")), "grouping destination and move");
                    Require(SortEngine.Plan(src, targetRoot, 0, 0, 1, !grouped).Count == 0, "existing category folders skipped");
                }
            }
            bool ancestorRejected = false;
            try { SortEngine.Plan(Path.Combine(root, "Keep"), root, 0, 0, 1, true); } catch (IOException) { ancestorRejected = true; }
            Require(ancestorRejected, "ungrouped output still rejects ancestor");
            string reuse = Path.Combine(root, "Reuse");
            Directory.CreateDirectory(Path.Combine(reuse, "Images")); Directory.CreateDirectory(Path.Combine(reuse, "Documents"));
            File.WriteAllText(Path.Combine(reuse, "Images", "photo.jpg"), "old-photo");
            for (int round = 1; round <= 2; round++) {
                File.WriteAllText(Path.Combine(reuse, "photo.jpg"), "new-photo-" + round);
                File.WriteAllText(Path.Combine(reuse, "document.pdf"), "pdf-" + round);
                Require(!SortEngine.SuggestGrouping(reuse), "existing category folders selected automatically");
                string reuseOutput = SortEngine.OutputFolder(reuse, "", SortEngine.SuggestGrouping(reuse));
                foreach (var plan in SortEngine.Plan(reuse, reuseOutput, 0, 0, 1, true)) SortEngine.Move(plan);
                Require(File.ReadAllText(Path.Combine(reuse, "Images", "photo (" + round + ").jpg")) == "new-photo-" + round, "new files added to existing Images");
            }
            Require(File.ReadAllText(Path.Combine(reuse, "Images", "photo.jpg")) == "old-photo", "old content preserved across repeated sorts");
            Require(Directory.GetDirectories(reuse).Length == 2 && !Directory.Exists(Path.Combine(reuse, "Sorted")), "no duplicate or wrapper folders for existing layout");
            string sortedRoot = Path.Combine(root, "AlreadySorted", "Sorted"); Directory.CreateDirectory(sortedRoot);
            Require(SortEngine.OutputFolder(sortedRoot + Path.DirectorySeparatorChar, "", true).TrimEnd('\\') == sortedRoot, "no nested Sorted for source");
            Require(SortEngine.OutputFolder(reuse, sortedRoot, true) == sortedRoot, "no nested Sorted for custom destination");
            File.WriteAllText(Path.Combine(sortedRoot, "image.png"), "png");
            foreach (var plan in SortEngine.Plan(sortedRoot, SortEngine.OutputFolder(sortedRoot, "", true), 0, 0, 1, true)) SortEngine.Move(plan);
            Require(File.ReadAllText(Path.Combine(sortedRoot, "Images", "image.png")) == "png", "sort directly in existing Sorted");
            string datedRoot = Path.Combine(root, "ExistingDate"); Directory.CreateDirectory(Path.Combine(datedRoot, "2020-02"));
            Require(!SortEngine.SuggestGrouping(datedRoot), "existing date layout detected");
            string blocked = Path.Combine(root, "BlockedFolder"); Directory.CreateDirectory(blocked); File.WriteAllText(Path.Combine(blocked, "Images"), "keep"); File.WriteAllText(Path.Combine(blocked, "a.jpg"), "jpg");
            bool blockedRejected = false; try { SortEngine.Plan(blocked, blocked, 0, 0, 1, true); } catch (IOException) { blockedRejected = true; }
            Require(blockedRejected && File.ReadAllText(Path.Combine(blocked, "Images")) == "keep", "folder-name file conflicts fail without changes");
            File.WriteAllText(report, "PASS: grouping ON/OFF, default/custom destinations, repeated sorting into existing categories, duplicate content preservation, no duplicate folders, no Sorted/Sorted, existing date layout detection, folder/file conflicts, date grouping, preview safety, changed sources, destination collisions, ancestor protection."); return 0;
        } catch (Exception ex) { File.WriteAllText(report, "FAIL: " + ex); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}

