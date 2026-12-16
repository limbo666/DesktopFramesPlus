using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void RefreshAutoRollSettings()
        {
            int autoRollDelay = 2000;
            try { if (SettingsManager.AutoRollTime > 0) autoRollDelay = SettingsManager.AutoRollTime * 1000; } catch { }
            foreach (var timer in _autoRollTimers.Values)
            {
                if (timer != null)
                {
                    bool wasRunning = timer.IsEnabled;
                    timer.Stop();
                    timer.Interval = TimeSpan.FromMilliseconds(autoRollDelay);
                    if (wasRunning) timer.Start();
                }
            }
        }

        internal static void ApplyFrameAutoRoll(string id, NonActivatingWindow? window, bool enabled)
        {
            if (enabled)
            {
                if (window is { IsVisible: true, IsMouseOver: false }) RestartAutoRollAfterMouseLeave(id);
                return;
            }
            if (_autoRollTimers.TryGetValue(id, out var timer)) timer.Stop();
            if (window != null && IsFrameAutoRolled(id)) WakeAutomaticallyRolledFrame(window, id);
        }

        private static string? SetupAutoRollTimer(dynamic frame, NonActivatingWindow win)
        {
            // --- NEW: Setup Auto Roll Timer ---
            string frameIdForTimer = frame.Id?.ToString() ?? win.Tag?.ToString();
            if (!string.IsNullOrEmpty(frameIdForTimer))
            {
                // Pull from options if it exists, otherwise strictly default to 2 seconds (hidden setting)
                int autoRollDelay = 2000;
                try { if (SettingsManager.AutoRollTime > 0) autoRollDelay = SettingsManager.AutoRollTime * 1000; } catch { }

                var autoRollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(autoRollDelay) };
                _autoRollTimers[frameIdForTimer] = autoRollTimer;

                autoRollTimer.Tick += (s, e) =>
                {
                    autoRollTimer.Stop();

                    if (win.IsKeyboardEntryActive)
                    {
                        autoRollTimer.Start();
                        return;
                    }

                    // --- BUG FIX: Prevent rolling up if the mouse is currently resting on the frame ---
                    if (win.IsMouseOver)
                    {
                        // We just abort. The MouseLeave event will restart the timer when they finally move away.
                        return;
                    }

                    var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameIdForTimer);
                    if (currentFrame == null || currentFrame.AutoRoll?.ToString().ToLower() != "true") return;
                    bool isManuallyRolled = currentFrame.IsRolled?.ToString().ToLower() == "true";

                    // Don't auto-roll if it's already rolled manually, or caught in transition
                    if (isManuallyRolled || _framesInTransition.Contains(frameIdForTimer)) return;

                    // Mark the frame as transiently auto-rolled. This does NOT write
                    // IsRolled="true" to JSON, and it must stay that way:
                    //   - IsRolled is the persistent user intent (manual roll), and
                    //   - auto-roll is a runtime visual state that the mouse is
                    //     expected to undo.
                    // If this distinction is ever collapsed into a single flag,
                    // frames will return rolled up after every restart and the
                    // hover-to-wake behavior will stop working. Any subsystem
                    // that resizes windows (LayoutManager, SnapManager, etc.)
                    // must therefore check Framemanager.IsFrameAutoRolled(id)
                    // before changing height.
                    _autoRolledFrames.Add(frameIdForTimer);
                    _framesInTransition.Add(frameIdForTimer);
                    win.HeaderAppearance?.SetRolled(true);
                    InterCore.SetSeasonalFrameRollingUp(win, true);

                    double currentHeight = win.Height;
                    double targetHeight = GetRolledFrameHeight((object)currentFrame, win);

                    var heightAnimation = new DoubleAnimation(currentHeight, targetHeight, TimeSpan.FromSeconds(0.3))
                    {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
                    };
                    heightAnimation.Completed += (animSender, animArgs) =>
                    {
                        var borderNode = win.Content as Border;
                        if (borderNode?.Child is DockPanel dockNode)
                        {
                            var scrollNode = dockNode.Children.OfType<ScrollViewer>().FirstOrDefault();
                            if (scrollNode?.Content is WrapPanel wpNode) wpNode.Visibility = Visibility.Collapsed;
                            else if (dockNode.Children.OfType<TextBox>().FirstOrDefault() is TextBox tbNode) tbNode.Visibility = Visibility.Collapsed;

                            // --- NEW: Plugin Pause & Hide ---
                            if (_activePlugins.TryGetValue(frameIdForTimer, out var plugin))
                            {
                                plugin.Pause();
                                foreach (UIElement child in dockNode.Children)
                                {
                                    if (child is FrameworkElement fe && fe.Name == "FrameMenuIcon") continue;
                                    if (DockPanel.GetDock(child) == Dock.Top) continue;
                                    child.Visibility = Visibility.Collapsed;
                                }
                            }
                        }
                        _framesInTransition.Remove(frameIdForTimer);
                        win.BeginAnimation(Window.HeightProperty, null);
                        win.Height = targetHeight;
                    };
                    win.BeginAnimation(Window.HeightProperty, heightAnimation);
                };

                // --- BUG FIX: Start timer immediately on startup if Auto Roll is enabled ---
                var currentFrameSetup = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameIdForTimer);
                if (currentFrameSetup != null)
                {
                    bool isAutoRollEnabled = currentFrameSetup.AutoRoll?.ToString().ToLower() == "true";
                    bool isManuallyRolled = currentFrameSetup.IsRolled?.ToString().ToLower() == "true";

                    if (isAutoRollEnabled && !isManuallyRolled)
                    {
                        autoRollTimer.Start();
                    }
                }
            }

            return frameIdForTimer;
        }

        private static void WakeAutomaticallyRolledFrame(NonActivatingWindow win, string? frameIdForTimer)
        {
            // --- NEW: Auto Roll Wake Up ---
            if (!string.IsNullOrEmpty(frameIdForTimer))
            {
                if (_autoRollTimers.ContainsKey(frameIdForTimer)) _autoRollTimers[frameIdForTimer].Stop();

                if (_autoRolledFrames.Contains(frameIdForTimer))
                {
                    if (_activePlugins.TryGetValue(frameIdForTimer, out var wakingPlugin) &&
                        wakingPlugin is Plugins.PictureSlideshowPlugin photo)
                        photo.MarkWakeStarted();
                    _autoRolledFrames.Remove(frameIdForTimer);
                    _framesInTransition.Add(frameIdForTimer);
                    win.HeaderAppearance?.SetRolled(false);
                    InterCore.SetSeasonalFrameRollingUp(win, false);

                    var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameIdForTimer);
                    double unrolledHeight = currentFrame != null ? Convert.ToDouble(currentFrame.UnrolledHeight?.ToString() ?? "130") : 130;

                    var heightAnimation = new DoubleAnimation(win.Height, unrolledHeight, TimeSpan.FromSeconds(0.3))
                    {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
                    };
                    heightAnimation.Completed += (animSender, animArgs) =>
                    {
                        var borderNode = win.Content as Border;
                        if (borderNode?.Child is DockPanel dockNode)
                        {
                            var scrollNode = dockNode.Children.OfType<ScrollViewer>().FirstOrDefault();
                            if (scrollNode?.Content is WrapPanel wpNode)
                            {
                                wpNode.Visibility = Visibility.Visible;

                                // --- MULTI-MONITOR INVISIBLE ICON FIX ---
                                wpNode.UpdateLayout();
                                wpNode.InvalidateVisual();
                                wpNode.Opacity = 0.99;
                                wpNode.Dispatcher.BeginInvoke(new Action(() => { wpNode.Opacity = 1.0; }), System.Windows.Threading.DispatcherPriority.Render);
                            }
                            else if (dockNode.Children.OfType<TextBox>().FirstOrDefault() is TextBox tbNode)
                            {
                                tbNode.Visibility = Visibility.Visible;
                            }

                            // --- NEW: Plugin Resume & Show ---
                            if (_activePlugins.TryGetValue(frameIdForTimer, out var plugin))
                            {
                                foreach (UIElement child in dockNode.Children)
                                {
                                    if (child is FrameworkElement fe && fe.Name == "FrameMenuIcon") continue;
                                    if (DockPanel.GetDock(child) == Dock.Top) continue;
                                    child.Visibility = Visibility.Visible;
                                }
                                plugin.Resume();
                            }
                        }
                        _framesInTransition.Remove(frameIdForTimer);
                        win.BeginAnimation(Window.HeightProperty, null);
                        win.Height = unrolledHeight;
                    };
                    win.BeginAnimation(Window.HeightProperty, heightAnimation);
                }
            }
        }

        private static void RestartAutoRollAfterMouseLeave(string? frameIdForTimer)
        {
            // --- NEW: Auto Roll Trigger ---
            if (!string.IsNullOrEmpty(frameIdForTimer))
            {
                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameIdForTimer);
                if (currentFrame != null)
                {
                    bool isAutoRollEnabled = currentFrame.AutoRoll?.ToString().ToLower() == "true";
                    bool isManuallyRolled = currentFrame.IsRolled?.ToString().ToLower() == "true";

                    // If Auto Roll is ON, it's not manually rolled up, and not already auto-rolled
                    if (isAutoRollEnabled && !isManuallyRolled && !_autoRolledFrames.Contains(frameIdForTimer))
                    {
                        if (_autoRollTimers.TryGetValue(frameIdForTimer, out var timer))
                        {
                            timer.Stop();
                            timer.Start();
                        }
                    }
                }
            }
        }
    }
}
