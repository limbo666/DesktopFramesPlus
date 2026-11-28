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
        private const double GuideDistance = 9;
        private const double SnapDistance = 4;
        private const double NearbyGap = 160;

        private readonly NonActivatingWindow frame;
        private readonly List<(NonActivatingWindow Window, LayoutDisplays.NativeRect Bounds)> neighbors = new();
        private GuideLine vertical;
        private GuideLine horizontal;
        private int? snappedX;
        private int? snappedY;
        private FrameResizeEdges lastEdges;

        private readonly record struct EdgeMatch(int Coordinate, int Start, int End, int Distance, int Gap);

        internal ResizeAlignmentGuides(NonActivatingWindow frame)
        {
            this.frame = frame;
            var unavailable = new HashSet<string> { frame.Tag?.ToString() };
            // A docked descendant follows this frame during resizing.
            bool added;
            do
            {
                added = false;
                foreach (var pair in FrameDataManager.DockingMap)
                {
                    if (pair.Value?.Any(unavailable.Contains) == true)
                        added |= unavailable.Add(pair.Key);
                }
            } while (added);

            foreach (var other in Application.Current.Windows.OfType<NonActivatingWindow>())
            {
                if (ReferenceEquals(other, frame) || !other.IsVisible || other.Opacity <= 0 ||
                    unavailable.Contains(other.Tag?.ToString())) continue;
                var handle = new WindowInteropHelper(other).Handle;
                if (handle != IntPtr.Zero && LayoutDisplays.GetWindowRect(handle, out var bounds))
                    neighbors.Add((other, bounds));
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

            EdgeMatch? x = (edges & (FrameResizeEdges.Left | FrameResizeEdges.Right)) != 0
                ? Closest(left ? bounds.Left : bounds.Right, bounds.Top, bounds.Bottom, horizontalAxis: true, dpi)
                : null;
            EdgeMatch? y = (edges & (FrameResizeEdges.Top | FrameResizeEdges.Bottom)) != 0
                ? Closest(top ? bounds.Top : bounds.Bottom, bounds.Left, bounds.Right, horizontalAxis: false, dpi)
                : null;

            if (SettingsManager.IsSnapEnabled && (x.HasValue || y.HasValue))
            {
                var handle = new WindowInteropHelper(frame).Handle;
                var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                if (x is EdgeMatch nearX && nearX.Distance <= SnapDistance * dpi.DpiScaleX)
                {
                    int width = left ? bounds.Right - nearX.Coordinate : nearX.Coordinate - bounds.Left;
                    if (Fits(width, dpi.DpiScaleX, frame.MinWidth, frame.MaxWidth, workArea.Width))
                    {
                        if (left) bounds.Left = nearX.Coordinate;
                        else bounds.Right = nearX.Coordinate;
                        snappedX = nearX.Coordinate;
                    }
                }
                if (y is EdgeMatch nearY && nearY.Distance <= SnapDistance * dpi.DpiScaleY)
                {
                    int height = top ? bounds.Bottom - nearY.Coordinate : nearY.Coordinate - bounds.Top;
                    if (Fits(height, dpi.DpiScaleY, frame.MinHeight, frame.MaxHeight, workArea.Height))
                    {
                        if (top) bounds.Top = nearY.Coordinate;
                        else bounds.Bottom = nearY.Coordinate;
                        snappedY = nearY.Coordinate;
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

        private EdgeMatch? Closest(int moving, int start, int end, bool horizontalAxis, DpiScale dpi)
        {
            double alongScale = horizontalAxis ? dpi.DpiScaleX : dpi.DpiScaleY;
            double acrossScale = horizontalAxis ? dpi.DpiScaleY : dpi.DpiScaleX;
            EdgeMatch? best = null;

            foreach (var (other, rect) in neighbors)
            {
                if (!other.IsVisible || other.Opacity <= 0) continue;
                int from = horizontalAxis ? rect.Top : rect.Left;
                int to = horizontalAxis ? rect.Bottom : rect.Right;
                int gap = Math.Max(0, Math.Max(start - to, from - end));
                if (gap > NearbyGap * acrossScale) continue;

                Consider(horizontalAxis ? rect.Left : rect.Top);
                Consider(horizontalAxis ? rect.Right : rect.Bottom);

                void Consider(int coordinate)
                {
                    int distance = Math.Abs(moving - coordinate);
                    if (distance > GuideDistance * alongScale) return;
                    if (best is EdgeMatch previous && (distance > previous.Distance ||
                        (distance == previous.Distance && gap >= previous.Gap))) return;
                    best = new EdgeMatch(coordinate, from, to, distance, gap);
                }
            }
            return best;
        }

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

