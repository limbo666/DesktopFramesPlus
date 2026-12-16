using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Desktop_Frames.Layouts;

namespace Desktop_Frames;

/// <summary>Paints the exterior shadow on an input-transparent window behind the glass.</summary>
internal sealed class GlassOutlineShadow : IDisposable
{
    private const int Spread = 18;
    private const int Drop = 5;
    private const int ExStyle = -20;
    private const int ExTopmost = 8;
    private const int NextWindow = 2;
    private const uint NoActivate = 0x0010;
    private const uint NoOwnerZOrder = 0x0200;
    private const uint ShowWindowFlag = 0x0040;
    private const uint KeepGeometry = 0x0001 | 0x0002;
    private static readonly Brush[] Bands = CreateBands();
    private readonly HwndSource surface;
    private readonly DrawingVisual visual = new();
    private (int Width, int Height, int PadX, int PadY, int DropY, int Radius, Matrix ToDip) previousShape;

    internal GlassOutlineShadow()
    {
        var parameters = new HwndSourceParameters("Desktop Frames glass shadow", 1, 1)
        {
            WindowStyle = unchecked((int)0x88000000), // WS_POPUP | WS_DISABLED
            ExtendedWindowStyle = 0x08000000 | 0x00000080 | 0x00000020, // NOACTIVATE | TOOLWINDOW | TRANSPARENT
            UsesPerPixelOpacity = true,
            TreatAsInputRoot = false
        };
        surface = new HwndSource(parameters);
        try
        {
            surface.CompositionTarget.BackgroundColor = Colors.Transparent;
            surface.RootVisual = visual;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    internal void Update(nint frame, nint behind, DpiScale dpi, double corner, double opacity)
    {
        if (opacity <= 0 || !IsWindowVisible(frame) || IsIconic(frame) ||
            !LayoutDisplays.GetWindowRect(frame, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            Hide();
            return;
        }

        int padX = (int)Math.Ceiling(Spread * dpi.DpiScaleX);
        int padY = (int)Math.Ceiling(Spread * dpi.DpiScaleY);
        int dropY = (int)Math.Round(Drop * dpi.DpiScaleY);
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        int left = rect.Left - padX, top = rect.Top - padY;
        int outerWidth = width + 2 * padX, outerHeight = height + 2 * padY + dropY;
        nint handle = surface.Handle;
        bool topmost = (GetWindowLong(frame, ExStyle) & ExTopmost) != 0;
        if (topmost != ((GetWindowLong(handle, ExStyle) & ExTopmost) != 0))
            LayoutDisplays.SetWindowPos(handle, topmost ? new nint(-1) : new nint(-2), 0, 0, 0, 0,
                NoActivate | NoOwnerZOrder | KeepGeometry);
        if (GetWindow(behind, NextWindow) != handle || !IsWindowVisible(handle) ||
            !LayoutDisplays.GetWindowRect(handle, out var position) || position.Left != left || position.Top != top ||
            position.Right != left + outerWidth || position.Bottom != top + outerHeight)
        {
            if (!LayoutDisplays.SetWindowPos(handle, behind, left, top, outerWidth, outerHeight,
                NoActivate | NoOwnerZOrder | ShowWindowFlag))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var toDip = surface.CompositionTarget.TransformFromDevice;
        int radius = (int)Math.Round(corner * dpi.DpiScaleX);
        var shape = (width, height, padX, padY, dropY, radius, toDip);
        if (shape != previousShape)
        {
            Draw(width, height, padX, padY, dropY, radius, toDip);
            previousShape = shape;
        }
        visual.Opacity = opacity;
    }

    private void Draw(int width, int height, int padX, int padY, int dropY, int radius, Matrix toDip)
    {
        using var context = visual.RenderOpen();
        var panel = new Rect(padX * toDip.M11, padY * toDip.M22, width * toDip.M11, height * toDip.M22);
        double corner = Math.Min(radius * toDip.M11, Math.Min(panel.Width, panel.Height) / 2);
        var area = new RectangleGeometry(new Rect(0, 0, (width + 2 * padX) * toDip.M11,
            (height + 2 * padY + dropY) * toDip.M22));
        context.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, area, new RectangleGeometry(panel, corner, corner)));
        panel.Offset(0, dropY * toDip.M22);
        for (int i = 0; i < Bands.Length; i++)
        {
            double distance = Spread * (Bands.Length - i) / Bands.Length;
            var band = panel;
            band.Inflate(distance, distance);
            context.DrawRoundedRectangle(Bands[i], null, band, corner + distance, corner + distance);
        }
        context.Pop();
    }

    private static Brush[] CreateBands()
    {
        var alpha = new byte[] { 1, 2, 4, 6, 9, 15, 23, 33, 42, 48 };
        var brushes = new Brush[alpha.Length];
        for (int i = 0; i < brushes.Length; i++)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha[i], 4, 10, 20));
            brush.Freeze();
            brushes[i] = brush;
        }
        return brushes;
    }

    internal void Hide() => ShowWindow(surface.Handle, 0);

    public void Dispose() => surface.Dispose();

    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
}
