using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Desktop_Frames.Plugins;

public partial class PictureSlideshowPlugin
{
    private Image? _visibleImage;
    private string? _visibleFile;
    private string _currentPath = "";
    private List<string> _imagePaths = [];
    private bool _scanRequired;
    private bool _isPaused;
    private bool _disposed;
    private CancellationTokenSource? _loadCancellation;
    private DispatcherTimer? _resizeTimer;
    private (int Width, int Height) _decodedFor;
    private int _transitionVersion;
    private string? _lastLoadError;
    private long _wakeStarted;

    private sealed record ImageLoad(List<string> Paths, string? File, BitmapSource? Bitmap, string? Error,
        double? DecodeMilliseconds = null);

    private bool CanPlay => !_disposed && !_isPaused && _timer != null && _currentPath.Length != 0 &&
        _containerGrid.IsLoaded && _containerGrid.IsVisible;

    public void Pause()
    {
        _isPaused = true;
        _wakeStarted = 0;
        PerformanceAudit.TrackPhoto("Paused");
        SuspendPlayback();
    }

    public void Resume()
    {
        _isPaused = false;
        ReportWakeIfReady();
        StartPlayback();
    }

    internal void MarkWakeStarted()
    {
        if (!PerformanceAudit.IsActive) return;
        _wakeStarted = Stopwatch.GetTimestamp();
        PerformanceAudit.TrackPhoto("WakeStarted");
    }

    private void ReportWakeIfReady()
    {
        if (_wakeStarted == 0 || _visibleImage?.Source is not BitmapSource image) return;
        PerformanceAudit.TrackPhoto("PhotoReady", _wakeStarted, image.PixelWidth, image.PixelHeight);
        _wakeStarted = 0;
    }

    public void Cleanup()
    {
        _disposed = true;
        _visibleImage = null;
        _visibleFile = null;
        _imagePaths = [];
        SuspendPlayback();
    }

    private void SetPicturePath(string path)
    {
        bool differentFolder = !string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase);
        _currentPath = path;
        _scanRequired = true;
        _lastLoadError = null;
        if (differentFolder)
        {
            _visibleImage = null;
            _visibleFile = null;
            _imagePaths = [];
        }
        SuspendPlayback();
        StartPlayback();
    }

    private void SuspendPlayback()
    {
        _timer?.Stop();
        _resizeTimer?.Stop();
        _loadCancellation?.Cancel();
        SettleTransition();
    }

    private void StartPlayback()
    {
        if (!CanPlay || _loadCancellation != null) return;
        if (_scanRequired || _visibleImage?.Source == null)
            RequestNextImage();
        else if (_imagePaths.Count != 1 || _autoRescan)
            _timer?.Start();
    }

    private void RefreshSinglePictureAfterResize()
    {
        if (!CanPlay || _imagePaths.Count != 1 || _visibleImage?.Source == null || _img1.Stretch == Stretch.None)
            return;
        if (_resizeTimer == null)
        {
            _resizeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
            _resizeTimer.Tick += (_, _) =>
            {
                _resizeTimer.Stop();
                if (PictureSize() != _decodedFor)
                    RequestNextImage(refreshCurrent: true);
            };
        }
        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private (int Width, int Height) PictureSize()
    {
        var dpi = VisualTreeHelper.GetDpi(_containerGrid);
        return (DecodeSize(_containerGrid.ActualWidth * dpi.DpiScaleX), DecodeSize(_containerGrid.ActualHeight * dpi.DpiScaleY));
    }

    private async void RequestNextImage(bool refreshCurrent = false)
    {
        if (!CanPlay || _loadCancellation != null) return;
        _timer?.Stop();

        var cancellation = new CancellationTokenSource();
        _loadCancellation = cancellation;
        string path = _currentPath;
        var known = _imagePaths;
        string? visible = refreshCurrent || _visibleImage?.Source == null ? null : _visibleFile;
        bool scan = _scanRequired || _autoRescan || known.Count == 0;
        var stretch = _img1.Stretch;
        var size = PictureSize();
        var dispatcher = _containerGrid.Dispatcher;
        long started = PerformanceAudit.IsActive ? Stopwatch.GetTimestamp() : 0;
        ImageLoad? loaded = null;
        try
        {
            loaded = await Task.Run(() => ReadNext(path, known, visible, scan, stretch, size.Width, size.Height, cancellation.Token),
                cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        try
        {
            await dispatcher.InvokeAsync(() => FinishLoad(loaded, cancellation, size, refreshCurrent, started),
                DispatcherPriority.Background).Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (dispatcher.HasShutdownStarted)
        {
            cancellation.Dispose();
        }
    }

    private void FinishLoad(ImageLoad? loaded, CancellationTokenSource cancellation,
        (int Width, int Height) size, bool refreshCurrent, long started)
    {
        bool cancelled = cancellation.IsCancellationRequested;
        _loadCancellation = null;
        cancellation.Dispose();

        if (!CanPlay) return;
        if (loaded == null || cancelled)
        {
            StartPlayback();
            return;
        }

        _imagePaths = loaded.Paths;
        _scanRequired = false;
        if (loaded.Error != null && loaded.Error != _lastLoadError)
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Widgets, $"Photo Frame could not load an image: {loaded.Error}");
        _lastLoadError = loaded.Error;
        if (loaded.Bitmap != null)
        {
            ShowImage(loaded.Bitmap, animate: !refreshCurrent);
            _visibleFile = loaded.File;
            _decodedFor = size;
            PerformanceAudit.TrackPhoto("Loaded", started, loaded.Bitmap.PixelWidth, loaded.Bitmap.PixelHeight,
                loaded.DecodeMilliseconds);
            ReportWakeIfReady();
        }
        else if (loaded.Error != null) PerformanceAudit.TrackPhoto("LoadFailed", started);

        // A missing folder or a lone unreadable image may recover on a later tick.
        if (_imagePaths.Count != 1 || _autoRescan || _visibleImage?.Source == null)
            _timer?.Start();
    }

    private static int DecodeSize(double pixels) => pixels < 2 ? 512 : (int)Math.Min(Math.Ceiling(pixels), 4096);

    private static ImageLoad ReadNext(string path, List<string> known, string? visible, bool scan,
        Stretch stretch, int width, int height, CancellationToken token)
    {
        var paths = known;
        if (scan)
        {
            try
            {
                if (File.Exists(path) && IsImageFile(path))
                    paths = [path];
                else if (Directory.Exists(path))
                {
                    paths = [];
                    foreach (string file in Directory.EnumerateFiles(path))
                    {
                        token.ThrowIfCancellationRequested();
                        if (IsImageFile(file)) paths.Add(file);
                    }
                }
                else
                    return new ImageLoad([], null, null, "The picture source is unavailable.");
            }
            catch (Exception ex) when (IsReadError(ex))
            {
                return new ImageLoad(known, null, null, ex.Message);
            }
        }

        if (paths.Count == 0) return new ImageLoad(paths, null, null, null);
        int current = paths.FindIndex(file => string.Equals(file, visible, StringComparison.OrdinalIgnoreCase));
        string? error = null;
        for (int step = 1; step <= paths.Count; step++)
        {
            token.ThrowIfCancellationRequested();
            int index = (current + step) % paths.Count;
            if (index == current) break;
            try
            {
                string file = paths[index];
                long started = Stopwatch.GetTimestamp();
                var bitmap = Decode(file, stretch, width, height);
                return new ImageLoad(paths, file, bitmap, null, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            catch (Exception ex) when (IsReadError(ex)) { error = ex.Message; }
        }

        return new ImageLoad(paths, null, null, error);
    }

    private static BitmapSource Decode(string file, Stretch stretch, int width, int height)
    {
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (stretch != Stretch.None)
        {
            var source = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            double xScale = (double)width / source.PixelWidth, yScale = (double)height / source.PixelHeight;
            double fit = stretch == Stretch.Uniform ? Math.Min(xScale, yScale) : Math.Max(xScale, yScale);
            double scale = Math.Min(1, Math.Min(fit, 4096.0 / Math.Max(source.PixelWidth, source.PixelHeight)));
            if (source.PixelWidth >= source.PixelHeight)
                bitmap.DecodePixelWidth = Math.Max(1, (int)Math.Ceiling(source.PixelWidth * scale));
            else
                bitmap.DecodePixelHeight = Math.Max(1, (int)Math.Ceiling(source.PixelHeight * scale));
            stream.Position = 0;
        }
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or InvalidOperationException or FormatException or ExternalException or
        OutOfMemoryException;

    private static bool IsImageFile(string file) =>
        Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp";

    private void SettleTransition()
    {
        _transitionVersion++;
        foreach (var image in new[] { _img1, _img2 })
        {
            if (image == null) continue;
            bool visible = ReferenceEquals(image, _visibleImage);
            image.Opacity = visible ? 1 : 0;
            image.BeginAnimation(UIElement.OpacityProperty, null);
            image.OpacityMask = null;
            image.Effect = null;
            image.RenderTransform = Transform.Identity;
            if (!visible) image.Source = null;
        }
    }

    private void ShowImage(BitmapSource bitmap, bool animate)
    {
        SettleTransition();
        var outgoing = _visibleImage;
        var incoming = ReferenceEquals(outgoing, _img1) ? _img2 : _img1;
        _visibleImage = incoming;
        incoming.Source = bitmap;
        incoming.Opacity = 1;
        Panel.SetZIndex(incoming, 1);
        if (outgoing == null) return;
        Panel.SetZIndex(outgoing, 0);
        if (!animate)
        {
            SettleTransition();
            return;
        }

        var duration = TimeSpan.FromSeconds(0.8);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
        var retire = new DoubleAnimation(1, 0, duration);
        int version = _transitionVersion;
        retire.Completed += (_, _) =>
        {
            if (version == _transitionVersion) SettleTransition();
        };

        switch (_currentTransition)
        {
            case "Blur":
                var blur = new BlurEffect { Radius = 0 };
                outgoing.Effect = blur;
                blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0, 30, duration) { EasingFunction = ease });
                goto case "Fade";
            case "Twist":
                var rotate = new RotateTransform(-2);
                var scale = new ScaleTransform(1.03, 1.03);
                incoming.RenderTransformOrigin = new Point(.5, .5);
                incoming.RenderTransform = new TransformGroup { Children = { scale, rotate } };
                rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-2, 0, duration) { EasingFunction = ease });
                var zoom = new DoubleAnimation(1.03, 1, duration) { EasingFunction = ease };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
                goto case "Fade";
            case "Fade":
                incoming.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
                break;
            case "Wipe":
                var top = new GradientStop(Colors.Black, -.2);
                var bottom = new GradientStop(Colors.Transparent, 0);
                incoming.OpacityMask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), GradientStops = { top, bottom }
                };
                top.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(-.2, 1, duration));
                bottom.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0, 1.2, duration));
                retire.BeginTime = TimeSpan.FromSeconds(.5);
                retire.Duration = TimeSpan.FromSeconds(.3);
                break;
            default:
                SettleTransition();
                return;
        }
        outgoing.BeginAnimation(UIElement.OpacityProperty, retire);
    }
}
