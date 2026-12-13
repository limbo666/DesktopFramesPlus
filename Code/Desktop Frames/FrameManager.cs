using Desktop_Frames.Localization;
using IWshRuntimeLibrary;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.Arm;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using static System.Net.Mime.MediaTypeNames;
using Color = System.Drawing.Color;
using Desktop_Frames.Plugins; // --- NEW: Plugins Support ---

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        internal static readonly Thickness ContentInset = new Thickness(8);


        // -------------------------------

        // Temporary override flag for the "Screen Bound" button
        public static bool IsManualRepositioning = false;



        // --- WM_GETMINMAXINFO Implementation ---
        private const int WM_GETMINMAXINFO = 0x0024;

        private const int WM_SYSCOMMAND = 0x0112; // <--- NEW
        private const int SC_MAXIMIZE = 0xF030;   // <--- NEW

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);


        // Tracks temporary navigation paths for Portal frames. Key: frameId, Value: CurrentPath
        private static Dictionary<string, string> _portalNavigationStates = new Dictionary<string, string>();

        // Track icon state to prevent GDI leaks from constant re-extraction
        // Key: FilePath
        // Value: (LastWriteTime of the .lnk/file, IsBroken state)
        private static Dictionary<string, (DateTime LastWrite, bool IsBroken)> _iconStates = new Dictionary<string, (DateTime, bool)>();

        private static dynamic _options;
        private static Dictionary<dynamic, PortalFramemanager> _portalFrames = new Dictionary<dynamic, PortalFramemanager>();

        // --- NEW: Active Plugins Registry ---
        public static Dictionary<string, IFramePlugin> _activePlugins = new Dictionary<string, IFramePlugin>();

        // Stores heart TextBlock references for each frame to enable efficient ContextMenu updates
        private static readonly Dictionary<dynamic, TextBlock> _heartTextBlocks = new Dictionary<dynamic, TextBlock>();

        //resize feedback
        private static Window _sizeFeedbackWindow;
        private static System.Windows.Threading.DispatcherTimer _hideTimer;

        // Add near other static fields
        private static TargetChecker _currentTargetChecker;

        #region Auto-Hide frames Engine
        private static DispatcherTimer _masterAutoHideTimer;
        public static bool _areFramesAutoHidden = false;
        private static int _hideSequenceId = 0;

        #endregion

        // Track frame currently in rollup/rolldown transition to prevent event conflicts
        private static readonly HashSet<string> _framesInTransition = new HashSet<string>();
        // Emergency cleanup timer to prevent permanently stuck transition states
        private static System.Windows.Threading.DispatcherTimer _transitionCleanupTimer;

        // --- NEW: Auto Roll Tracking Engine ---
        //
        // _autoRolledFrames is the single source of truth for the *transient*
        // auto-roll state. It is deliberately kept separate from the JSON
        // "IsRolled" flag, because that flag represents the user's *manual*
        // roll intent and is expected to survive restarts. Auto-roll is a
        // runtime behavior: it rolls idle frames up and silently wakes them
        // on hover. If we wrote IsRolled="true" here, frames would come back
        // rolled up on next launch and would never wake on hover, which is
        // not what the feature is for.
        //
        // Because the state lives only in memory, other subsystems that
        // resize windows (most notably LayoutManager.ApplyWindows) must
        // explicitly consult this set before touching a frame's height.
        // IsFrameAutoRolled below is the supported way to do that.
        private static readonly HashSet<string> _autoRolledFrames = new HashSet<string>();
        private static readonly Dictionary<string, DispatcherTimer> _autoRollTimers = new Dictionary<string, DispatcherTimer>();
        // --------------------------------------

        /// <summary>
        /// Read-only query for the transient auto-roll state.
        ///
        /// LayoutManager calls this before applying a layout so it does not
        /// grow a rolled-up frame behind Framemanager's back. A frame that is
        /// auto-rolled has a header-height window and a collapsed
        /// WrapPanel; forcing its Height back to the unrolled value without
        /// also restoring the WrapPanel would leave the frame expanded and
        /// empty until the user happens to mouse over it.
        ///
        /// Safe to call from the UI thread only (the set is populated from
        /// DispatcherTimer ticks and mouse handlers, both of which run there).
        /// </summary>
        public static bool IsFrameAutoRolled(string frameId)
        {
            if (string.IsNullOrEmpty(frameId)) return false;
            return _autoRolledFrames.Contains(frameId);
        }
        // --------------------------------------

        public static void RefreshScrollbarSettings()
        {
            var allFrames = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>();
            foreach (var win in allFrames)
            {
                if (win.Tag is string id && _activePlugins.TryGetValue(id, out var plugin))
                {
                    plugin.RefreshScrollbarSettings();
                    continue;
                }

                var border = win.Content as Border;
                var dockPanel = border?.Child as DockPanel;
                var scrollViewer = dockPanel?.Children.OfType<ScrollViewer>().FirstOrDefault();

                if (scrollViewer != null)
                {
                    scrollViewer.VerticalScrollBarVisibility = SettingsManager.DisableFrameScrollbars ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
                    if (scrollViewer is DataFrameScrollViewer dataViewer && dataViewer.Content is DataFrameIconPanel icons)
                    {
                        icons.SetGridAlignment(SettingsManager.DataFrameIconAlignment);
                        dataViewer.RefreshOverflowControls();
                    }
                }
            }
        }

        private static int _registryMonitorTickCount = 0;


        /// <summary>
        /// Gets the next display order for new items
        /// </summary>
        private static int GetNextDisplayOrder(dynamic frame)
        {
            try
            {
                var items = frame.Items as JArray ?? new JArray();
                int maxOrder = items.Count > 0 ? items.Max(i => i["DisplayOrder"]?.Value<int>() ?? 0) : -1;
                return maxOrder + 1;
            }
            catch { return 0; }
        }

        public static List<dynamic> GetFrameData()
        {
            return FrameDataManager.FrameData;
        }

        /// <summary>
        /// Public access to portal frames dictionary for CustomizeFrameForm
        /// </summary>
        public static Dictionary<dynamic, PortalFramemanager> GetPortalFrames()
        {
            return _portalFrames;
        }





        internal static void OpenWorkspaceFrame(JObject frame) =>
            CreateFrame(frame, _currentTargetChecker ??= new TargetChecker(1000));

        internal static bool IsFrameInTransition(string id) => _framesInTransition.Contains(id);

        public static void CreateFrame(dynamic frame, TargetChecker targetChecker) =>
            CreateFrameCore((object)frame, targetChecker, null);

        private static void CreateFrameCore(dynamic frame, TargetChecker targetChecker, FrameStartupReveal? startupReveal)
        {

            // --- FIX: Declare Title TextBox EARLY ---
            TextBox titletb = new TextBox
            {
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Background = System.Windows.Media.Brushes.White,
                Foreground = System.Windows.Media.Brushes.Black,
                Padding = new Thickness(2)
            };

            // --- NEW: Declare Commit Action for robust saving ---
            Action CommitRename = null;
            // ---------------------------------------------------

            DockPanel dp = new DockPanel();
            // Get frame border color and thickness from frame data
            System.Windows.Media.Brush borderBrush = null;
            double borderThickness = 0;
            try
            {
                string borderColorName = frame.FrameBorderColor?.ToString();
                int customThickness = Convert.ToInt32(frame.FrameBorderThickness?.ToString() ?? "2");
                if (!string.IsNullOrEmpty(borderColorName))
                {
                    var borderColor = Utility.GetColorFromName(borderColorName);
                    borderBrush = new SolidColorBrush(borderColor);
                    borderThickness = customThickness; // Use custom thickness
                }
                else if (customThickness > 0)
                {
                    // Even without color, apply thickness with default color
                    borderBrush = new SolidColorBrush(System.Windows.Media.Colors.Gray);
                    borderThickness = customThickness;
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.General, $"Error applying border: {ex.Message}");
                borderBrush = null;
                borderThickness = 0;
            }
            Border cborder = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 0, 0, 0)),
                // --- APPLY HIDDEN SETTING: Sharp corners if enabled, otherwise default 6px round ---
                CornerRadius = SettingsManager.FramesWithNoRoundCorners ? new CornerRadius(0) : new CornerRadius(6),
                BorderBrush = borderBrush, // Apply border color
                BorderThickness = new Thickness(borderThickness), // Apply border thickness
                Child = dp
            };
            // Open SpotSearch on a triple-click.
            cborder.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 3)
                {
                    SearchFormManager.ToggleSearch();
                    e.Handled = true;
                }
            };


            TextBlock heart = CreateFrameHeartIcon((object)frame, titletb, () => CommitRename?.Invoke());
            TextBlock lockIcon = CreateFrameLockIcon((object)frame, titletb, () => CommitRename?.Invoke());

            // Create a Grid for the titlebar - move here to ensure it is created before mouse handler
            Grid titleGrid = new Grid { Background = System.Windows.Media.Brushes.Transparent };
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); // Col 0: Menu
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Col 1: Title
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Col 2: Filter
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); // Col 3: Lock

            // One strip paints behind both icons. Follow the frame's upper corners
            // so the tint stays inside the silhouette of rounded frames.
            var titleBackground = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 0, 0, 0)),
                CornerRadius = new CornerRadius(cborder.CornerRadius.TopLeft, cborder.CornerRadius.TopRight, 0, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumnSpan(titleBackground, titleGrid.ColumnDefinitions.Count);
            titleGrid.Children.Add(titleBackground);

                                                                                                                      // End of ctrl+click handler
            ContextMenu CnMnFramemanager = new FrameContextMenu((object)frame);

            MenuItem miNewnoteFrame = new MenuItem { Header = Strings.MenuNewNoteFrame };

            // --- NEW: Auto Roll Menu Item ---
            MenuItem miAutoRoll = new MenuItem { Header = Strings.MenuAutoRoll, IsCheckable = true };
            miAutoRoll.IsChecked = frame.AutoRoll?.ToString().ToLower() == "true";
            miAutoRoll.Click += (s, e) =>
            {
                UpdateFrameProperty(frame, "AutoRoll", miAutoRoll.IsChecked.ToString().ToLower(), $"Set Auto Roll to {miAutoRoll.IsChecked}");

                string? fId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(fId))
                {
                    var targetWin = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>().FirstOrDefault(w => w.Tag?.ToString() == fId);
                    ApplyFrameAutoRoll(fId, targetWin, miAutoRoll.IsChecked);
                }
            };
            CnMnFramemanager.Opened += (_, _) => miAutoRoll.IsChecked = frame.AutoRoll?.ToString().ToLower() == "true";
            CnMnFramemanager.Items.Add(miAutoRoll);

            // --- NEW: Always On Top Menu Item ---
            MenuItem miAlwaysOnTop = new MenuItem { Header = Strings.MenuAlwaysOnTop, IsCheckable = true };
            miAlwaysOnTop.IsChecked = frame.AlwaysOnTop?.ToString().ToLower() == "true";
            miAlwaysOnTop.Click += (s, e) =>
            {
                UpdateFrameProperty(frame, "AlwaysOnTop", miAlwaysOnTop.IsChecked.ToString().ToLower(), $"Set Always on Top to {miAlwaysOnTop.IsChecked}");
            };
            CnMnFramemanager.Items.Add(miAlwaysOnTop);

            CnMnFramemanager.Items.Add(new Separator());
            // --------------------------------

            MenuItem miHide = new MenuItem { Header = Strings.MenuHideFrame }; // New Hide Frame item
                                                                   
            CnMnFramemanager.Items.Add(miHide); // Add Hide Frame
                                                // Add Note Frame specific context menu items if this is a Note Frame
            if (frame.ItemsType?.ToString() == "Note")
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                    $"Adding Note frame context menu items for '{frame.Title}'");
                // We'll add the TextBox reference after the window is created
                // For now, just mark that this will need Note menu items
            }
            bool initiallyHidden = string.Equals(ReadFrameSetting((object)frame, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase);
            NonActivatingWindow win = new NonActivatingWindow
            {
                ContextMenu = CnMnFramemanager,
                AllowDrop = true,
                AllowsTransparency = true,
                Opacity = initiallyHidden || startupReveal != null ? 0 : 1,
                Background = System.Windows.Media.Brushes.Transparent,
                Title = frame.Title?.ToString() ?? "New Frame", // Handle null title
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Content = cborder,
                ResizeMode = NonActivatingWindow.GetFrameResizeMode(frame.IsLocked?.ToString().ToLower() == "true"),
                Topmost = frame.AlwaysOnTop?.ToString().ToLower() == "true", // --- NEW: Apply Always On Top ---
                Width = (double)frame.Width,
                Height = (double)frame.Height,
                Top = (double)frame.Y,
                Left = (double)frame.X,
                Tag = frame.Id?.ToString() ?? Guid.NewGuid().ToString() // Ensure ID exists
            };
            if (initiallyHidden || startupReveal != null) win.BeginGlobalVisibilityTransition();
            // Add Note frame specific context menu items after window creation
            if (ReadFrameSetting((object)frame, "ItemsType") == "Note" && win.Tag?.ToString() is { } alarmFrameId)
            {
                var headerActions = new StackPanel { Orientation = Orientation.Horizontal };
                var heartSlot = new Grid { Width = 30 };
                heartSlot.Children.Add(heart);
                headerActions.Children.Add(heartSlot);
                headerActions.Children.Add(new NoteAlarmBell(win, alarmFrameId, heart));
                titleGrid.ColumnDefinitions[0].Width = GridLength.Auto;
                // Reserve the same width opposite the heart and bell so the title stays centered.
                headerActions.SizeChanged += (_, e) =>
                    titleGrid.ColumnDefinitions[3].Width = new GridLength(e.NewSize.Width);
                titleGrid.Children.Add(headerActions);
            }
            else
                titleGrid.Children.Add(heart);
            var (miPasteItem, miClearDeadShortcuts, sepClearDead) = AddTitleMenuCommands(CnMnFramemanager, (object)frame, win);

            AttachInitialFrameState((object)frame, win, lockIcon, miHide);
            AttachFrameSizePersistence(win);
            win.KeyDown += (sender, e) =>
            {
                if (IconDragDropManager.IsLocalDragging && e.Key == Key.Escape)
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.UI, "Escape pressed during drag, cancelling operation");
                    IconDragDropManager.CancelDrag();
                    e.Handled = true;
                }


            };

            // --- NEW: Auto-Hide Interaction Hook ---
            string? usageFrameType = ReadFrameSetting((object)frame, "ItemsType");
            win.PreviewMouseDown += (s, e) =>
            {
                if (SettingsManager.AutoResetHideTimer) ResetAutoHideTimer();
                if (e.ChangedButton is MouseButton.Left or MouseButton.Right && UsageStatistics.Collect)
                    UsageStatistics.RecordFrame(ProfileManager.CurrentProfileName, win.Tag as string, usageFrameType);
            };
            win.PreviewMouseWheel += (s, e) => { if (SettingsManager.AutoResetHideTimer) ResetAutoHideTimer(); };

            Action<bool> ToggleOverlays = AttachReorderOverlay((object)frame, win);

            string? frameIdForTimer = SetupAutoRollTimer((object)frame, win);
            // ----------------------------------

            win.MouseEnter += (s, e) =>
            {
                if (SettingsManager.AutoResetHideTimer) ResetAutoHideTimer();

                WakeAutomaticallyRolledFrame(win, frameIdForTimer);
                // ------------------------------

                // --- BUG FIX: Event-Driven Overlay Trigger (Zero Polling) ---
                if (frame.ItemsType?.ToString() != "Portal")
                {
                    bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                    if (isCtrl) ToggleOverlays(true);
                }
            };

            win.MouseLeave += (s, e) =>
            {
                if (frame.ItemsType?.ToString() != "Portal")
                {
                    ToggleOverlays(false); // Instantly hide if mouse leaves the frame
                }

                RestartAutoRollAfterMouseLeave(frameIdForTimer);
                // ------------------------------
            };



            // Make window focusable for key events during drag
            win.Focusable = true;
            win.Show();



            // --- FIX START ---

            AttachNativeFrameSizeLimits(win);
            // --- FIX END ---





            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameCreation,
        $"Frame '{frame.Title}' successfully created and displayed");
  



            bool isBoldTitle = false;
            try
            {
                isBoldTitle = frame.BoldTitleText?.ToString().ToLower() == "true";
            }
            catch { /* Safe fallback */ }
            // Get title text color or use default white
            System.Windows.Media.Brush titleTextBrush = System.Windows.Media.Brushes.White; // Default
            try
            {
                string titleColorName = frame.TitleTextColor?.ToString();
                if (!string.IsNullOrEmpty(titleColorName))
                {
                    var titleColor = Utility.GetColorFromName(titleColorName);
                    titleTextBrush = new SolidColorBrush(titleColor);
                }
            }
            catch
            {
                titleTextBrush = System.Windows.Media.Brushes.White; // Fallback
            }
            double titleFontSize = GetTitleFontSize(ReadFrameSetting((object)frame, "TitleTextSize"));
            Label titlelabel = new Label
            {
                Name = "FrameTitleLabel",
                Content = frame.Title.ToString(),
                Foreground = titleTextBrush, // Changed from hardcoded White
                HorizontalContentAlignment = HorizontalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Cursor = Cursors.SizeAll,
                FontWeight = isBoldTitle ? FontWeights.Bold : FontWeights.Normal,
                FontSize = titleFontSize // Apply custom title text size
            };
            Grid.SetColumn(titlelabel, 1);
            titleGrid.Children.Add(titlelabel);

            AttachTitleMenuUpdates(CnMnFramemanager, (object)frame, win, titlelabel, titletb,
                miPasteItem, miClearDeadShortcuts, sepClearDead);

            Grid.SetColumn(titletb, 1);
            titleGrid.Children.Add(titletb);

            var (filterBar, filterAction) = BuildPortalFilter((object)frame, win, titleGrid);


            CommitRename = WireFrameTitleEditor((object)frame, win, titlelabel, titletb);

            // Move lockIcon to the Grid
            Grid.SetColumn(lockIcon, 3); // Moved to Column 3
            Grid.SetRow(lockIcon, 0);
            titleGrid.Children.Add(lockIcon);
            bool headerRolled = string.Equals(ReadFrameSetting((object)frame, "IsRolled"), "true", StringComparison.OrdinalIgnoreCase)
                || IsFrameAutoRolled(win.Tag?.ToString());
            bool headerLocked = string.Equals(ReadFrameSetting((object)frame, "IsLocked"), "true", StringComparison.OrdinalIgnoreCase);
            win.HeaderAppearance = new FrameHeaderAppearance(win, titleGrid, titleBackground, titlelabel, titletb,
                heart, lockIcon, filterAction, headerRolled, headerLocked);
            // Add the titleGrid to the DockPanel
            DockPanel.SetDock(titleGrid, Dock.Top);
            dp.Children.Add(titleGrid);
            RefreshRolledFrameHeight(win, (object)frame);
            if (filterBar != null)
            {
                DockPanel.SetDock(filterBar, Dock.Top);
                dp.Children.Add(filterBar);
            }




            // TABS FEATURE: Add TabStrip
            // We delegate to the shared method to ensure consistent "Scrollable" layout on startup.
            TabManager.RefreshTabStripUI(win, frame);

           string frameId = win.Tag?.ToString();
            if (string.IsNullOrEmpty(frameId))
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"Frame Id is missing for window '{win.Title}'");
                return;
            }
            dynamic currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
            if (currentFrame == null)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"Frame with Id '{frameId}' not found in FrameDataManager.FrameData");
                return;
            }
            bool isLocked = currentFrame.IsLocked?.ToString().ToLower() == "true";
            titlelabel.MouseDown += (sender, e) =>
            {
                // FIX: Directly call CommitRename logic
                if (titletb.IsVisible)
                {
                    CommitRename?.Invoke();
                    return;
                }

                if (e.ClickCount == 2)
                {
                    ToggleManualRoll(titlelabel, e);
                }
                else if (e.LeftButton == MouseButtonState.Pressed)
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                    {
                        // Rename frame (swapped from double-click)
                        titletb.Text = titlelabel.Content.ToString();
                        titlelabel.Visibility = Visibility.Collapsed;
                        titletb.Visibility = Visibility.Visible;
                        win.BeginKeyboardInteractiveEdit(titletb);
                        e.Handled = true;
                    }
                    else
                    {
                        string frameId = win.Tag?.ToString();
                        if (string.IsNullOrEmpty(frameId))
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"Frame Id is missing for window '{win.Title}' during MouseDown");
                            return;
                        }
                        dynamic currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                        if (currentFrame == null)
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"Frame with Id '{frameId}' not found in FrameDataManager.FrameData during MouseDown");
                            return;
                        }
                        bool isLocked = currentFrame.IsLocked?.ToString().ToLower() == "true";
                        if (!isLocked)
                        {
                            if (e.ChangedButton == MouseButton.Left && FrameMoveSession.TryStart(win, titlelabel))
                                e.Handled = true;
                        }
                        else
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"DragMove blocked for locked frame '{currentFrame.Title}'");
                        }
                    }
                }
            };



            //titletb.KeyDown += (sender, e) =>
            //{
            //    if (e.Key == Key.Enter)
            //    {
            //        string originalTitle = frame.Title.ToString();
            //        string newTitle = titletb.Text;

            //        // Process through InterCore for special triggers
            //        string finalTitle = InterCore.ProcessTitleChange(frame, newTitle, originalTitle);

            //        // --- FIX START: Update LIVE Data ---
            //        // Get the ID to find the fresh object in the global list
            //        string id = frame.Id?.ToString();
            //        var liveFrame = GetFrameData().FirstOrDefault(f => f.Id?.ToString() == id);

            //        if (liveFrame != null)
            //        {
            //            // Update the live object in the list
            //            // Handle both JObject (JSON) and ExpandoObject (New frame)
            //            if (liveFrame is Newtonsoft.Json.Linq.JObject jFrame)
            //                jFrame["Title"] = finalTitle;
            //            else
            //                liveFrame.Title = finalTitle;

            //            // Also update the local reference just in case
            //            frame.Title = finalTitle;
            //        }
            //        // --- FIX END ---

            //        // Update UI
            //        titlelabel.Content = finalTitle;
            //        win.Title = finalTitle;
            //        titletb.Visibility = Visibility.Collapsed;
            //        titlelabel.Visibility = Visibility.Visible;

            //        // Save the global list which now contains the updated title
            //        FrameDataManager.SaveFrameData();

            //        win.ShowActivated = false;
            //        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation, $"Exited edit mode via Enter, final title for frame: {finalTitle}");
            //        win.Focus();
            //    }
            //    else if (e.Key == Key.Escape)
            //    {
            //        // FIX: ESCAPE Logic (Cancel)
            //        titletb.Text = frame.Title.ToString(); // Revert text
            //        titletb.Visibility = Visibility.Collapsed;
            //        titlelabel.Visibility = Visibility.Visible;

            //        Keyboard.ClearFocus(); // Drop focus
            //        win.ShowActivated = false;
            //        e.Handled = true;

            //        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, "Rename cancelled via Escape");
            //    }
            //};

            //// 2. Handle Focus Loss (Auto-Save)
            //titletb.LostFocus += (sender, e) =>
            //{
            //    // Don't save if we are cancelling (Escape key handles UI)
            //    if (titletb.Visibility != Visibility.Visible) return;

            //    string originalTitle = frame.Title.ToString();
            //    string newTitle = titletb.Text;
            //    string finalTitle = InterCore.ProcessTitleChange(frame, newTitle, originalTitle);

            //    string id = frame.Id?.ToString();
            //    var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == id);

            //    if (liveFrame != null)
            //    {
            //        IDictionary<string, object> frameDict = liveFrame as IDictionary<string, object> ??
            //            ((JObject)liveFrame).ToObject<IDictionary<string, object>>();
            //        frameDict["Title"] = finalTitle;

            //        int index = FrameDataManager.FrameData.IndexOf(liveFrame);
            //        if (index >= 0) FrameDataManager.FrameData[index] = JObject.FromObject(frameDict);

            //        frame.Title = finalTitle;
            //    }

            //    titlelabel.Content = finalTitle;
            //    win.Title = finalTitle;
            //    titletb.Visibility = Visibility.Collapsed;
            //    titlelabel.Visibility = Visibility.Visible;

            //    FrameDataManager.SaveFrameData();

            //    win.ShowActivated = false;
            //    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Rename saved via LostFocus: {finalTitle}");
            //};






            var (wpcont, wpcontscr) = CreateFrameContentHost((object)frame, win, cborder, dp);

            AttachFrameDropHandlers((object)frame, win, wpcont, targetChecker);

            if (SettingsManager.EnableDimensionSnap)
            {
                win.SizeChanged += UpdateSizeFeedback;
            }






            InitializeFrameContent((object)frame, win, dp, wpcont, wpcontscr, targetChecker);
            // Add Note frame specific context menu items after content is initialized
            if (frame.ItemsType?.ToString() == "Note")
            {
                // Use a small delay to ensure the TextBox is fully created and added to the visual tree
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // Find the TextBox that was created in InitializeFrameContent()
                        var border = win.Content as Border;
                        var dockPanel = border?.Child as DockPanel;
                        var noteTextBox = dockPanel?.Children.OfType<TextBox>().FirstOrDefault();
                        if (noteTextBox != null)
                        {
                            NoteFramemanager.AddNoteContextMenuItems(CnMnFramemanager, frame, noteTextBox);
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                                $"Added Note context menu items for frame '{frame.Title}'");
                        }
                        else
                        {
                            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                                $"CRITICAL: Could not find TextBox for Note frame '{frame.Title}' - checking DockPanel children");
                            // Debug: Log what children actually exist
                            if (dockPanel != null)
                            {
                                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                                    $"DockPanel has {dockPanel.Children.Count} children:");
                                for (int i = 0; i < dockPanel.Children.Count; i++)
                                {
                                    var child = dockPanel.Children[i];
                                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                                        $" Child {i}: {child.GetType().Name}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                            $"Error adding Note context menu: {ex.Message}");
                    }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            SeasonalFrameScene.Attach(win, dp, headerRolled);
            win.Show();

            // Check for persistent Legendary Mode (Nikos or >:)
            string fTitle = frame.Title?.ToString() ?? "";
            if (fTitle == "Nikos" || fTitle == "Nikos Georgousis" || fTitle.Contains(">:"))
            {
                // Defer slightly to ensure window is loaded
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    // We call ProcessTitleChange to trigger the visual effect
                    InterCore.ProcessTitleChange(frame, fTitle, "");
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            {
                // Defer slightly to ensure window is loaded
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    // We call ProcessTitleChange with same names just to trigger the logic
                    InterCore.ProcessTitleChange(frame, frame.Title.ToString(), "");
                }), System.Windows.Threading.DispatcherPriority.Background);
            }







            // Apply custom color if present, otherwise let Utility handle the fallback
            string customColor = frame.CustomColor?.ToString();
            Utility.ApplyTintAndColorToFrame(win, customColor);
            targetChecker.Start();
            if (initiallyHidden)
            {
                win.Visibility = Visibility.Hidden;
                win.Opacity = 1;
                win.EndGlobalVisibilityTransition(false);
            }
            else startupReveal?.Add(win, _activePlugins.ContainsKey(win.Tag.ToString()));
        }

        internal static string ReadFrameSetting(object frame, string key)
        {
            if (frame is JObject json) return json[key]?.ToString();
            return frame is IDictionary<string, object> properties && properties.TryGetValue(key, out var value)
                ? value?.ToString() : null;
        }

        internal static double GetTitleFontSize(string size) => size switch
        {
            "Small" => 10,
            "Large" => 16,
            _ => 12
        };

        internal static double GetRolledFrameHeight(object frame, NonActivatingWindow? window = null)
        {
            const double minimumHeaderHeight = 27;
            double borderHeight;
            if (window?.Content is Border border)
            {
                borderHeight = border.BorderThickness.Top + border.BorderThickness.Bottom;
            }
            else
            {
                string thickness = ReadFrameSetting(frame, "FrameBorderThickness");
                borderHeight = thickness == null ? 4 :
                    int.TryParse(thickness, out int parsed) ? 2.0 * Math.Max(0, parsed) : 0;
            }

            double headerHeight = window?.HeaderAppearance?.MeasureHeight() ??
                (System.Windows.SystemFonts.MessageFontFamily.LineSpacing *
                    GetTitleFontSize(ReadFrameSetting(frame, "TitleTextSize")) + 10);
            return Math.Ceiling(Math.Max(minimumHeaderHeight, headerHeight) + borderHeight) + 1;
        }

        internal static void RefreshRolledFrameHeight(NonActivatingWindow window, object frame)
        {
            if (window.HeaderAppearance?.IsRolled == true && !IsFrameInTransition(window.Tag?.ToString()))
                window.Height = GetRolledFrameHeight(frame, window);
        }

        internal static WrapPanel FindFrameIconPanel(NonActivatingWindow window) => FindWrapPanel(window);

        // Safety method to ensure no frames are stuck in transition state
        public static void ClearAllTransitionStates()
        {
            if (_framesInTransition.Count > 0)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"Clearing {_framesInTransition.Count} stuck transition states");
                _framesInTransition.Clear();
            }
        }

        private static T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return parent as T;
        }








    }

}
