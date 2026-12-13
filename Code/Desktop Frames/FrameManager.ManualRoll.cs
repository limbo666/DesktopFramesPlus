using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static void ToggleManualRoll(Label titlelabel, MouseButtonEventArgs e)
        {
            // Roll-up/roll-down logic (swapped from Ctrl+Click)
            NonActivatingWindow win = FindVisualParent<NonActivatingWindow>(titlelabel);
            string frameId = win?.Tag?.ToString();
            // DebugLog("IMMEDIATE", frameId ?? "UNKNOWN", $"Ctrl+Click FIRST LINE - win.Height:{win?.Height ?? -1:F1}");
            if (string.IsNullOrEmpty(frameId) || win == null)
            {
                // DebugLog("ERROR", frameId ?? "UNKNOWN", "Missing window or frameId in Ctrl+Click");
                return;
            }

            dynamic currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
            if (currentFrame == null)
            {
                // DebugLog("ERROR", frameId, "Frame not found in FrameDataManager.FrameData for Ctrl+Click");
                return;
            }
            bool isRolled = currentFrame.IsRolled?.ToString().ToLower() == "true";
            // Get frame data height (always accurate from SizeChanged handler)
            double frameHeight = Convert.ToDouble(currentFrame.Height?.ToString() ?? "130");
            double windowHeight = win.Height;
            // DebugLog("SYNC_CHECK", frameId, $"Before sync - frameHeight:{frameHeight:F1} | WindowHeight:{windowHeight:F1} | IsRolled:{isRolled}");
            if (!isRolled)
            {
                // ROLLUP: Use frame data height (always current)
                // DebugLog("ACTION", frameId, "Starting ROLLUP");
                _framesInTransition.Add(frameId);
                // DebugLog("TRANSITION", frameId, "Added to transition state");
                // FINAL FIX: Use frame data height which is always accurate from SizeChanged handler
                double currentHeight = frameHeight;

                double targetHeight = GetRolledFrameHeight((object)currentFrame, win);
                // A stored header-only height cannot be used as the expanded size.
                if (currentHeight <= targetHeight)
                {
                    currentHeight = Convert.ToDouble(currentFrame.UnrolledHeight?.ToString() ?? "130");
                    if (currentHeight <= targetHeight) currentHeight = 130;
                }

                // DebugLog("ROLLUP_HEIGHT_SOURCE", frameId, $"Using frame.Height:{frameHeight:F1} (win.Height was stale:{win.Height:F1})");
                // Save current frame height as UnrolledHeight
                IDictionary<string, object> frameDict = currentFrame as IDictionary<string, object> ?? ((JObject)currentFrame).ToObject<IDictionary<string, object>>();
                frameDict["UnrolledHeight"] = currentHeight;
                frameDict["IsRolled"] = "true";
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                }
                FrameDataManager.SaveFrameData();
                // DebugLog("SAVE", frameId, $"Saved ROLLUP state | UnrolledHeight:{currentHeight:F1} | IsRolled:true");
                // Roll up animation - starts from current height
                win.HeaderAppearance?.SetRolled(true);
                InterCore.SetSeasonalFrameRollingUp(win, true);
                var heightAnimation = new DoubleAnimation(currentHeight, targetHeight, TimeSpan.FromSeconds(0.3))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
                };
                heightAnimation.Completed += (animSender, animArgs) =>
                {
                    // DebugLog("ANIMATION", frameId, "ROLLUP animation completed");
                    // Update WrapPanel visibility
                    var border = win.Content as Border;
                    if (border != null)
                    {
                        var dockPanel = border.Child as DockPanel;
                        if (dockPanel != null)
                        {
                            var scrollViewer = dockPanel.Children.OfType<ScrollViewer>().FirstOrDefault();
                            if (scrollViewer != null)
                            {
                                var wpcont = scrollViewer.Content as WrapPanel;
                                if (wpcont != null)
                                {
                                    wpcont.Visibility = Visibility.Collapsed;
                                    // DebugLog("UI", frameId, "Set WrapPanel visibility to Collapsed");
                                }
                            }

                            if ((string)currentFrame.ItemsType?.ToString() == "Note" &&
                                dockPanel.Children.OfType<TextBox>().FirstOrDefault() is TextBox noteTextBox)
                            {
                                noteTextBox.Visibility = Visibility.Collapsed;
                            }

                            // --- NEW: Plugin Pause & Hide ---
                            if (_activePlugins.TryGetValue(frameId, out var plugin))
                            {
                                plugin.Pause();
                                foreach (UIElement child in dockPanel.Children)
                                {
                                    if (child is FrameworkElement fe && fe.Name == "FrameMenuIcon") continue;
                                    if (DockPanel.GetDock(child) == Dock.Top) continue;
                                    child.Visibility = Visibility.Collapsed;
                                }
                            }
                        }
                    }
                    _framesInTransition.Remove(frameId);

                    // FIX: Release animation lock so manual resizes track correctly later
                    win.BeginAnimation(Window.HeightProperty, null);
                    win.Height = targetHeight;
                };
                win.BeginAnimation(Window.HeightProperty, heightAnimation);
                // DebugLog("ANIMATION", frameId, $"Started ROLLUP animation from {currentHeight:F1} to height {targetHeight:F1}");
            }
            else
            {
                // ROLLDOWN: Roll down to UnrolledHeight
                double unrolledHeight = Convert.ToDouble(currentFrame.UnrolledHeight?.ToString() ?? "130");
                // // DebugLog("ACTION", frameId, $"Starting ROLLDOWN to {unrolledHeight:F1}");
                _framesInTransition.Add(frameId);
                // DebugLog("TRANSITION", frameId, "Added to transition state");
                IDictionary<string, object> frameDict = currentFrame as IDictionary<string, object> ?? ((JObject)currentFrame).ToObject<IDictionary<string, object>>();
                frameDict["IsRolled"] = "false";
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                }
                FrameDataManager.SaveFrameData();
                // DebugLog("SAVE", frameId, $"Saved ROLLDOWN state | IsRolled:false | TargetHeight:{unrolledHeight:F1}");
                win.HeaderAppearance?.SetRolled(false);
                InterCore.SetSeasonalFrameRollingUp(win, false);
                var heightAnimation = new DoubleAnimation(win.Height, unrolledHeight, TimeSpan.FromSeconds(0.3))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
                };
                heightAnimation.Completed += (animSender, animArgs) =>
                {
                    // DebugLog("ANIMATION", frameId, "ROLLDOWN animation completed");
                    // Update WrapPanel visibility
                    var border = win.Content as Border;
                    if (border != null)
                    {
                        var dockPanel = border.Child as DockPanel;
                        if (dockPanel != null)
                        {
                            var scrollViewer = dockPanel.Children.OfType<ScrollViewer>().FirstOrDefault();
                            if (scrollViewer != null)
                            {
                                var wpcont = scrollViewer.Content as WrapPanel;
                                if (wpcont != null)
                                {
                                    wpcont.Visibility = Visibility.Visible;

                                    // --- MULTI-MONITOR INVISIBLE ICON FIX ---
                                    wpcont.UpdateLayout();
                                    wpcont.InvalidateVisual();
                                    wpcont.Opacity = 0.99;
                                    wpcont.Dispatcher.BeginInvoke(new Action(() => { wpcont.Opacity = 1.0; }), System.Windows.Threading.DispatcherPriority.Render);
                                    // DebugLog("UI", frameId, "Set WrapPanel visibility to Visible");
                                }
                            }

                            if ((string)currentFrame.ItemsType?.ToString() == "Note" &&
                                dockPanel.Children.OfType<TextBox>().FirstOrDefault() is TextBox noteTextBox)
                            {
                                noteTextBox.Visibility = Visibility.Visible;
                            }

                            // --- NEW: Plugin Resume & Show ---
                            if (_activePlugins.TryGetValue(frameId, out var plugin))
                            {
                                foreach (UIElement child in dockPanel.Children)
                                {
                                    if (child is FrameworkElement fe && fe.Name == "FrameMenuIcon") continue;
                                    if (DockPanel.GetDock(child) == Dock.Top) continue;
                                    child.Visibility = Visibility.Visible;
                                }
                                plugin.Resume();
                            }
                        }
                    }
                    _framesInTransition.Remove(frameId);
                    // FIX: Release animation lock and force real height so SizeChanged updates the JSON properly
                    win.BeginAnimation(Window.HeightProperty, null);
                    win.Height = unrolledHeight;
                };
                win.BeginAnimation(Window.HeightProperty, heightAnimation);
                // DebugLog("ANIMATION", frameId, $"Started ROLLDOWN animation to height {unrolledHeight:F1}");
            }
            e.Handled = true;
        }
    }
}
