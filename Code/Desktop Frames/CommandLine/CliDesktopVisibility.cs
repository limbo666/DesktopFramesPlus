using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DesktopFrames.CommandLine;

internal static class CliDesktopVisibility
{
    internal sealed record DesktopState(string State, bool IsOnInputDesktop);
    internal sealed record FrameState(string State, bool OnInputDesktop, bool WindowCreated,
        bool VisibleOnDesktop, bool? IconViewportVisible, bool? HasIconOverflow);

    internal static DesktopState ReadDesktop()
    {
        IntPtr input = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
        if (input == IntPtr.Zero) return new("unknown", false);
        try
        {
            string? app = DesktopName(GetThreadDesktop(GetCurrentThreadId()));
            string? active = DesktopName(input);
            if (app == null || active == null) return new("unknown", false);
            return string.Equals(app, active, StringComparison.OrdinalIgnoreCase)
                ? new("interactive", true) : new("alternate_desktop", false);
        }
        finally { CloseDesktop(input); }
    }

    internal static FrameState ReadFrame(DesktopState desktop, NonActivatingWindow? window)
    {
        IntPtr handle = window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
        var viewer = window?.Content is Border { Child: DockPanel dock }
            ? dock.Children.OfType<Desktop_Frames.DataFrameScrollViewer>().FirstOrDefault()
            : null;
        bool? viewport = viewer?.Content is Desktop_Frames.DataFrameIconPanel panel
            ? panel.IsVisible && panel.IsArrangeValid && panel.ActualHeight > 0
            : null;
        bool? overflow = viewport == true && viewer?.Content is Desktop_Frames.DataFrameIconPanel icons
            ? viewer.ScrollableHeight > 0.5 || icons.HasHorizontalClip : null;
        string state = handle == IntPtr.Zero ? "not_created"
            : !desktop.IsOnInputDesktop ? desktop.State
            : !IsWindowVisible(handle) || !window!.IsVisible || window.Opacity <= 0 ? "hidden"
            : IsIconic(handle) ? "minimized"
            : DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0 ? "cloaked"
            : MonitorFromWindow(handle, 0) == IntPtr.Zero ? "off_screen"
            : "visible";
        return new(state, desktop.IsOnInputDesktop, handle != IntPtr.Zero, state == "visible", viewport, overflow);
    }

    private static string? DesktopName(IntPtr desktop)
    {
        if (desktop == IntPtr.Zero) return null;
        var name = new StringBuilder(256);
        return GetUserObjectInformation(desktop, 2, name, name.Capacity * sizeof(char), out _) ? name.ToString() : null;
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint threadId);
    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, int length, out int needed);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr handle, uint attribute, out int value, int size);
}
