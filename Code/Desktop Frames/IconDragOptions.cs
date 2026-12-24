using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public enum IconDragModifier { Control, Shift, None }
public enum ShortcutDropAction { Copy, Move }

/// <summary>Options for dragging shortcuts out of a Data Frame.</summary>
internal static class IconDragOptions
{
    private static readonly string[] FileManagers =
        ["explorer", "rust-explorer", "totalcmd", "totalcmd64", "doublecmd", "dopus", "files", "freecommander", "xyplorer"];

    internal static T Parse<T>(JToken? value, T fallback) where T : struct, Enum =>
        value is JValue { Type: JTokenType.String } && Enum.TryParse<T>((string?)value, true, out var parsed) && Enum.IsDefined(parsed) &&
        string.Equals((string?)value, parsed.ToString(), StringComparison.OrdinalIgnoreCase) ? parsed : fallback;

    internal static bool IsHeld() => SettingsManager.IconDragModifier switch
    {
        IconDragModifier.Control => Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl),
        IconDragModifier.Shift => Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift),
        _ => true
    };

    internal static bool PassedThreshold(Point start, Point now) =>
        Math.Abs(now.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(now.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance;

    internal static bool IsFileManager(string process) => FileManagers.Contains(process, StringComparer.OrdinalIgnoreCase);

    internal static bool IsFileManagerUnderCursor()
    {
        try
        {
            if (!GetCursorPos(out var point)) return false;
            GetWindowThreadProcessId(WindowFromPoint(point), out uint id);
            if (id == 0) return false;
            using var process = Process.GetProcessById((int)id);
            return IsFileManager(process.ProcessName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
