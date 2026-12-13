using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Desktop_Frames.Layouts;

namespace Desktop_Frames
{
    internal sealed class ResizeAlignmentGuides : IDisposable
    {
        private const double GuideDistance = 12;
        private const double SnapDistance = 4;
        private const double GuideGap = 240;
        private const double SnapGap = 160;

        private readonly NonActivatingWindow frame;
        private readonly List<(NonActivatingWindow Window, IntPtr Handle, bool FollowsVertically)> neighbors = new();
        private readonly List<(LayoutDisplays.NativeRect Bounds, bool FollowsVertically)> visibleNeighbors = new();
        private GuideLine vertical;
        private GuideLine horizontal;
        private int? snappedX;
        private int? snappedY;
        private FrameResizeEdges lastEdges;

        private readonly record struct EdgeMatch(int Coordinate, int Start, int End, int Distance, int Gap);

        internal ResizeAlignmentGuides(NonActivatingWindow frame)
        {
            this.frame = frame;
            var stack = new HashSet<string> { frame.Tag?.ToString() };
            // Docking recomputes descendant Y positions. Their X coordinates and widths remain independent.
            bool added;
            do
            {
                added = false;
                foreach (var pair in FrameDataManager.DockingMap)
                {
                    if (pair.Value?.Any(stack.Contains) == true)
                        added |= stack.Add(pair.Key);
                }
            } while (added);

            foreach (var other in Application.Current.Windows.OfType<NonActivatingWindow>())
            {
                if (ReferenceEquals(other, frame)) continue;
                var handle = new WindowInteropHelper(other).Handle;
                if (handle != IntPtr.Zero)
                    neighbors.Add((other, handle, stack.Contains(other.Tag?.ToString())));
            }
        }

        internal bool Update(IntPtr rectPointer, FrameResizeEdges edges)
        {
            if (rectPointer == IntPtr.Zero) return false;
            var bounds = Marshal.PtrToStructure<LayoutDisplays.NativeRect>(rectPointer);
            var dpi = VisualTreeHelper.GetDpi(frame);
            lastEdges = edges;
            snappedX = snappedY = null;
            bool left = (edges & FrameResizeEdges.Left) != 0;
            bool top = (edges & FrameResizeEdges.Top) != 0;
            bool snapping = SettingsManager.IsSnapEnabled;

            visibleNeighbors.Clear();
            foreach (var (other, handle, followsVertically) in neighbors)
            {
                if (other.IsVisible && other.Opacity > 0 && other.WindowState != WindowState.Minimized &&
                    LayoutDisplays.GetWindowRect(handle, out var current))
                    visibleNeighbors.Add((current, followsVertically));
            }

            var (x, snapX) = (edges & (FrameResizeEdges.Left | FrameResizeEdges.Right)) != 0
                ? FindMatches(left ? bounds.Left : bounds.Right, bounds.Top, bounds.Bottom, horizontalAxis: true, dpi, snapping)
                : default;
            var (y, snapY) = (edges & (FrameResizeEdges.Top | FrameResizeEdges.Bottom)) != 0
                ? FindMatches(top ? bounds.Top : bounds.Bottom, bounds.Left, bounds.Right, horizontalAxis: false, dpi, snapping)
                : default;

            if (snapX.HasValue || snapY.HasValue)
            {
                var handle = new WindowInteropHelper(frame).Handle;
                var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                if (snapX is EdgeMatch nearX)
                {
                    int width = left ? bounds.Right - nearX.Coordinate : nearX.Coordinate - bounds.Left;
                    if (Fits(width, dpi.DpiScaleX, frame.MinWidth, frame.MaxWidth, workArea.Width))
                    {
                        if (left) bounds.Left = nearX.Coordinate;
                        else bounds.Right = nearX.Coordinate;
                        snappedX = nearX.Coordinate;
                        x = nearX;
                    }
                }
                if (snapY is EdgeMatch nearY)
                {
                    int height = top ? bounds.Bottom - nearY.Coordinate : nearY.Coordinate - bounds.Top;
                    if (Fits(height, dpi.DpiScaleY, frame.MinHeight, frame.MaxHeight, workArea.Height))
                    {
                        if (top) bounds.Top = nearY.Coordinate;
                        else bounds.Bottom = nearY.Coordinate;
                        snappedY = nearY.Coordinate;
                        y = nearY;
                    }
                }
            }

            if (x is EdgeMatch lineX)
            {
                int thickness = Math.Max(1, (int)Math.Round(dpi.DpiScaleX));
                (vertical ??= new GuideLine()).ShowAt(lineX.Coordinate, Math.Min(lineX.Start, bounds.Top), thickness,
                    Math.Max(lineX.End, bounds.Bottom) - Math.Min(lineX.Start, bounds.Top));
            }
            else vertical?.Hide();

            if (y is EdgeMatch lineY)
            {
                int thickness = Math.Max(1, (int)Math.Round(dpi.DpiScaleY));
                (horizontal ??= new GuideLine()).ShowAt(Math.Min(lineY.Start, bounds.Left), lineY.Coordinate,
                    Math.Max(lineY.End, bounds.Right) - Math.Min(lineY.Start, bounds.Left), thickness);
            }
            else horizontal?.Hide();

            if (!snappedX.HasValue && !snappedY.HasValue) return false;
            Marshal.StructureToPtr(bounds, rectPointer, false);
            return true;
        }

        internal FrameResizeEdges GetSnappedEdges(LayoutDisplays.NativeRect current)
        {
            var result = FrameResizeEdges.None;
            if ((lastEdges & FrameResizeEdges.Left) != 0 && snappedX == current.Left) result |= FrameResizeEdges.Left;
            if ((lastEdges & FrameResizeEdges.Right) != 0 && snappedX == current.Right) result |= FrameResizeEdges.Right;
            if ((lastEdges & FrameResizeEdges.Top) != 0 && snappedY == current.Top) result |= FrameResizeEdges.Top;
            if ((lastEdges & FrameResizeEdges.Bottom) != 0 && snappedY == current.Bottom) result |= FrameResizeEdges.Bottom;
            return result;
        }

        private (EdgeMatch? Guide, EdgeMatch? Snap) FindMatches(int moving, int start, int end,
            bool horizontalAxis, DpiScale dpi, bool snapping)
        {
            double alongScale = horizontalAxis ? dpi.DpiScaleX : dpi.DpiScaleY;
            double acrossScale = horizontalAxis ? dpi.DpiScaleY : dpi.DpiScaleX;
            EdgeMatch? guide = null;
            EdgeMatch? snap = null;

            foreach (var (rect, followsVertically) in visibleNeighbors)
            {
                if (!horizontalAxis && followsVertically) continue;
                int from = horizontalAxis ? rect.Top : rect.Left;
                int to = horizontalAxis ? rect.Bottom : rect.Right;
                int gap = Math.Max(0, Math.Max(start - to, from - end));
                if (gap > GuideGap * acrossScale) continue;

                Consider(horizontalAxis ? rect.Left : rect.Top);
                Consider(horizontalAxis ? rect.Right : rect.Bottom);

                void Consider(int coordinate)
                {
                    int distance = Math.Abs(moving - coordinate);
                    if (distance > GuideDistance * alongScale) return;
                    var candidate = new EdgeMatch(coordinate, from, to, distance, gap);
                    if (IsCloser(candidate, guide)) guide = candidate;
                    if (snapping && gap <= SnapGap * acrossScale && distance <= SnapDistance * alongScale &&
                        IsCloser(candidate, snap)) snap = candidate;
                }
            }
            return (guide, snap);
        }

        private static bool IsCloser(EdgeMatch candidate, EdgeMatch? previous) =>
            previous is not EdgeMatch match || candidate.Distance < match.Distance ||
            (candidate.Distance == match.Distance && candidate.Gap < match.Gap);

        private static bool Fits(int pixels, double scale, double minimum, double maximum, int workArea)
        {
            return pixels >= Math.Max(1, Math.Ceiling(minimum * scale)) &&
                   pixels <= Math.Min(maximum * scale, Math.Floor(workArea * 0.90));
        }

        public void Dispose()
        {
            vertical?.Close();
            horizontal?.Close();
        }

        private sealed class GuideLine : Window
        {
            private IntPtr handle;
            private (int X, int Y, int Width, int Height) lastBounds;

            internal GuideLine()
            {
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = true;
                Background = new SolidColorBrush(Color.FromArgb(195, 84, 218, 255));
                ShowActivated = false;
                ShowInTaskbar = false;
                Focusable = false;
                IsHitTestVisible = false;
                Topmost = true;
                Width = Height = 1;
                Left = Top = -10000;
                SourceInitialized += (_, _) =>
                {
                    handle = new WindowInteropHelper(this).Handle;
                    const int exStyle = -20;
                    const int clickThroughNoActivate = 0x20 | 0x80 | 0x08000000;
                    SetWindowLong(handle, exStyle, GetWindowLong(handle, exStyle) | clickThroughNoActivate);
                };
            }

            internal void ShowAt(int x, int y, int width, int height)
            {
                var bounds = (x, y, width, height);
                if (!IsVisible)
                {
                    Show();
                    lastBounds = default;
                }
                if (bounds == lastBounds) return;
                const uint keepZOrderAndFocus = 0x0004 | 0x0010;
                if (LayoutDisplays.SetWindowPos(handle, IntPtr.Zero, x, y, width, height, keepZOrderAndFocus))
                    lastBounds = bounds;
            }

            [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
            [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
        }
    }
}

