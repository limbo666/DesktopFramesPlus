using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Desktop_Frames;

internal enum SystemMeterKind { Cpu, Memory, DiskSpace, Gpu, GpuMemory, DiskBusy, DiskRead, DiskWrite, Download, Upload, Battery }
internal enum SystemMeterStyle { Auto, Number, Bar, Sparkline, Ring }

internal readonly record struct SystemMeterKey(SystemMeterKind Kind, string? Drive);

internal readonly record struct SystemMeterReading(double Value, ulong Available = 0, ulong Total = 0);

internal static class SystemMeterSampler
{
    internal const int RefreshIntervalSeconds = 1;
    private static readonly HashSet<SystemMeterArtwork> Visible = new();
    private static DispatcherTimer? timer;
    private static Task<Dictionary<SystemMeterKey, SystemMeterReading?>>? pending;
    private static Readings? session;

    internal static bool IsDisk(SystemMeterKind kind) => kind is SystemMeterKind.DiskSpace or SystemMeterKind.DiskBusy
        or SystemMeterKind.DiskRead or SystemMeterKind.DiskWrite;
    internal static bool IsNetwork(SystemMeterKind kind) => kind is SystemMeterKind.Download or SystemMeterKind.Upload;
    internal static bool IsRate(SystemMeterKind kind) => IsNetwork(kind) || kind is SystemMeterKind.DiskRead or SystemMeterKind.DiskWrite;
    internal static bool IsPercentage(SystemMeterKind kind) => !IsRate(kind) && kind != SystemMeterKind.GpuMemory;
    internal static SystemMeterStyle ResolveStyle(SystemMeterKind kind, SystemMeterStyle style) => style == SystemMeterStyle.Auto
        ? kind is SystemMeterKind.Cpu or SystemMeterKind.Gpu or SystemMeterKind.DiskBusy || IsRate(kind)
            ? SystemMeterStyle.Sparkline : IsPercentage(kind) ? SystemMeterStyle.Bar : SystemMeterStyle.Number
        : !IsPercentage(kind) && style is SystemMeterStyle.Bar or SystemMeterStyle.Ring ? SystemMeterStyle.Sparkline : style;

    internal static bool IsDriveRoot(string? drive) =>
        drive is { Length: 3 } && char.IsAsciiLetter(drive[0]) && drive[1] == ':' && drive[2] == '\\';

    internal static IReadOnlyList<FrameCommandTarget> FixedDrives()
    {
        return DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed && IsDriveRoot(drive.Name))
            .OrderBy(drive => drive.Name, StringComparer.OrdinalIgnoreCase)
            .Select(drive => new FrameCommandTarget(drive.Name, drive.Name[..2])).ToArray();
    }

    internal static IReadOnlyList<FrameCommandTarget> NetworkAdapters() => NetworkAdaptersOnThisPc()
        .OrderByDescending(adapter => adapter.OperationalStatus == OperationalStatus.Up)
        .ThenBy(adapter => adapter.Name, StringComparer.CurrentCultureIgnoreCase)
        .Select(adapter => new FrameCommandTarget(adapter.Id, adapter.Name)).ToArray();

    private static NetworkInterface[] NetworkAdaptersOnThisPc()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(adapter =>
                adapter.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)).ToArray();
        }
        catch (NetworkInformationException) { return []; }
    }

    internal static void SetVisible(SystemMeterArtwork meter, bool visible)
    {
        if (!visible)
        {
            if (Visible.Remove(meter) && Visible.Count == 0)
            {
                timer?.Stop();
                var old = session;
                session = null;
                if (old != null)
                {
                    if (pending is { } work)
                        _ = work.ContinueWith(_ => old.Dispose(), TaskScheduler.Default);
                    else _ = Task.Run(old.Dispose);
                }
            }
            return;
        }
        if (!Visible.Add(meter) || Visible.Count != 1) return;
        timer ??= CreateTimer(meter.Dispatcher);
        session = new Readings();
        timer.Start();
        Sample();
    }

    private static DispatcherTimer CreateTimer(Dispatcher dispatcher)
    {
        var result = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromSeconds(RefreshIntervalSeconds)
        };
        result.Tick += (_, _) => Sample();
        return result;
    }

    private static async void Sample()
    {
        if (pending != null || session is not { } active) return;
        try
        {
            SystemMeterKey[] keys = Visible.Select(meter => meter.Key).Distinct().ToArray();
            pending = Task.Run(() => active.Read(keys));
            var readings = await pending;
            if (ReferenceEquals(active, session))
                foreach (var meter in Visible)
                    if (readings.TryGetValue(meter.Key, out var reading)) meter.Update(reading);
        }
        finally { pending = null; }
    }

    private sealed class Readings : IDisposable
    {
        private (ulong Idle, ulong Total, long Time)? previousCpu;
        private readonly MeterPerformanceCounters counters = new();
        private Dictionary<string, (long Rx, long Tx)> previousNetwork = new(StringComparer.OrdinalIgnoreCase);
        private long previousNetworkTime;

        internal Dictionary<SystemMeterKey, SystemMeterReading?> Read(SystemMeterKey[] keys)
        {
            counters.Collect(keys);
            var network = keys.Any(key => IsNetwork(key.Kind)) ? ReadNetwork(keys) : null;
            if (network == null) previousNetwork.Clear();
            return keys.ToDictionary(key => key, key => IsNetwork(key.Kind)
                ? network!.GetValueOrDefault(key) : ReadOne(key));
        }

        private Dictionary<SystemMeterKey, SystemMeterReading?> ReadNetwork(SystemMeterKey[] keys)
        {
            var rates = new Dictionary<SystemMeterKey, SystemMeterReading?>();
            var now = Stopwatch.GetTimestamp();
            double elapsed = Stopwatch.GetElapsedTime(previousNetworkTime, now).TotalSeconds;
            var current = new Dictionary<string, (long Rx, long Tx)>(StringComparer.OrdinalIgnoreCase);
            var selected = keys.Where(key => IsNetwork(key.Kind)).ToLookup(key => key.Drive, StringComparer.OrdinalIgnoreCase);
            foreach (var adapter in NetworkAdaptersOnThisPc())
            {
                if (!selected.Contains(adapter.Id) || adapter.OperationalStatus != OperationalStatus.Up) continue;
                try
                {
                    var info = adapter.GetIPStatistics();
                    var bytes = (Rx: info.BytesReceived, Tx: info.BytesSent);
                    current[adapter.Id] = bytes;
                    if (elapsed is <= 0 or > 6 || !previousNetwork.TryGetValue(adapter.Id, out var prior)) continue;
                    foreach (var key in selected[adapter.Id])
                    {
                        long delta = key.Kind == SystemMeterKind.Download ? bytes.Rx - prior.Rx : bytes.Tx - prior.Tx;
                        if (delta >= 0) rates[key] = new(delta / elapsed);
                    }
                }
                catch (NetworkInformationException) { }
            }
            previousNetwork = current;
            previousNetworkTime = now;
            return rates;
        }

        public void Dispose() => counters.Dispose();

        private SystemMeterReading? ReadOne(SystemMeterKey key)
        {
            try
            {
                switch (key.Kind)
                {
                    case SystemMeterKind.Cpu:
                        if (!GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) return null;
                        ulong total = kernel + user;
                        long now = Stopwatch.GetTimestamp();
                        var previous = previousCpu;
                        previousCpu = (idle, total, now);
                        if (previous is not { } last || total <= last.Total || idle < last.Idle ||
                            Stopwatch.GetElapsedTime(last.Time, now) > TimeSpan.FromSeconds(6)) return null;
                        return new(Math.Clamp(100 * (1.0 - (double)(idle - last.Idle) / (total - last.Total)), 0, 100));
                    case SystemMeterKind.Memory:
                        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                        return GlobalMemoryStatusEx(ref memory) && memory.TotalPhysical > 0
                            ? new(memory.Load, memory.AvailablePhysical, memory.TotalPhysical) : null;
                    case SystemMeterKind.DiskSpace when IsDriveRoot(key.Drive):
                        var drive = new DriveInfo(key.Drive!);
                        if (drive.DriveType != DriveType.Fixed || !drive.IsReady) return null;
                        long size = drive.TotalSize, free = drive.TotalFreeSpace;
                        return size > 0 && free >= 0 && free <= size
                            ? new(100.0 * (size - free) / size, (ulong)free, (ulong)size) : null;
                    case SystemMeterKind.Battery:
                        var battery = System.Windows.Forms.SystemInformation.PowerStatus;
                        float charge = battery.BatteryLifePercent;
                        return battery.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.Unknown &&
                            !battery.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) &&
                            charge is >= 0 and <= 1 ? new(100 * charge) : null;
                    default: return counters.Read(key);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
            TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
