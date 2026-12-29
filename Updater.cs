using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// A configured PUBLIC GitHub repository is required. Git pushes alone are not updates:
// a non-prerelease GitHub Release must contain FileSorter.exe and FileSorter.exe.sha256.
[DataContract]
public class GitHubAsset {
    [DataMember(Name = "name")] public string Name;
    [DataMember(Name = "browser_download_url")] public string Url;
    [DataMember(Name = "size")] public long Size;
}
[DataContract]
public class GitHubRelease {
    [DataMember(Name = "tag_name")] public string Tag;
    [DataMember(Name = "body")] public string Notes;
    [DataMember(Name = "html_url")] public string Page;
    [DataMember(Name = "draft")] public bool Draft;
    [DataMember(Name = "prerelease")] public bool Prerelease;
    [DataMember(Name = "assets")] public GitHubAsset[] Assets;
}
public static class ReleaseClient {
    const long MaxExecutableBytes = 250L * 1024 * 1024;
    static string ConfigFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileSorterFAC"); } }
    static string ConfigPath { get { return Path.Combine(ConfigFolder, "github-repository.txt"); } }
    public static string ReadRepository() {
        try {
            if (File.Exists(ConfigPath)) return File.ReadAllText(ConfigPath).Trim();
            string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update-repository.txt");
            return File.Exists(fallback) ? File.ReadAllText(fallback).Trim() : "";
        } catch { return ""; }
    }
    public static void SaveRepository(string repo) {
        repo = NormalizeRepo(repo);
        Directory.CreateDirectory(ConfigFolder);
        File.WriteAllText(ConfigPath, repo, Encoding.UTF8);
    }
    public static string NormalizeRepo(string repo) {
        repo = (repo ?? "").Trim().TrimEnd('/');
        const string prefix = "https://github.com/";
        if (repo.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(prefix.Length);
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(0, repo.Length-4);
        if (!Regex.IsMatch(repo, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z") || repo.Contains("..") || repo.StartsWith(".") || repo.Contains("/."))
            throw new ArgumentException("Enter a GitHub repository as owner/repo or https://github.com/owner/repo.");
        return repo;
    }
    public static Version ParseVersion(string value) {
        string v = (value ?? "").Trim(); if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
        Version result;
        if (!Version.TryParse(v, out result)) throw new FormatException("Invalid version tag: " + value);
        return result;
    }
    public static bool IsNewer(string tag) { return ParseVersion(tag).CompareTo(ParseVersion(AppInfo.Version)) > 0; }
    public static GitHubRelease GetLatest(string repo) {
        // GitHub requires TLS 1.2; older .NET Framework installations can default to TLS 1.0.
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        repo = NormalizeRepo(repo);
        var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + repo + "/releases/latest");
        request.UserAgent = "FileSorterFAC/" + AppInfo.Version; request.Accept = "application/vnd.github+json";
        request.Timeout = 15000; request.ReadWriteTimeout = 15000; request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var stream = response.GetResponseStream()) {
            var serializer = new DataContractJsonSerializer(typeof(GitHubRelease));
            var release = (GitHubRelease)serializer.ReadObject(stream);
            if (release == null || release.Draft || release.Prerelease) throw new IOException("No eligible stable release was found.");
            ParseVersion(release.Tag);
            return release;
        }
    }
    static GitHubAsset FindAsset(GitHubRelease release, string name) {
        var asset = (release.Assets ?? new GitHubAsset[0]).FirstOrDefault(a => String.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        if (asset == null) throw new IOException("Release is missing " + name + ". Publish a release with both required assets.");
        Uri uri;
        if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || !String.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Release asset URL must be an HTTPS github.com link.");
        return asset;
    }
    static byte[] DownloadSmall(GitHubAsset asset) {
        if (asset.Size <= 0 || asset.Size > 8192) throw new IOException("Invalid checksum asset size.");
        var request = (HttpWebRequest)WebRequest.Create(asset.Url); request.UserAgent = "FileSorterFAC/" + AppInfo.Version;
        request.Timeout = 20000; request.ReadWriteTimeout = 20000;
        using (var response = request.GetResponse()) using (var stream = response.GetResponseStream()) using (var memory = new MemoryStream()) {
            var buffer = new byte[4096]; int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) > 0) {
                if (memory.Length + count > 8192) throw new IOException("Checksum asset is too large.");
                memory.Write(buffer, 0, count);
            }
            return memory.ToArray();
        }
    }
    public static string ReadExpectedChecksum(GitHubRelease release) {
        string checksum = Encoding.UTF8.GetString(DownloadSmall(FindAsset(release,"FileSorter.exe.sha256"))).Trim();
        // Accept bare hexadecimal SHA-256, not ambiguous lists of filenames.
        if (!Regex.IsMatch(checksum, @"\A[0-9a-fA-F]{64}\z")) throw new IOException("Invalid FileSorter.exe.sha256 content (must be a 64-character SHA-256 digest).");
        return checksum.ToLowerInvariant();
    }
    public static string HashFile(string file) {
        using (var sha = SHA256.Create()) using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
    public static string DownloadVerified(GitHubRelease release, IProgress<int> progress, CancellationToken token) {
        var asset = FindAsset(release, "FileSorter.exe");
        if (asset.Size <= 0 || asset.Size > MaxExecutableBytes) throw new IOException("Unexpected release EXE size.");
        string expected = ReadExpectedChecksum(release);
        token.ThrowIfCancellationRequested();
        string dir = Path.Combine(Path.GetTempPath(), "FileSorterFAC-Updates"); Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, "fac-" + Guid.NewGuid().ToString("N") + ".exe");
        try {
            var request = (HttpWebRequest)WebRequest.Create(asset.Url); request.UserAgent = "FileSorterFAC/" + AppInfo.Version;
            request.Timeout = 30000; request.ReadWriteTimeout = 30000;
            using (var response = request.GetResponse()) using (var reader = response.GetResponseStream())
            using (var writer = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                var buffer = new byte[65536]; long total = 0; int count;
                while ((count = reader.Read(buffer, 0, buffer.Length)) > 0) {
                    token.ThrowIfCancellationRequested(); total += count;
                    if (total > asset.Size || total > MaxExecutableBytes) throw new IOException("Downloaded EXE exceeded expected size.");
                    writer.Write(buffer, 0, count);
                    if (progress != null) progress.Report((int)(100 * total / asset.Size));
                }
                writer.Flush(true);
                if (total != asset.Size) throw new IOException("Incomplete update download.");
            }
            if (!String.Equals(HashFile(temp), expected, StringComparison.OrdinalIgnoreCase)) throw new IOException("Downloaded EXE failed SHA-256 verification.");
            return temp;
        } catch { try { if (File.Exists(temp)) File.Delete(temp); } catch { } throw; }
    }
    // The helper runs from a temporary COPY of the existing EXE, not the installed app. It waits
    // until the parent exits, then uses File.Replace to preserve a backup and avoid partial files.
    public static void LaunchHelper(string verifiedDownload) {
        string helper = Path.Combine(Path.GetDirectoryName(verifiedDownload), "fac-helper-" + Guid.NewGuid().ToString("N") + ".exe");
        File.Copy(System.Windows.Forms.Application.ExecutablePath, helper);
        string target = System.Windows.Forms.Application.ExecutablePath;
        string hash = HashFile(verifiedDownload);
        var start = new ProcessStartInfo(helper) {UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)};
        start.Arguments = "--apply-update " + Process.GetCurrentProcess().Id + " " + Quote(verifiedDownload) + " " + Quote(target) + " " + hash;
        Process.Start(start);
    }
    static string Quote(string arg) { return "\"" + arg.Replace("\"", "") + "\""; }
    public static int RunHelper(string[] args) {
        if (args.Length != 5) return 2;
        int parentId; if (!Int32.TryParse(args[1],out parentId)) return 2;
        string source = args[2], target = args[3], expected = args[4];
        try {
            if (!Regex.IsMatch(expected, @"\A[0-9a-f]{64}\z") || !String.Equals(Path.GetFileName(target), "FileSorter.exe",StringComparison.OrdinalIgnoreCase)) return 2;
            try { using (var parent = Process.GetProcessById(parentId)) if (!parent.WaitForExit(45000)) throw new IOException("Application did not close; update canceled."); }
            catch (ArgumentException) { /* Parent already exited before helper began waiting. */ }
            if (!String.Equals(HashFile(source), expected,StringComparison.OrdinalIgnoreCase)) throw new IOException("Update package changed before installation.");
            string backup = target + ".previous", staged = target + ".updating";
            if (!File.Exists(target)) throw new FileNotFoundException("Installed executable is missing.",target);
            if (File.Exists(staged)) File.Delete(staged);
            File.Copy(source, staged);
            if (!String.Equals(HashFile(staged),expected,StringComparison.OrdinalIgnoreCase)) throw new IOException("Staging failed verification.");
            File.Replace(staged, target, backup, true);
            Process.Start(new ProcessStartInfo(target) {UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(target)});
            return 0;
        } catch (Exception ex) {
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(target), "FAC-update-error.txt"),ex.ToString()); } catch { }
            return 1;
        }
    }
}

// Exact SHA-256 duplicate groups must always keep at least one scanned copy.
public static class DuplicateSelection {
    public static bool CanSelect(IList<ScannedFile> all, ICollection<string> selected, string path) {
        if (all == null) return false;
        var target = all.FirstOrDefault(x => String.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase));
        if (target == null) return false;
        if (String.IsNullOrEmpty(target.Hash)) return true; // Similar name / image is not necessarily identical.
        var group = all.Where(x => x.Hash == target.Hash && x.Length == target.Length).ToList();
        return group.Count < 2 || group.Any(x => !String.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase) && !selected.Contains(x.Path));
    }
    public static bool LeavesCopy(IList<ScannedFile> all, ICollection<string> selected) {
        if (all == null) return false;
        return !all.Where(x => !String.IsNullOrEmpty(x.Hash)).GroupBy(x => x.Hash + ":" + x.Length)
            .Any(g => g.Count() > 1 && g.All(x => selected.Contains(x.Path)));
    }
}
