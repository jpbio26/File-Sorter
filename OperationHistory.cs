using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

// An append-only, durable journal. Each state transition is written and flushed immediately.
// A move is recorded BEFORE the filesystem changes to retain a recoverable trail after crashes.
[DataContract]
public sealed class SortOperationRecord {
    [DataMember] public string Id;
    [DataMember] public string Source;
    [DataMember] public string Target;
    [DataMember] public long Length;
    [DataMember] public DateTime ModifiedUtc;
    // JSON dates only keep milliseconds, but NTFS timestamps are 100 ns. Restore compares the exact
    // value, so the ticks are stored as well.
    [DataMember] public long ModifiedTicks;
    [DataMember] public DateTime CreatedUtc;
    [DataMember] public string State;
    [DataMember] public string Error;
}
public static class SortHistory {
    static readonly object Sync = new object();
    internal static string TestHistoryFile;
    public static string HistoryFile { get { return TestHistoryFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileSorterFAC", "sort-history.jsonl"); } }
    static void Write(SortOperationRecord record) {
        lock (Sync) {
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile));
            var serializer = new DataContractJsonSerializer(typeof(SortOperationRecord));
            using (var bytes = new MemoryStream()) {
                serializer.WriteObject(bytes, record);
                byte[] line = bytes.ToArray();
                bool unfinished = EndsMidLine();
                using (var output = new FileStream(HistoryFile, FileMode.Append, FileAccess.Write, FileShare.Read)) {
                    // Keep a line cut short by a crash from swallowing this entry.
                    if (unfinished) output.WriteByte(10);
                    output.Write(line, 0, line.Length); output.WriteByte(10); output.Flush(true);
                }
            }
        }
    }
    static bool EndsMidLine() {
        if (!File.Exists(HistoryFile)) return false;
        using (var input = new FileStream(HistoryFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            if (input.Length == 0) return false;
            input.Seek(-1, SeekOrigin.End); return input.ReadByte() != 10;
        }
    }
    public static SortOperationRecord Stage(MovePlan plan) {
        var record = new SortOperationRecord {Id = Guid.NewGuid().ToString("N"), Source = plan.Source, Target = plan.Target, Length = plan.Length,
            ModifiedUtc = plan.Modified, ModifiedTicks = plan.Modified.Ticks, CreatedUtc = DateTime.UtcNow, State = "Pending", Error = ""};
        Write(record); return record;
    }
    static SortOperationRecord Update(SortOperationRecord record, string state, string error) {
        record.State = state; record.Error = error ?? ""; Write(record); return record;
    }
    public static void Complete(SortOperationRecord record) {
        // Drives such as exFAT/FAT USB sticks round timestamps, so remember what the moved file really has.
        var moved = new FileInfo(record.Target);
        if (moved.Exists && moved.Length == record.Length) { record.ModifiedUtc = moved.LastWriteTimeUtc; record.ModifiedTicks = moved.LastWriteTimeUtc.Ticks; }
        Update(record, "Moved", "");
    }
    public static void Fail(SortOperationRecord record, string reason) { Update(record, "Review", reason); }
    public static List<SortOperationRecord> All() {
        lock (Sync) {
            var results = new Dictionary<string, SortOperationRecord>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(HistoryFile)) return new List<SortOperationRecord>();
            var serializer = new DataContractJsonSerializer(typeof(SortOperationRecord));
            foreach (var line in File.ReadLines(HistoryFile, Encoding.UTF8)) {
                if (String.IsNullOrWhiteSpace(line)) continue;
                // One damaged line (for example after a power loss) must not hide every other entry.
                SortOperationRecord record;
                try { using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(line))) record = (SortOperationRecord)serializer.ReadObject(stream); }
                catch (SerializationException) { continue; }
                if (record == null || String.IsNullOrWhiteSpace(record.Id)) continue;
                results[record.Id] = record;
            }
            return results.Values.OrderByDescending(r => r.CreatedUtc).ToList();
        }
    }
    public static void Restore(string id) {
        lock (Sync) {
            var entry = All().FirstOrDefault(r => r.Id == id);
            if (entry == null || entry.State != "Moved") throw new IOException("This operation is not ready to restore. Refresh history.");
            if (File.Exists(entry.Source) || Directory.Exists(entry.Source)) throw new IOException("Original path is occupied; nothing was overwritten: " + entry.Source);
            // Deliberately verify length and modification time before moving back. Never restore modified files silently.
            var reverse = new MovePlan {Source = entry.Target, Target = entry.Source, Length = entry.Length, Modified = entry.ModifiedTicks > 0 ? new DateTime(entry.ModifiedTicks, DateTimeKind.Utc) : entry.ModifiedUtc};
            FileSafety.Verify(reverse);
            Update(entry, "Restoring", "");
            try { SortEngine.Move(reverse); Update(entry, "Restored", ""); }
            catch (Exception ex) { Update(entry, "Review", "Restore interrupted: " + ex.Message); throw; }
        }
    }
}
