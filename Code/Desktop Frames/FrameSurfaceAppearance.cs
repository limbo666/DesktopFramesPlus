using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Desktop_Frames;

public enum FrameSurfaceStyle
{
    Classic,
    Frosted,
    Crystal
}

internal static class FrameSurfaceAppearance
{
    private static readonly ConditionalWeakTable<Border, RimState> Rims = new();
    private static readonly ConditionalWeakTable<TextBlock, LabelState> Labels = new();
    private static readonly Geometry UnitSurface = MakeUnitSurface();
    private static readonly Brush FrostedRim = Gradient(Colors.White, Color.FromRgb(113, 143, 171), 0.62, 0.29);
    private static readonly Brush CrystalRim = MakeCrystalRim();
    private static readonly Brush FrostedSheen = Sheen(new Point(0.15, 0), 0.87, 0.78, Color.FromArgb(66, 206, 232, 255));
    private static readonly Brush CrystalSheen = Sheen(new Point(0.07, 0), 0.62, 0.36, Color.FromArgb(91, 220, 244, 255));
    private static readonly Brush CrystalLowerReflection = Sheen(new Point(0.93, 1), 0.46, 0.57, Color.FromArgb(78, 114, 211, 255));
    private static readonly Brush CrystalBevel = Gradient(Colors.White, Color.FromRgb(131, 215, 255),
        0.33, 0.15);
    private static readonly Lazy<Brush> Grain = new(CreateGrain);
    internal static event Action? EngineChanged;
    internal static void NotifyEngineChanged() => EngineChanged?.Invoke();

    internal static void RefreshMotionOutline(NonActivatingWindow window)
    {
        if (window.Content is Border border && Rims.TryGetValue(border, out var rim))
            rim.Surface?.RefreshMotionOutline();
    }

    private static GlassSurface? SurfaceFor(NonActivatingWindow window) =>
        window.Content is Border border && Rims.TryGetValue(border, out var state) ? state.Surface : null;

    internal static bool ExpectsNativeBackdrop(NonActivatingWindow window) =>
        SurfaceFor(window)?.ExpectsNativeBackdrop == true;

    internal static void RenderTransitionSnapshot(NonActivatingWindow window, FrameworkElement target, RenderTargetBitmap bitmap)
    {
        if (SurfaceFor(window) is { ExpectsNativeBackdrop: true } surface)
            surface.RenderTransitionSnapshot(bitmap);
        else
            bitmap.Render(target);
    }

    internal static (bool Native, bool WpfFallback) MotionBackdrops(GlassEngine engine)
    {
        bool native = false, fallback = false;
        if (Application.Current == null) return (native, fallback);
        foreach (Window window in Application.Current.Windows)
        {
            if (window is not NonActivatingWindow frame || SurfaceFor(frame) is not { } surface ||
                surface.RequestedEngine != engine) continue;
            native |= surface.ExpectsNativeBackdrop;
            fallback |= surface.Fallback != null;
            if (native && fallback) break;
        }
        return (native, fallback);
    }

    internal static (int Ready, int Fallback, string[] Details) EngineStatus()
    {
        int ready = 0, fallback = 0;
        var details = new HashSet<string>();
        if (Application.Current == null) return (0, 0, []);
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.IsVisible || window.Content is not Border border ||
                !Rims.TryGetValue(border, out var state) || state.Surface == null)
                continue;
            if (state.Surface.IsNative) ready++;
            if (state.Surface.Fallback is { } failure)
            {
                fallback++;
                details.Add(failure);
            }
        }
        return (ready, fallback, [.. details]);
    }

    internal readonly record struct Palette(Color Top, Color Bottom, double Opacity, double Dim, double Reflection)
    {
        internal Color DarkestBackdrop => Blend(Colors.Black, Bottom, Opacity);
        internal Color LightestBackdrop => Blend(
            Blend(Blend(Colors.White, Colors.Black, Dim), Top, Opacity), Colors.White, Reflection * 0.18);
        internal Brush CreateBackground() => Gradient(Top, Bottom, Opacity, Opacity);
    }

    internal static Palette GlassPalette(Color theme)
    {
        theme = GlassTuning.ResolveTint(theme);
        if (theme.A == 0) theme = Utility.GetColorFromName("Gray");
        bool crystal = GlassTuning.Style == FrameSurfaceStyle.Crystal;
        var look = GlassTuning.For(GlassTuning.Style);
        double tint = Math.Clamp(GlassTuning.TintLevel / 100.0, 0, 1);
        // Bring very light colors into the glass palette before mixing them. Color and opacity stay independent.
        int peak = Math.Max(theme.R, Math.Max(theme.G, theme.B));
        if (peak > 158) theme = Blend(Colors.Black, theme, 158.0 / peak);
        Color bottom = Blend(Color.FromRgb(10, 22, 37), theme, tint * look.ColorInfluence / 100.0);
        Color top = Blend(bottom, Color.FromRgb(92, 161, 206), crystal ? 0.10 : 0.21);
        return new Palette(top, bottom, look.BodyTint / 100.0, look.Dim / 100.0, look.Reflection / 100.0);
    }

    internal static bool Apply(NonActivatingWindow window, Border border, Color theme)
    {
        var style = GlassTuning.Style;
        if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            var mode = NonActivatingWindow.GetFrameResizeMode(isLocked: false);
            if (window.ResizeMode != mode) window.ResizeMode = mode;
        }
        if (style == FrameSurfaceStyle.Classic)
        {
            if (Rims.TryGetValue(border, out var previous))
            {
                previous.Surface?.Dispose();
                if (ReferenceEquals(border.BorderBrush, previous.Applied)) border.BorderBrush = previous.Original;
                border.CornerRadius = previous.OriginalCorners;
                Rims.Remove(border);
                RefreshIconLabels(window, false, default);
            }
            window.HeaderAppearance?.SetGlassBackground(null);
            return false;
        }

        bool crystal = style == FrameSurfaceStyle.Crystal;
        var look = GlassTuning.For(style);
        var palette = GlassPalette(theme);
        window.HeaderAppearance?.SetGlassBackground(
            Gradient(Color.FromRgb(16, 29, 45), Colors.Black, look.HeaderShade / 160.0, look.HeaderShade / 100.0),
            look.CornerRadius);

        // The rim uses the existing border thickness. Preserve a customized border and a hidden border.
        var rim = Rims.GetOrCreateValue(border);
        if (rim.Surface == null)
        {
            rim.OriginalCorners = border.CornerRadius;
            rim.Surface = new GlassSurface(window, border);
        }
        rim.Surface.Apply(palette, crystal, look);
        if (!ReferenceEquals(border.BorderBrush, rim.Applied)) rim.Original = border.BorderBrush;
        if (look.HideBorder)
        {
            rim.Applied = Brushes.Transparent;
            border.BorderBrush = rim.Applied;
        }
        else if (rim.Original is SolidColorBrush original && original.Color == Colors.Gray &&
            border.BorderThickness != new Thickness(0))
        {
            rim.Applied = WithOpacity(crystal ? CrystalRim : FrostedRim, look.Rim / 100.0);
            border.BorderBrush = rim.Applied;
        }
        else
        {
            border.BorderBrush = rim.Original;
            rim.Applied = null;
        }
        RefreshIconLabels(window, true, palette.LightestBackdrop);
        return true;
    }

    internal static void SetIconLabel(TextBlock label, Brush original, object frame)
    {
        var state = Labels.GetOrCreateValue(label);
        state.Original = original;
        state.GlassApplied = GlassTuning.Style != FrameSurfaceStyle.Classic;
        label.Foreground = state.GlassApplied
            ? IconInk(original, GlassPalette(Utility.GetFrameThemeColor(
                Framemanager.ReadFrameSetting(frame, "CustomColor"))).LightestBackdrop)
            : original;
    }

    private static void RefreshIconLabels(NonActivatingWindow window, bool glass, Color backdrop)
    {
        var panel = Framemanager.FindFrameIconPanel(window);
        if (panel == null) return;
        foreach (var child in panel.Children)
        {
            if (child is not DataFrameIconTile tile) continue;
            foreach (var element in tile.Children)
            {
                if (element is not TextBlock label || !Labels.TryGetValue(label, out var state)) continue;
                if (glass || state.GlassApplied)
                    label.Foreground = glass ? IconInk(state.Original, backdrop) : state.Original;
                state.GlassApplied = glass;
            }
        }
    }

    private static Brush IconInk(Brush original, Color background)
    {
        if (original is not SolidColorBrush solid || solid.Color.A == 0) return Brushes.White;
        Color preferred = solid.Color;
        if (Contrast(preferred, background) >= 4.5) return original;
        for (int step = 0; step < 10; step++)
        {
            Color candidate = Blend(preferred, Colors.White, step / 10.0);
            if (Contrast(candidate, background) >= 4.5)
            {
                var brush = new SolidColorBrush(candidate);
                brush.Freeze();
                return brush;
            }
        }
        return Brushes.White;
    }

    private static Brush Gradient(Color top, Color bottom, double topAlpha, double bottomAlpha)
    {
        top.A = (byte)Math.Round(topAlpha * 255);
        bottom.A = (byte)Math.Round(bottomAlpha * 255);
        var brush = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    private static Brush WithOpacity(Brush brush, double opacity)
    {
        var copy = brush.Clone();
        copy.Opacity = opacity;
        copy.Freeze();
        return copy;
    }

    private static Brush CreateGrain()
    {
        const int size = 72;
        var noise = new byte[size * size * 4];
        var random = new Random(173);
        for (int i = 0; i < noise.Length; i += 4)
        {
            byte shade = random.Next(2) == 0 ? (byte)0 : (byte)255;
            noise[i] = noise[i + 1] = noise[i + 2] = shade;
            noise[i + 3] = (byte)random.Next(24, 85);
        }
        var texture = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, noise, size * 4);
        texture.Freeze();
        var brush = new ImageBrush(texture) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 0.24, 0.38) };
        brush.Freeze();
        return brush;
    }

    private static Geometry MakeUnitSurface()
    {
        var geometry = new RectangleGeometry(new Rect(0, 0, 1, 1));
        geometry.Freeze();
        return geometry;
    }

    private static Brush MakeCrystalRim()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0.92, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(246, 232, 247, 255), 0),
                new GradientStop(Color.FromArgb(235, 181, 221, 255), 0.18),
                new GradientStop(Color.FromArgb(117, 115, 145, 183), 0.47),
                new GradientStop(Color.FromArgb(205, 156, 207, 246), 0.80),
                new GradientStop(Color.FromArgb(250, 225, 247, 255), 1)
            }
        };
        brush.Freeze();
        return brush;
    }

    private static Brush Sheen(Point center, double radiusX, double radiusY, Color highlight)
    {
        var brush = new RadialGradientBrush
        {
            Center = center, GradientOrigin = center, RadiusX = radiusX, RadiusY = radiusY,
            GradientStops =
            {
                new GradientStop(highlight, 0),
                new GradientStop(Color.FromArgb(0, highlight.R, highlight.G, highlight.B), 1)
            }
        };
        brush.Freeze();
        return brush;
    }

    internal static Color Blend(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount),
        (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    private static double Contrast(Color light, Color dark) => (Luminance(light) + 0.05) / (Luminance(dark) + 0.05);

    private static double Luminance(Color color) => 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB;

    private sealed class RimState
    {
        internal Brush? Original { get; set; }
        internal Brush? Applied { get; set; }
        internal CornerRadius OriginalCorners { get; set; }
        internal GlassSurface? Surface { get; set; }
    }

    private sealed class LabelState
    {
        internal Brush Original { get; set; } = Brushes.White;
        internal bool GlassApplied { get; set; }
    }

    private sealed class GlassSurface : IDisposable
    {
        private readonly NonActivatingWindow window;
        private readonly Border border;
        private readonly ImageBrush wallpaper = new() { Stretch = Stretch.Fill };
        private readonly ImageBrush softerWallpaper = new() { Stretch = Stretch.Fill };
        private DispatcherOperation? pending;
        private int blur;
        private HwndSource? source;
        private GlassCompositionBackdrop? composition;
        private GlassOutlineShadow? shadow;
        private GlassEdgeGlow? glow;
        private double shadowStrength, glowStrength;
        private bool sharpGlow;
        private bool shadowUnavailable;
        private GlassEngine requestedEngine;
        private double backdropOpacity;
        private readonly Geometry? originalClip;
        private static readonly DependencyPropertyDescriptor OpacityPropertyDescriptor =
            DependencyPropertyDescriptor.FromProperty(UIElement.OpacityProperty, typeof(Window));
        internal bool IsNative => composition != null;
        internal GlassEngine RequestedEngine => requestedEngine;
        // A pending native host can become visible as the frame reveals.
        internal bool ExpectsNativeBackdrop => requestedEngine != GlassEngine.Wpf && Fallback == null;
        internal string? Fallback { get; private set; }

        internal GlassSurface(NonActivatingWindow window, Border border)
        {
            this.window = window;
            this.border = border;
            originalClip = border.Clip;
            border.SizeChanged += GeometryChanged;
            window.LocationChanged += GeometryChanged;
            window.DpiChanged += GeometryChanged;
            window.IsVisibleChanged += VisibilityChanged;
            window.Closed += WindowClosed;
            GlassWallpaperBackdrop.Changed += QueueMapping;
        }

        internal void Apply(Palette palette, bool crystal, GlassParameters look)
        {
            blur = look.Blur;
            shadowStrength = look.Shadow / 100.0;
            glowStrength = look.EdgeGlow / 100.0;
            sharpGlow = crystal;
            if (shadowStrength == 0) ClearShadow();
            if (glowStrength == 0)
            {
                glow?.Detach();
                glow = null;
            }
            border.CornerRadius = new CornerRadius(look.CornerRadius);
            RefreshClip();
            backdropOpacity = look.Wallpaper / 100.0;
            var engine = GlassTuning.Engine;
            if (engine != requestedEngine)
            {
                ClearComposition();
                requestedEngine = engine;
                Fallback = null;
            }
            if (ExpectsNativeBackdrop && SystemParameters.ClientAreaAnimation &&
                FramePeek.SelectedEffect() == FrameVisibilityEffect.Origami3D)
                _ = GlassWallpaperBackdrop.Get();
            var backdrop = new DrawingGroup { Opacity = backdropOpacity };
            backdrop.Children.Add(new GeometryDrawing(wallpaper, null, UnitSurface));
            backdrop.Children.Add(new GeometryDrawing(softerWallpaper, null, UnitSurface));
            var layers = new DrawingGroup();
            layers.Children.Add(backdrop);
            double veil = engine == GlassEngine.Wpf ? palette.Dim : Math.Max(palette.Dim, 1.0 / 255);
            layers.Children.Add(new GeometryDrawing(WithOpacity(Brushes.Black, veil), null, UnitSurface));
            layers.Children.Add(new GeometryDrawing(palette.CreateBackground(), null, UnitSurface));
            layers.Children.Add(new GeometryDrawing(WithOpacity(crystal ? CrystalSheen : FrostedSheen, palette.Reflection), null, UnitSurface));
            if (crystal)
            {
                layers.Children.Add(new GeometryDrawing(WithOpacity(CrystalLowerReflection, palette.Reflection), null, UnitSurface));
                var bevel = new RectangleGeometry(new Rect(0.014, 0, 0.972, 0.035), 0.018, 0.017);
                layers.Children.Add(new GeometryDrawing(WithOpacity(CrystalBevel, palette.Reflection), null, bevel));
            }
            if (look.Grain > 0)
                layers.Children.Add(new GeometryDrawing(WithOpacity(Grain.Value, look.Grain / 160.0), null, UnitSurface));
            border.Background = new DrawingBrush(layers);
            QueueMapping();
        }

        private void GeometryChanged(object? sender, EventArgs e)
        {
            if (ReferenceEquals(sender, border)) RefreshClip();
            QueueMapping();
        }

        private void RefreshClip()
        {
            double width = border.ActualWidth, height = border.ActualHeight;
            double radius = Math.Min(border.CornerRadius.TopLeft, Math.Min(width, height) / 2);
            if (width <= 0 || height <= 0 || radius == 0)
            {
                border.Clip = originalClip;
                return;
            }
            var rounded = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
            Geometry clip = originalClip == null ? rounded : new CombinedGeometry(GeometryCombineMode.Intersect, originalClip, rounded);
            if (clip.CanFreeze) clip.Freeze();
            border.Clip = clip;
        }
        private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => QueueMapping();
        private void WindowClosed(object? sender, EventArgs e) => Dispose();

        internal void RefreshMotionOutline()
        {
            if (FrameVisibilityTransition.IsMotionActive(window))
            {
                // The adorner and the native shadow do not share the frame content's transform.
                if (glow != null) glow.Visibility = Visibility.Hidden;
                shadow?.Hide();
            }
            if (FrameVisibilityTransition.HasSnapshot(window)) composition?.Hide();
            QueueMapping();
        }

        private void QueueMapping()
        {
            if (!window.IsVisible)
            {
                composition?.Hide();
                shadow?.Hide();
                return;
            }
            if (FrameVisibilityTransition.HasSnapshot(window) ||
                pending?.Status == DispatcherOperationStatus.Pending || window.Dispatcher.HasShutdownStarted) return;
            pending = window.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(UpdateMapping));
        }

        private void UpdateMapping()
        {
            pending = null;
            if (FrameVisibilityTransition.HasSnapshot(window) || !window.IsVisible ||
                PresentationSource.FromVisual(border) is not HwndSource windowSource ||
                border.ActualWidth <= 0 || border.ActualHeight <= 0) return;

            bool showOutline = !FrameVisibilityTransition.IsMotionActive(window);
            if (showOutline && glowStrength > 0)
            {
                glow ??= GlassEdgeGlow.Attach(border);
                if (glow != null)
                {
                    glow.Update(glowStrength, sharpGlow);
                    glow.Visibility = Visibility.Visible;
                }
            }
            if ((showOutline && shadowStrength > 0) || (requestedEngine != GlassEngine.Wpf && Fallback == null))
                WatchSource(windowSource);
            else
                UnwatchSource();

            var dpi = VisualTreeHelper.GetDpi(border);
            bool useCachedWallpaper = true;
            if (requestedEngine != GlassEngine.Wpf && Fallback == null)
            {
                try
                {
                    if (composition == null)
                    {
                        composition = new GlassCompositionBackdrop(windowSource, requestedEngine);
                        NotifyEngineChanged();
                    }
                    bool hybrid = requestedEngine == GlassEngine.CompositionHybrid;
                    composition.Update((int)Math.Round(border.CornerRadius.TopLeft * dpi.DpiScaleX),
                        (float)((hybrid ? 1 : backdropOpacity) * window.Opacity));
                    useCachedWallpaper = hybrid;
                }
                catch (Exception ex) when (ex is ExternalException or PlatformNotSupportedException or EntryPointNotFoundException
                    or DllNotFoundException or InvalidOperationException)
                {
                    ClearComposition();
                    Fallback = $"{ex.Message} (0x{ex.HResult:X8})";
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Composition glass fallback: {Fallback}");
                    NotifyEngineChanged();
                }
            }

            if (showOutline) UpdateShadow(windowSource.Handle, dpi);
            if (!useCachedWallpaper)
            {
                wallpaper.ImageSource = softerWallpaper.ImageSource = null;
                return;
            }

            MapWallpaper();
        }

        internal void RenderTransitionSnapshot(RenderTargetBitmap bitmap)
        {
            var oldWallpaper = wallpaper.ImageSource;
            var oldSofterWallpaper = softerWallpaper.ImageSource;
            var oldViewbox = wallpaper.Viewbox;
            double oldSofterOpacity = softerWallpaper.Opacity;
            try
            {
                MapWallpaper();
                if (wallpaper.ImageSource == null)
                {
                    // A plain desktop or a wallpaper that is still loading still needs a backdrop in the texture.
                    wallpaper.Viewbox = new Rect(0, 0, 1, 1);
                    wallpaper.ImageSource = new DrawingImage(new GeometryDrawing(SystemColors.DesktopBrush, null, UnitSurface));
                }
                bitmap.Render(border);
            }
            finally
            {
                wallpaper.ImageSource = oldWallpaper;
                softerWallpaper.ImageSource = oldSofterWallpaper;
                wallpaper.Viewbox = softerWallpaper.Viewbox = oldViewbox;
                softerWallpaper.Opacity = oldSofterOpacity;
            }
        }

        private void MapWallpaper()
        {
            var snapshot = GlassWallpaperBackdrop.Get();
            if (snapshot == null)
            {
                wallpaper.ImageSource = null;
                softerWallpaper.ImageSource = null;
                return;
            }

            Point topLeft = border.PointToScreen(new Point(0, 0));
            Point bottomRight = border.PointToScreen(new Point(border.ActualWidth, border.ActualHeight));
            if (bottomRight.X <= topLeft.X || bottomRight.Y <= topLeft.Y) return;
            var desktop = snapshot.Bounds;
            Rect viewport = new((topLeft.X - desktop.X) / desktop.Width, (topLeft.Y - desktop.Y) / desktop.Height,
                (bottomRight.X - topLeft.X) / desktop.Width, (bottomRight.Y - topLeft.Y) / desktop.Height);
            wallpaper.Viewbox = softerWallpaper.Viewbox = viewport;
            wallpaper.ImageSource = blur < 30 ? snapshot.Clear : snapshot.Crystal;
            softerWallpaper.ImageSource = blur < 30 ? snapshot.Crystal : snapshot.Frosted;
            softerWallpaper.Opacity = blur < 30 ? blur / 30.0 : (blur - 30) / 70.0;
        }

        private nint WatchWindowPosition(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            if (message is 0x0047 or 0x0018 or 0x0005) QueueMapping(); // Window position, visibility, and size.
            return 0;
        }

        private void UpdateShadow(nint frame, DpiScale dpi)
        {
            if (shadowStrength <= 0 || shadowUnavailable) return;
            try
            {
                shadow ??= new GlassOutlineShadow();
                nint backdrop = composition?.VisibleHandle ?? 0;
                shadow.Update(frame, backdrop != 0 ? backdrop : frame, dpi,
                    border.CornerRadius.TopLeft, shadowStrength * window.Opacity);
            }
            catch (Exception ex) when (ex is ExternalException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
            {
                ClearShadow();
                shadowUnavailable = true;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Glass shadow unavailable: {ex.Message}");
            }
        }

        private void WatchSource(HwndSource windowSource)
        {
            if (source == windowSource) return;
            UnwatchSource();
            source = windowSource;
            source.AddHook(WatchWindowPosition);
            OpacityPropertyDescriptor.AddValueChanged(window, GeometryChanged);
        }

        private void UnwatchSource()
        {
            if (source != null)
            {
                if (!source.IsDisposed) source.RemoveHook(WatchWindowPosition);
                source = null;
                OpacityPropertyDescriptor.RemoveValueChanged(window, GeometryChanged);
            }
        }

        private void ClearComposition()
        {
            composition?.Dispose();
            composition = null;
        }

        private void ClearShadow()
        {
            shadow?.Dispose();
            shadow = null;
            shadowUnavailable = false;
        }

        public void Dispose()
        {
            UnwatchSource();
            ClearComposition();
            ClearShadow();
            glow?.Detach();
            glow = null;
            border.Clip = originalClip;
            pending?.Abort();
            pending = null;
            border.SizeChanged -= GeometryChanged;
            window.LocationChanged -= GeometryChanged;
            window.DpiChanged -= GeometryChanged;
            window.IsVisibleChanged -= VisibilityChanged;
            window.Closed -= WindowClosed;
            GlassWallpaperBackdrop.Changed -= QueueMapping;
        }
    }
}
