using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Desktop_Frames;

/// <summary>Hosts a Composition visual behind the layered WPF frame in a non-interactive sibling HWND.</summary>
internal sealed class GlassCompositionBackdrop : IDisposable
{
    private const int NoActivate = 0x0010;
    private const int NoMove = 0x0002;
    private const int NoSize = 0x0001;
    private const int NoOwnerZOrder = 0x0200;
    private const int Show = 0x0040;
    private const int HostStyles = 0x08000000 | 0x00000080 | 0x00000020;
    private const int NoRedirectionBitmap = 0x00200000;
    private const int PopupDisabled = unchecked((int)0x88000000);
    private const int ExStyle = -20;
    private const int ExTopmost = 8;
    private const int UseHostBackdrop = 17;

    private readonly nint frame;
    private nint host;
    private GlassCompositionInterop.Reference? target;
    private GlassCompositionInterop.Reference? root;
    private int previousWidth, previousHeight, previousRadius;
    private float previousOpacity = -1;

    internal static bool IsAvailable => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) &&
        !SystemParameters.HighContrast;
    internal nint VisibleHandle => host != 0 && IsWindowVisible(host) ? host : 0;

    internal GlassCompositionBackdrop(HwndSource source, GlassEngine engine)
    {
        if (!IsAvailable) throw new PlatformNotSupportedException("Windows 11 Composition backdrop unavailable.");
        frame = source.Handle;
        host = CreateWindowEx(HostStyles | NoRedirectionBitmap,
            "Static", "", PopupDisabled, 0, 0, 0, 0, 0, 0, 0, 0);
        if (host == 0) throw new Win32Exception(Marshal.GetLastWin32Error());

        try
        {
            bool usesLiveBackdrop = engine is GlassEngine.CompositionLive or GlassEngine.CompositionHybrid;
            if (usesLiveBackdrop)
            {
                int enabled = 1;
                GlassCompositionInterop.Check(DwmSetWindowAttribute(host, UseHostBackdrop, ref enabled, sizeof(int)), "Enable host backdrop");
            }
            (target, root) = GlassCompositionInterop.Attach(host,
                usesLiveBackdrop ? GlassEngine.CompositionLive : engine);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Update(int radiusInPixels, float opacity)
    {
        if (root == null || !IsWindowVisible(frame) || IsIconic(frame) || opacity <= 0 ||
            !GetWindowRect(frame, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            Hide();
            return;
        }

        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width != previousWidth || height != previousHeight || radiusInPixels != previousRadius)
        {
            GlassCompositionInterop.SetSize(root, width, height);
            int diameter = Math.Min(radiusInPixels * 2, Math.Min(width, height));
            nint region = diameter > 0 ? CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter) : 0;
            if (SetWindowRgn(host, region, false) == 0 && region != 0) DeleteObject(region);
            previousWidth = width;
            previousHeight = height;
            previousRadius = radiusInPixels;
        }
        if (opacity != previousOpacity)
        {
            GlassCompositionInterop.SetOpacity(root, opacity);
            previousOpacity = opacity;
        }

        bool topmost = (GetWindowLong(frame, ExStyle) & ExTopmost) != 0;
        if (GetWindow(frame, 2) == host && IsWindowVisible(host) && GetWindowRect(host, out var hostRect) &&
            hostRect.Equals(rect))
            return;
        if (topmost != ((GetWindowLong(host, ExStyle) & ExTopmost) != 0))
            SetWindowPos(host, topmost ? new nint(-1) : new nint(-2), 0, 0, 0, 0, NoMove | NoSize | NoActivate | NoOwnerZOrder);
        if (!SetWindowPos(host, frame, rect.Left, rect.Top, width, height, NoActivate | NoOwnerZOrder | Show))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    internal void Hide()
    {
        if (host != 0) ShowWindow(host, 0);
    }

    public void Dispose()
    {
        Hide();
        if (target != null)
        {
            try { GlassCompositionInterop.SetRoot(target, null); }
            catch (COMException) { }
            target.Dispose();
            target = null;
        }
        root?.Dispose();
        root = null;
        if (host == 0) return;
        DestroyWindow(host);
        host = 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(int exStyle, string className, string title, int style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int enabled, int size);
}
