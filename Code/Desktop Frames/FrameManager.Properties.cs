using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        // Update frame property, save to JSON, and apply runtime changes
        public static void UpdateFrameProperty(dynamic frame, string propertyName, string value, string logMessage)
        {
            try
            {


                string frameId = frame.Id?.ToString();
                if (string.IsNullOrEmpty(frameId))
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Frame '{frame.Title}' has no Id");
                    return;
                }

                // Skip updates if frame is in transition (except for IsRolled and UnrolledHeight which are rollup-specific)
                if (_framesInTransition.Contains(frameId) && propertyName != "IsRolled" && propertyName != "UnrolledHeight")
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Skipping {propertyName} update for frame '{frameId}' - in transition");
                    return;
                }

                // Find by GUID instead of title or reference
                int index = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (index >= 0)
                {
                    // Get the frame from FrameDataManager.FrameData
                    dynamic actualFrame = FrameDataManager.FrameData[index];





                    // Convert to dictionary safely
                    IDictionary<string, object> frameDict = actualFrame as IDictionary<string, object> ?? ((JObject)actualFrame).ToObject<IDictionary<string, object>>();

                    // Handle IsHidden specifically to store as string to match JSON format
                    if (propertyName == "IsHidden")
                    {
                        // Convert boolean-like string input to string "true" or "false"
                        bool parsedValue = value?.ToLower() == "true";
                        frameDict[propertyName] = parsedValue.ToString().ToLower(); // Store as "true" or "false"
                    }
                    else if (propertyName == "FrameBorderThickness")
                    {
                        // BUG FIX: Enforce integer serialization to prevent JSON type wiping/fallback
                        if (int.TryParse(value, out int parsedThickness))
                        {
                            frameDict[propertyName] = parsedThickness;
                        }
                        else
                        {
                            frameDict[propertyName] = 2; // Failsafe
                        }
                    }
                    else
                    {
                        // Update other properties as provided
                        frameDict[propertyName] = value;
                    }

                    // Update the frame in FrameDataManager.FrameData
                    FrameDataManager.FrameData[index] = JObject.FromObject(frameDict);
                    FrameDataManager.SaveFrameData();
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate, $"{logMessage} for frame '{frame.Title}'");

                    // Find the window to apply runtime changes
                    var windows = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>();
                    //var win = windows.FirstOrDefault(w => w.Title == frame.Title.ToString());
                    var win = windows.FirstOrDefault(w => w.Tag?.ToString() == frameId);
                    if (win != null)
                    {
                        // Apply runtime changes
                        if (propertyName == "CustomColor")
                        {
                            Utility.ApplyTintAndColorToFrame(win, value);
                        }
                        if ((propertyName == "CustomColor" || propertyName == "TextColor") &&
                            (string)FrameDataManager.FrameData[index]["ItemsType"] == "Note" &&
                            win.Content is Border noteBorder &&
                            noteBorder.Child is DockPanel noteHost &&
                            noteHost.Children.OfType<TextBox>().FirstOrDefault() is TextBox note)
                        {
                            NoteFramemanager.RefreshNoteVisuals(FrameDataManager.FrameData[index], note);
                        }
                        else if (propertyName == "IsHidden")
                        {
                            // Update visibility based on IsHidden
                            bool isHidden = value?.ToLower() == "true";
                            win.Visibility = isHidden ? Visibility.Hidden : Visibility.Visible;
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Set visibility to {(isHidden ? "Hidden" : "Visible")} for frame '{frame.Title}'");
                        }
                        else if (propertyName == "AlwaysOnTop")
                        {
                            bool alwaysOnTop = value?.ToLower() == "true";
                            win.Topmost = alwaysOnTop;

                            // --- BULLETPROOF FIX: Delay Native OS Call to beat WPF's internal queue ---
                            win.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                // Brute-force WPF to re-evaluate the handle state
                                if (alwaysOnTop) { win.Topmost = false; win.Topmost = true; }

                                var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
                                if (hwnd != IntPtr.Zero)
                                {
                                    IntPtr HWND_TOPMOST = new IntPtr(-1);
                                    IntPtr HWND_NOTOPMOST = new IntPtr(-2);
                                    uint SWP_NOMOVE = 0x0002;
                                    uint SWP_NOSIZE = 0x0001;
                                    uint SWP_NOACTIVATE = 0x0010;

                                    SetWindowPos(hwnd, alwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                                }
                            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Set Topmost to {alwaysOnTop} for frame '{frame.Title}'");
                        }
                        //step 7
                        else if (propertyName == "IsRolled")
                        {
                            bool isRolled = value?.ToLower() == "true";
                            win.HeaderAppearance?.SetRolled(isRolled);
                            InterCore.SetSeasonalFrameRollingUp(win, isRolled);
                            double targetHeight = isRolled
                                ? GetRolledFrameHeight((object)actualFrame, win)
                                : Convert.ToDouble(actualFrame.UnrolledHeight?.ToString() ?? "130");
                            var heightAnimation = new DoubleAnimation(win.Height, targetHeight, TimeSpan.FromSeconds(0.3))
                            {
                                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
                                FillBehavior = FillBehavior.Stop
                            };
                            win.Height = targetHeight;
                            win.BeginAnimation(Window.HeightProperty, heightAnimation);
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
                                            wpcont.Visibility = isRolled ? Visibility.Collapsed : Visibility.Visible;

                                            // --- MULTI-MONITOR INVISIBLE ICON FIX ---
                                            if (!isRolled)
                                            {
                                                wpcont.UpdateLayout();
                                                wpcont.InvalidateVisual();
                                                wpcont.Opacity = 0.99;
                                                wpcont.Dispatcher.BeginInvoke(new Action(() => { wpcont.Opacity = 1.0; }), System.Windows.Threading.DispatcherPriority.Render);
                                            }
                                        }
                                    }
                                }
                            }
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Set height to {targetHeight} for frame '{actualFrame.Title}' (IsRolled={isRolled})");
                        }
                        else if (propertyName == "UnrolledHeight")
                        {
                        }
                        else if (propertyName == "FrameBorderThickness")
                        {
                            if (win.Content is Border frameBorder)
                            {
                                int thickness = 2;
                                int.TryParse(value, out thickness);
                                frameBorder.BorderThickness = new Thickness(thickness);

                                if (thickness > 0 && frameBorder.BorderBrush == null)
                                {
                                    string borderColorName = actualFrame.FrameBorderColor?.ToString();
                                    if (!string.IsNullOrEmpty(borderColorName))
                                        frameBorder.BorderBrush = new SolidColorBrush(Utility.GetColorFromName(borderColorName));
                                    else
                                        frameBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Colors.Gray);
                                }
                                else if (thickness == 0)
                                {
                                    frameBorder.BorderBrush = null;
                                }
                                RefreshRolledFrameHeight(win, (object)actualFrame);
                            }
                        }

                        // Update context menu checkmarks
                        if (win.ContextMenu != null)
                        {
                            var customizeMenu = win.ContextMenu.Items.OfType<MenuItem>().FirstOrDefault(m => m.Header.ToString() == "Customize");
                            if (customizeMenu != null)
                            {
                                var submenu = propertyName == "CustomColor"
                                    ? customizeMenu.Items.OfType<MenuItem>().FirstOrDefault(m => m.Header.ToString() == "Color")
                                    : customizeMenu.Items.OfType<MenuItem>().FirstOrDefault(m => m.Header.ToString() == "Launch Effect");
                                if (submenu != null)
                                {
                                    foreach (MenuItem item in submenu.Items)
                                    {
                                        item.IsChecked = item.Tag?.ToString() == value || (value == null && item.Header.ToString() == "Default");
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, $"Failed to find window for frame '{frame.Title}' to apply {propertyName}");
                    }
                }
                else
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, $"Failed to find frame '{frame.Title}' in FrameDataManager.FrameData for {propertyName} update");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Error updating {propertyName} for frame '{frame.Title}': {ex.Message}");
            }
        }



    }
}
