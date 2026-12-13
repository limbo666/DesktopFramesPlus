using Desktop_Frames.Layouts;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Desktop_Frames;

internal static class ProfileBackupStorage
{
    private const string FramesFile = "frames.json";
    private const string OptionsFile = "options.json";
    private const string ShortcutsFolder = "Shortcuts";

    internal static string Create(string profile, string name, Action<string> log)
    {
        profile = Path.GetFullPath(profile);
        if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) ||
            name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Invalid backup folder name.", nameof(name));

        string backups = Path.Combine(profile, "Backups");
        Directory.CreateDirectory(backups);
        string staging = Path.Combine(backups, ".pending-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            string frames = File.ReadAllText(Path.Combine(profile, FramesFile));
            JToken data = ParseFrames(frames);
            string sourceShortcuts = Path.Combine(profile, ShortcutsFolder);
            CheckMissingShortcuts(data, profile, sourceShortcuts);
            File.WriteAllText(Path.Combine(staging, FramesFile), frames);

            string options = Path.Combine(profile, OptionsFile);
            if (ReadAttributes(options) != null) File.Copy(options, Path.Combine(staging, OptionsFile));
            StageShortcuts(sourceShortcuts, Path.Combine(staging, ShortcutsFolder));

            return Publish(staging, backups, name);
        }
        finally
        {
            TryClean(staging, log);
        }
    }

    internal static string ReadFrames(string backup, string profile)
    {
        profile = Path.GetFullPath(profile);
        if (SameDirectory(backup, profile))
            throw new InvalidDataException("Select a dated backup folder instead of the active profile folder.");

        string path = Path.Combine(backup, FramesFile);
        if (ReadAttributes(path) == null) path = Path.Combine(backup, "fences.json");
        if (ReadAttributes(path) == null)
            throw new InvalidDataException("Select a dated backup folder containing frames.json or fences.json.");

        string content = File.ReadAllText(path);
        JToken data = ParseFrames(content);
        CheckMissingShortcuts(data, profile, Path.Combine(backup, ShortcutsFolder));
        return content;
    }

    internal static string? Restore(string profile, string backup, bool restoreOptions, Action<string> log)
    {
        profile = Path.GetFullPath(profile);
        string frames = ReadFrames(backup, profile);
        // Keep the existing legacy key migration and the original frame data representation.
        frames = frames.Replace("\"FenceBorderColor\"", "\"FrameBorderColor\"")
            .Replace("\"frameBorderColor\"", "\"FrameBorderColor\"")
            .Replace("\"FenceBorderThickness\"", "\"FrameBorderThickness\"")
            .Replace("\"frameBorderThickness\"", "\"FrameBorderThickness\"");

        string work = Path.Combine(profile, ".restore-" + Guid.NewGuid().ToString("N"));
        string incoming = Path.Combine(work, "incoming");
        string original = Path.Combine(work, "original");
        var rollback = new Stack<Action>();
        bool keepRecovery = false;
        try
        {
            Directory.CreateDirectory(incoming);
            Directory.CreateDirectory(original);
            File.WriteAllText(Path.Combine(incoming, FramesFile), frames);
            if (restoreOptions)
            {
                string options = Path.Combine(incoming, OptionsFile);
                File.Copy(Path.Combine(backup, OptionsFile), options);
                using var input = File.OpenText(options);
                JsonData.ReadObject(input);
            }

            string stagedShortcuts = Path.Combine(incoming, ShortcutsFolder);
            StageShortcuts(Path.Combine(backup, ShortcutsFolder), stagedShortcuts);

            string liveShortcuts = Path.Combine(profile, ShortcutsFolder);
            if (ReadAttributes(liveShortcuts) is FileAttributes attributes)
            {
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("The current profile's Shortcuts path must be a regular directory.");
                string previousShortcuts = Path.Combine(original, ShortcutsFolder);
                Directory.Move(liveShortcuts, previousShortcuts);
                rollback.Push(() => Directory.Move(previousShortcuts, liveShortcuts));
            }
            Directory.Move(stagedShortcuts, liveShortcuts);
            rollback.Push(() => Directory.Move(liveShortcuts, stagedShortcuts));

            if (restoreOptions) InstallFile(profile, incoming, original, OptionsFile, rollback);
            InstallFile(profile, incoming, original, FramesFile, rollback);
            DisplaceIntendedLayout(profile, original, rollback);

            // The restore is committed. Preserve the displaced data even if publishing the recovery copy fails.
            keepRecovery = true;
            try
            {
                if (!Directory.EnumerateFileSystemEntries(original).Any())
                {
                    keepRecovery = false;
                    return null;
                }

                Directory.CreateDirectory(Path.Combine(original, ShortcutsFolder));
                string backups = Path.Combine(profile, "Backups");
                Directory.CreateDirectory(backups);
                string recovery = Publish(original, backups, DateTime.Now.ToString("yyMMddHHmmss") + "_before_restore");
                keepRecovery = false;
                return recovery;
            }
            catch (Exception ex)
            {
                log($"Could not publish the pre-restore recovery folder {original}: {ex.Message}");
                return original;
            }
        }
        catch (Exception failure)
        {
            var rollbackFailures = new List<Exception>();
            foreach (Action undo in rollback)
            {
                try { undo(); }
                catch (Exception ex) { rollbackFailures.Add(ex); }
            }

            if (rollbackFailures.Count == 0) throw;
            keepRecovery = true;
            rollbackFailures.Insert(0, failure);
            throw new IOException($"Restore rollback could not finish. Recovery files are in {work}.",
                new AggregateException(rollbackFailures));
        }
        finally
        {
            if (!keepRecovery) TryClean(work, log);
        }
    }

    internal static bool SameDirectory(string first, string second) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)), StringComparison.OrdinalIgnoreCase);

    private static string Publish(string staging, string backups, string name)
    {
        // A completed backup only appears under its final name after all copies finish.
        for (int attempt = 0; ; attempt++)
        {
            string destination = Path.Combine(backups, attempt == 0 ? name : $"{name} ({attempt})");
            try
            {
                Directory.Move(staging, destination);
                return destination;
            }
            catch (IOException) when (Directory.Exists(destination) || File.Exists(destination))
            {
                // Manual and automatic operations can request a backup in the same second.
            }
        }
    }

    private static JToken ParseFrames(string json)
    {
        return JsonData.ReadFrames(json);
    }

    private static void CheckMissingShortcuts(JToken frames, string profile, string folder)
    {
        if (ReadAttributes(folder) is FileAttributes attributes)
        {
            if ((attributes & FileAttributes.Directory) != 0) return;
            throw new InvalidDataException("Shortcuts is a file instead of a folder.");
        }

        string managedRoot = Path.TrimEndingDirectorySeparator(Path.Combine(profile, ShortcutsFolder)) +
            Path.DirectorySeparatorChar;
        var properties = frames is JContainer container
            ? container.Descendants().OfType<JProperty>() : Enumerable.Empty<JProperty>();
        foreach (JProperty property in properties)
        {
            if (!string.Equals(property.Name, "Filename", StringComparison.OrdinalIgnoreCase) ||
                property.Value.Type != JTokenType.String) continue;

            string? filename = (string?)property.Value;
            if (string.IsNullOrWhiteSpace(filename)) continue;
            if (filename.StartsWith("Shortcuts\\", StringComparison.OrdinalIgnoreCase) ||
                filename.StartsWith("Shortcuts/", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFullPath(filename, profile).StartsWith(managedRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The backup is missing its Shortcuts folder, but its frames reference stored shortcuts.");
        }
    }

    private static void InstallFile(string profile, string incoming, string original, string name, Stack<Action> rollback)
    {
        string staged = Path.Combine(incoming, name);
        string live = Path.Combine(profile, name);
        string previous = Path.Combine(original, name);
        if (ReadAttributes(live) is FileAttributes attributes)
        {
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException($"The current profile's {name} must be a regular file.");
            // ReplaceFile can leave its recovery file if an error occurs during replacement.
            rollback.Push(() =>
            {
                if (File.Exists(previous)) File.Move(previous, live, overwrite: true);
            });
            File.Replace(staged, live, previous);
        }
        else
        {
            File.Move(staged, live);
            rollback.Push(() => File.Delete(live));
        }
    }

    private static void DisplaceIntendedLayout(string profile, string original, Stack<Action> rollback)
    {
        string liveDirectory = Path.Combine(profile, LayoutStore.DirectoryName);
        if (ReadAttributes(liveDirectory) is not FileAttributes directoryAttributes) return;
        if ((directoryAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new IOException("The current profile's Layouts path must be a regular directory.");

        // A profile backup supplies its own frame positions. Retire both copies of the
        // active layout in the same transaction, leaving named snapshots in place.
        string recoveryDirectory = Path.Combine(original, LayoutStore.DirectoryName);
        foreach (string name in new[] { LayoutStore.IntendedFileName, LayoutStore.IntendedFileName + ".previous" })
        {
            string live = Path.Combine(liveDirectory, name);
            if (ReadAttributes(live) is not FileAttributes attributes) continue;
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException($"The current layout's {name} must be a regular file.");

            Directory.CreateDirectory(recoveryDirectory);
            string previous = Path.Combine(recoveryDirectory, name);
            File.Move(live, previous);
            rollback.Push(() => File.Move(previous, live));
        }
    }

    private static void StageShortcuts(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        if (ReadAttributes(source) == null) return;

        var directory = new DirectoryInfo(source);
        RejectReparsePoint(directory);
        foreach (FileInfo file in directory.EnumerateFiles())
        {
            RejectReparsePoint(file);
            file.CopyTo(Path.Combine(destination, file.Name));
        }
        foreach (DirectoryInfo child in directory.EnumerateDirectories())
            StageShortcuts(child.FullName, Path.Combine(destination, child.Name));
    }

    private static FileAttributes? ReadAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void RejectReparsePoint(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Cannot copy a linked shortcut file or folder: {entry.FullName}");
    }

    private static void TryClean(string directory, Action<string> log)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex)
        {
            log($"Could not clean up {directory}: {ex.Message}");
        }
    }
}
