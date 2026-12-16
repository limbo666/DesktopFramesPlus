using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        // Size feedback during resizing
        private static void ShowSizeFeedback(double width, double height)
        {
            if (_sizeFeedbackWindow == null)
            {
                _sizeFeedbackWindow = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = System.Windows.Media.Brushes.Transparent,
                    Width = 100,
                    Height = 30,
                    ShowInTaskbar = false,
                    Topmost = true
                };

                var label = new Label
                {
                    Content = "",
                    Foreground = System.Windows.Media.Brushes.White,
                    Background = System.Windows.Media.Brushes.Black,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _sizeFeedbackWindow.Content = label;
            }

            var labelContent = (Label)_sizeFeedbackWindow.Content;
            labelContent.Content = $"{Math.Round(width)} x {Math.Round(height)}";

            var mousePos = System.Windows.Forms.Cursor.Position;
            _sizeFeedbackWindow.Left = mousePos.X + 10;
            _sizeFeedbackWindow.Top = mousePos.Y + 10;

            _sizeFeedbackWindow.Show();

            // --- BUG FIX: Unified Debounce Timer ---
            // This guarantees the indicator will ALWAYS disappear 1.5 seconds 
            // after the last call, preventing orphaned windows on screen.
            if (_hideTimer == null)
            {
                _hideTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1500)
                };
                _hideTimer.Tick += (s, e) => HideSizeFeedback();
            }
            _hideTimer.Stop();
            _hideTimer.Start();
        }

        private static void HideSizeFeedback()
        {
            if (_sizeFeedbackWindow != null)
            {
                _sizeFeedbackWindow.Hide();
            }
            if (_hideTimer != null)
            {
                _hideTimer.Stop();
            }
        }

        public static void OnResizingStarted(NonActivatingWindow frame)
        {
            if (SettingsManager.EnableDimensionSnap)
            {
                frame.SizeChanged += UpdateSizeFeedback;
                ShowSizeFeedback(frame.Width, frame.Height);
            }
        }

        internal static void OnResizingEnded(NonActivatingWindow frame, FrameResizeEdges edges, FrameResizeEdges alignedEdges, bool changed)
        {
            frame.SizeChanged -= UpdateSizeFeedback;
            if (!changed || !SettingsManager.EnableDimensionSnap) return;

            var handle = new WindowInteropHelper(frame).Handle;
            if (!Layouts.LayoutDisplays.GetWindowRect(handle, out var bounds)) return;
            var dpi = VisualTreeHelper.GetDpi(frame);
            var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            int width = bounds.Right - bounds.Left;
            int height = bounds.Bottom - bounds.Top;
            int snappedWidth = width;
            int snappedHeight = height;
            if (((edges & ~alignedEdges) & (FrameResizeEdges.Left | FrameResizeEdges.Right)) != 0)
                snappedWidth = SnapResizeLength(width, dpi.DpiScaleX, frame.MinWidth, frame.MaxWidth, workArea.Width);
            if (((edges & ~alignedEdges) & (FrameResizeEdges.Top | FrameResizeEdges.Bottom)) != 0)
                snappedHeight = SnapResizeLength(height, dpi.DpiScaleY, frame.MinHeight, frame.MaxHeight, workArea.Height);

            int x = (edges & FrameResizeEdges.Left) != 0 ? bounds.Right - snappedWidth : bounds.Left;
            int y = (edges & FrameResizeEdges.Top) != 0 ? bounds.Bottom - snappedHeight : bounds.Top;
            if (snappedWidth != width || snappedHeight != height)
            {
                const uint keepZOrderAndFocus = 0x0004 | 0x0010;
                Layouts.LayoutDisplays.SetWindowPos(handle, IntPtr.Zero, x, y, snappedWidth, snappedHeight, keepZOrderAndFocus);
            }

            // The layout manager commits the final window rectangle after the edit settles.
            ShowSizeFeedback(snappedWidth / dpi.DpiScaleX, snappedHeight / dpi.DpiScaleY);
        }

        private static int SnapResizeLength(int pixels, double scale, double minimum, double maximum, int workingAreaPixels)
        {
            int lower = Math.Max(1, (int)Math.Ceiling(minimum * scale));
            int upper = (int)(workingAreaPixels * 0.90);
            if (double.IsFinite(maximum)) upper = Math.Min(upper, (int)Math.Floor(maximum * scale));
            int rounded = (int)Math.Round(Math.Round(pixels / scale / 10.0) * 10 * scale);
            return Math.Clamp(rounded, lower, Math.Max(lower, upper));
        }

        private static void UpdateSizeFeedback(object sender, SizeChangedEventArgs e)
        {
            var frame = sender as NonActivatingWindow;
            if (frame != null)
            {
                // --- BUG FIX: Ignore programmatic animations ---
                // Do not show the resizing indicator if the frame is just rolling up or down
                string frameId = frame.Tag?.ToString();
                if (!string.IsNullOrEmpty(frameId) && _framesInTransition.Contains(frameId)) return;

                ShowSizeFeedback(frame.Width, frame.Height);
            }
        }


    }
}
