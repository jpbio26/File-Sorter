using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public static class FeatureTests {
    static int assertions; static List<string> notes = new List<string>();
    static string lastCheck = "(none)";
    static void Check(bool condition, string text) { assertions++; if (!condition) throw new Exception(text); lastCheck = text; }
    static bool Throws(Action a) { try { a(); return false; } catch (IOException) { return true; } }
    static MovePlan Rename(string src, string filename) { var f = new FileInfo(src); return new MovePlan {Source = src, Target = Path.Combine(f.DirectoryName, filename), Length = f.Length, Modified = f.LastWriteTimeUtc}; }
    static void ImageFixture(string path, int size, bool reversed) {
        using (var b = new Bitmap(size, size)) {
            using (var g = Graphics.FromImage(b)) {
                g.Clear(Color.White); g.FillEllipse(Brushes.Navy, reversed ? 0 : size / 3, 0, size * 2 / 3, size * 2 / 3); g.FillRectangle(Brushes.OrangeRed, 0, size * 2 / 3, size / 2, size / 3); g.DrawLine(Pens.Black, 0, 0, size, size);
            } b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    public static int Run(string report) {
        string root = Path.Combine(Path.GetTempPath(), "SorterFeatures-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        // Cleanup refuses AppData, and the temp folder is inside it, so cleanup fixtures live in the user profile.
        string cleanupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FileSorterFAC-QA-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(cleanupRoot);
        try {
            Check(AppInfo.Name == "File Sorter FAC" && AppInfo.Version == "2.8.0", "FAC branding and version");
            string cleanupFixture=Path.Combine(cleanupRoot,"cleanup-fixture");Directory.CreateDirectory(cleanupFixture);
            string emptyLeaf=Path.Combine(cleanupFixture,"empty-leaf");Directory.CreateDirectory(emptyLeaf);
            string nonemptyFolder=Path.Combine(cleanupFixture,"nonempty");Directory.CreateDirectory(nonemptyFolder);
            File.WriteAllText(Path.Combine(nonemptyFolder,"big.dat"),new string('x',2048));
            var cleanupCheck=CleanupScanner.Scan(cleanupFixture,1024,CancellationToken.None);
            Check(cleanupCheck.EmptyFolders.Contains(emptyLeaf) && !cleanupCheck.EmptyFolders.Contains(cleanupFixture), "empty cleanup identifies leaf folders but never the selected root");
            Check(cleanupCheck.LargeFiles.Any(f=>f.Length==2048),"large file finder uses configurable byte threshold");
            Check(Throws(()=>CleanupScanner.ValidateEmptyFolder(cleanupFixture,nonemptyFolder)),"never delete nonempty folders");
            Check(Throws(()=>CleanupScanner.ValidateEmptyFolder(cleanupFixture,cleanupFixture)),"never delete scanned root");

            SortHistory.TestHistoryFile = Path.Combine(root, "test-history.jsonl");
            string histRoot = Path.Combine(root,"history-check"); Directory.CreateDirectory(histRoot);
            string hSource = Path.Combine(histRoot,"test.txt"); File.WriteAllText(hSource,"journal test");
            string hTarget = Path.Combine(histRoot,"output","test.txt");
            var hPlan = Rename(hSource,"test.txt"); hPlan.Target = hTarget;
            var journal = SortHistory.Stage(hPlan); SortEngine.Move(hPlan); SortHistory.Complete(journal);
            Check(SortHistory.All().Any(x => x.Id == journal.Id && x.State == "Moved"), "completed sort move written to persistent history");
            SortHistory.Restore(journal.Id);
            Check(File.Exists(hSource) && !File.Exists(hTarget) && File.ReadAllText(hSource)=="journal test", "undo restores original path and content");
            Check(SortHistory.All().Any(x => x.Id == journal.Id && x.State == "Restored"), "restore status persisted");
            // NTFS timestamps are finer than the milliseconds kept by JSON dates.
            string preciseSource=Path.Combine(histRoot,"precise.txt"), preciseTarget=Path.Combine(histRoot,"output","precise.txt"); File.WriteAllText(preciseSource,"precise");
            var preciseTime=new DateTime(2024,5,6,7,8,9,DateTimeKind.Utc).AddTicks(1234567); File.SetLastWriteTimeUtc(preciseSource,preciseTime);
            var precisePlan=Rename(preciseSource,"precise.txt"); precisePlan.Target=preciseTarget;
            var preciseRecord=SortHistory.Stage(precisePlan); SortEngine.Move(precisePlan); SortHistory.Complete(preciseRecord); SortHistory.Restore(preciseRecord.Id);
            Check(File.GetLastWriteTimeUtc(preciseSource)==precisePlan.Modified && !File.Exists(preciseTarget), "undo works for files with sub-millisecond timestamps");
            int historyCount=SortHistory.All().Count; File.AppendAllText(SortHistory.HistoryFile,"{\"Id\":\"cut\",\"Sour");
            Check(SortHistory.All().Count==historyCount, "a history line cut short by a crash does not hide other entries");
            var afterCrash=SortHistory.Stage(Rename(preciseSource,"after-crash.txt"));
            Check(SortHistory.All().Any(x=>x.Id==afterCrash.Id), "history recorded after a cut line is still readable");

            // Restore must refuse an existing path, including a newly created user file.
            string collisionSource=Path.Combine(histRoot,"collision.txt");
            File.WriteAllText(collisionSource,"original data");
            string collisionTarget=Path.Combine(histRoot,"output","collision.txt");
            var collisionPlan=Rename(collisionSource,"collision.txt");collisionPlan.Target=collisionTarget;
            var collisionRecord=SortHistory.Stage(collisionPlan);SortEngine.Move(collisionPlan);SortHistory.Complete(collisionRecord);
            File.WriteAllText(collisionSource,"new user data");
            Check(Throws(()=>SortHistory.Restore(collisionRecord.Id)), "undo rejects occupied original path");
            Check(File.ReadAllText(collisionSource)=="new user data" && File.ReadAllText(collisionTarget)=="original data", "undo never overwrites new file");
            File.Delete(collisionSource);
            File.AppendAllText(collisionTarget," modified after move");
            Check(Throws(()=>SortHistory.Restore(collisionRecord.Id)), "undo rejects modified moved file");
            Check(File.Exists(collisionTarget) && !File.Exists(collisionSource), "undo leaves changed destination untouched");
            string outside=Path.Combine(cleanupRoot,"not-in-cleanup-fixture");Directory.CreateDirectory(outside);
            Check(Throws(()=>CleanupScanner.ValidateEmptyFolder(cleanupFixture,outside)),"cleanup never accepts a sibling outside its scanned root");
            Check(Throws(()=>CleanupScanner.RequireSafeRoot(Path.GetPathRoot(cleanupFixture))),"cleanup refuses an entire drive");
            Check(Throws(()=>CleanupScanner.RequireSafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))),"cleanup refuses application data folders");
            var cancelled=new CancellationTokenSource();cancelled.Cancel();
            bool cancelledScan=false;
            try {CleanupScanner.Scan(cleanupFixture,1,cancelled.Token);} catch(OperationCanceledException) {cancelledScan=true;}
            Check(cancelledScan,"cleanup scanning honors cancellation");
            int progressSignals=0, visitedFolders=0, visitedFiles=0;
            string stress=Path.Combine(cleanupRoot,"streaming-scanner"); Directory.CreateDirectory(stress);
            for(int idx=0;idx<1025;idx++) File.WriteAllText(Path.Combine(stress,"f"+idx+".txt"),"x");
            var streamed=CleanupScanner.Scan(stress,1,CancellationToken.None,(dirs,items)=>{
                progressSignals++;visitedFolders=dirs;visitedFiles=items;
            });
            Check(streamed.FileCount==1025 && streamed.LargeFiles.Count==1025,"streaming cleanup lists large directories without losing results");
            Check(progressSignals>0 && visitedFiles==1025,"streaming cleanup reports scan progress");
            var capped=new CleanupScanResult(); for(int k=0;k<500;k++)capped.Warn("warning "+k);
            Check(capped.Warnings.Count==200 && capped.AdditionalWarnings==300 && capped.TotalWarnings==500,"cleanup warning memory is bounded and totals preserved");



            Check(ReleaseClient.NormalizeRepo("https://github.com/acme/fac.git") == "acme/fac", "normalize HTTPS GitHub repository");
            bool repoRejected = false; try { ReleaseClient.NormalizeRepo("https://example.com/unsafe"); } catch (ArgumentException) { repoRejected = true; }
            Check(repoRejected, "invalid repository rejected");
            Check(ReleaseClient.IsNewer("v2.8.1") && !ReleaseClient.IsNewer("v" + AppInfo.Version), "newer release version recognized");
            Check(ReleaseClient.ParseVersion("v2.3.1").CompareTo(ReleaseClient.ParseVersion(AppInfo.Version)) < 0, "older release rejected");
            var exactCopies = new List<ScannedFile> {
                new ScannedFile {Path = "C:\\fixtures\\copy1.bin", Hash = "abcdef", Length = 5},
                new ScannedFile {Path = "C:\\fixtures\\copy2.bin", Hash = "abcdef", Length = 5}
            };
            var checkedCopies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Check(DuplicateSelection.CanSelect(exactCopies, checkedCopies, exactCopies[0].Path), "first duplicate copy selectable");
            checkedCopies.Add(exactCopies[0].Path);
            Check(!DuplicateSelection.CanSelect(exactCopies, checkedCopies, exactCopies[1].Path), "last identical copy protected");
            Check(DuplicateSelection.LeavesCopy(exactCopies, checkedCopies), "selected duplicates retain a copy");
            checkedCopies.Add(exactCopies[1].Path);
            Check(!DuplicateSelection.LeavesCopy(exactCopies, checkedCopies), "deletion blocked when all copies selected");
            Check(RenameEngine.Pattern("Trip_{number}", "a.jpg", DateTime.Now, 1, 3) == "Trip_001", "pattern numbering");
            foreach (string invalid in new string[] {"", "../bad", "a/b", "CON", "nul.txt", "name.", "a ", "a:b"}) Check(Throws(() => RenameEngine.ValidateName(invalid, ".jpg")), "reject invalid name " + invalid);
            string a = Path.Combine(root, "a.txt"), b = Path.Combine(root, "b.txt"); File.WriteAllText(a, "alpha"); File.WriteAllText(b, "beta");
            var swaps = new List<MovePlan> {Rename(a, "b.txt"), Rename(b, "a.txt")}; Check(RenameEngine.Apply(swaps) == 2, "swap rename count"); Check(File.ReadAllText(a) == "beta" && File.ReadAllText(b) == "alpha", "swap preserves both contents");
            Check(Throws(() => RenameEngine.Apply(new List<MovePlan> {Rename(a, "b.txt")})), "rename never overwrites unrelated file");
            Check(File.ReadAllText(a) == "beta" && File.ReadAllText(b) == "alpha", "collision leaves files unchanged");
            Check(Throws(() => RenameEngine.Apply(new List<MovePlan> {Rename(a, "same.txt"), Rename(b, "same.txt")})), "duplicate planned names rejected");
            var changed = Rename(a, "new.txt"); File.AppendAllText(a, "changed"); Check(Throws(() => RenameEngine.Apply(new List<MovePlan> {changed})), "changed source rejected for rename");
            var caseOnly = Rename(b, "B.txt"); Check(RenameEngine.Apply(new List<MovePlan> {caseOnly}) == 1 && Directory.GetFiles(root).Any(f => Path.GetFileName(f) == "B.txt"), "case-only rename");
            Check(Throws(() => RenameEngine.ValidatePlans(new List<MovePlan> {Rename(a, "a.jpg")})), "extension protected");
            string output = Path.Combine(root, "Sorted"); var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {{a, "Renamed.txt"}};
            var sort = SortEngine.Plan(root, output, 0, 0, 1, true, names); Check(sort.Any(p => p.Source == a && p.Target.EndsWith(Path.Combine("Documents", "Renamed.txt"))), "custom name reaches sort destination");
            string scans = Path.Combine(root, "scan"), destination = Path.Combine(scans, "Sorted"); Directory.CreateDirectory(scans); Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(scans, "report.txt"), "version one"); File.WriteAllText(Path.Combine(scans, "report_final.txt"), "version two");
            File.WriteAllText(Path.Combine(scans, "original.bin"), "exact contents"); File.WriteAllText(Path.Combine(destination, "backup.bin"), "exact contents");
            ImageFixture(Path.Combine(scans, "scene.png"), 180, false); ImageFixture(Path.Combine(scans, "resized.png"), 360, false);
            ImageFixture(Path.Combine(scans, "scene (1).png"), 180, true);
            File.WriteAllText(Path.Combine(scans, "broken.jpg"), "not an image");
            var r = DuplicateEngine.Scan(scans, destination, true, true, true, true, CancellationToken.None, s => {});
            Check(r.Files.Count == 8, "overlapping source/destination paths deduplicated");
            Check(r.DirectoriesVisited == 2, "overlapping destination is not traversed twice");
            Check(r.Pairs.Any(p => p.Kind == "Exact duplicate" && Path.GetFileName(p.Right.Path) == "backup.bin"), "exact duplicate in existing destination detected");
            Check(r.Pairs.Any(p => p.Kind == "Similar name" && p.Reason.Contains("DIFFERENT contents")), "similar names with different document contents remain potential only");
            Check(r.Pairs.Any(p => p.Kind == "Similar image" && new string[] {Path.GetFileName(p.Left.Path), Path.GetFileName(p.Right.Path)}.Contains("resized.png")), "resized image similarity");
            Check(r.Pairs.Any(p => p.Kind == "Similar name" && new string[] {Path.GetFileName(p.Left.Path), Path.GetFileName(p.Right.Path)}.Contains("scene (1).png")), "different photo same base name marked for name only");
            Check(r.Warnings.Any(w => w.Contains("broken.jpg")), "unreadable image reported");
            Check(r.Pairs.All(p => !String.IsNullOrEmpty(p.Left.Hash) && !String.IsNullOrEmpty(p.Right.Hash)), "every displayed match retains verified content fingerprints");
            var imagesOnly = DuplicateEngine.Scan(scans, "", false, false, false, true, CancellationToken.None, s => {});
            Check(imagesOnly.Pairs.Any(p => p.Kind == "Similar image"), "image-only mode still finds resized images");
            string samePhotos = Path.Combine(root, "same-photos"); Directory.CreateDirectory(samePhotos); File.Copy(Path.Combine(scans, "scene.png"), Path.Combine(samePhotos, "one.png")); File.Copy(Path.Combine(scans, "scene.png"), Path.Combine(samePhotos, "two.png"));
            var identicalImages = DuplicateEngine.Scan(samePhotos, "", false, false, false, true, CancellationToken.None, s => {});
            Check(identicalImages.Pairs.Count == 1 && identicalImages.Pairs[0].Kind == "Similar image", "image-only mode finds identical pictures when exact option is off");
            Check(DuplicateEngine.NameKey("photocopy.txt") != DuplicateEngine.NameKey("photo.txt"), "ordinary words are not stripped as copy suffixes");
            string unique = Path.Combine(root, "unique"); Directory.CreateDirectory(unique);
            for (int i = 1; i <= 10; i++) File.WriteAllBytes(Path.Combine(unique, "file-" + i + ".dat"), new byte[i * 100]);
            var uniqueScan = DuplicateEngine.Scan(unique, "", false, false, true, false, CancellationToken.None, s => {});
            Check(uniqueScan.Pairs.Count == 0 && uniqueScan.FilesHashed == 0 && uniqueScan.BytesHashed == 0, "unique-size files require no content reads in exact scan");
            Check(Throws(() => DuplicateEngine.VerifyForDeletion(new ScannedFile[] {uniqueScan.Files[0]})), "unfingerprinted unmatched file cannot be deleted");
            var sameSize = Path.Combine(unique, "equal-size.dat"); File.WriteAllBytes(sameSize, Enumerable.Repeat((byte)9, 100).ToArray());
            var contentScan = DuplicateEngine.Scan(unique, "", false, false, true, false, CancellationToken.None, s => {});
            Check(contentScan.Pairs.Count == 0 && contentScan.FilesHashed == 2, "same size with different content is not an exact duplicate");
            var visualIndex = new VisualIndex(); var indexed = new List<ScannedFile>(); var random = new Random(8793); var bytes = new byte[8];
            for (int i = 0; i < 400; i++) { random.NextBytes(bytes); var f = new ScannedFile {Path = i.ToString(), VisualHash = BitConverter.ToUInt64(bytes, 0)}; visualIndex.Add(f); indexed.Add(f); }
            for (int bit = 0; bit < 64; bit++) {
                ulong query = indexed[0].VisualHash.Value ^ (1UL << bit);
                var found = new HashSet<ScannedFile>(visualIndex.Find(query, CancellationToken.None));
                var expected = new HashSet<ScannedFile>(indexed.Where(f => BitCountIndependent(query ^ f.VisualHash.Value) <= 6));
                Check(found.SetEquals(expected), "visual index agrees with exhaustive search at bit " + bit);
            }
            for (int distance = 0; distance <= 7; distance++) {
                ulong query = indexed[1].VisualHash.Value; for (int bit = 0; bit < distance; bit++) query ^= 1UL << (bit * 9);
                Check(visualIndex.Find(query, CancellationToken.None).Contains(indexed[1]) == (distance <= 6), "visual threshold boundary " + distance);
            }
            Check(visualIndex.Comparisons < 72 * indexed.Count / 4, "visual index avoids most unrelated comparisons on deterministic random fixture");
            var onlyNames = DuplicateEngine.Scan(scans, "", false, true, false, false, CancellationToken.None, s => {}); Check(onlyNames.Pairs.All(p => p.Kind == "Similar name"), "detection option filtering");
            var exact = r.Files.First(f => Path.GetFileName(f.Path) == "original.bin"); DuplicateEngine.VerifyForDeletion(new ScannedFile[] {exact}); Check(File.Exists(exact.Path), "verification never deletes");
            File.WriteAllText(exact.Path, "tampered bytes"); File.SetLastWriteTimeUtc(exact.Path, exact.Modified); Check(Throws(() => DuplicateEngine.VerifyForDeletion(new ScannedFile[] {exact})), "deletion rejects changed contents even with restored timestamp");
            int calls = 0; var selected = new List<ScannedFile> {r.Files[0]};
            Check(!DeleteConfirmations.Confirm(new List<ScannedFile>(), () => {calls++; return true;}, () => {calls++; return true;}) && calls == 0, "empty deletion has no confirmation/action");
            Check(!DeleteConfirmations.Confirm(selected, () => false, () => {calls++; return true;}) && calls == 0, "cancel first warning stops second");
            Check(!DeleteConfirmations.Confirm(selected, () => true, () => false), "cancel final confirmation stops deletion");
            Check(DeleteConfirmations.Confirm(selected, () => {calls++; return true;}, () => {calls++; return true;}) && calls == 2, "both confirmations required");
            using (var cts = new CancellationTokenSource()) { cts.Cancel(); bool canceled = false; try { DuplicateEngine.Scan(scans, "", true, true, true, true, cts.Token, s => {}); } catch (OperationCanceledException) { canceled = true; } Check(canceled, "scan cancellation"); }
            // ---- 2.3 engine regressions ----
            string largeDir = Path.Combine(root, "large-files"); Directory.CreateDirectory(largeDir);
            var head = new byte[400000]; new Random(5).NextBytes(head);
            File.WriteAllBytes(Path.Combine(largeDir, "a.bin"), head); File.WriteAllBytes(Path.Combine(largeDir, "a-copy.bin"), head);
            var tail = (byte[])head.Clone(); tail[tail.Length - 1] ^= 0xFF; File.WriteAllBytes(Path.Combine(largeDir, "same-head-different-tail.bin"), tail);
            var otherHead = (byte[])head.Clone(); otherHead[10] ^= 0xFF; File.WriteAllBytes(Path.Combine(largeDir, "different-head.bin"), otherHead);
            var sampled = DuplicateEngine.Scan(largeDir, "", false, false, true, false, CancellationToken.None, s => {});
            Check(sampled.Pairs.Count == 1 && sampled.Pairs[0].Kind == "Exact duplicate" && new[] {Path.GetFileName(sampled.Pairs[0].Left.Path), Path.GetFileName(sampled.Pairs[0].Right.Path)}.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(new[] {"a-copy.bin", "a.bin"}), "large exact duplicates found after head sampling");
            Check(sampled.FilesHashed == 3 && sampled.BytesSampled > 0, "same-size file with a different first 64 KiB is never fully read");
            Check(!sampled.Pairs.Any(p => p.Left.Path.EndsWith("tail.bin") || p.Right.Path.EndsWith("tail.bin")), "identical first 64 KiB but different ending is not an exact duplicate");
            using (var managed = new System.Security.Cryptography.SHA256Managed()) using (var stream = File.OpenRead(Path.Combine(largeDir, "a.bin"))) Check(BitConverter.ToString(managed.ComputeHash(stream)) == FileSafety.Hash(Path.Combine(largeDir, "a.bin"), CancellationToken.None), "native SHA-256 equals managed SHA-256");
            string hidden = Path.Combine(largeDir, "hidden-copy.bin"); File.WriteAllBytes(hidden, head); File.SetAttributes(hidden, FileAttributes.Hidden);
            var hiddenScan = DuplicateEngine.Scan(largeDir, "", false, true, true, false, CancellationToken.None, s => {});
            Check(!hiddenScan.Files.Any(f => String.Equals(f.Path, hidden, StringComparison.OrdinalIgnoreCase)), "hidden files are excluded using listing attributes");
            File.SetAttributes(hidden, FileAttributes.Normal); File.Delete(hidden);
            string manyImages = Path.Combine(root, "many-images"); Directory.CreateDirectory(manyImages);
            for (int i = 0; i < 32; i++) ImageFixture(Path.Combine(manyImages, "pic-" + i + ".png"), 120 + (i % 8) * 20, i % 3 == 0);
            Func<ScanResult, string> signature = x => String.Join("\n", x.Pairs.Select(p => p.Kind + "|" + p.Left.Path + "|" + p.Right.Path).OrderBy(z => z, StringComparer.Ordinal));
            var firstImages = DuplicateEngine.Scan(manyImages, "", false, false, false, true, CancellationToken.None, s => {});
            Check(firstImages.Pairs.Count > 0 && signature(firstImages) == signature(DuplicateEngine.Scan(manyImages, "", false, false, false, true, CancellationToken.None, s => {})), "parallel image reading gives identical results on every run");
            Check(firstImages.Files.All(f => f.Width > 0 && f.VisualHash.HasValue), "every fixture image was decoded");
            using (var cts = new CancellationTokenSource()) {
                var stopwatch = new System.Diagnostics.Stopwatch(); bool canceled = false;
                try { DuplicateEngine.Scan(manyImages, "", false, true, true, true, cts.Token, s => { if (s.StartsWith("Reading images") && !cts.IsCancellationRequested) { cts.Cancel(); stopwatch.Start(); } }); } catch (OperationCanceledException) { canceled = true; }
                Check(canceled && stopwatch.ElapsedMilliseconds < 2000, "cancel during parallel image reading stops promptly (" + stopwatch.ElapsedMilliseconds + " ms)");
            }
            var budget = new PixelBudget(100); budget.Acquire(80, CancellationToken.None);
            using (var cts = new CancellationTokenSource()) { cts.Cancel(); bool stopped = false; try { budget.Acquire(50, cts.Token); } catch (OperationCanceledException) { stopped = true; } Check(stopped, "pixel budget wait is cancelable and bounded"); }
            budget.Release(80); budget.Acquire(1000, CancellationToken.None); budget.Release(1000); Check(true, "an image larger than the budget still runs alone");
            var cache = new ThumbnailCache(4); var bitmaps = Enumerable.Range(0, 6).Select(i => new Bitmap(4, 4)).ToList();
            for (int i = 0; i < 6; i++) cache.Add("k" + i, bitmaps[i], bitmaps[0]);
            Check(cache.Count == 4 && cache.Get("k0") == bitmaps[0] && IsDisposed(bitmaps[1]) && IsDisposed(bitmaps[2]) && !IsDisposed(bitmaps[5]), "thumbnail cache is bounded, disposes evicted images, and keeps on-screen images");
            cache.Clear(); Check(cache.Count == 0 && IsDisposed(bitmaps[0]) && IsDisposed(bitmaps[5]), "thumbnail cache clear disposes every bitmap");
            string planDir = Path.Combine(root, "plan-cache"), planTarget = Path.Combine(planDir, "Sorted", "Documents"); Directory.CreateDirectory(planTarget);
            File.WriteAllText(Path.Combine(planDir, "note.txt"), "new"); File.WriteAllText(Path.Combine(planTarget, "note.txt"), "old hidden"); File.SetAttributes(Path.Combine(planTarget, "note.txt"), FileAttributes.Hidden); Directory.CreateDirectory(Path.Combine(planTarget, "note (1).txt"));
            var cachedPlan = SortEngine.Plan(planDir, Path.Combine(planDir, "Sorted"), 0, 0, 1, true);
            Check(cachedPlan.Count == 1 && cachedPlan[0].Target == Path.Combine(planTarget, "note (2).txt"), "planning never targets hidden files or folders that already use the name");
            File.SetAttributes(Path.Combine(planTarget, "note.txt"), FileAttributes.Normal);
            string realFolder = Path.Combine(root, "real-folder"), linkFolder = Path.Combine(scans, "linked-folder"); Directory.CreateDirectory(realFolder); File.WriteAllText(Path.Combine(realFolder, "inside.txt"), "exact contents");
            if (RunHidden("cmd.exe", "/c mklink /J \"" + linkFolder + "\" \"" + realFolder + "\"") && Directory.Exists(linkFolder)) {
                try {
                    var linked = DuplicateEngine.Scan(scans, "", true, true, true, false, CancellationToken.None, s => {});
                    Check(!linked.Files.Any(f => f.Path.StartsWith(linkFolder, StringComparison.OrdinalIgnoreCase)), "linked (junction) subfolders are not entered");
                    var insideLink = DuplicateEngine.Scan(linkFolder, "", true, true, true, false, CancellationToken.None, s => {});
                    Check(insideLink.Files.Count == 0 && insideLink.Warnings.Any(w => w.Contains("Linked")), "a scan root inside a linked folder is refused with a warning");
                } finally { Directory.Delete(linkFolder); }
                Check(File.Exists(Path.Combine(realFolder, "inside.txt")), "removing the test junction leaves its target intact");
            } else notes.Add("Junction checks skipped: mklink /J was unavailable.");
            var previewRequests = new List<string>();
            using (var window = new SorterWindow(false, path => previewRequests.Add(path))) {
                window.StartPosition=FormStartPosition.Manual; window.Location=new Point(-30000,-30000); window.ShowInTaskbar=false; window.Show();
                Check(window.Text == AppInfo.Name + " v" + AppInfo.Version && AppInfo.Version == "2.8.0", "new UI constructs with current version");
                Check(window.KeyPreview && !String.IsNullOrWhiteSpace(window.AccessibleName), "main window exposes keyboard navigation and accessibility metadata");
                var controls = Descendants(window).ToList(); var tabs = controls.OfType<TabControl>().First(t => t.TabPages.Cast<TabPage>().Any(p => p.Text == "Sort & Rename")); Check(tabs.TabPages.Count == 5, "separate workflows");
                var theme = controls.OfType<ComboBox>().First(c => c.Items.Contains("System")); theme.SelectedIndex = 1; Check(window.BackColor == Color.FromArgb(241,245,251), "light theme override"); theme.SelectedIndex = 2; Check(window.BackColor == Color.FromArgb(49,61,79), "brighter dark theme override");
                Check(controls.OfType<Button>().Single(c => c.Text == "Delete selected (0)").Enabled == false, "delete disabled initially");
                var dup = controls.OfType<DataGridView>().Single(g => g.Columns.Contains("delete")); Check(dup.Rows.Count == 0 && dup.Columns[0] is DataGridViewCheckBoxColumn, "duplicate checkbox column");
                Check(dup.VirtualMode, "duplicate rows are virtualized");
                var cleanupGrids = controls.OfType<DataGridView>().Where(g => g.Columns.Contains("choose")).ToList();
                Check(cleanupGrids.Count == 2 && cleanupGrids.All(g => g.VirtualMode), "cleanup results use memory-efficient virtual rows");
                Check(cleanupGrids.All(g => !String.IsNullOrWhiteSpace(g.AccessibleName) && !String.IsNullOrWhiteSpace(g.AccessibleDescription)), "cleanup result tables expose assistive labels");
                var historyView = controls.OfType<DataGridView>().Single(g => g.Columns.Contains("state") && g.Columns.Contains("source"));
                Check(historyView.VirtualMode, "undo history uses memory-efficient virtual rows");

                // 2,000 synthetic results avoid touching any real user files or invoking the Recycle Bin.
                var emptyResultsGrid = cleanupGrids.Single(g => g.Columns.Count == 2);
                var largeResultsGrid = cleanupGrids.Single(g => g.Columns.Count == 4);
                var syntheticCleanup = new CleanupScanResult();
                for (int ci = 0; ci < 2000; ci++) {
                    syntheticCleanup.EmptyFolders.Add(Path.Combine(root, "synthetic-empty-" + ci));
                    syntheticCleanup.LargeFiles.Add(new ScannedFile {Path=Path.Combine(root,"synthetic-large-" + ci + ".bin"),Length=ci+2048});
                }
                window.DisplayCleanupResults(syntheticCleanup, root);
                Check(emptyResultsGrid.RowCount == 2000 && largeResultsGrid.RowCount == 2000, "2,000 cleanup results display with virtual rows");
                emptyResultsGrid.Rows[1999].Cells["choose"].Value = true;
                largeResultsGrid.Rows[1999].Cells["choose"].Value = true;
                Check(Convert.ToBoolean(emptyResultsGrid.Rows[1999].Cells["choose"].Value), "empty-folder checkbox keeps selection in last virtual row");
                Check(Convert.ToBoolean(largeResultsGrid.Rows[1999].Cells["choose"].Value), "large-file checkbox keeps selection in last virtual row");
                Check(emptyResultsGrid.Rows[1999].Cells["path"].Value.ToString().Contains("synthetic-empty"), "virtual empty folder path resolves on demand");
                Check(largeResultsGrid.Rows[1999].Cells["path"].Value.ToString().Contains("synthetic-large"), "virtual large file path resolves on demand");


                window.DisplayScanResult(r); Check(dup.RowCount > 0 && dup.Rows.Cast<DataGridViewRow>().All(row => !Convert.ToBoolean(row.Cells[0].Value)), "rendered duplicates initially unchecked");
                dup.Rows[0].Cells[0].Value = true;
                Check(controls.OfType<Button>().Single(c => c.Text == "Delete selected (1)").Enabled, "virtual checkbox updates explicit deletion selection");
                controls.OfType<ComboBox>().Single(c => c.Items.Contains("All potential matches")).SelectedIndex = 1;
                Check(controls.OfType<Button>().Single(c => c.Text == "Delete selected (0)").Enabled == false && dup.Rows.Cast<DataGridViewRow>().All(row => !Convert.ToBoolean(row.Cells[0].Value)), "filter resets virtual deletion selections");
                Check(!Descendants(tabs.TabPages[0]).OfType<Button>().Any(c => c.Text.StartsWith("Delete")), "no delete action in Sort and Rename");
                var handle = window.Handle; controls.OfType<TextBox>().Single(c => c.AccessibleName == "Source folder").Text = unique;
                Pump(window.LoadFiles()); var fileGrid = controls.OfType<DataGridView>().Single(g => g.Columns.Contains("newname"));
                Check(fileGrid.Columns.Contains("include") && Convert.ToBoolean(fileGrid.Rows[0].Cells["include"].Value), "sort preview has checked per-file selection");
                fileGrid.Rows[0].Cells["include"].Value = false;
                Check(!Convert.ToBoolean(fileGrid.Rows[0].Cells["include"].Value), "sort preview allows deselecting one file");
                fileGrid.Rows[0].Cells["include"].Value = true;
                Check(fileGrid.RowCount == 11, "background load populates file preview");
                fileGrid.Rows[0].Cells[2].Value = "Polished_001"; Pump(window.ReplanRows());
                Check(Convert.ToString(fileGrid.Rows[0].Cells[4].Value).EndsWith("Polished_001.dat") && fileGrid.Rows[0].ErrorText == "", "background replan preserves edited filename");
                fileGrid.Rows[0].Cells[2].Value = "CON"; Pump(window.ReplanRows());
                Check(fileGrid.Rows[0].ErrorText.Length > 0 && !controls.OfType<Button>().Single(c => c.Text == "Rename only").Enabled, "background validation blocks invalid names");
                fileGrid.Rows[0].Cells[2].Value = "Recovered"; Pump(window.ReplanRows());
                Check(fileGrid.Rows[0].ErrorText.Length == 0 && controls.OfType<Button>().Single(c => c.Text == "Rename only").Enabled, "correcting invalid name restores actions");
                var large = new ScanResult(); var anchor = new ScannedFile {Path = Path.Combine(unique, "anchor.txt"), Hash = "test", Modified = DateTime.UtcNow}; large.Files.Add(anchor);
                for (int i = 0; i < 3000; i++) { var other = new ScannedFile {Path = Path.Combine(unique, "duplicate-" + i + ".txt"), Hash = "test", Modified = DateTime.UtcNow}; large.Files.Add(other); large.Pairs.Add(new DuplicatePair {Left = anchor, Right = other, Kind = "Exact duplicate", Reason = "Test exact match"}); }
                window.DisplayScanResult(large);
                Check(dup.RowCount == 3001 && dup.VirtualMode, "large duplicate list uses virtual rows");
                dup.Rows[3000].Cells[0].Value = true; Check(controls.OfType<Button>().Single(c => c.Text == "Delete selected (1)").Enabled, "virtual checkbox works beyond the first page");
                var photoResult = new ScanResult(); ScannedFile photoA = new ScannedFile {Path = Path.Combine(scans,"scene.png"),Hash = "photo",Modified = DateTime.UtcNow}, photoB = new ScannedFile {Path = Path.Combine(samePhotos,"two.png"),Hash = "photo",Modified = DateTime.UtcNow};
                photoResult.Files.Add(photoA); photoResult.Files.Add(photoB); photoResult.Pairs.Add(new DuplicatePair {Left = photoA,Right = photoB,Kind = "Exact duplicate",Reason = "Same image contents"});
                window.DisplayScanResult(photoResult);
                PictureBox leftThumbnail = controls.OfType<PictureBox>().Single(p => p.AccessibleName == "Enlarge selected image"), rightThumbnail = controls.OfType<PictureBox>().Single(p => p.AccessibleName == "Enlarge matching image");
                RaiseClick(leftThumbnail); Check(previewRequests.Last() == ((ScannedFile)leftThumbnail.Tag).Path, "left thumbnail opens the displayed source image");
                RaiseClick(rightThumbnail); Check(previewRequests.Last() == ((ScannedFile)rightThumbnail.Tag).Path, "right thumbnail opens the displayed match image");
                RaiseDoubleClick(dup,0,1); Check(previewRequests.Last() == Convert.ToString(dup.Rows[0].Cells["location"].Value), "filename column opens the corresponding image");
                int before = previewRequests.Count; RaiseDoubleClick(dup,0,0); Check(previewRequests.Count == before, "deletion checkbox never opens an image viewer");
                RaiseDoubleClick(fileGrid,0,1); Check(previewRequests.Last() == window.SortSource(0), "sort table original filename previews its source");
                Check(!controls.OfType<Button>().Single(c => c.Text == "Delete selected (0)").Enabled, "opening previews does not select files for deletion");
                // ---- 2.3 UI regressions ----
                var sourceBox = controls.OfType<TextBox>().Single(c => c.AccessibleName == "Source folder");
                sourceBox.Text = ""; sourceBox.Text = unique; Pump(window.LoadFiles());
                Check(fileGrid.VirtualMode && fileGrid.RowCount == 11, "sort preview uses virtual rows");
                Check(fileGrid.Rows[0].Cells[1].ToolTipText.Contains(window.SortSource(0)), "original filename tooltip shows the full source path");
                Check(fileGrid.Rows[0].Cells[4].ToolTipText == Convert.ToString(fileGrid.Rows[0].Cells[4].Value) && fileGrid.Rows[0].Cells[4].ToolTipText.Length > 0, "destination tooltip shows the full destination path");
                fileGrid.Rows[1].Cells[2].Value = "First_edit"; var firstPlan = window.ReplanRows(); fileGrid.Rows[1].Cells[2].Value = "Second_edit"; var secondPlan = window.ReplanRows(); Pump(secondPlan); Pump(firstPlan);
                Check(Convert.ToString(fileGrid.Rows[1].Cells[4].Value).EndsWith("Second_edit" + Path.GetExtension(window.SortSource(1))), "an edit made while a plan runs is planned with the latest name");
                fileGrid.Rows[0].Cells[2].Value = "CON"; Pump(window.ReplanRows());
                Check(fileGrid.Rows[0].Cells[5].ToolTipText.Contains("reserved"), "status tooltip explains an invalid name");
                fileGrid.Rows[0].Cells[2].Value = "Fixed"; Pump(window.ReplanRows());
                fileGrid.Rows[2].Cells[2].Value = "Late_edit"; var stalePlan = window.ReplanRows(); sourceBox.Text = ""; Pump(stalePlan);
                Check(fileGrid.RowCount == 0 && !controls.OfType<Button>().Single(c => c.Text == "Rename only").Enabled, "a plan that finishes after the folder changed is discarded");
                sourceBox.Text = unique;
                string manyFiles = Path.Combine(root, "many-files"); Directory.CreateDirectory(manyFiles); for (int i = 0; i < 2000; i++) File.WriteAllText(Path.Combine(manyFiles, "file-" + i + ".txt"), "x" + i);
                sourceBox.Text = manyFiles; var loadWatch = System.Diagnostics.Stopwatch.StartNew(); Pump(window.LoadFiles()); tabs.SelectedIndex = 0; fileGrid.CurrentCell = fileGrid.Rows[5].Cells[2]; Application.DoEvents();
                Check(fileGrid.RowCount == 2000 && loadWatch.ElapsedMilliseconds < 5000, "2,000 files load into the preview quickly (" + loadWatch.ElapsedMilliseconds + " ms)");
                var clearWatch = System.Diagnostics.Stopwatch.StartNew(); sourceBox.Text = unique; Application.DoEvents();
                Check(fileGrid.RowCount == 0 && clearWatch.ElapsedMilliseconds < 1500, "clearing 2,000 virtual rows is fast (" + clearWatch.ElapsedMilliseconds + " ms)");
                var statusLabel = controls.OfType<Label>().Single(c => c.AccessibleName == "Status");
                tabs.SelectedIndex = 0; statusLabel.Text = "sort-tab-message"; tabs.SelectedIndex = 3; statusLabel.Text = "duplicate-tab-message"; tabs.SelectedIndex = 0;
                Check(statusLabel.Text == "sort-tab-message", "each tab keeps its own status message"); tabs.SelectedIndex = 3;
                Check(statusLabel.Text == "duplicate-tab-message", "duplicate tab status restored");
                string portrait = Path.Combine(root, "portrait.png"); using (var tall = new Bitmap(90, 240)) { using (var g = Graphics.FromImage(tall)) { g.Clear(Color.White); g.FillRectangle(Brushes.Teal, 10, 10, 60, 200); } tall.Save(portrait, System.Drawing.Imaging.ImageFormat.Png); }
                var twoRows = new ScanResult(); var wide = new ScannedFile {Path = Path.Combine(scans, "resized.png"), Hash = "a", Modified = DateTime.UtcNow}; var tallFile = new ScannedFile {Path = portrait, Hash = "b", Modified = DateTime.UtcNow};
                twoRows.Files.Add(wide); twoRows.Files.Add(tallFile); twoRows.Pairs.Add(new DuplicatePair {Left = wide, Right = tallFile, Kind = "Similar image", Reason = "Potential match only"});
                controls.OfType<ComboBox>().Single(c => c.Items.Contains("All potential matches")).SelectedIndex = 0; window.DisplayScanResult(twoRows); dup.CurrentCell = dup.Rows[0].Cells[1]; dup.CurrentCell = dup.Rows[1].Cells[1]; PumpFor(1200);
                var shown = leftThumbnail.Tag as ScannedFile;
                Check(shown != null && shown.Path == Convert.ToString(dup.Rows[1].Cells["location"].Value) && leftThumbnail.Image != null && (leftThumbnail.Image.Height > leftThumbnail.Image.Width) == (shown.Path == portrait), "only the latest selection's thumbnail is displayed");
                dup.CurrentCell = dup.Rows[0].Cells[1]; PumpFor(400); dup.CurrentCell = dup.Rows[1].Cells[1]; PumpFor(400);
                Check(leftThumbnail.Image != null && leftThumbnail.Tag == shown && (leftThumbnail.Image.Height > leftThumbnail.Image.Width) == (shown.Path == portrait), "returning to a row shows its (cached) thumbnail again");
                foreach (bool dark in new bool[] {false, true}) {
                    theme.SelectedIndex = dark ? 2 : 1; string mode = dark ? "dark" : "light";
                    Check(Contrast(AppTheme.Text, AppTheme.Page) >= 7 && Contrast(AppTheme.Text, AppTheme.Surface) >= 7, "body text contrast (" + mode + ")");
                    Check(Contrast(AppTheme.Muted, AppTheme.Page) >= 4.5 && Contrast(AppTheme.Muted, AppTheme.Surface) >= 4.5, "secondary text contrast (" + mode + ")");
                    Check(Contrast(AppTheme.DisabledText, AppTheme.DisabledFill) >= 4.5 && Contrast(AppTheme.DisabledText, AppTheme.Page) >= 4.5, "disabled text stays readable (" + mode + ")");
                    Check(Contrast(Color.White, AppTheme.Accent) >= 4.5, "primary button contrast (" + mode + ")");
                    using (var strip = new Bitmap(tabs.Width, tabs.Height)) { tabs.DrawToBitmap(strip, new Rectangle(Point.Empty, tabs.Size)); Check(strip.GetPixel(tabs.Width - UiScale.Px(12), tabs.ItemSize.Height / 2).ToArgb() == AppTheme.Page.ToArgb(), "tab strip background follows the " + mode + " theme"); }
                }
                theme.SelectedIndex = 1;
                foreach (var size in new Size[] {new Size(700,600),new Size(620,480),new Size(1180,850),new Size(780,650),new Size(1180,850)}) {
                    window.Size = size; tabs.SelectedIndex = 3; window.ApplyResponsiveLayout(); window.PerformLayout();
                    bool compact; using (var g = window.CreateGraphics()) compact=window.ClientSize.Width < 820*g.DpiX/96;
                    Check(window.CompactLayout == compact, "responsive breakpoint at " + size);
                    var rootLayout=(TableLayoutPanel)tabs.Parent;
                    Check(rootLayout.Controls.Cast<Control>().All(c=>c.Right<=rootLayout.ClientSize.Width+2),"root layout remains inside resized window at "+size);
                    Check(dup.Columns["location"].Visible == !compact, "compact columns at " + size);
                    var review = (TableLayoutPanel)leftThumbnail.Parent.Parent;
                    Check(review.GetCellPosition(rightThumbnail.Parent).Column == (compact?0:1) && review.GetCellPosition(rightThumbnail.Parent).Row == (compact?3:1), "preview stacking at " + size);
                    Check(duplicatePageHeight(dup) >= 100, "file list remains usable at " + size);
                    // Pages of unselected tabs are not laid out by Windows, so only measure toolbars that are on screen.
                    foreach (var flow in controls.OfType<FlowLayoutPanel>().Where(f => f.Visible && f.Controls.OfType<Button>().Any())) {
                        flow.PerformLayout(); Check(flow.Controls.Cast<Control>().All(c => c.Bottom <= flow.ClientSize.Height + 2 && c.Right <= flow.ClientSize.Width + 2), "toolbar controls fit after resize at " + size + ": " + flow.ClientSize + " " + String.Join("; ", flow.Controls.Cast<Control>().Select(Describe)));
                    }
                }
            }
            using (var viewer = new ImageViewer(Path.Combine(scans,"scene.png"))) {
                viewer.StartPosition = FormStartPosition.Manual; viewer.Location = new Point(-30000,-30000); viewer.ShowInTaskbar = false; viewer.Show(); var handle = viewer.Handle; Pump(viewer.LoadOriginal());
                Check(viewer.Canvas.OriginalSize == new Size(180,180), "viewer loads original pixels without thumbnail downsizing");
                viewer.Canvas.SetZoom(1); Check(Math.Abs(viewer.Canvas.Zoom-1)<.001 && !viewer.Canvas.IsFit, "100 percent zoom");
                viewer.Canvas.SetZoom(2); Check(viewer.Canvas.Zoom == 2, "image zoom in"); viewer.Canvas.SetZoom(.5); Check(viewer.Canvas.Zoom == .5,"image zoom out");
                viewer.Canvas.SetZoom(20); Check(viewer.Canvas.Zoom == 8,"zoom upper bound"); viewer.Canvas.SetZoom(0); Check(viewer.Canvas.Zoom > 0,"zoom lower bound");
                viewer.Canvas.Fit(); Check(viewer.Canvas.IsFit && viewer.Canvas.Zoom<=1,"fit to viewer");
                using (var exclusive = new FileStream(Path.Combine(scans,"scene.png"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)) Check(exclusive.Length>0,"full viewer releases original file handle");
                viewer.Size = new Size(480,420); viewer.PerformLayout(); Application.DoEvents();
                foreach (var flow in Descendants(viewer).OfType<FlowLayoutPanel>()) {flow.PerformLayout(); Check(flow.Controls.Cast<Control>().All(c=>c.Bottom<=flow.ClientSize.Height+2),"viewer toolbar wraps at small size: row=" + ((TableLayoutPanel)flow.Parent).RowStyles[1].Height + " type=" + ((TableLayoutPanel)flow.Parent).RowStyles[1].SizeType + " root=" + flow.Parent.Size + " client=" + flow.ClientSize + " " + String.Join("; ", flow.Controls.Cast<Control>().Select(c => c.Text + "=" + c.Bounds)));}
            }
            foreach (float scale in new float[] {1f, 1.25f, 1.5f}) LayoutChecks(scale, scans);
            Check(SorterWindow.HasImagePreview("photo.PNG") && !SorterWindow.HasImagePreview("document.pdf"),"image viewer format routing");
            using (var thumbnail = ThumbnailLoader.Load(Path.Combine(scans, "resized.png"), 120)) {
                Check(thumbnail.Width <= 120 && thumbnail.Height <= 120, "preview bitmap is bounded");
                using (var exclusive = new FileStream(Path.Combine(scans, "resized.png"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(exclusive.Length > 0, "preview does not lock original image");
            }
            var view = DuplicateView.Build(r.Pairs, "Similar name"); Check(view.Count > 0 && view.All(row => row.Matches.All(p => p.Kind == "Similar name")), "indexed duplicate view filters matches correctly");
            using (var confirmation = new ConfirmRecycleDialog(selected)) {
                Check(((Button)confirmation.AcceptButton).Text == "Cancel" && ((Button)confirmation.CancelButton).Text == "Cancel", "final confirmation defaults to cancel");
                confirmation.Shown += (s, e) => confirmation.BeginInvoke((Action)(() => ((Button)confirmation.CancelButton).PerformClick()));
                Check(confirmation.ShowDialog() == DialogResult.Cancel, "final Cancel closes dialog without deletion");
            }
            File.WriteAllText(report, "PASS: " + assertions + " checks. Manual/batch names, swaps, case-only rename, invalid/reserved names, extension protection, collision preservation, changed sources, rename+sort, exact duplicate, different document/photo contents, resized images, destination reuse, unreadable images, scan options/cancellation, content revalidation, two confirmation gates, tabs/themes/checkboxes/default Cancel, dialog cancellation, original image viewer, thumbnail and table activation, zoom bounds, responsive layout and toolbar wrapping. Engine 2.3: head-sampled exact checks, native SHA-256, listing attributes, parallel image determinism and cancellation, pixel budget, thumbnail cache, plan conflict listing, junction handling. UI 2.3: virtual sort rows, path tooltips, coalesced and stale plans, per-tab status, stale thumbnails, theme contrast, themed tab strip, layout bounds at 100/125/150% simulated scaling. Native recycling requires separate integration verification; these checks do not delete user files." + (notes.Count > 0 ? " Notes: " + String.Join(" ", notes) : "")); return 0;
        } catch (Exception ex) { File.WriteAllText(report, "FAIL after " + assertions + " checks (last passed: " + lastCheck + "): " + ex); return 1; }
        finally { SortHistory.TestHistoryFile = null; foreach (string folder in new string[] {root, cleanupRoot}) if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    // Layout bounds and accessibility at simulated display scales (100/125/150%). The scale is
    // simulated with UiScale.Override plus proportionally larger fonts on this monitor; it does not
    // change the Windows DPI setting.
    static void LayoutChecks(float scale, string scans) {
        UiScale.Override = scale;
        try {
            using (var window = new SorterWindow(false, p => {})) {
                window.StartPosition = FormStartPosition.Manual; window.Location = new Point(-30000, -30000); window.ShowInTaskbar = false; window.Show(); Application.DoEvents();
                var controls = Descendants(window).ToList(); var tabs = controls.OfType<TabControl>().First(t => t.TabPages.Cast<TabPage>().Any(p => p.Text == "Sort & Rename"));
                var result = new ScanResult();
                for (int i = 0; i < 6; i++) { var a = new ScannedFile {Path = Path.Combine(scans, "Quarterly report with a long name " + i + ".docx"), Hash = "x" + i, Length = 1000, Modified = DateTime.UtcNow}; var b = new ScannedFile {Path = Path.Combine(scans, "Quarterly report with a long name " + i + " (1).docx"), Hash = "y" + i, Length = 1200, Modified = DateTime.UtcNow}; result.Files.Add(a); result.Files.Add(b); result.Pairs.Add(new DuplicatePair {Left = a, Right = b, Kind = "Similar name", Reason = "Similar names, DIFFERENT contents."}); }
                window.DisplayScanResult(result);
                float baseSize = window.Font.SizeInPoints; int line = TextRenderer.MeasureText("Ag", window.Font).Height;
                Check(Math.Abs(baseSize - 10 * scale / UiScale.System) < 0.05, "base font follows the display scale x" + scale);
                Check(controls.All(c => c.Font.SizeInPoints >= baseSize - 0.05), "no control shrinks its font x" + scale);
                foreach (var logical in new Size[] {new Size(620, 480), new Size(760, 560), new Size(900, 680), new Size(1280, 860), new Size(1920, 1040)}) {
                    window.Size = new Size((int)Math.Round(logical.Width * scale), (int)Math.Round(logical.Height * scale));
                    foreach (int tab in new int[] {0, 1, 2, 3, 4}) {
                        tabs.SelectedIndex = tab; window.ApplyResponsiveLayout(); window.PerformLayout(); Application.DoEvents(); window.ApplyResponsiveLayout(); window.PerformLayout();
                        string at = " at " + logical.Width + "x" + logical.Height + " scale " + scale + " tab " + tab;
                        var page = tabs.TabPages[tab]; var body = page.Controls[0];
                        Check(window.CompactLayout == (window.ClientSize.Width < UiScale.Px(820)), "breakpoint" + at);
                        var visible = Descendants(window).Where(c => c.Visible && c.Parent != null && !(c.Parent is DataGridView) && !(c.Parent is NumericUpDown) && !(c.Parent is ComboBox)).ToList();
                        foreach (var c in visible) Check(c.Left >= -1 && c.Right <= c.Parent.ClientSize.Width + 1 + (c.Parent == body ? 0 : 0), "no horizontal overflow: " + Describe(c) + " in " + Describe(c.Parent) + at);
                        foreach (var b in visible.OfType<Button>()) { Size text = TextRenderer.MeasureText(b.Text, b.Font); Check(b.Width >= text.Width + UiScale.Px(6) && b.Height >= text.Height + UiScale.Px(4), "button text fits: " + b.Text + at); }
                        foreach (var c in visible.Where(c => (c is Button || c is CheckBox || c is ComboBox || c is DataGridView) && IsInside(c, page))) {
                            var r = body.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                            Check(r.Top >= -1 && r.Bottom <= body.Height + 1, "reachable inside page: " + Describe(c) + at);
                        }
                        Check(body.Height <= page.ClientSize.Height + 4 || page.AutoScrollMinSize.Height >= body.Height - 4, "short pages scroll to every control" + at);
                        foreach (var flow in visible.OfType<FlowLayoutPanel>()) foreach (Control c in flow.Controls) if (c.Visible) Check(c.Bottom <= flow.ClientSize.Height + 2 && c.Right <= flow.ClientSize.Width + 2, "wrapped toolbar keeps " + Describe(c) + " visible" + at);
                        var grid = visible.OfType<DataGridView>().SingleOrDefault(g => IsInside(g, page));
                        Check((grid == null) == (tab == 4), "every tab except Updates shows its table" + at);
                        if (tab == 4) { var rows = body.Controls.Cast<Control>().OrderBy(c => c.Top).ToList(); for (int i = 1; i < rows.Count; i++) Check(rows[i].Top >= rows[i - 1].Bottom, "Updates controls do not overlap: " + Describe(rows[i]) + at); }
                        else Check(grid.Height >= grid.ColumnHeadersHeight + grid.RowTemplate.Height * 2, "table shows at least two rows" + at);
                        foreach (var label in visible.OfType<Label>().Where(l => !l.AutoSize)) Check(label.Height >= line, "label text is not clipped vertically: " + label.Text + at);
                        foreach (var combo in visible.OfType<ComboBox>()) Check(combo.ItemHeight >= line && combo.Height >= line && combo.Height == combo.PreferredSize.Height, "combo text fits and its height is stable under layout: " + combo.AccessibleName + at);
                        var heading = visible.OfType<Label>().First(l => l.Text == "File Sorter FAC");
                        Check(heading.Parent.Height >= heading.Bottom - 1 && heading.Parent.Parent.Height >= heading.Parent.Height - 1, "title is not clipped" + at);
                        var pathBox = visible.OfType<TextBox>().Single(t => t.AccessibleName == "Source folder"); var browse = visible.OfType<Button>().First(b => b.Text == "Browse...");
                        int browseWidth = browse.Width; window.ApplyResponsiveLayout(); window.PerformLayout(); window.ApplyResponsiveLayout(); window.PerformLayout();
                        Check(browse.Width == browseWidth && browse.Width <= UiScale.Px(170) && pathBox.Width >= UiScale.Px(250), "folder row is stable and keeps the path box usable" + at);
                        Check(Math.Abs((pathBox.Top + pathBox.Height / 2) - (browse.Top + browse.Height / 2)) <= UiScale.Px(3), "path box and Browse button are vertically aligned" + at);
                        var destination = visible.OfType<Label>().FirstOrDefault(l => l.Text.StartsWith("Destination"));
                        Check(destination != null && destination.Height >= line, "destination line remains visible" + at);
                        if (tab == 3) {
                            var review = (TableLayoutPanel)visible.OfType<PictureBox>().First().Parent.Parent;
                            Check(review.ColumnCount == (window.CompactLayout ? 1 : 2), "preview cards stack only on narrow windows" + at);
                            foreach (var picture in visible.OfType<PictureBox>()) Check(picture.Height >= UiScale.Px(60) && picture.Width >= UiScale.Px(60), "thumbnail stays clickable" + at);
                        }
                    }
                }
            }
            using (var viewer = new ImageViewer(Path.Combine(scans, "scene.png"))) {
                viewer.StartPosition = FormStartPosition.Manual; viewer.Location = new Point(-30000, -30000); viewer.ShowInTaskbar = false; viewer.Show(); Pump(viewer.LoadOriginal());
                foreach (var logical in new Size[] {new Size(440, 360), new Size(1050, 760)}) {
                    viewer.Size = new Size((int)(logical.Width * scale), (int)(logical.Height * scale)); viewer.PerformLayout(); Application.DoEvents(); Application.DoEvents();
                    foreach (var flow in Descendants(viewer).OfType<FlowLayoutPanel>()) { flow.PerformLayout(); Check(flow.Controls.Cast<Control>().All(c => c.Bottom <= flow.ClientSize.Height + 2 && c.Right <= flow.ClientSize.Width + 2), "viewer toolbar fits at " + logical + " scale " + scale); }
                    Check(viewer.Canvas.Height >= UiScale.Px(80), "viewer image area remains usable at " + logical + " scale " + scale);
                }
            }
        } finally { UiScale.Override = null; }
    }
    static bool IsInside(Control c, Control ancestor) { for (var p = c.Parent; p != null; p = p.Parent) if (p == ancestor) return true; return false; }
    static string Describe(Control c) { return c.GetType().Name + "('" + (c.Text.Length > 24 ? c.Text.Substring(0, 24) : c.Text) + "' " + c.Bounds + ")"; }
    static bool IsDisposed(Bitmap bitmap) { try { return bitmap.Width < 0; } catch (ArgumentException) { return true; } }
    static double Luminance(Color c) { Func<int, double> f = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); }
    static double Contrast(Color a, Color b) { double x = Luminance(a), y = Luminance(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
    static void PumpFor(int milliseconds) { var until = DateTime.UtcNow.AddMilliseconds(milliseconds); while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(5); } }
    static bool RunHidden(string file, string arguments) {
        try { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, arguments) {CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true})) { p.WaitForExit(15000); return p.HasExited && p.ExitCode == 0; } }
        catch { return false; }
    }
    static IEnumerable<Control> Descendants(Control c) { foreach (Control child in c.Controls) { yield return child; foreach (Control nested in Descendants(child)) yield return nested; } }
    static int BitCountIndependent(ulong value) { int count = 0; for (int i = 0; i < 64; i++) if ((value & (1UL << i)) != 0) count++; return count; }
    static void Pump(Task task) { var timeout = DateTime.UtcNow.AddSeconds(15); while (!task.IsCompleted) { if (DateTime.UtcNow > timeout) throw new Exception("UI task timed out"); Application.DoEvents(); Thread.Sleep(1); } task.GetAwaiter().GetResult(); }
    static void RaiseClick(Control control) {typeof(Control).GetMethod("OnClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(control,new object[] {EventArgs.Empty});}
    static void RaiseDoubleClick(DataGridView grid,int row,int column) {typeof(DataGridView).GetMethod("OnCellDoubleClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(grid,new object[] {new DataGridViewCellEventArgs(column,row)});}
    static int duplicatePageHeight(DataGridView grid) {return grid.Height;}
    // Opt-in native check: creates one disposable temp file and sends it through the app's real
    // recycle-only path (IFileOperation with RECYCLEONDELETE). It never touches other files.
    public static int RecycleCheck(string report) {
        string folder = Path.Combine(Path.GetTempPath(), "FileSorterRecycleCheck-" + Guid.NewGuid().ToString("N")), file = Path.Combine(folder, "FileSorter-recycle-check-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
        try {
            Directory.CreateDirectory(folder); File.WriteAllText(file, "Disposable File Sorter recycle check. Safe to delete.");
            var info = new FileInfo(file); var scanned = new ScannedFile {Path = file, Length = info.Length, Modified = info.LastWriteTimeUtc, Hash = FileSafety.Hash(file, CancellationToken.None)};
            Exception failure = null; var thread = new Thread(() => { try { RecycleService.Send(scanned, IntPtr.Zero); } catch (Exception ex) { failure = ex; } }); thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
            if (failure != null) { File.WriteAllText(report, "FAIL: " + failure.Message + " | file still present: " + File.Exists(file) + " | " + file); return 1; }
            File.WriteAllText(report, "SENT: " + Path.GetFileName(file) + " | file still present: " + File.Exists(file) + " | " + file); return File.Exists(file) ? 1 : 0;
        } finally { try { if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder); } catch { } }
    }
    public static int Render(string directory) {
        Directory.CreateDirectory(directory); Application.EnableVisualStyles();
        using (var window = new SorterWindow(false)) {
            window.Size = new Size(1080, 820); window.StartPosition = FormStartPosition.Manual; window.Location = new Point(-30000,-30000); window.ShowInTaskbar = false; window.Show(); window.PerformLayout(); Application.DoEvents();
            var controls = Descendants(window).ToList(); var theme = controls.OfType<ComboBox>().First(c => c.Items.Contains("System")); var tabs = controls.OfType<TabControl>().First(t => t.TabPages.Cast<TabPage>().Any(p => p.Text == "Sort & Rename"));
            foreach (int themeIndex in new int[] {1,2}) {
                theme.SelectedIndex = themeIndex; tabs.SelectedIndex = 0; window.PerformLayout(); Application.DoEvents();
                using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size)); bitmap.Save(Path.Combine(directory, themeIndex == 1 ? "sort-light.png" : "sort-dark.png")); }
            }
            theme.SelectedIndex = 1; tabs.SelectedIndex = 3;
            string folder = Path.Combine(directory, "sample-files"); Directory.CreateDirectory(folder);
            var result = new ScanResult();
            for (int i = 0; i < 8; i++) {
                var a = new ScannedFile {Path = Path.Combine(folder, "Report_" + i + ".txt"), Hash = "left-" + i, Length = 100, Modified = DateTime.UtcNow};
                var b = new ScannedFile {Path = Path.Combine(folder, "Report_" + i + " (1).txt"), Hash = "right-" + i, Length = 120, Modified = DateTime.UtcNow};
                result.Files.Add(a); result.Files.Add(b); result.Pairs.Add(new DuplicatePair {Left = a, Right = b, Kind = "Similar name", Reason = "Similar names with different contents. Review both files."});
            }
            window.DisplayScanResult(result); window.PerformLayout(); Application.DoEvents();
            using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size)); bitmap.Save(Path.Combine(directory, "duplicates-light.png")); }
            foreach (var size in new Size[] {new Size(700,650),new Size(620,480)}) {
                window.Size=size; window.ApplyResponsiveLayout(); window.PerformLayout(); Application.DoEvents();
                using (var bitmap=new Bitmap(window.Width,window.Height)) {window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,window.Size)); bitmap.Save(Path.Combine(directory,"duplicates-"+size.Width+".png"));}
            }
            tabs.SelectedIndex=0; window.PerformLayout(); Application.DoEvents();
            using (var bitmap=new Bitmap(window.Width,window.Height)) {window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,window.Size)); bitmap.Save(Path.Combine(directory,"sort-compact.png"));}
            string imagePath=Path.Combine(folder,"portrait.png");
            using (var portrait=new Bitmap(198,924)) {using (var g=Graphics.FromImage(portrait)) {g.Clear(Color.White); g.FillRectangle(Brushes.SteelBlue,10,10,178,140); using (var font=new Font("Segoe UI",10)) for (int i=0;i<25;i++) g.DrawString("Original detail "+(i+1),font,Brushes.Black,10,170+i*27);} portrait.Save(imagePath);}
            using (var viewer=new ImageViewer(imagePath)) {
                viewer.StartPosition=FormStartPosition.Manual; viewer.Location=new Point(-30000,-30000); viewer.ShowInTaskbar=false; viewer.Show(); Pump(viewer.LoadOriginal()); viewer.Canvas.SetZoom(1); Application.DoEvents();
                using (var bitmap=new Bitmap(viewer.Width,viewer.Height)) {viewer.DrawToBitmap(bitmap,new Rectangle(Point.Empty,viewer.Size)); bitmap.Save(Path.Combine(directory,"image-viewer-100.png"));}
                viewer.Size=new Size(480,420); viewer.Canvas.Fit(); Application.DoEvents();
                using (var bitmap=new Bitmap(viewer.Width,viewer.Height)) {viewer.DrawToBitmap(bitmap,new Rectangle(Point.Empty,viewer.Size)); bitmap.Save(Path.Combine(directory,"image-viewer-small.png"));}
            }
        }
        // Simulated 150% scaling, dark theme, narrow and medium windows.
        UiScale.Override = 1.5f;
        try {
            using (var window = new SorterWindow(false)) {
                window.StartPosition = FormStartPosition.Manual; window.Location = new Point(-30000,-30000); window.ShowInTaskbar = false; window.Show();
                var controls = Descendants(window).ToList(); controls.OfType<ComboBox>().First(c => c.Items.Contains("System")).SelectedIndex = 2; var tabs = controls.OfType<TabControl>().First(t => t.TabPages.Cast<TabPage>().Any(p => p.Text == "Sort & Rename"));
                string folder = Path.Combine(directory, "sample-files"); var result = new ScanResult();
                for (int i = 0; i < 8; i++) { var a = new ScannedFile {Path = Path.Combine(folder, "Report_" + i + ".txt"), Hash = "l" + i, Length = 100, Modified = DateTime.UtcNow}; var b = new ScannedFile {Path = Path.Combine(folder, "Report_" + i + " (1).txt"), Hash = "r" + i, Length = 120, Modified = DateTime.UtcNow}; result.Files.Add(a); result.Files.Add(b); result.Pairs.Add(new DuplicatePair {Left = a, Right = b, Kind = "Similar name", Reason = "Similar names with different contents."}); }
                window.DisplayScanResult(result);
                foreach (var logical in new Size[] {new Size(900, 680), new Size(640, 520)}) foreach (int tab in new int[] {0, 3}) {
                    window.Size = new Size((int)(logical.Width * 1.5), (int)(logical.Height * 1.5)); tabs.SelectedIndex = tab; window.ApplyResponsiveLayout(); window.PerformLayout(); Application.DoEvents();
                    using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size)); bitmap.Save(Path.Combine(directory, "scale150-dark-" + (tab == 0 ? "sort-" : "duplicates-") + logical.Width + ".png")); }
                }
            }
        } finally { UiScale.Override = null; }
        return 0;
    }
}
