using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Desktop_Frames;

internal sealed class MeterPerformanceCounters : IDisposable
{
    private const uint DoubleValue = 0x00000200;
    private const uint NoCap = 0x00008000;
    private const uint MoreData = 0x800007D2;
    private const uint MaximumBuffer = 4 * 1024 * 1024;
    private readonly Dictionary<SystemMeterKey, IntPtr> handles = new();
    private IntPtr query;
    private IntPtr buffer;
    private uint capacity;
    private bool collected;

    private static string? CounterPath(SystemMeterKey key)
    {
        if (key.Kind == SystemMeterKind.Gpu) return @"\GPU Engine(*)\Utilization Percentage";
        if (key.Kind == SystemMeterKind.GpuMemory) return @"\GPU Adapter Memory(*)\Dedicated Usage";
        if (!SystemMeterSampler.IsDriveRoot(key.Drive)) return null;
        string? counter = key.Kind switch
        {
            SystemMeterKind.DiskBusy => "% Idle Time",
            SystemMeterKind.DiskRead => "Disk Read Bytes/sec",
            SystemMeterKind.DiskWrite => "Disk Write Bytes/sec",
            _ => null
        };
        return counter == null ? null : $@"\LogicalDisk({key.Drive![..2]})\{counter}";
    }

    internal void Collect(SystemMeterKey[] keys)
    {
        var requested = keys.Select(key => (Key: key, Path: CounterPath(key))).Where(item => item.Path != null).ToArray();
        collected = false;
        if (requested.Length == 0) { if (query != IntPtr.Zero) Dispose(); return; }
        if (query == IntPtr.Zero && PdhOpenQuery(null, 0, out query) != 0) return;

        foreach (var key in handles.Keys.Except(requested.Select(item => item.Key)).ToArray())
        {
            if (handles.Remove(key, out var counter) && counter != IntPtr.Zero) PdhRemoveCounter(counter);
        }
        foreach (var item in requested)
        {
            if (!handles.ContainsKey(item.Key))
                handles[item.Key] = PdhAddEnglishCounter(query, item.Path!, 0, out var counter) == 0
                    ? counter : IntPtr.Zero;
        }
        collected = handles.Values.Any(handle => handle != IntPtr.Zero) && PdhCollectQueryData(query) == 0;
    }

    internal SystemMeterReading? Read(SystemMeterKey key)
    {
        if (!collected || !handles.TryGetValue(key, out var counter) || counter == IntPtr.Zero) return null;
        if (key.Kind is SystemMeterKind.Gpu or SystemMeterKind.GpuMemory)
        {
            var values = ReadArray(counter);
            return values.Count == 0 ? null : key.Kind == SystemMeterKind.Gpu
                ? new(Math.Clamp(values.GroupBy(value => EngineKey(value.Name), StringComparer.OrdinalIgnoreCase)
                    .Max(engine => engine.Sum(value => value.Value)), 0, 100))
                : new(values.Sum(value => value.Value));
        }
        if (PdhGetFormattedCounterValue(counter, DoubleValue | NoCap, IntPtr.Zero, out var formatted) != 0 ||
            !Valid(formatted)) return null;
        return new(key.Kind == SystemMeterKind.DiskBusy ? Math.Clamp(100 - formatted.Value, 0, 100) : formatted.Value);
    }

    private static string EngineKey(string name)
    {
        // GPU Engine instances carry a process prefix. Add activity on the same physical engine.
        int start = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return name;
        int duplicate = name.IndexOf('#', start);
        return duplicate >= 0 ? name[start..duplicate] : name[start..];
    }

    private static bool Valid(FormattedValue value) => value.Status is 0 or 1 && double.IsFinite(value.Value) && value.Value >= 0;

    private List<(string Name, double Value)> ReadArray(IntPtr counter)
    {
        var result = new List<(string, double)>();
        uint size = capacity;
        uint status = PdhGetFormattedCounterArray(counter, DoubleValue | NoCap, ref size, out uint count, buffer);
        if (status == MoreData)
        {
            size = 0;
            if (PdhGetFormattedCounterArray(counter, DoubleValue | NoCap, ref size, out _, IntPtr.Zero) != MoreData ||
                size is 0 or > MaximumBuffer) return result;
            buffer = Marshal.ReAllocHGlobal(buffer, (IntPtr)size);
            capacity = size;
            status = PdhGetFormattedCounterArray(counter, DoubleValue | NoCap, ref size, out count, buffer);
        }
        int stride = Marshal.SizeOf<CounterItem>();
        if (status != 0 || count > size / stride) return result;
        for (int index = 0; index < count; index++)
        {
            var item = Marshal.PtrToStructure<CounterItem>(buffer + index * stride);
            if (item.Name != IntPtr.Zero && Valid(item.Value) && Marshal.PtrToStringUni(item.Name) is { } name)
                result.Add((name, item.Value.Value));
        }
        return result;
    }

    public void Dispose()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        query = IntPtr.Zero;
        if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        buffer = IntPtr.Zero;
        capacity = 0;
        handles.Clear();
        collected = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FormattedValue { public uint Status; public double Value; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem { public IntPtr Name; public FormattedValue Value; }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, nuint userData, out IntPtr query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, nuint userData, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr counterType, out FormattedValue value);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
    [DllImport("pdh.dll")]
    private static extern uint PdhRemoveCounter(IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
