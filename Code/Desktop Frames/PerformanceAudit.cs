using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Newtonsoft.Json;

namespace Desktop_Frames;

internal static class PerformanceAudit
{
    internal sealed record Snapshot(DateTimeOffset Time, string Version, Guid Build, int ProcessId, double UptimeSeconds,
        double? CpuPercent, double? CpuSampleSeconds,
        long WorkingSet, long PrivateBytes, long ManagedBytes, int Handles, int Threads, uint Gdi, uint User,
        double DispatcherDelayMs, double PeakDispatcherDelayMs, int Frames, int VisibleFrames, int RolledFrames,
        int Widgets, string Surface, string Engine, int NativeFrames, int FallbackFrames, PhotoEvent? LastPhotoEvent);
    internal sealed record PhotoEvent(DateTimeOffset Time, string State, double? Milliseconds, int? Width, int? Height,
        double? DecodeMilliseconds);

    private const int RecordLimit = 50_000;
    private static readonly string Version = typeof(PerformanceAudit).Assembly.GetName().Version?.ToString() ?? "";
    private static readonly Guid Build = typeof(PerformanceAudit).Module.ModuleVersionId;
    private static DispatcherTimer? timer;
    private static bool watching;
    private static long lastTick;
    private static long lastViewSample;
    private static long lastRecordingSample;
    private static long lastCpuSample;
    private static TimeSpan cpuAtLastSample;
    private static double peakDelay;
    private static Snapshot? latest;
    private static PhotoEvent? lastPhotoEvent;
    private static Recording? recording;
    private static Recording? lastRecording;
    internal static event Action? Changed;
    internal static Snapshot? Latest => latest;
    internal static bool IsRecording => recording != null;
    internal static int IntervalSeconds => lastRecording?.Seconds ?? 30;
    internal static bool IsActive => watching || IsRecording;
    internal static string? RecordingPath => lastRecording?.Path;
    internal static string? RecordingError { get; private set; }
    internal static bool ReachedLimit { get; private set; }

    internal static void SetWatching(bool value)
    {
        watching = value;
        UpdateTimer();
        if (value) TakeSnapshot();
    }

    internal static Snapshot TakeSnapshot()
    {
        latest = ReadSnapshot(latest?.DispatcherDelayMs ?? 0);
        Changed?.Invoke();
        return latest;
    }

    internal static void StartRecording(int seconds)
    {
        if (recording != null) return;
        if (seconds is < 5 or > 120) throw new ArgumentOutOfRangeException(nameof(seconds));
        string folder = Path.Combine(AppContext.BaseDirectory, "PerformanceAudit");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"Audit-{DateTime.Now:yyyyMMdd-HHmmssfff}-{Environment.ProcessId}.jsonl");
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, useAsync: true);
        var target = new Recording(path, seconds);
        recording = lastRecording = target;
        RecordingError = null;
        ReachedLimit = false;
        peakDelay = 0;
        lastRecordingSample = Stopwatch.GetTimestamp();
        target.Worker = Task.Run(() => WriteRecording(target, stream));
        QueueRecord(new
        {
            Type = "session", Version, Build, IntervalSeconds = seconds, Started = DateTimeOffset.Now
        });
        UpdateTimer();
        QueueRecord(new { Type = "sample", Data = TakeSnapshot() });
    }

    internal static void StopRecording()
    {
        if (recording is not { } target) return;
        recording = null;
        target.Lines.Writer.TryComplete();
        UpdateTimer();
        Changed?.Invoke();
    }

    internal static void TrackPhoto(string state, long started = 0, int? width = null, int? height = null,
        double? decodeMilliseconds = null)
    {
        if (!IsActive) return;
        double? elapsed = started == 0 ? null : Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        lastPhotoEvent = new PhotoEvent(DateTimeOffset.Now, state, elapsed, width, height, decodeMilliseconds);
        QueueRecord(new { Type = "photo", Data = lastPhotoEvent });
    }

    internal static async Task ExportRecordingAsync(string destination)
    {
        var target = lastRecording ?? throw new InvalidOperationException();
        if (string.Equals(Path.GetFullPath(destination), target.Path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The export destination is the active audit file.");
        if (ReferenceEquals(target, recording))
        {
            var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (target.Lines.Writer.TryWrite(new AuditLine(null, flushed)))
                await Task.WhenAny(flushed.Task, target.Worker);
        }
        else await target.Worker;
        await target.FileAccess.WaitAsync();
        try
        {
            await using var source = new FileStream(target.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, useAsync: true);
            await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            await source.CopyToAsync(output);
        }
        finally { target.FileAccess.Release(); }
    }

    private static void UpdateTimer()
    {
        if (!IsActive)
        {
            timer?.Stop();
            return;
        }
        if (timer == null)
        {
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => Tick();
            Application.Current.Exit += (_, _) => StopRecording();
        }
        if (timer.IsEnabled) return;
        lastTick = lastViewSample = Stopwatch.GetTimestamp();
        lastCpuSample = 0;
        timer.Start();
    }

    private static void Tick()
    {
        long now = Stopwatch.GetTimestamp();
        double delay = Math.Max(0, Stopwatch.GetElapsedTime(lastTick, now).TotalMilliseconds - 1000);
        lastTick = now;
        peakDelay = Math.Max(peakDelay, delay);
        bool viewDue = watching && Stopwatch.GetElapsedTime(lastViewSample, now).TotalSeconds >= 1.9;
        bool recordingDue = recording is { } target &&
            Stopwatch.GetElapsedTime(lastRecordingSample, now).TotalSeconds >= target.Seconds - 0.1;
        if (!viewDue && !recordingDue) return;
        latest = ReadSnapshot(delay);
        if (viewDue) lastViewSample = now;
        if (recordingDue)
        {
            lastRecordingSample = now;
            QueueRecord(new { Type = "sample", Data = latest });
        }
        if (watching) Changed?.Invoke();
    }

    private static Snapshot ReadSnapshot(double delay)
    {
        using var process = Process.GetCurrentProcess();
        long now = Stopwatch.GetTimestamp();
        var cpu = process.TotalProcessorTime;
        double? sampleSeconds = lastCpuSample == 0 ? null : Stopwatch.GetElapsedTime(lastCpuSample, now).TotalSeconds;
        double? percentage = sampleSeconds is > 0 ? Math.Clamp(100 * (cpu - cpuAtLastSample).TotalSeconds /
            (Environment.ProcessorCount * sampleSeconds.Value), 0, 100) : null;
        lastCpuSample = now;
        cpuAtLastSample = cpu;
        var frames = Application.Current.Windows.OfType<NonActivatingWindow>().ToArray();
        var (native, fallback, _) = FrameSurfaceAppearance.EngineStatus();
        return new Snapshot(DateTimeOffset.Now, Version, Build, process.Id, (DateTime.Now - process.StartTime).TotalSeconds,
            percentage, sampleSeconds,
            process.WorkingSet64, process.PrivateMemorySize64, GC.GetTotalMemory(false), process.HandleCount,
            process.Threads.Count, GetGuiResources(process.Handle, 0), GetGuiResources(process.Handle, 1),
            delay, peakDelay, frames.Length, frames.Count(frame => frame.IsVisible),
            frames.Count(frame => frame.HeaderAppearance?.IsRolled == true), Framemanager._activePlugins.Count,
            GlassTuning.Style.ToString(), GlassTuning.Engine.ToString(), native, fallback, lastPhotoEvent);
    }

    private static void QueueRecord(object row)
    {
        if (recording is not { } target) return;
        if (target.Count >= RecordLimit)
        {
            ReachedLimit = true;
            StopRecording();
        }
        else if (target.Lines.Writer.TryWrite(new AuditLine(JsonConvert.SerializeObject(row), null)))
            target.Count++;
    }

    private static async Task WriteRecording(Recording target, FileStream stream)
    {
        try
        {
            await using var writer = new StreamWriter(stream);
            await foreach (var line in target.Lines.Reader.ReadAllAsync())
            {
                if (line.Flushed != null)
                {
                    line.Flushed.TrySetResult();
                    continue;
                }
                await target.FileAccess.WaitAsync();
                try
                {
                    await writer.WriteLineAsync(line.Json);
                    await writer.FlushAsync();
                }
                finally { target.FileAccess.Release(); }
            }
        }
        catch (Exception ex) when (AppOptionsStore.IsStorageError(ex))
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is { HasShutdownStarted: false })
                _ = dispatcher.BeginInvoke(() =>
                {
                    if (!ReferenceEquals(lastRecording, target)) return;
                    RecordingError = ex.Message;
                    StopRecording();
                    Changed?.Invoke();
                });
        }
    }

    private sealed record AuditLine(string? Json, TaskCompletionSource? Flushed);

    private sealed class Recording(string path, int seconds)
    {
        internal string Path { get; } = path;
        internal int Seconds { get; } = seconds;
        internal int Count;
        internal readonly SemaphoreSlim FileAccess = new(1, 1);
        internal Task Worker = Task.CompletedTask;
        internal readonly Channel<AuditLine> Lines = Channel.CreateBounded<AuditLine>(128);
    }

    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
}
