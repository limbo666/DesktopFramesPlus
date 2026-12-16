using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace Desktop_Frames;

/// <summary>Shares a small wallpaper image and two blur levels across all glass frames.</summary>
internal static class GlassWallpaperBackdrop
{
    internal sealed record Snapshot(Rect Bounds, BitmapSource Frosted, BitmapSource Crystal, BitmapSource Clear);

    private static Snapshot? current;
    private static bool subscribed;
    private static bool loading;
    private static bool loaded;
    private static int generation;
    internal static event Action? Changed;
    internal static bool IsLoading => loading;
    internal static bool HasImage => current != null;

    internal static Snapshot? Get()
    {
        if (!subscribed)
        {
            subscribed = true;
            WallpaperColorManager.WallpaperColorChanged += (_, _) => Invalidate();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher is { HasShutdownStarted: false })
                    _ = dispatcher.BeginInvoke(new Action(Invalidate));
            };
        }

        if (!loaded && !loading) Load();
        return current;
    }

    private static void Invalidate()
    {
        generation++;
        loaded = false;
        if (Changed != null && !loading) Load();
    }

    private static async void Load()
    {
        loading = true;
        int requested = generation;
        var dispatcher = Application.Current.Dispatcher;
        var result = await Task.Run(ReadSafely).ConfigureAwait(false);
        if (dispatcher.HasShutdownStarted) return;
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                loading = false;
                if (requested == generation)
                {
                    current = result;
                    loaded = true;
                    Changed?.Invoke();
                }
                else if (Changed != null) Load();
            });
        }
        catch (TaskCanceledException) when (dispatcher.HasShutdownStarted) { }
    }

    private static Snapshot? ReadSafely()
    {
        try { return ReadDesktop(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException
            or ArgumentException or InvalidCastException or InvalidOperationException or NotSupportedException or OutOfMemoryException)
        {
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI,
                $"Wallpaper unavailable for glass frames: {ex.Message}");
            return null;
        }
    }

    private static Snapshot? ReadDesktop()
    {
        var desktop = (IDesktopWallpaper)new DesktopWallpaper();
        try
        {
            if (desktop.GetPosition(out var position) < 0 || position == Position.Tile ||
                desktop.GetMonitorDevicePathCount(out uint count) < 0)
                return null;

            var monitors = new List<(Rect Bounds, string? Path)>();
            for (uint index = 0; index < count; index++)
            {
                if (desktop.GetMonitorDevicePathAt(index, out var id) != 0 ||
                    desktop.GetMonitorRect(id, out var rect) != 0 || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                    continue;
                desktop.GetWallpaper(id, out var path);
                monitors.Add((new Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top), path));
            }
            if (monitors.Count == 0) return null;

            Rect bounds = Rect.Empty;
            foreach (var monitor in monitors) bounds.Union(monitor.Bounds);
            if (position == Position.Span)
            {
                var spanPath = monitors.FirstOrDefault(m => !string.IsNullOrEmpty(m.Path)).Path;
                monitors = [(bounds, spanPath)];
                position = Position.Fill;
            }
            if (monitors.All(m => string.IsNullOrEmpty(m.Path))) return null;

            desktop.GetBackgroundColor(out uint color);
            var solid = Drawing.Color.FromArgb((byte)color, (byte)(color >> 8), (byte)(color >> 16));
            return Render(bounds, monitors, position, solid);
        }
        finally { Marshal.ReleaseComObject(desktop); }
    }

    private static Snapshot? Render(Rect bounds, List<(Rect Bounds, string? Path)> monitors,
        Position position, Drawing.Color solid)
    {
        const int longestSide = 704;
        double scale = longestSide / Math.Max(bounds.Width, bounds.Height);
        int width = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
        using var bitmap = new Drawing.Bitmap(width, height, Imaging.PixelFormat.Format32bppRgb);
        bool anyImage = false;
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        {
            graphics.Clear(solid);
            graphics.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            foreach (var monitor in monitors)
            {
                if (string.IsNullOrEmpty(monitor.Path)) continue;
                try
                {
                    using var file = new FileStream(monitor.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var image = Drawing.Image.FromStream(file);
                    var area = new Drawing.RectangleF((float)((monitor.Bounds.X - bounds.X) * scale),
                        (float)((monitor.Bounds.Y - bounds.Y) * scale), (float)(monitor.Bounds.Width * scale),
                        (float)(monitor.Bounds.Height * scale));
                    var state = graphics.Save();
                    try
                    {
                        graphics.SetClip(area);
                        graphics.DrawImage(image, Placement(area, image.Width, image.Height, position, scale));
                    }
                    finally { graphics.Restore(state); }
                    anyImage = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or ArgumentException)
                {
                    // A missing monitor image can still use the desktop color.
                }
            }
        }
        if (!anyImage) return null;

        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        var data = bitmap.LockBits(new Drawing.Rectangle(0, 0, width, height), Imaging.ImageLockMode.ReadOnly,
            Imaging.PixelFormat.Format32bppRgb);
        try
        {
            for (int y = 0; y < height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * stride, stride);
        }
        finally { bitmap.UnlockBits(data); }

        return new Snapshot(bounds, Blur(pixels, width, height, 9), Blur(pixels, width, height, 3),
            MakeBitmap(pixels, width, height));
    }

    private static Drawing.RectangleF Placement(Drawing.RectangleF area, int width, int height, Position position, double scale)
    {
        if (position == Position.Stretch) return area;
        double ratio = position switch
        {
            Position.Center => scale,
            Position.Fit => Math.Min(area.Width / width, area.Height / height),
            _ => Math.Max(area.Width / width, area.Height / height)
        };
        float w = (float)(width * ratio);
        float h = (float)(height * ratio);
        return new Drawing.RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
    }

    private static BitmapSource Blur(byte[] source, int width, int height, int radius)
    {
        byte[] horizontal = new byte[source.Length];
        byte[] result = new byte[source.Length];
        BlurPass(source, horizontal, width, height, 4, width * 4, radius);
        BlurPass(horizontal, result, height, width, width * 4, 4, radius);
        // A second pass softens the hard edge of the box filter.
        BlurPass(result, horizontal, width, height, 4, width * 4, radius);
        BlurPass(horizontal, result, height, width, width * 4, 4, radius);
        return MakeBitmap(result, width, height);
    }

    private static BitmapSource MakeBitmap(byte[] pixels, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static void BlurPass(byte[] source, byte[] result, int length, int lines, int step, int lineStep, int radius)
    {
        int kernel = 2 * radius + 1;
        for (int line = 0; line < lines; line++)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int start = line * lineStep + channel;
                int sum = 0;
                for (int x = -radius; x <= radius; x++)
                    sum += source[start + Math.Clamp(x, 0, length - 1) * step];
                for (int x = 0; x < length; x++)
                {
                    result[start + x * step] = (byte)(sum / kernel);
                    int entering = Math.Min(x + radius + 1, length - 1);
                    int leaving = Math.Max(x - radius, 0);
                    sum += source[start + entering * step] - source[start + leaving * step];
                }
            }
        }
    }

    private enum Position { Center, Tile, Stretch, Fit, Fill, Span }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorRect
    {
        internal int Left, Top, Right, Bottom;
    }

    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaper { }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRect([MarshalAs(UnmanagedType.LPWStr)] string monitor, out MonitorRect rect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(Position position);
        [PreserveSig] int GetPosition(out Position position);
    }
}
