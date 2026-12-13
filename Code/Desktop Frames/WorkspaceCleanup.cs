using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Desktop_Frames.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal enum CleanupKind { Backups, Shortcuts, PurgeQuarantine }

internal sealed record CleanupEntry(string Path, string RelativePath, long Bytes, string Stamp);

internal sealed record CleanupPlan(IReadOnlyList<CleanupEntry> Candidates, int Scanned, int Protected)
{
    internal bool Matches(CleanupPlan other) => Candidates.SequenceEqual(other.Candidates);
}

internal static class WorkspaceCleanup
{
    private const int MaxFrameFileBytes = 32 * 1024 * 1024;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly Regex BackupName = new(@"^(\d{10}(?:\d{2})?)_backup(?:_auto)?(?: \(([1-9]\d*)\))?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex QuarantineBatch = new(@"^\d{8}-\d{6}-[0-9a-f]{8}$", RegexOptions.CultureInvariant);
    private static readonly string[] ShortcutFolders = ["Shortcuts", "Temp Shortcuts"];
    internal static string LogPath => Path.Combine(AppContext.BaseDirectory, "Cleanup.log");

    internal static CleanupPlan ScanBackups(string profile, int days, int count, DateTime now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        string root = Path.Combine(profile, "Backups");
        if (!Directory.Exists(root)) return new([], 0, 0);
        CheckDirectory(root);

        var directories = new DirectoryInfo(root).EnumerateDirectories().ToArray();
        var backups = new List<(DateTime Date, int Sequence, CleanupEntry Entry)>();
        foreach (var directory in directories)
        {
            var match = BackupName.Match(directory.Name);
            if (!match.Success) continue;
            string timestamp = match.Groups[1].Value;
            string format = timestamp.Length == 10 ? "yyyyMMddHHmm" : "yyyyMMddHHmmss";
            if (!DateTime.TryParseExact("20" + timestamp, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date > now)
                continue;
            int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int sequence);
            if (InspectBackup(directory) is { } entry) backups.Add((date, sequence, entry));
        }

        var candidates = backups.OrderByDescending(backup => backup.Date)
            .ThenByDescending(backup => backup.Sequence)
            .ThenByDescending(backup => backup.Entry.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Where((backup, index) => index > 0 && (index >= count || backup.Date < now.AddDays(-days)))
            .Select(backup => backup.Entry).ToArray();
        return new(candidates, directories.Length, directories.Length - candidates.Length);
    }

    private static CleanupEntry? InspectBackup(DirectoryInfo directory)
    {
        if (IsLink(directory)) return null;
        try
        {
            var entries = directory.EnumerateFileSystemInfos().ToArray();
            if (entries.Any(item => IsLink(item) || (item is DirectoryInfo
                    ? !Paths.Equals(item.Name, "Shortcuts")
                    : !Paths.Equals(item.Name, "frames.json") && !Paths.Equals(item.Name, "fences.json") && !Paths.Equals(item.Name, "options.json"))))
                return null;
            var frames = entries.OfType<FileInfo>().FirstOrDefault(file => Paths.Equals(file.Name, "frames.json")) ??
                entries.OfType<FileInfo>().FirstOrDefault(file => Paths.Equals(file.Name, "fences.json"));
            if (frames == null) return null;
            JToken data = ReadFrames(frames);

            var files = new List<FileInfo>(entries.OfType<FileInfo>());
            foreach (var shortcuts in entries.OfType<DirectoryInfo>())
            {
                if (!CollectBackupShortcuts(shortcuts, files)) return null;
            }
            string profile = directory.Parent!.Parent!.FullName;
            string managed = Path.Combine(profile, "Shortcuts");
            var stored = new HashSet<string>(files.Select(file => Path.GetRelativePath(directory.FullName, file.FullName)), Paths);
            foreach (var property in ((JContainer)data).Descendants().OfType<JProperty>())
            {
                if (!Paths.Equals(property.Name, "Filename") || property.Value.Type != JTokenType.String ||
                    (string?)property.Value is not { Length: > 0 } filename || !IsShortcut(filename)) continue;
                string path = Path.GetFullPath(filename, profile);
                if (IsWithin(path, managed) && !stored.Contains(Path.Combine("Shortcuts", Path.GetRelativePath(managed, path))))
                    return null;
            }
            string manifest = string.Join("\n", files.OrderBy(file => file.FullName, Paths)
                .Select(file => $"{Path.GetRelativePath(directory.FullName, file.FullName)}|{FileStamp(file)}"));
            string stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifest)));
            return new(directory.FullName, directory.Name, files.Sum(file => file.Length), stamp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool CollectBackupShortcuts(DirectoryInfo directory, List<FileInfo> files)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (IsLink(entry)) return false;
            if (entry is DirectoryInfo child)
            {
                if (!CollectBackupShortcuts(child, files)) return false;
            }
            else if (entry is FileInfo file && IsShortcut(file.Name)) files.Add(file);
            else return false;
        }
        return true;
    }

    internal static CleanupPlan ScanShortcuts(string profile, JToken liveFrames, DateTime utcNow) =>
        ScanShortcutFiles(profile, liveFrames, utcNow, purge: false);

    internal static CleanupPlan ScanQuarantine(string profile, JToken liveFrames) =>
        ScanShortcutFiles(profile, liveFrames, DateTime.UtcNow, purge: true);

    private static CleanupPlan ScanShortcutFiles(string profile, JToken liveFrames, DateTime utcNow, bool purge)
    {
        string root = Directory.GetParent(profile)?.FullName ?? throw new IOException(Strings.Get("CleanupUnsafePath"));
        string installation = Directory.GetParent(root)?.FullName ?? throw new IOException(Strings.Get("CleanupUnsafePath"));
        CheckDirectory(root);
        CheckDirectory(profile);
        var protectedNames = new HashSet<string>(Paths);
        var portalPaths = new List<string>();
        AddReferences(liveFrames, profile);
        foreach (var folder in new DirectoryInfo(root).EnumerateDirectories())
        {
            CheckDirectory(folder.FullName);
            foreach (string file in new[] { "frames.json", "fences.json" })
                ReadReference(Path.Combine(folder.FullName, file), folder.FullName);

            foreach (string name in new[] { "Last Frame Deleted", "Last Fence Deleted", "CopiedItem" })
            {
                string path = Path.Combine(folder.FullName, name);
                if (!Directory.Exists(path)) continue;
                CheckDirectory(path);
                foreach (var file in new DirectoryInfo(path).EnumerateFiles().Where(file => IsShortcut(file.Name)))
                    protectedNames.Add(file.Name);
                ReadReference(Path.Combine(path, "frame.json"), folder.FullName);
                ReadReference(Path.Combine(path, "CopiedItem.json"), folder.FullName);
            }
            foreach (var recovery in folder.EnumerateDirectories(".restore-*"))
                ReadReference(Path.Combine(recovery.FullName, "original", "frames.json"), folder.FullName);
        }
        foreach (string file in new[] { "frames.json", "fences.json", Path.Combine("CopiedItem", "CopiedItem.json") })
            ReadReference(Path.Combine(installation, file), installation);

        var candidates = new List<CleanupEntry>();
        int scanned = 0;
        if (purge)
        {
            string quarantine = Path.Combine(profile, "Cleanup Quarantine");
            string log = Path.Combine(installation, "Cleanup.log");
            if (!Directory.Exists(quarantine)) return new([], 0, 0);
            CheckDirectory(quarantine);
            var moves = File.Exists(log) ? ReadQuarantineMoves(log, profile) : new(Paths);
            foreach (var batch in new DirectoryInfo(quarantine).EnumerateDirectories()
                .Where(batch => QuarantineBatch.IsMatch(batch.Name) && !IsLink(batch)))
            {
                foreach (string name in ShortcutFolders)
                {
                    var folder = new DirectoryInfo(Path.Combine(batch.FullName, name));
                    if (!folder.Exists || IsLink(folder)) continue;
                    foreach (var file in folder.EnumerateFiles().Where(file => IsShortcut(file.Name)))
                    {
                        scanned++;
                        string original = Path.Combine(profile, name, file.Name);
                        if (!moves.TryGetValue(file.FullName, out var move) || !Paths.Equals(original, move.Source) ||
                            IsProtected(file, original) || file.LastWriteTimeUtc > move.Time.UtcDateTime ||
                            file.CreationTimeUtc > move.Time.UtcDateTime)
                            continue;
                        candidates.Add(new(file.FullName, Path.GetRelativePath(quarantine, file.FullName), file.Length, FileStamp(file)));
                    }
                }
            }
        }
        else
        {
            foreach (string name in ShortcutFolders)
            {
                var directory = new DirectoryInfo(Path.Combine(profile, name));
                if (!directory.Exists) continue;
                CheckDirectory(directory.FullName);
                foreach (var file in directory.EnumerateFiles().Where(file => IsShortcut(file.Name)))
                {
                    scanned++;
                    if (IsProtected(file, file.FullName) || file.LastWriteTimeUtc > utcNow.AddDays(-1) ||
                        file.CreationTimeUtc > utcNow.AddDays(-1))
                        continue;
                    candidates.Add(new(file.FullName, Path.Combine(name, file.Name), file.Length, FileStamp(file)));
                }
            }
        }
        return new(candidates.OrderBy(entry => entry.RelativePath, Paths).ToArray(), scanned, scanned - candidates.Count);

        bool IsProtected(FileInfo file, string original) => IsLink(file) || protectedNames.Contains(file.Name) ||
            portalPaths.Any(path => IsWithin(original, path) || IsWithin(file.FullName, path));

        void ReadReference(string path, string basePath)
        {
            var file = new FileInfo(path);
            if (!file.Exists) return;
            CheckDirectory(file.DirectoryName!);
            AddReferences(ReadFrames(file), basePath);
        }

        void AddReferences(JToken frames, string basePath)
        {
            if (frames is not JContainer container) throw new InvalidDataException(Strings.Get("CleanupInvalidData"));
            foreach (JProperty property in container.Descendants().OfType<JProperty>())
            {
                if (property.Value.Type != JTokenType.String) continue;
                string? value = (string?)property.Value;
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (Paths.Equals(property.Name, "Filename"))
                {
                    // Same-name copies in recovery folders and older profiles are ambiguous. Keep them.
                    if (IsShortcut(value)) protectedNames.Add(Path.GetFileName(value));
                }
                else if (Paths.Equals(property.Name, "Path") && property.Parent is JObject record &&
                    (string?)record["ItemsType"] == "Portal")
                {
                    portalPaths.Add(PortalPaths.Resolve(value, (string?)record["PortalRelativePath"], installation, basePath)
                        ?? throw new InvalidDataException(Strings.Get("CleanupInvalidData")));
                }
            }
        }
    }

    private static Dictionary<string, (string Source, DateTimeOffset Time)> ReadQuarantineMoves(string log, string profile)
    {
        if (IsLink(new FileInfo(log))) throw new IOException(Strings.Get("CleanupUnsafePath"));
        var moves = new Dictionary<string, (string Source, DateTimeOffset Time)>(Paths);
        using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var json = System.Text.Json.JsonDocument.Parse(line);
            var entry = json.RootElement;
            if (entry.GetProperty("operation").GetString() != nameof(CleanupKind.Shortcuts) ||
                entry.GetProperty("status").GetString() != "quarantined" ||
                !Paths.Equals(entry.GetProperty("profile").GetString(), profile))
                continue;
            string? source = entry.GetProperty("source").GetString();
            string? destination = entry.GetProperty("detail").GetString();
            if (source != null && destination != null && entry.GetProperty("time").TryGetDateTimeOffset(out var time))
                moves[destination] = (source, time);
        }
        return moves;
    }

    internal static string? Apply(string profile, CleanupKind kind, CleanupPlan plan)
    {
        if (plan.Candidates.Count == 0) return null;
        string? quarantine = kind == CleanupKind.Shortcuts
            ? Path.Combine(profile, "Cleanup Quarantine", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8])
            : null;
        using var audit = OpenAudit();
        WriteAudit(audit, kind, profile, "started", plan.Candidates.Count.ToString(CultureInfo.InvariantCulture));
        int failures = 0;
        foreach (var entry in plan.Candidates)
        {
            if (!BelongsToProfile(profile, kind, entry))
                throw new IOException(Strings.Get("CleanupUnsafePath"));
            string? destination = quarantine == null ? null : Path.Combine(quarantine, entry.RelativePath);
            WriteAudit(audit, kind, profile, "planned", entry.Path, destination);
            try
            {
                CheckDirectory(Path.GetDirectoryName(entry.Path)!);
                if (kind == CleanupKind.Backups)
                {
                    if (InspectBackup(new DirectoryInfo(entry.Path)) != entry)
                        throw new IOException(Strings.Get("CleanupChanged"));
                    Directory.Delete(entry.Path, recursive: true);
                }
                else
                {
                    var file = new FileInfo(entry.Path);
                    if (!file.Exists || IsLink(file) || FileStamp(file) != entry.Stamp)
                        throw new IOException(Strings.Get("CleanupChanged"));
                    if (kind == CleanupKind.PurgeQuarantine) File.Delete(entry.Path);
                    else
                    {
                        string destinationFolder = Path.GetDirectoryName(destination!)!;
                        CheckDirectory(destinationFolder);
                        Directory.CreateDirectory(destinationFolder);
                        File.Move(entry.Path, destination!, overwrite: false);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failures++;
                WriteAudit(audit, kind, profile, "failed", entry.Path, ex.Message);
                continue;
            }
            string status = kind == CleanupKind.PurgeQuarantine ? "purged" : quarantine == null ? "deleted" : "quarantined";
            WriteAudit(audit, kind, profile, status, entry.Path, destination);
        }
        if (kind == CleanupKind.PurgeQuarantine)
            RemoveEmptyQuarantineFolders(profile, plan, audit);
        WriteAudit(audit, kind, profile, "finished", $"{plan.Candidates.Count - failures}/{plan.Candidates.Count}", quarantine);
        if (failures != 0)
            throw new IOException(Strings.Get("CleanupPartial", plan.Candidates.Count - failures, plan.Candidates.Count, LogPath));
        return quarantine;
    }

    private static bool BelongsToProfile(string profile, CleanupKind kind, CleanupEntry entry)
    {
        string name = Path.GetFileName(entry.RelativePath);
        if (kind == CleanupKind.Backups)
            return Paths.Equals(name, entry.RelativePath) && BackupName.IsMatch(name) &&
                Paths.Equals(entry.Path, Path.Combine(profile, "Backups", name));
        if (kind == CleanupKind.PurgeQuarantine)
        {
            string[] parts = entry.RelativePath.Split(Path.DirectorySeparatorChar);
            return parts.Length == 3 && QuarantineBatch.IsMatch(parts[0]) &&
                ShortcutFolders.Contains(parts[1], Paths) && IsShortcut(name) &&
                Paths.Equals(entry.Path, Path.Combine(profile, "Cleanup Quarantine", parts[0], parts[1], name));
        }
        string? folder = Path.GetDirectoryName(entry.RelativePath);
        return folder is "Shortcuts" or "Temp Shortcuts" && IsShortcut(name) &&
            Paths.Equals(entry.Path, Path.Combine(profile, folder, name));
    }

    private static void RemoveEmptyQuarantineFolders(string profile, CleanupPlan plan, StreamWriter audit)
    {
        var folders = plan.Candidates.Select(entry => Path.GetDirectoryName(entry.Path)!).Distinct(Paths).ToArray();
        foreach (string folder in folders.Concat(folders.Select(folder => Path.GetDirectoryName(folder)!).Distinct(Paths)))
        {
            try
            {
                CheckDirectory(folder);
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                    Directory.Delete(folder, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WriteAudit(audit, CleanupKind.PurgeQuarantine, profile, "folder-retained", folder, ex.Message);
            }
        }
    }

    internal static void Record(CleanupKind kind, string profile, string status, string message)
    {
        using var audit = OpenAudit();
        WriteAudit(audit, kind, profile, status, message);
    }

    private static StreamWriter OpenAudit() => new(new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.Read))
    {
        AutoFlush = true
    };

    private static void WriteAudit(StreamWriter writer, CleanupKind kind, string profile, string status, string source, string? detail = null) =>
        writer.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
        {
            time = DateTimeOffset.UtcNow, operation = kind.ToString(), profile, status, source, detail
        }));

    private static JToken ReadFrames(FileInfo file)
    {
        if (IsLink(file) || file.Length > MaxFrameFileBytes) throw new InvalidDataException(Strings.Get("CleanupInvalidData"));
        using var input = file.OpenText();
        using var reader = new JsonTextReader(input) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
        var frames = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read() || (frames is not JObject && (frames is not JArray array || array.Any(frame => frame is not JObject))))
            throw new InvalidDataException(Strings.Get("CleanupInvalidData"));
        return frames;
    }

    private static string FileStamp(FileInfo file) => $"{file.Length}:{file.CreationTimeUtc.Ticks}:{file.LastWriteTimeUtc.Ticks}";
    private static bool IsLink(FileSystemInfo entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;
    private static bool IsShortcut(string path) => Paths.Equals(Path.GetExtension(path), ".lnk") || Paths.Equals(Path.GetExtension(path), ".url");
    private static bool IsWithin(string file, string path) =>
        file.StartsWith(Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void CheckDirectory(string path)
    {
        for (var directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
        {
            if (directory.Exists && IsLink(directory)) throw new IOException(Strings.Get("CleanupUnsafePath"));
        }
    }
}
