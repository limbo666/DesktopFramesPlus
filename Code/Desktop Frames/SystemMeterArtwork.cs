using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed class SystemMeterArtwork
{
    private const int HistoryLength = 60 / SystemMeterSampler.RefreshIntervalSeconds;
    private readonly StackPanel tile;
    private readonly FrameIconImage image;
    private readonly object frame;
    private readonly string label;
    private readonly SystemMeterStyle style;
    private readonly Queue<double> history = new(HistoryLength);
    private ScrollViewer? scroll;
    private SystemMeterReading? reading;
    private bool visible;

    internal Dispatcher Dispatcher => tile.Dispatcher;
    internal SystemMeterKey Key { get; }

    private SystemMeterArtwork(StackPanel tile, FrameIconImage image, object frame, string label, SystemMeterKey key, SystemMeterStyle style)
    {
        this.tile = tile;
        this.image = image;
        this.frame = frame;
        this.label = label;
        Key = key;
        this.style = SystemMeterSampler.ResolveStyle(key.Kind, style);
        image.RefreshBuiltInArtwork = Refresh;
        tile.Loaded += Loaded;
        tile.Unloaded += Unloaded;
        tile.IsVisibleChanged += (_, _) => UpdateVisibility();
        tile.SizeChanged += (_, _) => UpdateVisibility();
    }

    internal static void Attach(StackPanel tile, FrameIconImage image, object frame, string label, SystemMeterKey key, SystemMeterStyle style) =>
        _ = new SystemMeterArtwork(tile, image, frame, label, key, style);

    private void Loaded(object sender, RoutedEventArgs e)
    {
        if (tile.Parent is DataFrameIconPanel panel && panel.ScrollOwner is { } viewer)
        {
            scroll = viewer;
            scroll.ScrollChanged += Scrolled;
        }
        UpdateVisibility();
    }

    private void Unloaded(object sender, RoutedEventArgs e)
    {
        if (scroll != null) scroll.ScrollChanged -= Scrolled;
        scroll = null;
        SetVisible(false);
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e) => UpdateVisibility();

    private void UpdateVisibility() => SetVisible(tile.IsLoaded && tile.IsVisible &&
        (tile.Parent is not DataFrameIconPanel panel || panel.IsTileInViewport(tile)));

    private void SetVisible(bool value)
    {
        if (visible == value) return;
        visible = value;
        if (!visible)
        {
            history.Clear();
            reading = null;
        }
        else Refresh();
        SystemMeterSampler.SetVisible(this, visible);
    }

    internal void Update(SystemMeterReading? next)
    {
        if (style != SystemMeterStyle.Sparkline && reading == next) return;
        reading = next;
        if (style == SystemMeterStyle.Sparkline && next is { } sample)
        {
            if (history.Count == HistoryLength) history.Dequeue();
            history.Enqueue(sample.Value);
        }
        else if (next == null) history.Clear();
        Refresh();
    }

    private void Refresh()
    {
        var theme = Utility.GetFrameThemeColor(Framemanager.ReadFrameSetting(frame, "CustomColor"));
        bool dark = Utility.IsDarkThemeColor(GlassTuning.Style == FrameSurfaceStyle.Classic
            ? theme : FrameSurfaceAppearance.GlassPalette(theme).Bottom);
        bool gray = string.Equals(Framemanager.ReadFrameSetting(frame, "GrayscaleIcons"), "true", StringComparison.OrdinalIgnoreCase);
        double size = double.IsNaN(image.Width) ? 24 : image.Width;
        image.Source = Draw(Key.Kind, size, dark, gray, reading?.Value, history.ToArray(), style);
        string tip = reading is not { } current ? Strings.Get("MeterUnavailable", label)
            : Key.Kind is not (SystemMeterKind.Memory or SystemMeterKind.DiskSpace) ? $"{label} · {ValueText(Key.Kind, current.Value)}"
            : Strings.Get(Key.Kind == SystemMeterKind.Memory ? "MeterMemoryDetails" : "MeterDiskDetails",
                label, GiB(Key.Kind == SystemMeterKind.Memory ? current.Total - Math.Min(current.Total, current.Available) : current.Available),
                GiB(current.Total));
        if (!Equals(tile.ToolTip, tip))
        {
            tile.ToolTip = tip;
            AutomationProperties.SetName(tile, tip);
        }
    }

    private static string GiB(double bytes) => (bytes / 1073741824.0).ToString("0.#", Strings.DisplayCulture);

    private static string ValueText(SystemMeterKind kind, double value)
    {
        if (SystemMeterSampler.IsPercentage(kind)) return $"{value.ToString("0", Strings.DisplayCulture)}%";
        if (!SystemMeterSampler.IsRate(kind)) return $"{GiB(value)} GiB";
        var (factor, unit) = value switch
        {
            >= 1073741824 => (1073741824.0, "GiB"),
            >= 1048576 => (1048576.0, "MiB"),
            >= 1024 => (1024.0, "KiB"),
            _ => (1.0, "B")
        };
        return $"{(value / factor).ToString(value / factor >= 100 ? "0" : "0.#", Strings.DisplayCulture)} {unit}/s";
    }

    internal static DrawingImage Draw(SystemMeterKind kind, double size, bool dark, bool gray, double? value,
        IReadOnlyList<double> points, SystemMeterStyle style)
    {
        var drawing = new DrawingGroup();
        using (DrawingContext dc = drawing.Open())
        {
            var bounds = new Rect(0, 0, size, size);
            dc.DrawRectangle(Brushes.Transparent, null, bounds);
            var plate = new Rect(0.6, 0.6, size - 1.2, size - 1.2);
            Brush ink = dark ? Brushes.White : Brushes.Black;
            Brush accent = gray ? ink : new SolidColorBrush(kind switch
            {
                SystemMeterKind.Cpu => dark ? Color.FromRgb(111, 215, 255) : Color.FromRgb(0, 99, 138),
                SystemMeterKind.Memory => dark ? Color.FromRgb(135, 232, 181) : Color.FromRgb(20, 108, 71),
                SystemMeterKind.Gpu or SystemMeterKind.GpuMemory => dark ? Color.FromRgb(193, 168, 255) : Color.FromRgb(104, 66, 170),
                SystemMeterKind.Download or SystemMeterKind.Upload => dark ? Color.FromRgb(99, 225, 218) : Color.FromRgb(0, 105, 101),
                SystemMeterKind.Battery => dark ? Color.FromRgb(206, 227, 130) : Color.FromRgb(68, 105, 16),
                _ => dark ? Color.FromRgb(255, 210, 130) : Color.FromRgb(149, 77, 11)
            });
            var background = new SolidColorBrush(dark ? Color.FromRgb(24, 32, 41) : Color.FromRgb(247, 249, 252));
            var line = new SolidColorBrush(dark ? Color.FromRgb(79, 95, 110) : Color.FromRgb(186, 198, 208));
            dc.DrawRoundedRectangle(background, new Pen(line, 1), plate, size * 0.17, size * 0.17);

            style = size < 32 || value == null ? SystemMeterStyle.Number : SystemMeterSampler.ResolveStyle(kind, style);
            bool showGraph = style is SystemMeterStyle.Bar or SystemMeterStyle.Sparkline;
            bool ring = style == SystemMeterStyle.Ring;
            string display = value is double number ? ValueText(kind, number) : "—";
            var text = new FormattedText(display,
                Strings.DisplayCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"),
                    FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                Math.Clamp(size * 0.30, 8, 17), ink, 1);
            double maxWidth = size * (ring ? .60 : .86);
            if (text.Width > maxWidth) text.SetFontSize(Math.Clamp(size * 0.30, 8, 17) * maxWidth / text.Width);
            dc.DrawText(text, new Point((size - text.Width) / 2, (showGraph ? size * 0.35 : size / 2) - text.Height / 2));
            if (ring)
            {
                var center = new Point(size / 2, size / 2);
                double radius = size * .37, stroke = Math.Max(1.8, size * .055);
                double amount = Math.Clamp(value!.Value / 100, 0, 1);
                dc.DrawEllipse(null, new Pen(line, stroke), center, radius, radius);
                if (amount >= .999)
                    dc.DrawEllipse(null, new Pen(accent, stroke), center, radius, radius);
                else if (amount > 0)
                {
                    double angle = amount * Math.Tau;
                    var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
                    var arc = new StreamGeometry();
                    using (var path = arc.Open())
                    {
                        path.BeginFigure(new Point(center.X, center.Y - radius), false, false);
                        path.ArcTo(end, new Size(radius, radius), 0, amount > .5, SweepDirection.Clockwise, true, false);
                    }
                    dc.DrawGeometry(null, new Pen(accent, stroke), arc);
                }
            }
            if (showGraph)
            {
                double left = size * 0.16, width = size - 2 * left;
                double bottom = size * 0.82;
                if (style == SystemMeterStyle.Sparkline && points.Count > 1)
                {
                    double scale = SystemMeterSampler.IsPercentage(kind) ? 100 : Math.Max(1, points.Max());
                    var plot = new StreamGeometry();
                    using (var path = plot.Open())
                    {
                        for (int i = 0; i < points.Count; i++)
                        {
                            var point = new Point(left + width * (HistoryLength - points.Count + i) / (HistoryLength - 1),
                                bottom - size * 0.21 * points[i] / scale);
                            if (i == 0) path.BeginFigure(point, false, false);
                            else path.LineTo(point, true, false);
                        }
                    }
                    dc.DrawLine(new Pen(line, 1), new Point(left, bottom), new Point(left + width, bottom));
                    dc.DrawGeometry(null, new Pen(accent, 1.25), plot);
                }
                else if (style == SystemMeterStyle.Bar)
                {
                    var track = new Rect(left, bottom - 3, width, 3);
                    dc.DrawRoundedRectangle(line, null, track, 1.5, 1.5);
                    track.Width *= Math.Clamp(value!.Value / 100.0, 0, 1);
                    if (track.Width > 0) dc.DrawRoundedRectangle(accent, null, track, 1.5, 1.5);
                }
            }
        }
        drawing.Freeze();
        var result = new DrawingImage(drawing);
        result.Freeze();
        return result;
    }
}
