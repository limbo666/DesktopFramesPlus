using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Layouts;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace Desktop_Frames;

internal sealed class FrameMoveSession
{
    private const uint MoveOnly = 0x0001 | 0x0004 | 0x0010; // NOSIZE | NOZORDER | NOACTIVATE
    private readonly NonActivatingWindow window;
    private readonly UIElement handle;
    private readonly IntPtr hwnd;
    private readonly PixelPoint startPointer;
    private readonly LayoutDisplays.NativeRect startBounds;
    private readonly DispatcherTimer pointerTimer;
    private readonly int primaryButton;
    private PixelPoint lastPointer;
    private bool hasPointerSample;
    private Screen[] monitors = Array.Empty<Screen>();
    private bool dragging;
    private bool editing;
    private bool finished;
    private List<string>? parents;

    private FrameMoveSession(NonActivatingWindow window, UIElement handle, IntPtr hwnd,
        PixelPoint startPointer, LayoutDisplays.NativeRect startBounds)
    {
        this.window = window;
        this.handle = handle;
        this.hwnd = hwnd;
        this.startPointer = startPointer;
        this.startBounds = startBounds;
        primaryButton = GetSystemMetrics(23) == 0 ? 0x01 : 0x02; // SM_SWAPBUTTON, VK_LBUTTON, VK_RBUTTON
        pointerTimer = new DispatcherTimer(DispatcherPriority.Input, window.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        pointerTimer.Tick += PollPointer;
    }

    internal static bool TryStart(NonActivatingWindow window, UIElement handle)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || Mouse.Captured != null || !GetCursorPos(out var pointer) ||
            !LayoutDisplays.GetWindowRect(hwnd, out var bounds))
            return false;

        var session = new FrameMoveSession(window, handle, hwnd, pointer, bounds);
        Mouse.Capture(handle);
        handle.PreviewMouseMove += session.MouseMoved;
        handle.PreviewMouseLeftButtonUp += session.MouseReleased;
        handle.LostMouseCapture += session.CaptureLost;
        window.IsVisibleChanged += session.VisibilityChanged;
        session.pointerTimer.Start();
        return true;
    }

    private void MouseMoved(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CompleteRelease();
            return;
        }
        Move();
        if (dragging) e.Handled = true;
    }

    private void MouseReleased(object sender, MouseButtonEventArgs e)
    {
        CompleteRelease(samplePointer: true);
        if (dragging) e.Handled = true;
    }

    private void CaptureLost(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Released || GetAsyncKeyState(primaryButton) >= 0)
            CompleteRelease();
        else if (Mouse.Captured is UIElement owner && owner != handle)
            Finish(commit: false);
        // A non-activating frame can lose capture while the button is held.
        // The active drag's pointer timer still tracks movement and release.
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!window.IsVisible) Finish(commit: false);
    }

    private void PollPointer(object? sender, EventArgs e)
    {
        // Frames do not activate on click. Track the held button even if Windows
        // limits a background window's capture when the pointer leaves the frame.
        if (GetAsyncKeyState(primaryButton) < 0)
        {
            Move();
            return;
        }
        CompleteRelease();
    }

    private void CompleteRelease(bool samplePointer = false)
    {
        if (finished) return;
        if (samplePointer && dragging) Move(final: true);
        Finish(commit: true);
    }

    private void Move(bool final = false)
    {
        if (!GetCursorPos(out var pointer) || (!final && hasPointerSample && pointer == lastPointer)) return;
        lastPointer = pointer;
        hasPointerSample = true;
        MoveTo(pointer);
    }

    private void MoveTo(PixelPoint pointer)
    {
        if (!LayoutDisplays.GetWindowRect(hwnd, out var bounds)) return;
        var dpi = VisualTreeHelper.GetDpi(window);
        if (!dragging)
        {
            if (Math.Abs(pointer.X - startPointer.X) < SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX &&
                Math.Abs(pointer.Y - startPointer.Y) < SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY)
                return;

            dragging = true;
            monitors = Screen.AllScreens;
            LayoutManager.BeginEdit(window);
            editing = LayoutManager.IsEditing(window);
        }
        if (editing && !LayoutManager.IsEditing(window))
        {
            Finish(commit: false);
            return;
        }

        int width = bounds.Right - bounds.Left;
        int height = bounds.Bottom - bounds.Top;
        int grabX = RescaleGrab(startPointer.X - startBounds.Left, startBounds.Right - startBounds.Left, width);
        int grabY = RescaleGrab(startPointer.Y - startBounds.Top, startBounds.Bottom - startBounds.Top, height);
        var proposed = new PixelRect(pointer.X - grabX, pointer.Y - grabY, width, height);
        var screen = Screen.FromPoint(pointer);
        var area = screen.WorkingArea;
        int gapX = SettingsManager.IsSnapEnabled ? (int)Math.Round(SettingsManager.ScreenEdgeGap * dpi.DpiScaleX) : 0;
        int gapY = SettingsManager.IsSnapEnabled ? (int)Math.Round(SettingsManager.ScreenEdgeGap * dpi.DpiScaleY) : 0;
        int radiusX = SettingsManager.IsSnapEnabled ? (int)Math.Round(SnapManager.SnapThreshold * dpi.DpiScaleX) : 0;
        int radiusY = SettingsManager.IsSnapEnabled ? (int)Math.Round(SnapManager.SnapThreshold * dpi.DpiScaleY) : 0;

        var (left, right, top, bottom) = AdjacentEdges(screen.Bounds, area, proposed, monitors);
        int? screenX = ScreenEdge(proposed.Left, width, area.Left, area.Right, gapX, radiusX, left, right);
        int? screenY = ScreenEdge(proposed.Top, height, area.Top, area.Bottom, gapY, radiusY, top, bottom);
        proposed.X = screenX ?? proposed.X;
        proposed.Y = screenY ?? proposed.Y;

        parents = null;
        if (editing && SettingsManager.IsSnapEnabled)
            (proposed, parents) = SnapManager.ResolveMove(window, proposed, screenX.HasValue, screenY.HasValue, dpi);
        if ((proposed.X != bounds.Left || proposed.Y != bounds.Top) &&
            !LayoutDisplays.SetWindowPos(hwnd, IntPtr.Zero, proposed.X, proposed.Y, 0, 0, MoveOnly))
        {
            Finish(commit: false);
            return;
        }
        SnapManager.ShowSnapPreview(window, parents?.Count > 0);
    }

    private void Finish(bool commit)
    {
        if (finished) return;
        finished = true;
        pointerTimer.Stop();
        handle.PreviewMouseMove -= MouseMoved;
        handle.PreviewMouseLeftButtonUp -= MouseReleased;
        handle.LostMouseCapture -= CaptureLost;
        window.IsVisibleChanged -= VisibilityChanged;
        if (Mouse.Captured == handle) Mouse.Capture(null);
        if (!dragging) return;

        bool canCommit = editing && LayoutManager.IsEditing(window);
        if (!commit && (!editing || canCommit) && window.IsLoaded)
            LayoutDisplays.SetWindowPos(hwnd, IntPtr.Zero, startBounds.Left, startBounds.Top, 0, 0, MoveOnly);
        if (commit && canCommit && parents?.Count > 0)
            SnapManager.AnimateSnapConfirmation(window);
        else
            SnapManager.ShowSnapPreview(window, false);
        LayoutManager.EndFrameMove(window, commit, parents);
    }

    private static int RescaleGrab(int offset, int originalLength, int currentLength) =>
        originalLength > 0 ? (int)Math.Round((double)offset * currentLength / originalLength) : offset;

    internal static int? ScreenEdge(int start, int span, int near, int far, int gap, int radius,
        bool canCrossNear, bool canCrossFar)
    {
        if (span > far - near)
            return !canCrossNear && start < near ? near : null;

        gap = Math.Min(gap, (far - near - span) / 2);
        int first = near + gap;
        int last = far - gap - span;
        if (!canCrossNear && start < first) return first;
        if (!canCrossFar && start > last) return last;
        int firstDistance = Math.Abs(start - first);
        int lastDistance = Math.Abs(start - last);
        if (firstDistance <= radius && firstDistance <= lastDistance) return first;
        return lastDistance <= radius ? last : null;
    }

    private static (bool Left, bool Right, bool Top, bool Bottom) AdjacentEdges(
        PixelRect monitor, PixelRect area, PixelRect frame, Screen[] monitors)
    {
        bool left = false, right = false, top = false, bottom = false;
        foreach (var screen in monitors)
        {
            var bounds = screen.Bounds;
            if (bounds == monitor) continue;
            if (frame.Top < bounds.Bottom && frame.Bottom > bounds.Top)
            {
                left |= area.Left == monitor.Left && bounds.Right == monitor.Left;
                right |= area.Right == monitor.Right && bounds.Left == monitor.Right;
            }
            if (frame.Left < bounds.Right && frame.Right > bounds.Left)
            {
                top |= area.Top == monitor.Top && bounds.Bottom == monitor.Top;
                bottom |= area.Bottom == monitor.Bottom && bounds.Top == monitor.Bottom;
            }
        }
        return (left, right, top, bottom);
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PixelPoint point);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
