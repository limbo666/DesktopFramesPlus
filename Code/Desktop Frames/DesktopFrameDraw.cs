using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Desktop_Frames;

public enum DesktopDrawModifier { ControlShift, Control, Shift, None }

/// <summary>Observes the optional desktop gesture and shows a click-through preview.</summary>
internal static class DesktopFrameDraw
{
    private const int MinimumWidth = 120;
    private const int MinimumHeight = 72;
    private const int LeftButton = 0x01;
    private const int Escape = 0x1B;
    private static readonly DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(20) };
    private static Mutex? gestureMutex;
    private static Task<bool>? hitTest;
    private static Gesture? active;
    private static bool confirming;

    internal static bool IsActive => active != null || confirming;

    static DesktopFrameDraw() => timer.Tick += (_, _) => Update();

    internal static async void Start(Point screenPoint, bool onIconList)
    {
        if (IsActive || Framemanager.IsDrawModeOpen || OptionsFormManager.IsOptionsOpen ||
            !SettingsManager.EnableDesktopFrameDrawing || FrameDataManager.FrameData == null ||
            hitTest is { IsCompleted: false }) return;

        try
        {
            double scale = Framemanager.GetDesktopDpiScale();
            var monitor = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)screenPoint.X, (int)screenPoint.Y));
            var work = monitor.WorkingArea;
            Rect area = new(work.Left / scale, work.Top / scale, work.Width / scale, work.Height / scale);
            Point start = ToFramePoint(screenPoint, scale);
            if (!area.Contains(start)) return;

            gestureMutex ??= new Mutex(false, @"Local\DesktopFrames.DrawFrame");
            try { if (!gestureMutex.WaitOne(0)) return; }
            catch (AbandonedMutexException) { }

            var gesture = new Gesture(start, area, scale, FrameDataManager.FrameData, Stopwatch.StartNew());
            active = gesture;
            timer.Start();
            if (onIconList)
            {
                hitTest = Task.Run(() => IsDesktopListBackground(screenPoint));
                bool isBackground = await hitTest;
                if (!ReferenceEquals(active, gesture)) return;
                if (!isBackground)
                {
                    Reset();
                    return;
                }
            }
            gesture.Validated = true;
            Update();
        }
        catch (Exception ex)
        {
            Reset();
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameCreation, $"Desktop frame gesture failed: {ex.Message}");
        }
    }

    internal static void Finish(Point screenPoint)
    {
        if (active == null || confirming) return;
        active.End = screenPoint;
        Update();
    }

    private static void Update()
    {
        if (confirming || active is not { } gesture) return;
        if (!SameProfile(gesture) || !SettingsManager.EnableDesktopFrameDrawing ||
            DesktopFrames.DesktopMouseHook.IsKeyDown(Escape) ||
            (!gesture.End.HasValue && gesture.Elapsed.ElapsedMilliseconds > 300 &&
             !DesktopFrames.DesktopMouseHook.IsKeyDown(LeftButton)) ||
            (!gesture.Validated && gesture.Elapsed.ElapsedMilliseconds > 1200))
        {
            Reset();
            return;
        }
        if (!gesture.Validated) return;

        Point screenEnd = gesture.End ?? CoreUtilities.GetCursorPosition();
        Point end = ToFramePoint(screenEnd, gesture.Scale);
        Rect bounds = GetBounds(gesture.Start, end, gesture.Area);
        if (gesture.End.HasValue)
        {
            gesture.Overlay?.Close();
            gesture.Overlay = null;
            timer.Stop();
            confirming = true;
            try
            {
                if (CanCreate(bounds)) Framemanager.PromptForDrawnFrame(bounds, screenEnd, requireGestureEnabled: true);
            }
            finally
            {
                confirming = false;
                Reset();
            }
            return;
        }
        if (CanCreate(bounds) && gesture.Overlay == null)
        {
            gesture.Overlay = new DrawFrameOverlay(gesture.Area);
            gesture.Overlay.Show();
        }
        gesture.Overlay?.ShowPreview(bounds);
    }

    internal static Rect GetBounds(Point start, Point end, Rect area) => Rect.Intersect(new Rect(start, end), area);

    internal static bool CanCreate(Rect bounds) =>
        !bounds.IsEmpty && bounds.Width >= MinimumWidth && bounds.Height >= MinimumHeight;

    private static Point ToFramePoint(Point screen, double scale) => new(screen.X / scale, screen.Y / scale);

    private static bool SameProfile(Gesture gesture) => ReferenceEquals(gesture.Frames, FrameDataManager.FrameData);

    private static void Reset()
    {
        timer.Stop();
        if (active is not { } gesture) return;
        active = null;
        try { gesture.Overlay?.Close(); }
        finally { gestureMutex!.ReleaseMutex(); }
    }

    internal static bool IsDesktopListBackground(Point point)
    {
        try
        {
            var element = AutomationElement.FromPoint(point);
            if (element == null) return false;
            var current = element.Current;
            return current.ControlType == ControlType.List && current.ClassName == "SysListView32";
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
        {
            return false;
        }
    }

    private sealed record Gesture(Point Start, Rect Area, double Scale, object Frames, Stopwatch Elapsed)
    {
        internal Point? End;
        internal bool Validated;
        internal DrawFrameOverlay? Overlay;
    }
}
