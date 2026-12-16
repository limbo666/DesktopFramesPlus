using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Threading;

namespace Desktop_Frames;

internal enum NoteAlarmSound { Beep, Bell, PhoneChime, Echo, Notification, Piano }

internal static class NoteAlarmAudio
{
    private sealed record Request(string? Id, NoteAlarmSound Sound, DateTimeOffset? Occurrence, bool IsPreview = false);

    private static readonly Queue<Request> queue = new();
    private static Request? playing;
    private static WaveOutEvent? output;
    private static Mp3FileReader? reader;
    private static Stream? stream;
    private static DispatcherTimer? gap;
    private static int remaining;
    private static NoteAlarmSound sound;

    internal static bool PlaySample(NoteAlarmSound choice, bool preview)
    {
        // Alarm playback takes priority over notification sounds and previews.
        if (playing?.Id != null || preview && playing is { IsPreview: false }) return false;
        StopPlayback();
        Start(new Request(null, choice, null, preview));
        return true;
    }

    internal static void Play(string id, NoteAlarmSound choice, DateTimeOffset occurrence)
    {
        queue.Enqueue(new Request(id, choice, occurrence));
        if (playing is { Id: null }) StopPlayback();
        PlayNext();
    }

    internal static void Cancel(string id)
    {
        var retained = queue.Where(request => request.Id != id).ToArray();
        queue.Clear();
        foreach (var request in retained) queue.Enqueue(request);
        if (playing?.Id != id) return;
        StopPlayback();
        PlayNext();
    }

    internal static void StopPreview()
    {
        if (playing is { IsPreview: true }) StopPlayback();
    }

    internal static void Stop()
    {
        queue.Clear();
        StopPlayback();
    }

    private static void PlayNext()
    {
        if (playing != null) return;
        while (queue.TryDequeue(out var request))
        {
            var alarm = NoteAlarms.Get(request.Id!);
            if (alarm?.AwaitingAcknowledgement == true && alarm.AlertUtc == request.Occurrence &&
                alarm.GetBellState(DateTimeOffset.UtcNow) != NoteAlarmBellState.Missed)
            {
                Start(request);
                return;
            }
        }
    }

    private static void Start(Request request)
    {
        playing = request;
        sound = request.Sound;
        remaining = request.Id == null ? 1 : 5;
        PlayPass();
    }

    internal static Stream? OpenSound(NoteAlarmSound choice) =>
        typeof(NoteAlarmAudio).Assembly.GetManifestResourceStream($"NoteAlarmSounds.{choice}.mp3");

    private static void PlayPass()
    {
        if (playing == null) return;
        remaining--;
        if (sound != NoteAlarmSound.Beep)
        {
            try
            {
                stream = OpenSound(sound) ?? throw new InvalidDataException($"Missing alarm sound {sound}.");
                reader = new Mp3FileReader(stream);
                output = new WaveOutEvent();
                output.Init(reader);
                output.PlaybackStopped += PlaybackStopped;
                output.Play();
                return;
            }
            catch (Exception ex)
            {
                ReleaseOutput();
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Notes, $"Playing note alarm MP3: {ex.Message}");
                sound = NoteAlarmSound.Beep;
            }
        }

        try { SystemSounds.Beep.Play(); }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Notes, $"Playing note alarm beep: {ex.Message}");
        }
        FinishPass(TimeSpan.FromSeconds(1));
    }

    private static void PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(sender, output)) return;
            ReleaseOutput();
            if (e.Exception != null)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Notes, $"Completing note alarm MP3: {e.Exception.Message}");
                sound = NoteAlarmSound.Beep;
            }
            FinishPass(TimeSpan.FromMilliseconds(250));
        }));
    }

    private static void FinishPass(TimeSpan delay)
    {
        if (remaining <= 0)
        {
            playing = null;
            PlayNext();
            return;
        }
        gap ??= new DispatcherTimer(DispatcherPriority.Background);
        gap.Interval = delay;
        gap.Tick -= Replay;
        gap.Tick += Replay;
        gap.Start();
    }

    private static void Replay(object? sender, EventArgs e)
    {
        gap?.Stop();
        PlayPass();
    }

    private static void ReleaseOutput()
    {
        if (output != null)
        {
            output.PlaybackStopped -= PlaybackStopped;
            var device = output;
            output = null;
            device.Dispose();
        }
        reader?.Dispose();
        stream?.Dispose();
        reader = null;
        stream = null;
    }

    private static void StopPlayback()
    {
        gap?.Stop();
        playing = null;
        ReleaseOutput();
    }
}
