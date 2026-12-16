using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal static class DeletedFrameRecovery
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private const string RecoveryFolder = "Last Frame Deleted";

    internal static string ManifestPath(string profile) => Path.Combine(profile, RecoveryFolder, "frame.json");

    internal static void Delete(object frame, string profile)
    {
        var frames = FrameDataManager.FrameData;
        int index = frames.FindIndex(entry => ReferenceEquals(entry, frame));
        if (index < 0) throw new InvalidOperationException("The frame is no longer in the active profile.");

        string folder = Path.Combine(profile, RecoveryFolder);
        string transaction = Path.Combine(profile, ".frame-delete-" + Guid.NewGuid().ToString("N"));
        string pending = Path.Combine(transaction, "next");
        string previous = Path.Combine(transaction, "previous");
        bool published = false;
        bool movedPrevious = false;
        bool canClean = true;
        try
        {
            Directory.CreateDirectory(pending);
            WriteSnapshot(frame, profile, pending);
            if (Path.Exists(folder))
            {
                CheckRecoveryPath(profile, folder);
                Directory.Move(folder, previous);
                movedPrevious = true;
            }
            Directory.Move(pending, folder);
            published = true;
            frames.RemoveAt(index);
            try { FrameDataManager.SaveFrameData(); }
            catch { frames.Insert(index, frame); throw; }
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport,
                $"Deleted frame '{ShortcutCleanup.Field(frame, "Title")}' from profile '{Path.GetFileName(profile)}'. A recovery copy is available.");
        }
        catch
        {
            canClean = false;
            if (published) Directory.Move(folder, pending);
            if (movedPrevious) Directory.Move(previous, folder);
            canClean = true;
            throw;
        }
        finally
        {
            if (canClean) CleanupDirectory(transaction);
        }
    }

    private static void WriteSnapshot(object frame, string profile, string folder)
    {
        var record = frame is JObject json ? (JObject)json.DeepClone() : JObject.FromObject(frame);
        var files = new JObject();
        foreach (var item in ShortcutCleanup.ItemLists(record, includeInactiveTabs: true).SelectMany(items => items.OfType<JObject>()))
        {
            string? source = ManagedShortcut(item.Value<string>("Filename"), profile);
            if (source == null) continue;
            string relative = Path.GetRelativePath(profile, source);
            if (files.Property(relative, StringComparison.OrdinalIgnoreCase) != null) continue;
            try { CheckRecoveryPath(profile, source); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { continue; }
            string asset = Guid.NewGuid().ToString("N") + Path.GetExtension(source);
            File.Copy(source, Path.Combine(folder, asset));
            files[relative] = asset;
        }
        AppOptionsStore.WriteAtomic(Path.Combine(folder, "frame.json"), new JObject { ["Frame"] = record, ["Shortcuts"] = files });
    }

    internal static JObject? ReadFrame(string profile)
    {
        var snapshot = ReadSnapshot(profile);
        return snapshot?["Frame"] as JObject ?? snapshot;
    }

    private static JObject? ReadSnapshot(string profile)
    {
        string manifest = ManifestPath(profile);
        if (!File.Exists(manifest)) return null;
        CheckRecoveryPath(profile, manifest);
        using var contents = File.OpenText(manifest);
        using var reader = new JsonTextReader(contents) { DateParseHandling = DateParseHandling.None };
        var snapshot = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Unexpected data after the deleted frame record.");
        return snapshot;
    }

    internal static JObject? Restore(string profile)
    {
        var snapshot = ReadSnapshot(profile);
        if (snapshot == null) return null;
        bool legacy = snapshot["Frame"] is not JObject;
        var record = (JObject)(legacy ? snapshot : snapshot["Frame"]!).DeepClone();
        string id = record.Value<string>("Id") ?? throw new InvalidDataException("The saved frame has no ID.");
        if (FrameDataManager.FindFrameById(id) != null) return null;

        var created = new List<string>();
        var frames = FrameDataManager.FrameData;
        try
        {
            RestoreShortcuts(profile, record, snapshot["Shortcuts"] as JObject, legacy, created);
            frames.Add(record);
            FrameDataManager.SaveFrameData();
        }
        catch
        {
            frames.Remove(record);
            foreach (string file in created) CleanupFile(file);
            throw;
        }

        // The frame is already committed. A cleanup failure must never allow a duplicate restore.
        try
        {
            string consumed = Path.Combine(profile, ".frame-restored-" + Guid.NewGuid().ToString("N"));
            Directory.Move(Path.Combine(profile, RecoveryFolder), consumed);
            CleanupDirectory(consumed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogCleanupFailure(ex); }
        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport,
            $"Restored frame '{record.Value<string>("Title")}' ({id}) to profile '{Path.GetFileName(profile)}'; recovered {created.Count} shortcut files.");
        return record;
    }

    private static void RestoreShortcuts(string profile, JObject record, JObject? files, bool legacy, List<string> created)
    {
        string sourceDirectory = Path.Combine(profile, RecoveryFolder);
        string destination = Path.Combine(profile, "Shortcuts");
        var items = ShortcutCleanup.ItemLists(record, includeInactiveTabs: true).SelectMany(list => list.OfType<JObject>())
            .Select(item => (Item: item, Path: ManagedShortcut(item.Value<string>("Filename"), profile)))
            .Where(item => item.Path != null).GroupBy(item => item.Path!, Paths).ToArray();
        var ambiguous = legacy ? items.GroupBy(group => Path.GetFileName(group.Key), Paths)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(Paths) : null;
        foreach (var group in items)
        {
            string original = group.Key;
            string name = Path.GetFileName(original);
            string? stored = legacy ? (ambiguous!.Contains(name) ? null : name)
                : files?.Property(Path.GetRelativePath(profile, original), StringComparison.OrdinalIgnoreCase)?.Value.Value<string>();
            if (stored == null) continue;
            if (stored != Path.GetFileName(stored) || stored.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !Paths.Equals(Path.GetExtension(stored), Path.GetExtension(name)))
                throw new InvalidDataException("Invalid shortcut name in deleted frame recovery.");
            string backup = Path.Combine(sourceDirectory, stored);
            if (legacy && !File.Exists(backup)) continue;
            CheckRecoveryPath(profile, backup);

            string restored;
            if (File.Exists(original) && IsSameShortcut(profile, original, backup))
                restored = original;
            else
            {
                if (!Directory.Exists(destination)) Directory.CreateDirectory(destination);
                CheckRecoveryPath(profile, destination);
                restored = CopyPasteManager.CopyWithUniqueName(backup, destination, name);
                created.Add(restored);
            }
            foreach (var entry in group) entry.Item["Filename"] = Path.GetRelativePath(profile, restored);
        }
    }

    private static bool IsSameShortcut(string profile, string original, string backup)
    {
        CheckRecoveryPath(profile, original);
        using var current = File.OpenRead(original);
        using var saved = File.OpenRead(backup);
        if (current.Length != saved.Length) return false;
        Span<byte> currentBytes = stackalloc byte[4096];
        Span<byte> savedBytes = stackalloc byte[4096];
        int read;
        while ((read = current.ReadAtLeast(currentBytes, currentBytes.Length, false)) > 0)
        {
            if (saved.ReadAtLeast(savedBytes, read, false) != read ||
                !currentBytes[..read].SequenceEqual(savedBytes[..read])) return false;
        }
        return saved.ReadByte() == -1;
    }

    private static string? ManagedShortcut(string? filename, string profile)
    {
        string? path = ShortcutCleanup.ResolvePath(filename, profile);
        if (path == null || !ShortcutCleanup.IsShortcut(path)) return null;
        string relative = Path.GetRelativePath(Path.Combine(profile, "Shortcuts"), path);
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("..\\", StringComparison.Ordinal)
            ? null : path;
    }

    private static void CheckRecoveryPath(string profile, string path)
    {
        for (string? current = path; current != null && !Paths.Equals(current, profile); current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A shortcut recovery path points to a linked file or folder.");
    }

    private static void CleanupFile(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogCleanupFailure(ex); }
    }

    private static void CleanupDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogCleanupFailure(ex); }
    }

    private static void LogCleanupFailure(Exception ex) =>
        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.ImportExport, $"Shortcut recovery cleanup: {ex.Message}");
}
