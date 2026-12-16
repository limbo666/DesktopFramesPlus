using System;
using System.Drawing;
using System.Linq;
using System.Windows;
using Desktop_Frames.Layouts;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        internal static double GetDesktopDpiScale()
        {
            using var graphics = Graphics.FromHwnd(IntPtr.Zero);
            return graphics.DpiX / 96.0;
        }



        private static void AdjustFramePositionToScreen(NonActivatingWindow win)
        {
            // 1. CONTROL CHECK:
            // If Auto-Reposition is OFF ... AND ... we are NOT manually forcing it -> EXIT.
            if (!SettingsManager.AllowAutoReposition && !IsManualRepositioning)
            {
                return;
            }

            // Get the DPI scale factor for the window
            double dpiScale = GetDesktopDpiScale();

            // Determine the screen based on the current position in pixels
            var screen = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)(win.Left * dpiScale), (int)(win.Top * dpiScale)));

            // Get the screen's working area in pixels (excludes taskbars)
            var workingArea = screen.WorkingArea;

            // Convert window position and size from DIUs to pixels
            double winLeftPx = win.Left * dpiScale;
            double winTopPx = win.Top * dpiScale;
            double winWidthPx = win.Width * dpiScale;
            double winHeightPx = win.Height * dpiScale;

            // Calculate new position in pixels
            double newLeftPx = winLeftPx;
            double newTopPx = winTopPx;

            // Ensure the right edge doesn't exceed the working area's right boundary
            if (newLeftPx + winWidthPx > workingArea.Right)
            {
                newLeftPx = workingArea.Right - winWidthPx;
            }
            // Ensure the left edge isn't off-screen to the left
            if (newLeftPx < workingArea.Left)
            {
                newLeftPx = workingArea.Left;
            }

            // Ensure the bottom edge doesn't exceed the working area's bottom boundary
            if (newTopPx + winHeightPx > workingArea.Bottom)
            {
                newTopPx = workingArea.Bottom - winHeightPx;
            }
            // Ensure the top edge isn't off-screen to the top
            if (newTopPx < workingArea.Top)
            {
                newTopPx = workingArea.Top;
            }

            // Convert the adjusted position back to DIUs
            double newLeft = newLeftPx / dpiScale;
            double newTop = newTopPx / dpiScale;

            // Apply the new position if it has changed
            if (newLeft != win.Left || newTop != win.Top)
            {
                win.Left = newLeft;
                win.Top = newTop;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Layouts, $"Adjusted frame '{win.Title}' position to ({newLeft}, {newTop}) to fit within screen bounds.");
                if (!IsManualRepositioning) FrameDataManager.SaveFrameData();
            }
        }




        public static void ForceRepositionallFrames()
        {
            var originalPositions = Application.Current.Windows.OfType<NonActivatingWindow>()
                .Where(window => window.Tag is string id && FrameDataManager.FindFrameById(id) is not null)
                .ToDictionary(window => window, window => new System.Windows.Point(window.Left, window.Top));

            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Layouts, "Manual maintenance: Forcing screen bound check.");

                IsManualRepositioning = true;
                foreach (var frame in originalPositions.Keys)
                {
                    AdjustFramePositionToScreen(frame);
                }

                LayoutManager.SaveScreenRecovery(originalPositions);
            }
            catch (Exception ex)
            {
                foreach (var (window, position) in originalPositions)
                {
                    if (window.Left != position.X) window.Left = position.X;
                    if (window.Top != position.Y) window.Top = position.Y;
                }
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Layouts, $"Force reposition failed: {ex.Message}");
                throw;
            }
            finally
            {
                IsManualRepositioning = false;
            }
        }
    }
}
