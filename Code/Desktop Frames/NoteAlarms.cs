using Desktop_Frames.Localization;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Desktop_Frames;

internal enum NoteAlarmMode { Once, Repeat, Countdown }
internal enum NoteAlarmBellState { Off, Ready, Ringing, Waiting, Missed, Caught }

internal sealed record NoteAlarm
{
    internal const NoteAlarmSound DefaultSound = NoteAlarmSound.Bell;
    internal static readonly TimeSpan RingDuration = TimeSpan.FromSeconds(15);
    internal static readonly TimeSpan MissedAfter = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan CaughtDuration = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan ExtendedReminderDuration = TimeSpan.FromMinutes(2);
    private const int ReminderIntervalSeconds = 30;
    private static readonly TimeSpan NewlySetDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan UpcomingWindow = TimeSpan.FromMinutes(5);

    public NoteAlarmMode Mode { get; init; }
    public bool Enabled { get; init; }
    public bool Silent { get; init; }
    public NoteAlarmSound Sound { get; init; }
    public bool ExtendedReminder { get; init; }
    public TimeSpan Time { get; init; }
    public int Days { get; init; } = 127;
    public int Minutes { get; init; } = 15;
    public DateTimeOffset? DueUtc { get; init; }
    public DateTimeOffset? ConfiguredDueUtc { get; init; }
    public DateTimeOffset? RepeatSinceUtc { get; init; }
    public DateTime? LastRepeatDay { get; init; }
    public DateTime? SkipRepeatDay { get; init; }
    public DateTimeOffset? OverrideUtc { get; init; }
    public DateTimeOffset? SnoozeUtc { get; init; }
    public DateTimeOffset? AlertUtc { get; init; }
    public DateTimeOffset? AcknowledgedUtc { get; init; }
    public DateTimeOffset? ScheduledUtc { get; init; }

    internal bool HasSchedule => Enabled &&
        (Mode == NoteAlarmMode.Repeat || DueUtc != null || SnoozeUtc != null);
    internal bool AwaitingAcknowledgement => Enabled && AlertUtc != null && AcknowledgedUtc == null;

    internal NoteAlarmBellState GetBellState(DateTimeOffset now)
    {
        if (AcknowledgedUtc is { } acknowledged && now < acknowledged + CaughtDuration)
            return NoteAlarmBellState.Caught;
        if (!Enabled) return NoteAlarmBellState.Off;
        if (AwaitingAcknowledgement)
        {
            var elapsed = now - AlertUtc!.Value;
            if (elapsed < RingDuration) return NoteAlarmBellState.Ringing;
            return elapsed < MissedAfter ? NoteAlarmBellState.Waiting : NoteAlarmBellState.Missed;
        }
        return HasSchedule ? NoteAlarmBellState.Ready : NoteAlarmBellState.Off;
    }

    internal bool ShowReadyBell(DateTimeOffset now, TimeZoneInfo zone) =>
        (ScheduledUtc is { } scheduled && now >= scheduled && now < scheduled + NewlySetDuration) ||
        Next(now, zone) is { } next && next <= now + UpcomingWindow;

    internal DateTimeOffset? BellTransition(NoteAlarmBellState state, DateTimeOffset now, TimeZoneInfo zone) => state switch
    {
        NoteAlarmBellState.Ringing => AlertUtc + RingDuration,
        NoteAlarmBellState.Waiting => AlertUtc + MissedAfter,
        NoteAlarmBellState.Caught => AcknowledgedUtc + CaughtDuration,
        NoteAlarmBellState.Missed => NextExtendedReminder(now),
        NoteAlarmBellState.Ready => Earlier(
            ScheduledUtc + NewlySetDuration > now ? ScheduledUtc + NewlySetDuration : null,
            Next(now, zone) is { } next && next - UpcomingWindow > now ? next - UpcomingWindow : null),
        _ => null
    };

    internal DateTimeOffset? CurrentOutlinePulse(DateTimeOffset now)
    {
        if (!AwaitingAcknowledgement || AlertUtc is not { } alert) return null;
        var elapsed = now - alert;
        if (elapsed < TimeSpan.Zero || elapsed >= ExtendedReminderDuration) return null;
        int interval = (int)elapsed.TotalSeconds / ReminderIntervalSeconds;
        if (interval > 0 && !ExtendedReminder) return null;
        var pulse = alert.AddSeconds(interval * ReminderIntervalSeconds);
        // Give a newly ringing alarm time to draw even if the UI was briefly busy.
        // Later pulses do not queue up when the app resumes from sleep.
        var window = interval == 0 ? RingDuration : TimeSpan.FromSeconds(2);
        return now - pulse < window ? pulse : null;
    }

    private DateTimeOffset? NextExtendedReminder(DateTimeOffset now)
    {
        if (!ExtendedReminder || !AwaitingAcknowledgement || AlertUtc is not { } alert) return null;
        var elapsed = now - alert;
        if (elapsed >= ExtendedReminderDuration) return null;
        int interval = (int)elapsed.TotalSeconds / ReminderIntervalSeconds + 1;
        return alert.AddSeconds(interval * ReminderIntervalSeconds);
    }

    internal static DateTimeOffset AsUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    private DateTimeOffset? RepeatOn(DateTime day, TimeZoneInfo zone) =>
        day.Date != LastRepeatDay && day.Date != SkipRepeatDay && (Days & (1 << (int)day.DayOfWeek)) != 0
            ? AsUtc(day.Date + Time, zone) : null;

    internal DateTimeOffset? NextRepeat(DateTimeOffset after, TimeZoneInfo zone)
    {
        var day = TimeZoneInfo.ConvertTime(after, zone).Date;
        // A weekly schedule can have both its last-handled and its moved date excluded.
        for (int i = 0; i <= 21; i++)
        {
            var candidate = RepeatOn(day.AddDays(i), zone);
            if (candidate > after) return candidate;
        }
        return null;
    }

    internal DateTimeOffset? Next(DateTimeOffset now, TimeZoneInfo zone)
    {
        if (!Enabled) return null;
        var regular = Mode == NoteAlarmMode.Repeat
            ? Earlier(OverrideUtc, NextRepeat(now, zone))
            : DueUtc;
        return Earlier(regular, SnoozeUtc);
    }

    private static DateTimeOffset? Earlier(DateTimeOffset? first, DateTimeOffset? second) =>
        first == null ? second : second == null || first <= second ? first : second;

    internal bool CanSnooze(DateTimeOffset now, TimeZoneInfo zone) =>
        Enabled && (AlertUtc != null || Next(now, zone) is { } next && next <= now + UpcomingWindow);

    internal NoteAlarm Dismiss(DateTimeOffset now) =>
        this with { AlertUtc = null, Enabled = HasSchedule, AcknowledgedUtc = now };

    internal NoteAlarm Disable() => this with
    {
        Enabled = false, AlertUtc = null, AcknowledgedUtc = null, SnoozeUtc = null,
        OverrideUtc = null, SkipRepeatDay = null
    };

    internal NoteAlarm Snooze(DateTimeOffset now, TimeZoneInfo zone, int minutes)
    {
        if (!CanSnooze(now, zone)) return this;
        if (AlertUtc != null)
            return this with { AlertUtc = null, SnoozeUtc = now.AddMinutes(minutes), AcknowledgedUtc = now };

        var next = Next(now, zone)!.Value;
        var restart = (next > now ? next : now).AddMinutes(minutes);
        bool postponingRepeat = Mode == NoteAlarmMode.Repeat && NextRepeat(now, zone) == next;
        return this with
        {
            DueUtc = DueUtc == next ? null : DueUtc,
            OverrideUtc = OverrideUtc == next ? null : OverrideUtc,
            LastRepeatDay = postponingRepeat ? TimeZoneInfo.ConvertTime(next, zone).Date : LastRepeatDay,
            SnoozeUtc = restart,
            AcknowledgedUtc = now
        };
    }

    internal NoteAlarm Advance(DateTimeOffset now, TimeZoneInfo zone, out bool sound)
    {
        sound = false;
        if (!Enabled) return this;

        DateTimeOffset? repeat = null;
        if (Mode == NoteAlarmMode.Repeat && RepeatSinceUtc < now)
        {
            var day = TimeZoneInfo.ConvertTime(now, zone).Date;
            for (int i = 0; i <= 7; i++)
            {
                var candidate = RepeatOn(day.AddDays(-i), zone);
                if (candidate <= RepeatSinceUtc) break;
                if (candidate > RepeatSinceUtc && candidate <= now)
                {
                    repeat = candidate;
                    break;
                }
            }
        }
        bool due = DueUtc <= now;
        bool moved = OverrideUtc <= now;
        bool snoozed = SnoozeUtc <= now;
        var scheduled = due ? DueUtc : moved ? OverrideUtc : null;
        if (scheduled == null || repeat > scheduled) scheduled = repeat;
        var latest = !snoozed || scheduled > SnoozeUtc ? scheduled : SnoozeUtc;
        if (latest == null) return this;
        sound = !Silent && !AwaitingAcknowledgement && now - latest.Value < MissedAfter;
        return this with
        {
            AlertUtc = latest,
            AcknowledgedUtc = null,
            DueUtc = due ? null : DueUtc,
            OverrideUtc = moved ? null : OverrideUtc,
            SnoozeUtc = snoozed ? null : SnoozeUtc,
            LastRepeatDay = repeat is { } occurrence ? TimeZoneInfo.ConvertTime(occurrence, zone).Date : LastRepeatDay,
            RepeatSinceUtc = repeat != null ? now : RepeatSinceUtc
        };
    }
}

internal static class NoteAlarms
{
    private const string FileName = "note-alarms.json";
    private static Dictionary<string, NoteAlarm> alarms = new(StringComparer.OrdinalIgnoreCase);
    private static DispatcherTimer? timer;
    private static string? file;
    private static bool writable;
    internal static event Action<string>? Changed;

    internal static NoteAlarm? Get(string id) =>
        alarms.TryGetValue(id, out var alarm) ? alarm : null;

    internal static object? FindNote(string id)
    {
        object? frame = FrameDataManager.FindFrameById(id);
        return FrameSetting(frame, "ItemsType") == "Note" ? frame : null;
    }

    internal static string FrameSetting(object? frame, string key) =>
        frame == null ? "" : Framemanager.ReadFrameSetting(frame, key) ?? "";

    internal static IEnumerable<string> AlertIds =>
        alarms.Where(pair => pair.Value.AwaitingAcknowledgement && FindNote(pair.Key) != null)
            .Select(pair => pair.Key).ToArray();

    internal static void LoadActiveProfile()
    {
        Stop();
        try
        {
            file = ProfileManager.GetProfileFilePath(FileName);
            writable = true;
            if (File.Exists(file))
            {
                var saved = JsonConvert.DeserializeObject<Dictionary<string, NoteAlarm>>(File.ReadAllText(file))
                    ?? throw new InvalidDataException("Note alarm data is empty.");
                foreach (var pair in saved)
                {
                    var alarm = pair.Value;
                    if (alarm == null || !Enum.IsDefined(alarm.Mode) || alarm.Days is < 1 or > 127 ||
                        alarm.Time < TimeSpan.Zero || alarm.Time >= TimeSpan.FromDays(1) ||
                        alarm.Minutes is < 1 or > 525600 ||
                        (alarm.Enabled && alarm.Mode == NoteAlarmMode.Repeat && alarm.RepeatSinceUtc == null))
                        throw new InvalidDataException("Invalid note alarm.");
                    if (!Enum.IsDefined(alarm.Sound)) alarm = alarm with { Sound = NoteAlarmSound.Beep };
                    if (alarm.Mode == NoteAlarmMode.Once && alarm.ConfiguredDueUtc == null)
                        alarm = alarm with { ConfiguredDueUtc = alarm.DueUtc };
                    alarms.Add(pair.Key, alarm);
                }
            }
        }
        catch (Exception ex)
        {
            alarms.Clear();
            writable = false;
            LogManager.LogError(LogManager.LogCategory.Notes, $"Could not load note alarms for profile '{ProfileManager.CurrentProfileName}'", ex);
        }
        foreach (var id in alarms.Keys) Changed?.Invoke(id);
        Schedule();
        if (AlertIds.Any(id => NoteAlarmWindow.VisibleNote(id) == null))
            TrayManager.Instance?.ShowNoteAlarm();
    }

    internal static void Stop()
    {
        timer?.Stop();
        NoteAlarmAudio.Stop();
        file = null;
        alarms.Clear();
        writable = false;
        NoteAlarmWindow.CloseCurrent();
    }

    private static bool Save(Dictionary<string, NoteAlarm> snapshot)
    {
        if (!writable || file == null) return false;
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
            if (File.Exists(file))
                File.Replace(temporary, file, file + ".bak");
            else
                File.Move(temporary, file);
            return true;
        }
        catch (Exception ex)
        {
            LogManager.LogError(LogManager.LogCategory.Notes, $"Could not save note alarms for profile '{ProfileManager.CurrentProfileName}'", ex);
            return false;
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static bool Set(string id, NoteAlarm alarm)
    {
        if (FindNote(id) == null) return false;
        var snapshot = new Dictionary<string, NoteAlarm>(alarms, alarms.Comparer) { [id] = alarm };
        return Commit(id, alarm, snapshot);
    }

    internal static bool SetSchedule(string id, NoteAlarm alarm) =>
        Set(id, alarm with { ScheduledUtc = DateTimeOffset.UtcNow });

    internal static bool Clear(string id)
    {
        var snapshot = new Dictionary<string, NoteAlarm>(alarms, alarms.Comparer);
        return !snapshot.Remove(id) || Commit(id, null, snapshot);
    }

    private static bool Commit(string id, NoteAlarm? alarm, Dictionary<string, NoteAlarm> snapshot)
    {
        if (!Save(snapshot)) return false;
        var previous = Get(id);
        alarms = snapshot;
        if (previous?.AlertUtc != alarm?.AlertUtc || alarm?.AwaitingAcknowledgement != true)
            NoteAlarmAudio.Cancel(id);
        Changed?.Invoke(id);
        Schedule();
        return true;
    }

    internal static void Acknowledge(string id)
    {
        if (Get(id) is { AwaitingAcknowledgement: true } alarm)
            Set(id, alarm with { AcknowledgedUtc = DateTimeOffset.UtcNow });
    }

    private static void Schedule()
    {
        timer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick -= Tick;
        if (alarms.Any(pair => pair.Value.HasSchedule))
        {
            timer.Tick += Tick;
            timer.Start();
        }
        else
            timer.Stop();
    }

    private static void Tick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.UtcNow;
        var zone = TimeZoneInfo.Local;
        Dictionary<string, NoteAlarm>? snapshot = null;
        List<(string Id, bool Sound)>? changed = null;
        foreach (var pair in alarms)
        {
            if (!pair.Value.HasSchedule) continue;
            var updated = pair.Value.Advance(now, zone, out bool sound);
            if (ReferenceEquals(updated, pair.Value) || FindNote(pair.Key) == null) continue;
            (snapshot ??= new Dictionary<string, NoteAlarm>(alarms, alarms.Comparer))[pair.Key] = updated;
            (changed ??= new List<(string Id, bool Sound)>()).Add((pair.Key, sound));
        }
        if (snapshot == null || changed == null) return;
        if (!Save(snapshot))
        {
            // Retry without duplicating alerts or repeatedly attempting I/O every second.
            timer!.Interval = TimeSpan.FromSeconds(15);
            return;
        }
        timer!.Interval = TimeSpan.FromSeconds(1);
        alarms = snapshot;
        foreach (var item in changed)
        {
            NoteAlarmAudio.Cancel(item.Id);
            Changed?.Invoke(item.Id);
            var alarm = alarms[item.Id];
            if (item.Sound && alarm.AlertUtc is { } alert)
                NoteAlarmAudio.Play(item.Id, alarm.Sound, alert);
        }
        var hidden = changed.Where(item => NoteAlarmWindow.VisibleNote(item.Id) == null).ToArray();
        if (hidden.Length > 0) TrayManager.Instance?.ShowNoteAlarm();
        Schedule();
    }

    internal static string Describe(NoteAlarm alarm, DateTimeOffset now, bool includeAcknowledged = false)
    {
        if (alarm.AlertUtc is { } alert)
        {
            string? key = alarm.GetBellState(now) switch
            {
                NoteAlarmBellState.Ringing or NoteAlarmBellState.Waiting => "AlarmDue",
                NoteAlarmBellState.Missed => "AlarmMissed",
                NoteAlarmBellState.Caught => "AlarmCaught",
                _ => includeAcknowledged && alarm.AcknowledgedUtc != null ? "AlarmCaught" : null
            };
            if (key != null)
                return Strings.Get(key, alert.ToLocalTime().ToString("g", Strings.DisplayCulture));
        }
        if (alarm.SnoozeUtc is { } snooze && alarm.Next(now, TimeZoneInfo.Local) == snooze)
            return Strings.Get("AlarmSnoozedUntil", snooze.ToLocalTime().ToString("g", Strings.DisplayCulture));
        if (alarm.Next(now, TimeZoneInfo.Local) is { } next)
            return Strings.Get("AlarmNext", next.ToLocalTime().ToString("g", Strings.DisplayCulture));
        return Strings.Get("AlarmOff");
    }
}
