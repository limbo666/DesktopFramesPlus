using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class TabManager
    {
        // TABS FEATURE: Rename tab with inline editing (in-button, focus-enabled)
        // v2.5.4.187: Fixed Visual Tree traversal to support ScrollViewer/Ghost Arrows structure
        public static void RenameTab(dynamic frame, int tabIndex, NonActivatingWindow frameWindow)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"RenameTab called for frame '{frame.Title}', tab {tabIndex}");

                // 1. Find the main DockPanel
                var border = frameWindow.Content as Border;
                var dockPanel = border?.Child as DockPanel;
                if (dockPanel == null) return;

                // 2. FIX: Find the new Grid Container first (Tag: TAB_STRIP_CONTAINER)
                var containerGrid = dockPanel.Children.OfType<Grid>()
                    .FirstOrDefault(g => g.Tag?.ToString() == "TAB_STRIP_CONTAINER");

                if (containerGrid == null)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, "RenameTab: Tab strip container not found.");
                    return;
                }

                // 3. FIX: Find the ScrollViewer inside the Grid
                var scrollViewer = containerGrid.Children.OfType<ScrollViewer>().FirstOrDefault();
                if (scrollViewer == null)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, "RenameTab: ScrollViewer not found.");
                    return;
                }

                // 4. FIX: Get the StackPanel from the ScrollViewer content
                var tabStrip = scrollViewer.Content as StackPanel;
                if (tabStrip == null)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, "RenameTab: Tab StackPanel not found.");
                    return;
                }

                // 5. Find the button for this tab index
                Button targetButton = null;
                foreach (Button btn in tabStrip.Children.OfType<Button>())
                {
                    if (btn.Tag is int buttonTabIndex && buttonTabIndex == tabIndex)
                    {
                        targetButton = btn;
                        break;
                    }
                }

                if (targetButton == null) return;

                // Get current tab data
                string frameId = frame.Id?.ToString();
                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (currentFrame == null) return;

                var tabs = currentFrame.Tabs as JArray ?? new JArray();
                if (tabIndex < 0 || tabIndex >= tabs.Count) return;

                var tab = tabs[tabIndex] as JObject;
                if (tab == null) return;

                string currentName = tab["TabName"]?.ToString() ?? $"Tab {tabIndex}";

                // Temporarily increase button height to accommodate TextBox properly
                double originalHeight = targetButton.Height;
                targetButton.Height = 22; // Slightly taller for TextBox

                // Create TextBox for inline editing
                TextBox editTextBox = new TextBox
                {
                    Text = currentName,
                    FontSize = targetButton.FontSize,
                    FontFamily = targetButton.FontFamily,
                    FontWeight = FontWeights.Normal,
                    Background = System.Windows.Media.Brushes.White,
                    Foreground = System.Windows.Media.Brushes.Black,
                    BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 70, 130, 180)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4, 2, 4, 2),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center
                };

                object originalContent = targetButton.Content;

                targetButton.Content = editTextBox;

                // CRITICAL: Disable NonActivatingWindow focus prevention during editing and force focus
                frameWindow.BeginKeyboardInteractiveEdit(editTextBox);
                bool editingComplete = false;

                // Action to complete editing and restore NonActivatingWindow behavior
                Action<bool> completeEditing = (save) =>
                {
                    if (editingComplete) return;
                    editingComplete = true;

                    try
                    {
                        if (save && !string.IsNullOrWhiteSpace(editTextBox.Text))
                        {
                            string newName = editTextBox.Text.Trim();

                            // Validate name length
                            if (newName.Length > 30)
                            {
                                newName = newName.Substring(0, 30);
                            }

                            // Update tab name in data
                            tab["TabName"] = newName;

                            // Save to JSON
                            int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                            if (frameIndex >= 0)
                            {
                                IDictionary<string, object> frameDict = currentFrame is IDictionary<string, object> dict ?
                                    dict : ((JObject)currentFrame).ToObject<IDictionary<string, object>>();

                                frameDict["Tabs"] = tabs;
                                FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                                FrameDataManager.SaveFrameData();

                                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                                    $"Renamed tab from '{currentName}' to '{newName}'");

                                // Update button with new name
                                targetButton.Content = newName;
                            }
                        }
                        else
                        {
                            // Cancel - restore original content
                            targetButton.Content = originalContent;
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, "Tab rename cancelled");
                        }

                        // Restore original button properties
                        targetButton.Height = originalHeight;

                        // CRITICAL: Re-enable NonActivatingWindow focus prevention
                        frameWindow.EndKeyboardInteractiveEdit();
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                            $"Error completing tab rename: {ex.Message}");

                        // Restore everything on error
                        targetButton.Content = originalContent;
                        targetButton.Height = originalHeight;
                        frameWindow.EndKeyboardInteractiveEdit();
                    }
                };

                // Handle Enter key (save) and Escape (cancel)
                editTextBox.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        completeEditing(true);
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        completeEditing(false);
                        e.Handled = true;
                    }
                };

                // Handle focus loss (save)
                editTextBox.LostFocus += (s, e) =>
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Background,
                        new Action(() => completeEditing(true))
                    );
                };

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate,
                    $"Started inline editing for tab '{currentName}' with focus enabled");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Error starting tab rename: {ex.Message}");

                // Ensure focus prevention is restored on any error
                frameWindow.EnableFocusPrevention(true);
            }
        }
    }
}
