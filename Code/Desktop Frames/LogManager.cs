using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Desktop_Frames;

public static class LogManager
{
    public enum LogLevel { Debug, Info, Warn, Error }

    public enum LogCategory
    {
        General, FrameCreation, FrameUpdate, UI, IconHandling, Error, ImportExport, Settings, BackgroundValidation,
        Startup, Profiles, Layouts, Portals, Notes, Widgets, DesktopOrganizer, Integration
    }

    internal const int CategoryVersion = 2;
    internal static readonly LogCategory[] Categories = Enum.GetValues<LogCategory>()
        .Where(category => category != LogCategory.Error).ToArray();

    private const int QueueLimit = 2048;
    private const int BatchLimit = 64;
    internal const long MaxFileSize = 5 * 1024 * 1024;
    internal const int RetainedArchives = 5;
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "Desktop_Frames.log");
    private static readonly string LockName = @"Local\DesktopFrames.Log." +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(LogPath.ToUpperInvariant())))[..24];
    private static readonly object Gate = new();
    private static readonly LinkedList<Entry> Pending = new();
    private static Task writer = Task.CompletedTask;
    private static bool draining;
    private static long dropped;
    private static long writeFailures;
    private static long reportedDrops;
    private static string? lastWriteError;
    private static DateTime retryAfterUtc;

    private readonly record struct Entry(DateTimeOffset Time, LogLevel Level, LogCategory Category, string Message);

    internal static (long Dropped, long WriteFailures, string? LastWriteError) Diagnostics =>
        (Interlocked.Read(ref dropped), Interlocked.Read(ref writeFailures), Volatile.Read(ref lastWriteError));

    internal static bool IsEnabled(LogLevel level, LogCategory category) =>
        SettingsManager.IsLogEnabled && level >= SettingsManager.MinLogLevel &&
        (level == LogLevel.Error || SettingsManager.EnabledLogCategories.Contains(NormalizeCategory(category)));

    internal static LogCategory NormalizeCategory(LogCategory category) =>
        category == LogCategory.Error ? LogCategory.General : category;

    internal static string DisplayKey(LogCategory category) => "LogCategory" + category;

    internal static List<LogCategory> ReadSelection(IEnumerable<string>? names, bool legacy, bool legacyValidation)
    {
        if (names == null)
        {
            var defaults = Categories.Where(category => category != LogCategory.BackgroundValidation).ToList();
            if (legacyValidation) defaults.Add(LogCategory.BackgroundValidation);
            return defaults;
        }

        var categories = new HashSet<LogCategory>();
        foreach (string name in names)
            if (Enum.TryParse(name, ignoreCase: true, out LogCategory category) && Enum.IsDefined(category) &&
                category != LogCategory.Error)
                categories.Add(category);
        if (legacy)
        {
            if (legacyValidation) categories.Add(LogCategory.BackgroundValidation);
            if (categories.Contains(LogCategory.General))
                categories.UnionWith([LogCategory.Startup, LogCategory.Profiles, LogCategory.DesktopOrganizer, LogCategory.Integration]);
            if (categories.Contains(LogCategory.FrameUpdate) || categories.Contains(LogCategory.FrameCreation))
                categories.UnionWith([LogCategory.Layouts, LogCategory.Portals]);
            if (categories.Contains(LogCategory.UI))
                categories.UnionWith([LogCategory.Notes, LogCategory.Widgets]);
        }
        return Categories.Where(categories.Contains).ToList();
    }

    public static void Log(LogLevel level, LogCategory category, string message)
    {
        if (IsEnabled(level, category)) Enqueue(level, category, message);
    }

    private static void Enqueue(LogLevel level, LogCategory category, string message)
    {
        if (message.Length > 8192) message = message[..8192] + " [truncated]";
        lock (Gate)
        {
            if (Pending.Count == QueueLimit)
            {
                Interlocked.Increment(ref dropped);
                if (level < LogLevel.Warn) return;
                var entry = Pending.First;
                while (entry != null && entry.Value.Level >= level) entry = entry.Next;
                if (entry == null) return;
                Pending.Remove(entry);
            }
            Pending.AddLast(new Entry(DateTimeOffset.Now, level, NormalizeCategory(category), message));
            if (draining) return;
            draining = true;
            writer = Task.Run(Drain);
        }
    }

    private static void Drain()
    {
        var batch = new List<Entry>(BatchLimit);
        while (true)
        {
            lock (Gate)
            {
                if (Pending.Count == 0)
                {
                    draining = false;
                    return;
                }
                while (batch.Count < BatchLimit && Pending.First is { } entry)
                {
                    batch.Add(entry.Value);
                    Pending.RemoveFirst();
                }
            }

            try
            {
                if (DateTime.UtcNow < retryAfterUtc)
                    Interlocked.Add(ref dropped, batch.Count);
                else WithFileLock(() =>
                {
                    var lines = new StringBuilder();
                    long totalDrops = Interlocked.Read(ref dropped);
                    if (reportedDrops < totalDrops)
                        Append(lines, new Entry(DateTimeOffset.Now, LogLevel.Warn, LogCategory.General,
                            $"Application log skipped {totalDrops - reportedDrops} entries because the queue or log file was unavailable."));
                    foreach (var entry in batch) Append(lines, entry);
                    string text = lines.ToString();
                    RotateIfNeeded(Utf8.GetByteCount(text));
                    File.AppendAllText(LogPath, text, Utf8);
                    reportedDrops = totalDrops;
                });
            }
            catch (Exception ex)
            {
                RecordWriteFailure(ex, batch.Count);
                retryAfterUtc = DateTime.UtcNow.AddSeconds(2);
            }
            batch.Clear();
        }
    }

    private static void Append(StringBuilder lines, Entry entry)
    {
        lines.Append(CultureInfo.InvariantCulture,
            $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff zzz} [{entry.Level}][{entry.Category}][PID {Environment.ProcessId}] ");
        lines.AppendLine(entry.Message.ReplaceLineEndings("\\n"));
    }

    private static void WithFileLock(Action action)
    {
        using var mutex = new Mutex(false, LockName);
        bool held;
        try { held = mutex.WaitOne(TimeSpan.FromMilliseconds(500)); }
        catch (AbandonedMutexException) { held = true; }
        if (!held) throw new IOException("The application log is busy.");
        try { action(); }
        finally { mutex.ReleaseMutex(); }
    }

    private static void RotateIfNeeded(int incomingBytes)
    {
        var active = new FileInfo(LogPath);
        if (!active.Exists || active.Length + incomingBytes <= MaxFileSize) return;
        string folder = AppContext.BaseDirectory;
        string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff", CultureInfo.InvariantCulture);
        string archive = Path.Combine(folder, $"Desktop_frames_{timestamp}_{Environment.ProcessId}.log");
        File.Move(LogPath, archive);
        foreach (var old in Directory.EnumerateFiles(folder, "Desktop_frames_*.log")
                     .Where(IsArchive).OrderByDescending(File.GetLastWriteTimeUtc).Skip(RetainedArchives))
        {
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { RecordWriteFailure(ex, 0); }
        }
    }

    private static bool IsArchive(string path)
    {
        string suffix = Path.GetFileNameWithoutExtension(path)["Desktop_frames_".Length..];
        if (DateTime.TryParseExact(suffix, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return true;
        int split = suffix.LastIndexOf('_');
        return split > 0 && int.TryParse(suffix.AsSpan(split + 1), out _) &&
            DateTime.TryParseExact(suffix[..split], "yyyyMMdd_HHmmss_fffffff", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static void RecordWriteFailure(Exception ex, int lost)
    {
        Interlocked.Increment(ref writeFailures);
        Interlocked.Add(ref dropped, lost);
        Volatile.Write(ref lastWriteError, $"{ex.GetType().Name}: {ex.Message}".ReplaceLineEndings(" "));
    }

    internal static void ClearAtStartup()
    {
        try { WithFileLock(() => File.Delete(LogPath)); }
        catch (Exception ex) { RecordWriteFailure(ex, 0); }
    }

    internal static Task FlushAsync()
    {
        lock (Gate) return writer;
    }

    public static string GetLogFilePath() => LogPath;

    public static void LogError(LogCategory category, string message, Exception ex)
    {
        if (!IsEnabled(LogLevel.Error, category)) return;
        string detail = SettingsManager.MinLogLevel == LogLevel.Debug ? ex.ToString() : $"{ex.GetType().Name}: {ex.Message}";
        Enqueue(LogLevel.Error, category, $"{message}: {detail}");
    }
}
