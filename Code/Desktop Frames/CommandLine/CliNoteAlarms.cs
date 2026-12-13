using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Desktop_Frames;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static readonly Dictionary<string, NoteAlarmSound> AlarmSounds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["beep"] = NoteAlarmSound.Beep,
        ["bell"] = NoteAlarmSound.Bell,
        ["phone-chime"] = NoteAlarmSound.PhoneChime,
        ["echo"] = NoteAlarmSound.Echo,
        ["notification"] = NoteAlarmSound.Notification,
        ["piano"] = NoteAlarmSound.Piano
    };

    private static readonly string[] AlarmDays = { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };

    private static CliResponse ListAlarms(CliRequest request)
    {
        NoInput(request);
        var now = DateTimeOffset.UtcNow;
        var alarms = Framemanager.GetFrameData().Cast<object>()
            .Where(frame => NoteAlarms.FrameSetting(frame, "ItemsType") == "Note")
            .Select(frame => (Id: NoteAlarms.FrameSetting(frame, "Id"), Title: NoteAlarms.FrameSetting(frame, "Title")))
            .Where(frame => NoteAlarms.Get(frame.Id) != null)
            .Select(frame => AlarmStatus(frame.Id, frame.Title, now)).ToArray();
        return Ok(new { Profile = ActiveProfile, Alarms = alarms });
    }

    private static CliResponse ReadAlarm(CliRequest request, string id)
    {
        NoInput(request);
        var frame = FindNote(id);
        return Ok(AlarmStatus(id, frame.Data["Title"]?.ToString() ?? "", DateTimeOffset.UtcNow));
    }

    private static string AlarmRevision(NoteAlarm? alarm) => Hash(JsonSerializer.Serialize(alarm));

    private static object AlarmStatus(string id, string title, DateTimeOffset now)
    {
        var alarm = NoteAlarms.Get(id);
        var zone = TimeZoneInfo.Local;
        var next = alarm?.Next(now, zone);
        return new
        {
            Profile = ActiveProfile,
            Id = id,
            Title = title,
            Revision = AlarmRevision(alarm),
            Configured = alarm != null,
            Armed = alarm?.HasSchedule == true,
            Enabled = alarm?.Enabled == true && (alarm.HasSchedule || alarm.AwaitingAcknowledgement),
            State = (alarm?.GetBellState(now) ?? NoteAlarmBellState.Off).ToString().ToLowerInvariant(),
            Mode = alarm?.Mode.ToString().ToLowerInvariant(),
            TimeZone = zone.Id,
            NextUtc = next,
            NextLocal = next is { } nextUtc ? TimeZoneInfo.ConvertTime(nextUtc, zone) : (DateTimeOffset?)null,
            AtUtc = alarm?.Mode == NoteAlarmMode.Once ? alarm.ConfiguredDueUtc ?? alarm.DueUtc : null,
            Days = alarm?.Mode == NoteAlarmMode.Repeat
                ? AlarmDays.Where((_, i) => (alarm.Days & (1 << i)) != 0).ToArray() : null,
            Time = alarm?.Mode == NoteAlarmMode.Repeat ? alarm.Time.ToString(@"hh\:mm") : null,
            Minutes = alarm?.Mode == NoteAlarmMode.Countdown ? alarm.Minutes : (int?)null,
            Sound = alarm == null ? null : alarm.Silent ? "silent" : AlarmSounds.First(item => item.Value == alarm.Sound).Key,
            ExtendedReminder = alarm?.ExtendedReminder == true,
            SnoozeUtc = alarm?.SnoozeUtc,
            AlertUtc = alarm?.AlertUtc,
            AcknowledgedUtc = alarm?.AcknowledgedUtc,
            CanSnooze = alarm?.CanSnooze(now, zone) == true
        };
    }

    private static CliResponse ChangeAlarm(CliRequest request, string operation, string id)
    {
        var input = operation switch
        {
            "set" => Input<AlarmScheduleInput>(request),
            "snooze" or "postpone" => (AlarmRevisionInput)Input<AlarmSnoozeInput>(request),
            _ => Input<AlarmRevisionInput>(request)
        };
        RequireProfile(input);
        var frame = FindNote(id);
        var current = NoteAlarms.Get(id);
        RequireRevision(input.Revision, AlarmRevision(current));
        var now = DateTimeOffset.UtcNow;
        NoteAlarm? next = operation switch
        {
            "set" => BuildSchedule((AlarmScheduleInput)input, now),
            "clear" => null,
            _ when current == null => throw new ArgumentException("This note has no saved alarm. Use note alarm set."),
            "disable" => current.Disable(),
            "reset" => ResetSchedule(current, now),
            "dismiss" when current.AlertUtc != null => current.Dismiss(now),
            "dismiss" => throw new ArgumentException("This note has no alert to dismiss."),
            _ => SnoozeAlarm(current, now, ((AlarmSnoozeInput)input).Minutes)
        };
        bool saved = next == null ? NoteAlarms.Clear(id) : operation is "set" or "reset"
            ? NoteAlarms.SetSchedule(id, next) : NoteAlarms.Set(id, next);
        if (!saved)
            throw new IOException("The alarm could not be saved in the active profile.");
        return Ok(AlarmStatus(id, frame.Data["Title"]?.ToString() ?? "", now));
    }

    private static NoteAlarm SnoozeAlarm(NoteAlarm alarm, DateTimeOffset now, int? minutes)
    {
        if (minutes is not (5 or 10 or 30)) throw new ArgumentException("Snooze minutes must be 5, 10, or 30.");
        var snoozed = alarm.Snooze(now, TimeZoneInfo.Local, minutes.Value);
        if (ReferenceEquals(snoozed, alarm))
            throw new ArgumentException("Snooze is available in the last five minutes or while an alert is pending.");
        return snoozed;
    }

    private static NoteAlarm ResetSchedule(NoteAlarm alarm, DateTimeOffset now)
    {
        var reset = alarm.Disable() with { Enabled = true, LastRepeatDay = null };
        return alarm.Mode switch
        {
            NoteAlarmMode.Countdown => reset with { DueUtc = now.AddMinutes(alarm.Minutes) },
            NoteAlarmMode.Repeat => reset with { RepeatSinceUtc = now },
            _ when (alarm.ConfiguredDueUtc ?? alarm.DueUtc) is { } due && due > now =>
                reset with { DueUtc = due, ConfiguredDueUtc = due },
            _ => throw new ArgumentException("The saved one-time date is unavailable or has passed. Use note alarm set with a future date.")
        };
    }

    private static NoteAlarm BuildSchedule(AlarmScheduleInput input, DateTimeOffset now)
    {
        bool silent = string.Equals(input.Sound, "silent", StringComparison.OrdinalIgnoreCase);
        var alarm = new NoteAlarm
        {
            Enabled = true, Silent = silent,
            ExtendedReminder = input.ExtendedReminder,
            Sound = input.Sound == null || silent ? NoteAlarm.DefaultSound : ReadSound(input.Sound)
        };
        switch (input.Mode?.ToLowerInvariant())
        {
            case "once" when input.Time == null && input.Days == null && input.Minutes == null:
                if (!DateTime.TryParseExact(input.At, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var local) || local.Year is <= 1 or >= 9999)
                    throw new ArgumentException("A one-time alarm needs at in local yyyy-MM-ddTHH:mm format.");
                var due = NoteAlarm.AsUtc(local, TimeZoneInfo.Local);
                if (due <= now) throw new ArgumentException("The one-time alarm must be in the future.");
                return alarm with { Mode = NoteAlarmMode.Once, DueUtc = due, ConfiguredDueUtc = due };
            case "repeat" when input.At == null && input.Minutes == null:
                if (!TimeSpan.TryParseExact(input.Time, @"hh\:mm", CultureInfo.InvariantCulture, out var time) ||
                    time >= TimeSpan.FromDays(1))
                    throw new ArgumentException("A repeating alarm needs time in 24-hour HH:mm format.");
                int days = 127;
                if (input.Days != null)
                {
                    if (input.Days.Length is < 1 or > 7)
                        throw new ArgumentException("Supply one to seven days or omit days for every day.");
                    days = 0;
                    foreach (var day in input.Days)
                    {
                        int index = Array.IndexOf(AlarmDays, day?.ToLowerInvariant());
                        if (index < 0 || (days & (1 << index)) != 0)
                            throw new ArgumentException("Use each weekday at most once: sun, mon, tue, wed, thu, fri, sat.");
                        days |= 1 << index;
                    }
                }
                return alarm with { Mode = NoteAlarmMode.Repeat, Time = time, Days = days, RepeatSinceUtc = now };
            case "countdown" when input.At == null && input.Time == null && input.Days == null:
                if (input.Minutes is not (>= 1 and <= 525600))
                    throw new ArgumentException("A countdown needs minutes from 1 to 525600.");
                return alarm with { Mode = NoteAlarmMode.Countdown, Minutes = input.Minutes.Value, DueUtc = now.AddMinutes(input.Minutes.Value) };
            default:
                throw new ArgumentException("Choose mode once (at), repeat (time and optional days), or countdown (minutes).");
        }
    }

    private static NoteAlarmSound ReadSound(string name) =>
        AlarmSounds.TryGetValue(name, out var sound) ? sound : throw new ArgumentException("Unknown sound. Use sound list for available names.");

    private static CliResponse ListSounds(CliRequest request)
    {
        NoInput(request);
        return Ok(new { Sounds = AlarmSounds.Keys.ToArray(), SilentAlarmSetting = "silent" });
    }

    private static CliResponse PlaySound(CliRequest request, string name)
    {
        NoInput(request);
        var sound = ReadSound(name);
        return NoteAlarmAudio.PlaySample(sound, preview: false)
            ? Ok(new { Profile = ActiveProfile, Sound = AlarmSounds.First(pair => pair.Value == sound).Key, PlaybackRequested = true })
            : CliResponse.Failure("alarm_audio_busy", "A note alarm is already playing.");
    }

    private class AlarmRevisionInput : ProfileScope { public string? Revision { get; set; } }
    private sealed class AlarmSnoozeInput : AlarmRevisionInput { public int? Minutes { get; set; } }
    private sealed class AlarmScheduleInput : AlarmRevisionInput
    {
        public string? Mode { get; set; }
        public string? At { get; set; }
        public string? Time { get; set; }
        public string[]? Days { get; set; }
        public int? Minutes { get; set; }
        public string? Sound { get; set; }
        public bool ExtendedReminder { get; set; }
    }
}
