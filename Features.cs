using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

public static class RenameEngine {
    static readonly Regex ReservedName = new Regex(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static string ValidateName(string stem, string extension) {
        if (String.IsNullOrWhiteSpace(stem) || stem == "." || stem == ".." || stem.EndsWith(".") || stem.EndsWith(" ") || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException("Use a valid file name without slashes, trailing spaces, or trailing dots.");
        if (ReservedName.IsMatch(stem)) throw new IOException("This name is reserved by Windows.");
        if ((stem + extension).Length > 240) throw new IOException("The file name is too long.");
        return stem + extension;
    }
    public static string Pattern(string pattern, string original, DateTime date, int number, int digits) {
        if (String.IsNullOrWhiteSpace(pattern)) throw new IOException("Enter a rename pattern.");
        string value = pattern.Replace("{number}", number.ToString("D" + digits)).Replace("{name}", Path.GetFileNameWithoutExtension(original)).Replace("{date}", date.ToString("yyyy-MM-dd"));
        if (value.Contains("{") || value.Contains("}")) throw new IOException("Supported tokens: {number}, {name}, {date}.");
        ValidateName(value, Path.GetExtension(original)); return value;
    }
    public static void ValidatePlans(List<MovePlan> plans) {
        var sources = new HashSet<string>(plans.Select(p => p.Source), StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in plans) {
            FileSafety.Verify(p);
            if (!String.Equals(Path.GetDirectoryName(p.Source), Path.GetDirectoryName(p.Target), StringComparison.OrdinalIgnoreCase)) throw new IOException("Rename only must stay in the original folder.");
            ValidateName(Path.GetFileNameWithoutExtension(p.Target), Path.GetExtension(p.Source));
            if (!String.Equals(Path.GetExtension(p.Source), Path.GetExtension(p.Target), StringComparison.OrdinalIgnoreCase)) throw new IOException("File extensions must be preserved.");
            if (!targets.Add(p.Target)) throw new IOException("Name conflict: two files would have the same name: " + p.Target);
            if (Directory.Exists(p.Target) || (File.Exists(p.Target) && !sources.Contains(p.Target))) throw new IOException("Name conflict with an existing file: " + p.Target);
        }
    }
    public static int Apply(List<MovePlan> plans) {
        ValidatePlans(plans);
        var changed = plans.Where(p => !String.Equals(p.Source, p.Target, StringComparison.Ordinal)).ToList();
        var staged = new Dictionary<MovePlan, string>();
        var committed = new HashSet<MovePlan>();
        try {
            foreach (var p in changed) {
                FileSafety.Verify(p);
                string temp = Path.Combine(Path.GetDirectoryName(p.Source), ".sorter-rename-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.Move(p.Source, temp); staged[p] = temp;
            }
            foreach (var p in changed) { File.Move(staged[p], p.Target); committed.Add(p); }
            return changed.Count;
        } catch (Exception error) {
            var recovery = new List<string>();
            foreach (var p in committed) {
                try { File.Move(p.Target, staged[p]); } catch (Exception ex) { recovery.Add(p.Target + ": " + ex.Message); }
            }
            foreach (var pair in staged) {
                try { if (File.Exists(pair.Value)) File.Move(pair.Value, pair.Key.Source); }
                catch (Exception ex) { recovery.Add(pair.Value + " -> " + pair.Key.Source + ": " + ex.Message); }
            }
            throw new IOException("Rename stopped: " + error.Message + (recovery.Count == 0 ? " Original names restored." : "\nRecovery needed (files retained):\n" + String.Join("\n", recovery)), error);
        }
    }
}

public static class FileSafety {
    const FileAttributes Excluded = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden;
    public static void CheckPath(string path) {
        if ((File.GetAttributes(path) & Excluded) != 0) throw new IOException("Hidden, system, or linked files are excluded.");
        CheckFolders(Path.GetDirectoryName(Path.GetFullPath(path)));
    }
    // Checks a folder and all of its ancestors for links (junctions/symlinks).
    public static void CheckFolders(string folder) {
        for (var parent = new DirectoryInfo(folder); parent != null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked folders are excluded: " + parent.FullName);
    }
    // Full check used before any file operation: attributes, linked ancestors, size and timestamp.
    public static void Verify(MovePlan p) {
        CheckPath(p.Source);
        VerifyFile(p);
    }
    // Single metadata read used during scans after the folder chain has already been checked once.
    public static void VerifyFile(MovePlan p) {
        var info = new FileInfo(p.Source);
        if (!info.Exists || (info.Attributes & Excluded) != 0 || info.Length != p.Length || info.LastWriteTimeUtc != p.Modified) throw new IOException("File changed since preview. Load or scan again: " + p.Source);
    }
    public static HashAlgorithm NewSha256() {
        // Native (CNG) SHA-256 is several times faster than SHA256Managed and produces identical digests.
        try { return new SHA256Cng(); } catch (PlatformNotSupportedException) { return SHA256.Create(); }
    }
    public static string Hash(string path, CancellationToken token) { return Hash(path, token, null); }
    public static string Hash(string path, CancellationToken token, byte[] buffer) {
        using (var sha = NewSha256()) return Hash(path, token, buffer, sha, long.MaxValue);
    }
    // limit < file length hashes only the first `limit` bytes (used as a cheap pre-filter, never as proof of equality).
    public static string Hash(string path, CancellationToken token, byte[] buffer, HashAlgorithm sha, long limit) {
        if (buffer == null) buffer = new byte[131072];
        sha.Initialize();
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan)) {
            int count; long remaining = limit;
            while (remaining > 0 && (count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining))) > 0) {
                token.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, count, buffer, 0); remaining -= count;
            }
            sha.TransformFinalBlock(new byte[0], 0, 0); return BitConverter.ToString(sha.Hash);
        }
    }
}

// Limits how many decoded pixels are in memory at once when images are read in parallel.
public sealed class PixelBudget {
    readonly long limit; long used; readonly object gate = new object();
    public PixelBudget(long limit) { this.limit = limit; }
    public void Acquire(long pixels, CancellationToken token) {
        lock (gate) {
            while (used > 0 && used + pixels > limit) { token.ThrowIfCancellationRequested(); Monitor.Wait(gate, 100); }
            used += pixels;
        }
    }
    public void Release(long pixels) { lock (gate) { used -= pixels; Monitor.PulseAll(gate); } }
}

public class ScannedFile {
    public string Path, Hash, ImageWarning;
    public long Length;
    public DateTime Modified;
    public ulong? VisualHash;
    public double Aspect;
    public int Width, Height;
    public MovePlan Snapshot() { return new MovePlan {Source = Path, Length = Length, Modified = Modified}; }
}
public static class ThumbnailLoader {
    public static Bitmap Load(string path, int maximum) {
        using (var original = Image.FromFile(path)) {
            double scale = Math.Min(1, (double)maximum / Math.Max(original.Width, original.Height));
            var thumbnail = new Bitmap(Math.Max(1, (int)(original.Width * scale)), Math.Max(1, (int)(original.Height * scale)));
            try { using (var g = Graphics.FromImage(thumbnail)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(original, 0, 0, thumbnail.Width, thumbnail.Height); } return thumbnail; }
            catch { thumbnail.Dispose(); throw; }
        }
    }
}
public class DuplicatePair {
    public ScannedFile Left, Right;
    public string Kind, Reason;
}
public class DuplicateViewRow {
    public ScannedFile File;
    public string Detection, Explanation;
    public List<DuplicatePair> Matches = new List<DuplicatePair>();
}
public static class DuplicateView {
    public static List<DuplicateViewRow> Build(IEnumerable<DuplicatePair> pairs, string filter) {
        var rows = new Dictionary<string,DuplicateViewRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in pairs) {
            if (filter != null && pair.Kind != filter) continue;
            foreach (var file in new ScannedFile[] {pair.Left, pair.Right}) {
                DuplicateViewRow row; if (!rows.TryGetValue(file.Path, out row)) rows[file.Path] = row = new DuplicateViewRow {File = file}; row.Matches.Add(pair);
            }
        }
        foreach (var row in rows.Values) {
            row.Detection = String.Join(", ", row.Matches.Select(p => p.Kind + (p.Kind == "Similar name" && p.Left.Hash != p.Right.Hash ? " / Different contents" : "")).Distinct());
            row.Explanation = String.Join(Environment.NewLine, row.Matches.Select(p => p.Reason).Distinct());
        }
        return rows.Values.OrderBy(r => r.File.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
public class ScanResult {
    public List<ScannedFile> Files = new List<ScannedFile>();
    public List<DuplicatePair> Pairs = new List<DuplicatePair>();
    public List<string> Warnings = new List<string>();
    public int FilesHashed, DirectoriesVisited;
    public long BytesHashed, BytesSampled, VisualComparisons;
}

// Seven disjoint bands cover 64 bits. At distance <= 6, at least one band
// must be identical, so candidate indexing cannot miss a qualifying hash.
public class VisualIndex {
    readonly Dictionary<ulong,List<ScannedFile>>[] bands = new Dictionary<ulong,List<ScannedFile>>[7];
    public long Comparisons;
    public VisualIndex() { for (int i = 0; i < bands.Length; i++) bands[i] = new Dictionary<ulong,List<ScannedFile>>(); }
    static ulong Band(ulong hash, int band) { return band == 0 ? hash & 1023UL : (hash >> (10 + (band - 1) * 9)) & 511UL; }
    public static int Distance(ulong a, ulong b) { ulong x = a ^ b; int count = 0; while (x != 0) { count++; x &= x - 1; } return count; }
    public void Add(ScannedFile file) {
        for (int i = 0; i < bands.Length; i++) {
            ulong key = Band(file.VisualHash.Value, i); List<ScannedFile> list;
            if (!bands[i].TryGetValue(key, out list)) bands[i][key] = list = new List<ScannedFile>(); list.Add(file);
        }
    }
    public IEnumerable<ScannedFile> Find(ulong hash, CancellationToken token) {
        var seen = new HashSet<ScannedFile>();
        for (int i = 0; i < bands.Length; i++) {
            List<ScannedFile> list; if (!bands[i].TryGetValue(Band(hash, i), out list)) continue;
            foreach (var file in list) {
                token.ThrowIfCancellationRequested(); if (!seen.Add(file)) continue; Comparisons++;
                if (Distance(hash, file.VisualHash.Value) <= 6) yield return file;
            }
        }
    }
}

public static class DuplicateEngine {
    static readonly Regex NameSuffix = new Regex(@"(?:[\s_-]+(?:copy|final|backup)|[\s_-]*\(\d+\))+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex NameSeparator = new Regex(@"[\s_-]+", RegexOptions.Compiled);
    public static readonly string[] ImageExtensions = {".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"};
    const FileAttributes Skipped = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;
    // One directory listing per folder. FileInfo/DirectoryInfo objects carry attributes, size and
    // timestamps from the listing, so no per-file metadata calls are needed. Linked, hidden and
    // system folders are never entered, and the root's own folder chain is checked once.
    static IEnumerable<FileInfo> Enumerate(string root, bool recursive, ScanResult result, HashSet<string> visited, CancellationToken token) {
        var warnings = result.Warnings; string exe = System.Windows.Forms.Application.ExecutablePath;
        string full = Path.GetFullPath(root), rootError = null;
        try { FileSafety.CheckFolders(full); } catch (Exception ex) { rootError = ex.Message; }
        if (rootError != null) { warnings.Add(full + ": " + rootError); yield break; }
        var dirs = new Stack<DirectoryInfo>(); dirs.Push(new DirectoryInfo(full));
        while (dirs.Count > 0) {
            token.ThrowIfCancellationRequested(); var dir = dirs.Pop();
            if (!visited.Add(dir.FullName.TrimEnd(Path.DirectorySeparatorChar))) continue;
            result.DirectoriesVisited++;
            FileInfo[] files; DirectoryInfo[] children;
            try {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) { warnings.Add("Skipped linked folder: " + dir.FullName); continue; }
                files = dir.GetFiles(); children = recursive ? dir.GetDirectories() : new DirectoryInfo[0];
            } catch (Exception ex) { warnings.Add(dir.FullName + ": " + ex.Message); continue; }
            foreach (var file in files) {
                token.ThrowIfCancellationRequested(); bool allowed = false;
                try { allowed = (file.Attributes & Skipped) == 0 && !file.Name.StartsWith(".") && !String.Equals(file.FullName, exe, StringComparison.OrdinalIgnoreCase); }
                catch (Exception ex) { warnings.Add(file.FullName + ": " + ex.Message); }
                if (allowed) yield return file;
            }
            foreach (var child in children) {
                try { if ((child.Attributes & Skipped) == 0) dirs.Push(child); }
                catch (Exception ex) { warnings.Add(child.FullName + ": " + ex.Message); }
            }
        }
    }
    public static bool IsImage(string path) { return ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()); }
    public static string NameKey(string path) {
        string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        name = NameSuffix.Replace(name, "");
        return NameSeparator.Replace(name, "") + "|" + Path.GetExtension(path).ToLowerInvariant();
    }
    static void ReadVisual(ScannedFile file, PixelBudget budget, CancellationToken token) {
        if (!IsImage(file.Path)) return;
        try {
            // Opening reads only the header; pixels are decoded by DrawImage below, under the shared pixel budget.
            using (var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            using (var input = Image.FromStream(stream, false, false)) {
                file.Width = input.Width; file.Height = input.Height; file.Aspect = (double)input.Width / input.Height;
                long pixels = Math.Max(1L, (long)input.Width * input.Height);
                budget.Acquire(pixels, token);
                try {
                using (var thumb = new Bitmap(9, 8)) {
                    using (var g = Graphics.FromImage(thumb)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(input, 0, 0, 9, 8); }
                    ulong bits = 0; int min = 255, max = 0;
                    for (int y = 0; y < 8; y++) for (int x = 0; x < 9; x++) {
                        Color c = thumb.GetPixel(x, y); int v = (c.R * 299 + c.G * 587 + c.B * 114) / 1000; min = Math.Min(min, v); max = Math.Max(max, v);
                        if (x < 8) { Color r = thumb.GetPixel(x + 1, y); int rv = (r.R * 299 + r.G * 587 + r.B * 114) / 1000; if (v > rv) bits |= 1UL << (y * 8 + x); }
                    }
                    if (max - min >= 20) file.VisualHash = bits; // Do not classify flat pictures as similar solely from a blank hash.
                }
                } finally { budget.Release(pixels); }
            }
        } catch (OperationCanceledException) { throw; }
        catch (Exception ex) { file.ImageWarning = "Image comparison unavailable: " + file.Path + " (" + ex.Message + ")"; }
    }
    const long SampleThreshold = 262144; const int SampleBytes = 65536;
    public static ScanResult Scan(string source, string destination, bool recursive, bool names, bool exact, bool images, CancellationToken token, Action<string> progress) {
        if (!Directory.Exists(source)) throw new IOException("Choose an existing source folder.");
        var result = new ScanResult(); var found = new Dictionary<string,FileInfo>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object progressGate = new object(); Action<string> report = text => { lock (progressGate) progress(text); };
        foreach (string root in new string[] {source, destination}.Where(p => !String.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase)) {
            if (!Directory.Exists(root)) continue;
            foreach (var info in Enumerate(root, recursive, result, visited, token)) {
                if (!found.ContainsKey(info.FullName)) found[info.FullName] = info;
                if (found.Count % 500 == 0) report("Listing files: " + found.Count + " found");
            }
        }
        foreach (var path in found.Keys.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) {
            try { var info = found[path]; result.Files.Add(new ScannedFile {Path = path, Length = info.Length, Modified = info.LastWriteTimeUtc}); }
            catch (Exception ex) { result.Warnings.Add(path + ": " + ex.Message); }
        }
        report("Found " + result.Files.Count + " file(s)");
        if (images) {
            var pictures = result.Files.Where(f => IsImage(f.Path)).ToList(); int read = 0;
            var budget = new PixelBudget(64000000); // about 256 MB of decoded pixels at most, across all workers
            var options = new ParallelOptions {CancellationToken = token, MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount))};
            try {
                Parallel.ForEach(pictures, options, file => {
                    token.ThrowIfCancellationRequested(); ReadVisual(file, budget, token);
                    int n = Interlocked.Increment(ref read); if (n % 8 == 0 || n == pictures.Count) report("Reading images " + n + " / " + pictures.Count + ": " + Path.GetFileName(file.Path));
                });
            } catch (AggregateException ex) {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                throw ex.InnerExceptions.Count == 1 ? ex.InnerExceptions[0] : ex;
            }
            var changed = new HashSet<ScannedFile>();
            foreach (var file in pictures) {
                token.ThrowIfCancellationRequested();
                if (file.ImageWarning != null) result.Warnings.Add(file.ImageWarning);
                try { FileSafety.VerifyFile(file.Snapshot()); } catch (Exception ex) { changed.Add(file); result.Warnings.Add(file.Path + ": " + ex.Message); }
            }
            if (changed.Count > 0) result.Files.RemoveAll(changed.Contains);
        }
        if (images && result.Files.Any(f => new string[] {".webp", ".heic", ".svg"}.Contains(Path.GetExtension(f.Path).ToLowerInvariant()))) result.Warnings.Add("WEBP, HEIC and SVG: name and exact-content checks only; no visual comparison.");
        var hashFailures = new HashSet<ScannedFile>();
        byte[] hashBuffer = new byte[131072];
        using (var sha = FileSafety.NewSha256()) {
        Func<ScannedFile,bool> ensureHash = file => {
            token.ThrowIfCancellationRequested(); if (file.Hash != null) return true; if (hashFailures.Contains(file)) return false;
            try {
                report("Checking contents: " + Path.GetFileName(file.Path)); FileSafety.VerifyFile(file.Snapshot());
                string hash = FileSafety.Hash(file.Path, token, hashBuffer, sha, long.MaxValue); FileSafety.VerifyFile(file.Snapshot());
                file.Hash = hash; result.FilesHashed++; result.BytesHashed += file.Length; return true;
            } catch (OperationCanceledException) { throw; } catch (Exception ex) { hashFailures.Add(file); result.Warnings.Add(file.Path + ": " + ex.Message); return false; }
        };
        // Large same-size files are first compared by a hash of their first 64 KiB. Files whose samples
        // differ cannot be identical, so they are never fully read for the exact check. Matching
        // samples are not trusted: exact matches still require the full SHA-256 below.
        Func<ScannedFile,string> sample = file => {
            token.ThrowIfCancellationRequested(); if (hashFailures.Contains(file)) return null;
            try {
                report("Sampling contents: " + Path.GetFileName(file.Path)); FileSafety.VerifyFile(file.Snapshot());
                string value = FileSafety.Hash(file.Path, token, hashBuffer, sha, SampleBytes); result.BytesSampled += Math.Min(file.Length, SampleBytes); return "head:" + value;
            } catch (OperationCanceledException) { throw; } catch (Exception ex) { hashFailures.Add(file); result.Warnings.Add(file.Path + ": " + ex.Message); return null; }
        };
        var pairKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<ScannedFile, ScannedFile, string, string> add = (a, b, kind, reason) => {
            if (!ensureHash(a) || !ensureHash(b)) return;
            string key = String.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase) < 0 ? a.Path + "\0" + b.Path : b.Path + "\0" + a.Path;
            if (pairKeys.Add(key)) result.Pairs.Add(new DuplicatePair {Left = a, Right = b, Kind = kind, Reason = reason});
        };
        if (exact) foreach (var sizes in result.Files.GroupBy(f => f.Length).Where(g => g.Count() > 1)) {
            var candidates = sizes.Key > SampleThreshold
                ? sizes.Select(f => new {File = f, Key = sample(f)}).ToList().Where(x => x.Key != null).GroupBy(x => x.Key).Where(g => g.Count() > 1).Select(g => g.Select(x => x.File).ToList()).ToList()
                : new List<List<ScannedFile>> {sizes.ToList()};
            foreach (var candidate in candidates)
            foreach (var group in candidate.Where(f => ensureHash(f)).GroupBy(f => f.Hash).Where(g => g.Count() > 1)) {
                var list = group.ToList(); for (int i = 1; i < list.Count; i++) add(list[0], list[i], "Exact duplicate", "Same file contents (SHA-256). File names may differ.");
            }
        }
        if (names) foreach (var group in result.Files.GroupBy(f => NameKey(f.Path)).Where(g => g.Count() > 1)) {
            var list = group.Where(f => ensureHash(f)).ToList(); for (int i = 1; i < list.Count; i++) add(list[0], list[i], "Similar name", list[0].Hash == list[i].Hash ? "Similar names; contents also match." : "Similar names, DIFFERENT contents. Review both; they may be different photos or document versions.");
        }
        if (images) {
            var photos = result.Files.Where(f => f.VisualHash.HasValue).ToList(); var index = new VisualIndex();
            for (int i = 0; i < photos.Count; i++) {
                token.ThrowIfCancellationRequested(); if (i % 16 == 0 || i == photos.Count - 1) report("Comparing images " + (i + 1) + " / " + photos.Count);
                var a = photos[i];
                foreach (var b in index.Find(a.VisualHash.Value, token)) {
                    if (Math.Abs(a.Aspect - b.Aspect) / Math.Max(a.Aspect, b.Aspect) > .05 || !ensureHash(a) || !ensureHash(b)) continue;
                    if (exact && a.Hash == b.Hash) continue;
                    int distance = VisualIndex.Distance(a.VisualHash.Value, b.VisualHash.Value);
                    add(a, b, "Similar image", "Similar image structure (" + distance + "/64 difference). Potential match only; review the previews.");
                }
                index.Add(a);
            }
            result.VisualComparisons = index.Comparisons;
        }
        }
        return result;
    }
    public static void VerifyForDeletion(IEnumerable<ScannedFile> files) {
        foreach (var f in files) {
            if (String.IsNullOrEmpty(f.Hash)) throw new IOException("No content fingerprint is available for this file. Scan again: " + f.Path);
            FileSafety.Verify(f.Snapshot());
            if (FileSafety.Hash(f.Path, CancellationToken.None) != f.Hash) throw new IOException("File contents changed since scan: " + f.Path + ". Scan again.");
            FileSafety.Verify(f.Snapshot());
        }
    }
}
