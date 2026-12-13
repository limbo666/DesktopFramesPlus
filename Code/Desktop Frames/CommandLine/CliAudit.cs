using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Desktop_Frames;
using Desktop_Frames.Localization;

namespace DesktopFrames.CommandLine;

internal static class CliAudit
{
    private const long MaxLogBytes = 512 * 1024;
    private const int MaxRecoveredBytes = 4 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false);

    internal static bool HasHistory(string path) => File.Exists(path) || File.Exists(path + ".previous");
    internal static string RecoveredPath(string path) => Path.Combine(Path.GetDirectoryName(path)!, "cli-history.recovered.jsonl");
    internal sealed record RecoveryResult(int Added, int Skipped);

    private sealed record HistoryEntry(DateTimeOffset TimestampUtc, string RequestId, string Command, string Profile,
        Guid[] Targets, string Outcome, long ElapsedMs);

    internal static RecoveryResult RecoverHistory(string source, string destination)
    {
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(Strings.Get("CliRecoverySameFolder"));

        var records = new Dictionary<Guid, HistoryEntry>();
        int skipped = 0;
        bool found = WithHistoryLock(source, () =>
        {
            bool exists = ReadEntries(RecoveredPath(source), MaxRecoveredBytes, records, ref skipped);
            exists |= ReadEntries(source + ".previous", MaxLogBytes * 2, records, ref skipped);
            return ReadEntries(source, MaxLogBytes * 2, records, ref skipped) || exists;
        });
        if (!found) throw new FileNotFoundException(Strings.Get("CliRecoveryNotFound"));
        if (records.Count == 0) throw new InvalidDataException(Strings.Get("CliRecoveryNoEntries"));

        return WithHistoryLock(destination, () =>
        {
            string recovered = RecoveredPath(destination);
            var combined = new Dictionary<Guid, HistoryEntry>();
            int invalid = 0;
            ReadEntries(recovered, MaxRecoveredBytes, combined, ref invalid);
            if (invalid > 0) throw new InvalidDataException(Strings.Get("CliRecoveryInvalidExisting"));
            int before = combined.Count;
            foreach (var record in records) combined.TryAdd(record.Key, record.Value);
            int added = combined.Count - before;
            if (added > 0) SaveRecovered(recovered, combined.Values);
            return new RecoveryResult(added, skipped);
        });
    }

    internal static void DeleteHistory(string path)
    {
        WithHistoryLock(path, () =>
        {
            File.Delete(path);
            File.Delete(path + ".previous");
            File.Delete(RecoveredPath(path));
            return true;
        });
    }

    internal static void Write(string path, CliRequest? request, string profile, string outcome, long elapsedMs)
    {
        try
        {
            string command = CommandName(request?.Args);
            bool usageQuery = command is "usage status" or "usage summary" or "usage list";
            var targets = new HashSet<Guid>();
            foreach (var token in usageQuery ? [] : request?.Args?.Skip(2) ?? Array.Empty<string>())
                if (Guid.TryParse(token, out var id)) targets.Add(id);
            if (!usageQuery && request?.Input is JsonElement { ValueKind: JsonValueKind.Object } input)
            {
                foreach (string key in new[] { "sourceFrame", "destinationFrame" })
                    if (input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                        Guid.TryParse(value.GetString(), out var id)) targets.Add(id);
            }

            string entry = JsonSerializer.Serialize(new
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                RequestId = Guid.NewGuid().ToString("N"),
                Command = command,
                Profile = usageQuery ? "" : profile,
                Targets = targets,
                Outcome = outcome,
                ElapsedMs = elapsedMs
            }, CliProtocol.Json);

            WithHistoryLock(path, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length >= MaxLogBytes)
                    File.Move(path, path + ".previous", overwrite: true);
                File.AppendAllText(path, entry + Environment.NewLine);
                return true;
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration,
                $"CLI audit entry could not be saved: {ex.Message}");
        }
    }

    private static bool ReadEntries(string path, long limit, Dictionary<Guid, HistoryEntry> records, ref int skipped)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = file.Length;
            if (length > limit) throw new InvalidDataException(Strings.Get("CliRecoveryTooLarge"));
            var bytes = new byte[(int)length];
            int count = file.ReadAtLeast(bytes, bytes.Length, false);
            using var reader = new StringReader(Utf8.GetString(bytes, 0, count).TrimStart('\uFEFF'));
            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var entry = JsonSerializer.Deserialize<HistoryEntry>(line, CliProtocol.Json);
                    if (entry != null && Guid.TryParse(entry.RequestId, out Guid id) && entry.TimestampUtc != default &&
                        entry.Command != null && entry.Profile != null && entry.Targets != null && entry.Outcome != null)
                    {
                        records.TryAdd(id, entry);
                        continue;
                    }
                }
                catch (JsonException) { }
                skipped++;
            }
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void SaveRecovered(string path, IEnumerable<HistoryEntry> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                foreach (var entry in records.OrderBy(entry => entry.TimestampUtc).ThenBy(entry => entry.RequestId, StringComparer.Ordinal))
                {
                    byte[] line = Utf8.GetBytes(JsonSerializer.Serialize(entry, CliProtocol.Json) + Environment.NewLine);
                    if (file.Length + line.Length > MaxRecoveredBytes)
                        throw new InvalidDataException(Strings.Get("CliRecoveryTooLarge"));
                    file.Write(line);
                }
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private static T WithHistoryLock<T>(string path, Func<T> operation)
    {
        string folder = Path.GetDirectoryName(path)!;
        using var mutex = new Mutex(false, @"Local\DesktopFrames.CliAudit." + CliProtocol.InstallationKey(folder));
        bool locked;
        try { locked = mutex.WaitOne(TimeSpan.FromMilliseconds(500)); }
        catch (AbandonedMutexException) { locked = true; }
        if (!locked) throw new IOException(Strings.Get("CliRecoveryBusy"));
        try { return operation(); }
        finally { mutex.ReleaseMutex(); }
    }

    internal static string CommandName(string[]? args)
    {
        if (args is ["status"] or ["capabilities"]) return args[0];
        if (args is ["status", "visible"]) return "status visible";
        if (args is ["log", "status"]) return "log status";
        if (args is ["usage", "status" or "summary" or "list"] or ["usage", "list", _]) return $"usage {args[1]}";
        if (args is ["appearance", "list" or "status"]) return $"appearance {args[1]}";
        if (args is ["desktop", "frames" or "icons", "status" or "show" or "hide"])
            return $"desktop {args[1]} {args[2]}";
        if (args is ["frame", "auto-roll", "status" or "enable" or "disable", _])
            return $"frame auto-roll {args[2]}";
        if (args is ["frame", "delete-preview" or "delete", _]) return $"frame {args[1]}";
        if (args is ["frame", "appearance", var appearance, ..] && appearance is "schema" or "get" or "set")
            return $"frame appearance {appearance}";
        if (args is ["note", "alarm", var alarm, ..] &&
            alarm is "list" or "status" or "set" or "reset" or "snooze" or "postpone" or "disable" or "dismiss" or "clear")
            return $"note alarm {alarm}";
        if (args is ["sound", var audio, ..] && audio is "list" or "play")
            return $"sound {audio}";
        if (args is not { Length: >= 2 }) return "unknown";
        if (args[0] is not ("profile" or "settings" or "frame" or "note" or "tab" or
            "item" or "portal" or "layout" or "plugin" or "organizer")) return "unknown";
        if (args is ["organizer", "rule", var action, ..] &&
            action is ("list" or "get" or "create" or "update" or "enable" or "disable" or "delete"))
            return $"organizer rule {action}";
        return args[1] is ("get" or "verify" or "list" or "create" or "rename" or "switch" or "set" or
            "show" or "hide" or "roll" or "unroll" or "lock" or "unlock" or "read" or "append" or
            "replace" or "select" or "add" or "move" or "remove" or "reorder" or "launch" or "export" or "set-arguments" or "resize" or "status" or
            "navigate" or "home" or "refresh" or "set-path" or "filter" or "view" or "preview" or
            "save" or "apply" or "pin" or "unpin") ? $"{args[0]} {args[1]}" : "unknown";
    }
}
