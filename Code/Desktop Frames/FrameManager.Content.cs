using Desktop_Frames.Plugins;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static (WrapPanel Panel, ScrollViewer Viewer) CreateFrameContentHost(dynamic frame, NonActivatingWindow win, Border cborder, DockPanel dp)
        {
            bool isDataFrame = frame.ItemsType?.ToString() == "Data";
            WrapPanel wpcont = isDataFrame
                ? new DataFrameIconPanel()
                : new WrapPanel { VerticalAlignment = VerticalAlignment.Top };
            if (wpcont is DataFrameIconPanel icons)
                icons.SetGridAlignment(SettingsManager.DataFrameIconAlignment);

            // CRITICAL: Tag the panel with the frame ID so AddIcon can find settings
            // even before the panel is attached to the window.
            wpcont.Tag = frame.Id?.ToString();
            // --- FIX END ---

            ScrollViewer wpcontscr = isDataFrame ? new DataFrameScrollViewer(cborder, wpcont) : new ScrollViewer();
            win.DataFrameViewer = wpcontscr as DataFrameScrollViewer;
            wpcontscr.CanContentScroll = isDataFrame;
            wpcontscr.Content = wpcont;
            wpcontscr.Margin = ContentInset;
            wpcontscr.VerticalScrollBarVisibility = SettingsManager.DisableFrameScrollbars ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;

            // --- PERFORMANCE TWEAK: Hardware Acceleration & Safe UI Culling ---
            IconManager.OptimizeFramePanel(wpcont, wpcontscr);

            if (frame.ItemsType?.ToString() == "Portal") ApplyPortalWatermark(wpcontscr);
            dp.Children.Add(wpcontscr);

            return (wpcont, wpcontscr);
        }

        internal static void ApplyPortalWatermark(ScrollViewer viewer)
        {
            viewer.Background = SettingsManager.ShowBackgroundImageOnPortalFrames ? new ImageBrush
            {
                ImageSource = new BitmapImage(new Uri("pack://application:,,,/Resources/portal.png")),
                Opacity = Math.Clamp(SettingsManager.PortalBackgroundOpacity, 0, 100) / 100.0,
                Stretch = Stretch.UniformToFill
            } : null;
        }

        internal static void RefreshPortalWatermarks()
        {
            foreach (var portal in _portalFrames.Values) portal.RefreshWatermark();
        }

        private static void InitializeFrameContent(dynamic frame, NonActivatingWindow win, DockPanel dp,
            WrapPanel wpcont, ScrollViewer wpcontscr, TargetChecker targetChecker)
        {
            // 1. Handle Note frames - they don't use WrapPanel
            if (frame.ItemsType?.ToString() == "Note")
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes, $"Creating Note frame content for '{frame.Title}'");
                dp.Children.Remove(wpcontscr); // Remove ScrollViewer
                TextBox noteTextBox = NoteFramemanager.CreateNoteContent(frame, dp, win);

                bool isNoteRolled = frame.IsRolled?.ToString().ToLower() == "true";
                noteTextBox.Visibility = isNoteRolled ? Visibility.Collapsed : Visibility.Visible;
                return;
            }

            // --- NEW: Handle Plugin frames ---
            if (frame.ItemsType?.ToString() == "Plugin")
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Widgets, $"Creating Plugin frame content for '{frame.Title}'");
                dp.Children.Remove(wpcontscr); // Remove default Icon ScrollViewer

                string pluginId = frame.PluginId?.ToString();
                var pluginInstance = PluginManager.CreatePluginInstance(pluginId);

                bool isPluginRolled = frame.IsRolled?.ToString().ToLower() == "true";

                if (pluginInstance != null)
                {
                    var visualElement = pluginInstance.CreateVisualElement();
                    if (visualElement != null)
                    {
                        visualElement.Margin = ContentInset;
                        visualElement.Visibility = isPluginRolled ? Visibility.Collapsed : Visibility.Visible;
                        dp.Children.Add(visualElement); // Inject plugin UI into frame

                        // Fade the whole widget so its backdrop fades with its contents.
                        if (SettingsManager.ApplyTintToIcons)
                        {
                            double targetOpacity = Math.Max(0.2, SettingsManager.TintValue / 100.0);
                            if (!win.IsGlobalVisibilityTransitionActive) win.Opacity = targetOpacity;

                            win.MouseEnter += (s, ev) =>
                            {
                                if (win.IsGlobalVisibilityTransitionActive) return;
                                win.BeginAnimation(Window.OpacityProperty, null);
                                win.Opacity = 1.0;
                            };

                            win.MouseLeave += (s, ev) =>
                            {
                                if (win.IsGlobalVisibilityTransitionActive) return;
                                System.Windows.Media.Animation.DoubleAnimation fadeBack = new System.Windows.Media.Animation.DoubleAnimation
                                {
                                    From = 1.0,
                                    To = targetOpacity,
                                    Duration = TimeSpan.FromMilliseconds(300),
                                    BeginTime = TimeSpan.FromMilliseconds(500)
                                };
                                win.BeginAnimation(Window.OpacityProperty, fadeBack);
                            };
                        }
                        // --------------------------------------------------------------

                        // Extract settings safely into Dictionary
                        Dictionary<string, object> pluginSettings = new Dictionary<string, object>();
                        try
                        {
                            if (frame is JObject jFrame && jFrame["PluginSettings"] is JObject settingsObj)
                            {
                                pluginSettings = settingsObj.ToObject<Dictionary<string, object>>();
                            }
                            else if (frame.PluginSettings != null)
                            {
                                var settingsDict = frame.PluginSettings as IDictionary<string, object>;
                                if (settingsDict != null) pluginSettings = new Dictionary<string, object>(settingsDict);
                            }
                        }
                        catch (Exception ex)
                        {
                            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation, $"Failed to parse PluginSettings: {ex.Message}");
                        }

                        // Track active plugin instance and initialize it
                        string fId = frame.Id?.ToString();
                        if (!string.IsNullOrEmpty(fId))
                        {
                            _activePlugins[fId] = pluginInstance;
                            win.Closed += (_, _) =>
                            {
                                if (_activePlugins.TryGetValue(fId, out var active) && ReferenceEquals(active, pluginInstance))
                                    _activePlugins.Remove(fId);
                                try { pluginInstance.Cleanup(); }
                                catch (Exception ex)
                                {
                                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                                        $"Plugin cleanup failed: {ex.Message}");
                                }
                            };
                        }

                        pluginInstance.Initialize(visualElement, pluginSettings);
                        if (isPluginRolled) pluginInstance.Pause();
                    }
                }
                else
                {
                    // Safe fallback UI if plugin is missing/unregistered
                    TextBlock errorText = new TextBlock
                    {
                        Margin = ContentInset,
                        Text = $"Plugin '{pluginId}' missing or failed to load.",
                        Foreground = System.Windows.Media.Brushes.Red,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextWrapping = TextWrapping.Wrap
                    };
                    errorText.Visibility = isPluginRolled ? Visibility.Collapsed : Visibility.Visible;
                    dp.Children.Add(errorText);
                }
                return;
            }
            // ---------------------------------

            // 2. Handle Data/Portal frames










            bool isRolled = frame.IsRolled?.ToString().ToLower() == "true";
            wpcont.Visibility = isRolled ? Visibility.Collapsed : Visibility.Visible;
            wpcont.Children.Clear();

            // 2a. Data frames (The complex logic)
            if (frame.ItemsType?.ToString() == "Data")
            {
                JArray items = null;
                bool tabsEnabled = frame.TabsEnabled?.ToString().ToLower() == "true";

                // Load Items (Tabs vs Main)
                if (tabsEnabled)
                {
                    try
                    {
                        var tabs = frame.Tabs as JArray ?? new JArray();
                        int currentTab = Convert.ToInt32(frame.CurrentTab?.ToString() ?? "0");
                        if (currentTab >= 0 && currentTab < tabs.Count)
                        {
                            var activeTab = tabs[currentTab] as JObject;
                            items = activeTab?["Items"] as JArray ?? new JArray();
                        }
                        else
                        {
                            items = frame.Items as JArray ?? new JArray();
                        }
                    }
                    catch { items = frame.Items as JArray ?? new JArray(); }
                }
                else
                {
                    items = frame.Items as JArray ?? new JArray();
                }

                if (items != null)
                {
                    // Sort
                    var sortedItems = items.OfType<JObject>()
                        .OrderBy(item => item["DisplayOrder"]?.Type == JTokenType.Integer ? item["DisplayOrder"].Value<int>() : 0)
                        .ToList();

                    foreach (dynamic icon in sortedItems)
                    {
                        // FIX: Pass 'frame' context for customization
                        AddIcon(icon, wpcont, frame);

                        StackPanel sp = wpcont.Children[wpcont.Children.Count - 1] as StackPanel;
                        if (sp != null)
                        {
                            // --- 1. DEFINE VARIABLES (Scope Fix) ---
                            // We extract these immediately so they are available for ALL blocks below
                            IDictionary<string, object> iconDict = icon is IDictionary<string, object> dict
                                ? dict : ((JObject)icon).ToObject<IDictionary<string, object>>();

                            string filePath = iconDict.ContainsKey("Filename") ? (string)iconDict["Filename"] : "Unknown";

                            // CRITICAL: Define these here to avoid CS0103 errors
                            bool isFolder = iconDict.ContainsKey("IsFolder") && (bool)iconDict["IsFolder"];
                            bool isLink = iconDict.ContainsKey("IsLink") && (bool)iconDict["IsLink"];

                            bool isNetwork = iconDict.TryGetValue("IsNetwork", out var networkFlag) && networkFlag is true;
                            string arguments = iconDict.TryGetValue("Arguments", out var argumentValue)
                                ? argumentValue?.ToString() : null;
                            ClickEventAdder(sp, filePath, isFolder, arguments);
                            RegisterIconTargetCheck(targetChecker, sp, filePath, isLink, isNetwork);

                            // --- 5. Attach Context Menu ---
                            AttachIconContextMenu(sp, icon, frame, win);
                        }
                    }
                }
            }
            // 2b. Portal frames
            else if (frame.ItemsType?.ToString() == "Portal")
            {
                try
                {
                    var portalManager = new PortalFramemanager(frame, wpcont);
                    _portalFrames[frame] = portalManager;
                    win.Closed += (s, e) =>
                    {
                        portalManager.Dispose();
                        _portalFrames.Remove(frame);
                    };

                    // --- BULLETPROOF FIX: Decoupled Sort Cycle on CTRL + Click ---
                    // We use the Window's PreviewMouseDown to fire BEFORE any UI is destroyed.
                    // We trace the Visual Tree to ensure the click hit empty space, not an icon.
                    win.PreviewMouseLeftButtonDown += (s, e) =>
                    {
                        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                        {
                            // --- STEP 6 FIX: Abort CTRL+Click background sorting completely if in Details/List View ---
                            if (portalManager.IsDetailsView) return;

                            DependencyObject parent = e.OriginalSource as DependencyObject;
                            bool isBackground = true;

                            while (parent != null && parent != win)
                            {
                                // Hit an icon? Abort and let the folder navigate!
                                if (parent is StackPanel sp && sp.Tag != null) { isBackground = false; break; }
                                // Hit a UI Control (Button, Scrollbar, Text, Title Label)? Abort!
                                if (parent is Button || parent is System.Windows.Controls.Primitives.ScrollBar || parent is TextBox || parent is Label || parent is TextBlock) { isBackground = false; break; }
                                // Hit the Nav Bar? Abort!
                                if (parent is Grid g && g.Tag?.ToString() == "PORTAL_NAV_BAR") { isBackground = false; break; }

                                // --- FIX: Safely step out of non-Visual text elements (like 'Run') ---
                                if (parent is FrameworkContentElement fce)
                                {
                                    parent = fce.Parent;
                                }
                                else if (parent is Visual || parent is System.Windows.Media.Media3D.Visual3D)
                                {
                                    parent = VisualTreeHelper.GetParent(parent);
                                }
                                else
                                {
                                    parent = null;
                                }
                            }

                            if (isBackground)
                            {
                                string newMode = portalManager.CycleSortMode();
                                ShowPortalToast(win, $"Sorted by: {newMode}");
                                e.Handled = true; // Stop event from triggering anything else
                            }
                        }
                    };
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                        $"Unable to initialize Portal frame '{frame.Title}': {ex.Message}");
                }
            }
        }
    }
}
