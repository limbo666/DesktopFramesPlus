using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;
using DesktopFrames.CommandLine;

namespace Desktop_Frames;

internal static class UsageStatistics
{
    internal const int WindowDays = 30;
    private const int MinimumGroupSize = 5;
    private const int MaximumSubjects = 4000;
    private const int MaximumFileBytes = 8 * 1024 * 1024;
    private const string Shortcut = "shortcut";
    private const string Profile = "profile";
    private const string DataFrame = "data-frame";
    private const string NoteFrame = "note-frame";
    private const string PortalFrame = "portal-frame";
    private const string WidgetFrame = "widget-frame";
    private static readonly string[] Kinds = [Shortcut, Profile, DataFrame, NoteFrame, PortalFrame, WidgetFrame];
    private static readonly JsonSerializerOptions ReportJson = new(CliProtocol.Json) { WriteIndented = true };
    private static readonly Dictionary<Subject, long> RecentInteractions = new();
    private static readonly Dictionary<Subject, Dictionary<int, int>> Counts = new();
    private static string storagePath = "";
    private static byte[] entropy = [];
    private static byte[]? key;
    private static bool initialized;
    private static bool dirty;
    private static int? firstDay;
    private static int lastPrunedDay = -1;
    private static FileStream? lease;
    private static DispatcherTimer? timer;
    private static Task<bool>? pendingWrite;

    internal static bool Collect { get; private set; }
    internal static bool AllowCli { get; private set; }
    internal static bool Available { get; private set; }
    internal static bool HasHistory
    {
        get { Prune(Today); return Counts.Count != 0; }
    }

    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;
    private static int FirstWindowDay(int today) => today - WindowDays + 1;
    internal static DateOnly? ObservedSince => firstDay is int day
        ? DateOnly.FromDayNumber(Math.Max(FirstWindowDay(Today), day)) : null;

    private sealed record Subject(string Kind, string Profile, string Item);
    private sealed record StoredSubject(Subject Subject, Dictionary<int, int> Days);
    private sealed record Store(int Version, bool Collect, bool AllowCli, byte[] Key,
        int? FirstDay, StoredSubject[] Rows);
    internal sealed record ShareableReport(int FormatVersion, int WindowDays, ShareableGroup[] Groups);
    internal sealed record ShareableGroup(string Category, string ObservedSubjects, string TotalUses);

    internal static void Initialize(Dispatcher dispatcher, string installation, string? localData = null)
    {
        if (initialized) return;
        initialized = true;
        string localRoot = localData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(localRoot)) return;
        string identity = CliProtocol.InstallationKey(installation);
        entropy = Encoding.UTF8.GetBytes("Desktop Frames+ Usage v1 " + identity);
        storagePath = Path.Combine(localRoot, "Desktop Frames Plus", "Usage", identity, "usage.bin");
        timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) => SaveInBackground();
        Available = true;
        if (!File.Exists(storagePath)) return;
        try { OpenStore(); }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Available = false;
            LogStorageFailure();
        }
    }

    private static void OpenStore(bool loadHistory = true)
    {
        if (lease != null) return;
        if (storagePath.Length == 0) throw new IOException("Local app data is unavailable.");
        Directory.CreateDirectory(Path.GetDirectoryName(storagePath)!);
        var acquired = new FileStream(storagePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (loadHistory && File.Exists(storagePath))
            {
                using var input = File.OpenRead(storagePath);
                if (input.Length is <= 0 or > MaximumFileBytes) throw new InvalidDataException();
                var bytes = new byte[(int)input.Length];
                input.ReadExactly(bytes);
                var stored = JsonSerializer.Deserialize<Store>(
                    ProtectedData.Unprotect(bytes, entropy, DataProtectionScope.CurrentUser), CliProtocol.Json);
                if (stored is not { Version: 1, Key.Length: 32, Rows.Length: <= MaximumSubjects } ||
                    stored.FirstDay is < 0 || stored.FirstDay > Today)
                    throw new InvalidDataException();
                key = stored.Key;
                firstDay = stored.FirstDay;
                foreach (var row in stored.Rows)
                    if (row?.Subject is { } subject && Kinds.Contains(subject.Kind) && IsHash(subject.Profile) &&
                        (subject.Kind == Profile ? subject.Item == "" : IsHash(subject.Item)) &&
                        row.Days is { Count: <= WindowDays } &&
                        row.Days.All(day => day.Key >= 0 && day.Key <= Today && day.Value > 0))
                        Counts.TryAdd(subject, row.Days);
                Collect = stored.Collect;
                AllowCli = stored.AllowCli;
            }
            lease = acquired;
            Available = true;
            lastPrunedDay = -1;
            Prune(Today);
            if (Collect || Counts.Count > 0 || dirty) timer?.Start();
        }
        catch
        {
            acquired.Dispose();
            throw;
        }
    }

    private static bool IsHash(string? value) => value is { Length: 32 } && value.All(Uri.IsHexDigit);

    internal static void SetOptions(bool collect, bool allowCli)
    {
        if (!initialized) throw new InvalidOperationException();
        OpenStore();
        CompletePendingWrite();
        bool oldCollect = Collect, oldAllowCli = AllowCli;
        int? oldFirstDay = firstDay;
        key ??= RandomNumberGenerator.GetBytes(32);
        if (collect && firstDay == null) firstDay = Today;
        Collect = collect;
        AllowCli = allowCli;
        try { Save(); }
        catch
        {
            Collect = oldCollect;
            AllowCli = oldAllowCli;
            firstDay = oldFirstDay;
            throw;
        }
        if (collect || Counts.Count != 0) timer?.Start();
        else timer?.Stop();
    }

    internal static void ClearHistory()
    {
        if (!initialized) throw new InvalidOperationException();
        OpenStore(loadHistory: Available);
        CompletePendingWrite();
        // Save the empty replacement first so a failed clear leaves the old history intact.
        byte[] replacement = RandomNumberGenerator.GetBytes(32);
        int? start = Collect ? Today : null;
        WriteStore(new Store(1, Collect, AllowCli, replacement, start, []));
        key = replacement;
        firstDay = start;
        Counts.Clear();
        RecentInteractions.Clear();
        dirty = false;
        if (!Collect) timer?.Stop();
    }

    internal static void RecordProfile(string profile) => Record(Profile, profile, "");

    internal static void RecordFrame(string profile, string? frameId, string? frameType)
    {
        if (!Collect || string.IsNullOrEmpty(frameId)) return;
        Record(FrameKind(frameType), profile, frameId, throttle: true);
    }

    internal static void RecordShortcut(string profile, string path, string directory)
    {
        if (Collect && TryShortcutIdentity(path, directory) is { } identity)
            Record(Shortcut, profile, identity);
    }

    private static string? TryShortcutIdentity(string path, string directory)
    {
        try
        {
            return Path.GetRelativePath(directory, Path.GetFullPath(path, directory));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static Subject Identify(string kind, string profile, string identity) =>
        new(kind, Hash("profile", profile), kind == Profile ? "" : Hash(kind, identity));

    private static string Hash(string kind, string value) =>
        Convert.ToHexString(HMACSHA256.HashData(key!, Encoding.UTF8.GetBytes(kind + "\0" + value.ToUpperInvariant())))[..32];

    private static void Record(string kind, string profile, string identity, bool throttle = false)
    {
        if (!Collect || key == null) return;
        int today = Today;
        Prune(today);
        var subject = Identify(kind, profile, identity);
        if (throttle && RecentInteractions.TryGetValue(subject, out long last) && Environment.TickCount64 - last < 2000)
        {
            RecentInteractions[subject] = Environment.TickCount64;
            return;
        }
        if (!Counts.TryGetValue(subject, out var days))
        {
            if (Counts.Count >= MaximumSubjects) return;
            Counts[subject] = days = new Dictionary<int, int>();
        }
        int count = days.GetValueOrDefault(today);
        if (count < int.MaxValue) days[today] = count + 1;
        if (throttle) RecentInteractions[subject] = Environment.TickCount64;
        firstDay ??= today;
        dirty = true;
    }

    internal static void RenameProfile(string oldName, string newName)
    {
        if (key == null) return;
        string oldKey = Hash("profile", oldName);
        string newKey = Hash("profile", newName);
        if (oldKey == newKey) return;
        RemoveProfile(newName);
        foreach (var subject in Counts.Keys.Where(row => row.Profile == oldKey).ToArray())
        {
            Counts.Remove(subject, out var days);
            Counts[subject with { Profile = newKey }] = days!;
            RecentInteractions.Remove(subject);
            dirty = true;
        }
        SaveInBackground();
    }

    internal static void RemoveProfile(string profile)
    {
        if (key == null) return;
        string profileKey = Hash("profile", profile);
        foreach (var subject in Counts.Keys.Where(row => row.Profile == profileKey).ToArray())
        {
            Counts.Remove(subject);
            RecentInteractions.Remove(subject);
            dirty = true;
        }
        SaveInBackground();
    }

    internal static long ProfileUses(string profile) => Uses(Profile, profile, "");
    internal static long FrameUses(string profile, string frameId, string? frameType) => Uses(FrameKind(frameType), profile, frameId);

    private static string FrameKind(string? frameType) => frameType switch
    {
        "Data" => DataFrame, "Note" => NoteFrame, "Portal" => PortalFrame, _ => WidgetFrame
    };

    internal static long ShortcutUses(string profile, string path, string directory) =>
        TryShortcutIdentity(path, directory) is { } identity ? Uses(Shortcut, profile, identity) : 0;

    private static long Uses(string kind, string profile, string identity) =>
        key != null && Counts.TryGetValue(Identify(kind, profile, identity), out var days)
            ? days.Where(day => day.Key >= FirstWindowDay(Today) && day.Key <= Today).Sum(day => (long)day.Value)
            : 0;

    internal static ShareableReport ShareableSummary()
    {
        Prune(Today);
        return new ShareableReport(1, WindowDays, Counts.GroupBy(row => row.Key.Kind)
            .Where(group => group.Count() >= MinimumGroupSize)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new ShareableGroup(group.Key, Band(group.Count()),
                Band(group.Sum(row => row.Value.Values.Sum(day => (long)day)))))
            .ToArray());
    }

    internal static string ExportJson(ShareableReport report) => JsonSerializer.Serialize(report, ReportJson);

    private static string Band(long count) => count switch
    {
        < 10 => "5-9", < 25 => "10-24", < 50 => "25-49", < 100 => "50-99", < 250 => "100-249", _ => "250+"
    };

    private static void Prune(int today)
    {
        if (today == lastPrunedDay) return;
        lastPrunedDay = today;
        foreach (var (subject, days) in Counts.ToArray())
        {
            foreach (int day in days.Keys.Where(day => day < FirstWindowDay(today) || day > today).ToArray())
                dirty |= days.Remove(day);
            if (days.Count != 0) continue;
            Counts.Remove(subject);
            RecentInteractions.Remove(subject);
        }
        if (firstDay > today) { firstDay = Collect ? today : null; dirty = true; }
    }

    private static void SaveInBackground()
    {
        Prune(Today);
        if (pendingWrite is { IsCompleted: false }) return;
        CompletePendingWrite();
        if (!dirty || key == null)
        {
            if (!Collect && Counts.Count == 0) timer?.Stop();
            return;
        }

        var snapshot = Snapshot(copyDays: true);
        dirty = false;
        pendingWrite = Task.Run(() =>
        {
            try { WriteStore(snapshot); return true; }
            catch (Exception ex) when (IsStorageError(ex)) { LogStorageFailure(); return false; }
        });
    }

    private static void Save()
    {
        if (key == null) return;
        WriteStore(Snapshot(copyDays: false));
        dirty = false;
    }

    private static Store Snapshot(bool copyDays) => new(1, Collect, AllowCli, key!, firstDay,
        Counts.Select(row => new StoredSubject(row.Key,
            copyDays ? new Dictionary<int, int>(row.Value) : row.Value)).ToArray());

    private static void CompletePendingWrite()
    {
        if (pendingWrite == null) return;
        dirty |= !pendingWrite.GetAwaiter().GetResult();
        pendingWrite = null;
    }

    private static void WriteStore(Store store)
    {
        byte[] encrypted = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(store, CliProtocol.Json),
            entropy, DataProtectionScope.CurrentUser);
        if (encrypted.Length > MaximumFileBytes) throw new InvalidDataException();
        string temporary = storagePath + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, storagePath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (IsStorageError(ex)) { LogStorageFailure(); }
        }
    }

    internal static bool IsStorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or InvalidDataException;

    private static void LogStorageFailure() => LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration,
        "Local usage statistics could not access their private store.");

    internal static void Stop()
    {
        timer?.Stop();
        CompletePendingWrite();
        Prune(Today);
        try { if (dirty) Save(); }
        catch (Exception ex) when (IsStorageError(ex)) { LogStorageFailure(); }
        lease?.Dispose();
        lease = null;
    }
}
