using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Desktop_Frames.Layouts;
using PixelRect = System.Drawing.Rectangle;

namespace Desktop_Frames
{
    public static class SnapManager
    {
        internal const double SnapThreshold = 20;

        internal static (PixelRect Bounds, List<string> Parents) ResolveMove(
            NonActivatingWindow window, PixelRect proposed, bool lockX, bool lockY, DpiScale dpi)
        {
            double thresholdX = SnapThreshold * dpi.DpiScaleX;
            double thresholdY = SnapThreshold * dpi.DpiScaleY;
            int gapX = (int)Math.Round(SettingsManager.FrameSnapGap * dpi.DpiScaleX);
            int gapY = (int)Math.Round(SettingsManager.FrameSnapGap * dpi.DpiScaleY);
            int rawTop = proposed.Top;
            int? deltaX = null, deltaY = null;
            var otherFrames = new List<(string Id, PixelRect Bounds)>();
            foreach (var frame in Application.Current.Windows.OfType<NonActivatingWindow>())
            {
                if (frame == window || !frame.IsVisible) continue;
                string id = GetFrameIdFromWindow(frame);
                var handle = new WindowInteropHelper(frame).Handle;
                if (string.IsNullOrEmpty(id) || !LayoutDisplays.GetWindowRect(handle, out var native)) continue;
                var target = PixelRect.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
                otherFrames.Add((id, target));

                if (!lockX)
                {
                    CheckSnap(target.Left - gapX - proposed.Right, thresholdX, ref deltaX);
                    CheckSnap(target.Right + gapX - proposed.Left, thresholdX, ref deltaX);
                    CheckSnap(target.Left - proposed.Left, thresholdX, ref deltaX);
                    CheckSnap(target.Right - proposed.Right, thresholdX, ref deltaX);
                }
                if (!lockY)
                {
                    CheckSnap(target.Top - gapY - proposed.Bottom, thresholdY, ref deltaY);
                    CheckSnap(target.Bottom + gapY - proposed.Top, thresholdY, ref deltaY);
                    CheckSnap(target.Top - proposed.Top, thresholdY, ref deltaY);
                    CheckSnap(target.Bottom - proposed.Bottom, thresholdY, ref deltaY);
                }
            }

            proposed.Offset(deltaX ?? 0, deltaY ?? 0);
            var parents = new List<string>();
            if (!lockY)
            {
                string childId = GetFrameIdFromWindow(window);
                int dockTop = int.MinValue;
                foreach (var (parentId, target) in otherFrames)
                {
                    double overlap = Math.Min(target.Right, proposed.Right) - Math.Max(target.Left, proposed.Left);
                    int parentDockTop = target.Bottom + gapY;
                    if (Math.Abs(parentDockTop - proposed.Top) < thresholdY &&
                        Math.Abs(parentDockTop - rawTop) <= thresholdY &&
                        overlap > Math.Min(target.Width, proposed.Width) * 0.2 &&
                        !IsAncestor(childId, parentId))
                    {
                        parents.Add(parentId);
                        dockTop = Math.Max(dockTop, parentDockTop);
                    }
                }
                if (parents.Count > 0) proposed.Y = dockTop;
            }
            return (proposed, parents);
        }

        private static void CheckSnap(int delta, double threshold, ref int? best)
        {
            if (Math.Abs(delta) <= threshold && (!best.HasValue || Math.Abs(delta) < Math.Abs(best.Value)))
                best = delta;
        }

        private static bool IsAncestor(string ancestor, string id)
        {
            var pending = new Stack<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            pending.Push(id);
            while (pending.TryPop(out var next))
            {
                if (next == ancestor) return true;
                if (visited.Add(next) && FrameDataManager.DockingMap.TryGetValue(next, out var parents) && parents != null)
                    foreach (string parent in parents)
                        pending.Push(parent);
            }
            return false;
        }

        // --- CONSTRAINT-BASED MULTI-PARENT STACK RESOLVER ---
        public static void CascadeStack(string parentId, double deltaY)
        {
            // Find all children that list this parentId in their co-parent list
            var childrenIds = FrameDataManager.DockingMap
                .Where(kvp => kvp.Value != null && kvp.Value.Contains(parentId))
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var childId in childrenIds)
            {
                var win = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>()
                    .FirstOrDefault(w => GetFrameIdFromWindow(w) == childId);

                if (win != null && FrameDataManager.DockingMap.TryGetValue(childId, out List<string> parentIds))
                {
                    // Find all currently active window instances for all co-parents of this child
                    var activeParents = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>()
                        .Where(w => parentIds.Contains(GetFrameIdFromWindow(w)))
                        .ToList();

                    if (activeParents.Count > 0)
                    {
                        // The golden geometric rule: Anchor below the lowest unrolled bottom edge among all co-parents
                        double maxParentBottom = activeParents.Max(p => p.Top + p.Height);
                        double targetTop = maxParentBottom + SettingsManager.FrameSnapGap;

                        if (Math.Abs(win.Top - targetTop) > 0.5)
                        {
                            double actualDeltaY = targetTop - win.Top;
                            win.Top = targetTop;

                            // Recursively cascade downstream to any frames docked beneath this child
                            CascadeStack(childId, actualDeltaY);
                        }
                    }
                }
            }
        }
        public static string GetFrameIdFromWindow(NonActivatingWindow win)
        {
            return win?.Tag?.ToString();
        }
        // --- ACCORDION SNAP FEEDBACK ENGINE ---
        // Holds a vibrant border pulse for 350ms before smoothly fading out over 650ms (1000ms total)
        // --- INTERACTIVE SNAP FEEDBACK ENGINE ---
        private static readonly Dictionary<NonActivatingWindow, System.Windows.Media.Brush> _snapOrigBrushes = new Dictionary<NonActivatingWindow, System.Windows.Media.Brush>();
        private static readonly Dictionary<NonActivatingWindow, Thickness> _snapOrigThicknesses = new Dictionary<NonActivatingWindow, Thickness>();
        private static readonly HashSet<NonActivatingWindow> _inSnapPreview = new HashSet<NonActivatingWindow>();
        public static void ShowSnapPreview(NonActivatingWindow win, bool isSnapped)
        {
            try
            {
                if (win?.Content is not Border border) return;

                if (isSnapped)
                {
                    if (!_inSnapPreview.Contains(win))
                    {
                        _inSnapPreview.Add(win);
                        _snapOrigBrushes[win] = border.BorderBrush;
                        _snapOrigThicknesses[win] = border.BorderThickness;

                        border.BeginAnimation(Border.BorderBrushProperty, null);
                        border.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 210, 255));
                        if (win.HeaderAppearance?.IsRolled != true)
                            border.BorderThickness = new Thickness(Math.Max(3, _snapOrigThicknesses[win].Top + 2));
                    }
                }
                else if (_inSnapPreview.Contains(win))
                {
                    _inSnapPreview.Remove(win);
                    border.BeginAnimation(Border.BorderBrushProperty, null);
                    if (_snapOrigBrushes.Remove(win, out System.Windows.Media.Brush origB)) border.BorderBrush = origB;
                    if (_snapOrigThicknesses.Remove(win, out Thickness origT)) border.BorderThickness = origT;
                }
            }
            catch { }
        }
        public static void AnimateSnapConfirmation(NonActivatingWindow win)
        {
            try
            {
                if (win?.Content is not Border border || !_inSnapPreview.Contains(win)) return;
                _inSnapPreview.Remove(win);

                System.Windows.Media.Brush origBrush = _snapOrigBrushes.Remove(win, out var previousBrush) ? previousBrush : border.BorderBrush;
                Thickness origThick = _snapOrigThicknesses.Remove(win, out var previousThickness) ? previousThickness : border.BorderThickness;

                var pulseBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 210, 255));
                border.BorderBrush = pulseBrush;
                border.BorderThickness = origThick;

                var fadePulse = new System.Windows.Media.Animation.DoubleAnimation
                {
                    From = 1.0,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                };

                fadePulse.Completed += (s, e) =>
                {
                    pulseBrush.BeginAnimation(System.Windows.Media.Brush.OpacityProperty, null);
                    if (ReferenceEquals(border.BorderBrush, pulseBrush))
                        border.BorderBrush = origBrush;
                };

                pulseBrush.BeginAnimation(System.Windows.Media.Brush.OpacityProperty, fadePulse);
            }
            catch { }
        }
    }
}
