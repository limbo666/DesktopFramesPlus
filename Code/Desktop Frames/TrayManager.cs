using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;
using WinFormsMouseEventArgs = System.Windows.Forms.MouseEventArgs;


namespace Desktop_Frames
{
    public class TrayManager : IDisposable
    {
        private NotifyIcon _trayIcon;
      
        private bool _disposed;
        private static readonly List<HiddenFrame> HiddenFrames = new List<HiddenFrame>();
    
        private ToolStripMenuItem _showHiddenFramesItem;

        private ToolStripMenuItem _profilesMenuItem;
        public static TrayManager Instance { get; private set; } // Singleton instance

        private bool _areFramesTempHidden = false;
    
        private List<NonActivatingWindow> _tempHiddenFrames = new List<NonActivatingWindow>();

        private bool Showintray = SettingsManager.ShowInTray;

        private const int WM_NCLBUTTONDOWN = 0xA1;

        private const int HT_CAPTION = 0x2;

        private ToolStripMenuItem _automationMenuItem; //
        private ToolStripMenuItem _autoOrganizeMenuItem; // NEW

        private class HiddenFrame
        {
            public string Title { get; set; }
            public NonActivatingWindow Window { get; set; }
        }

        public void UpdateAutomationMenuCheck(bool isChecked)
        {
            if (_automationMenuItem != null)
            {
                // This prevents infinite loops by checking the value first
                if (_automationMenuItem.Checked != isChecked)
                {
                    _automationMenuItem.Checked = isChecked;
                }
            }
        }

        public void UpdateAutoOrganizeMenuCheck(bool isChecked)
        {
            if (_autoOrganizeMenuItem != null)
            {
                if (_autoOrganizeMenuItem.Checked != isChecked)
                {
                    _autoOrganizeMenuItem.Checked = isChecked;
                }
            }
        }

        public TrayManager()
        {
            // 3. Start Remote Info System (Runs 25s later)
            RemoteInfoManager.Initialize();

            Instance = this; // Set singleton instance
        }

        private void OnTrayIconDoubleClick(object sender, EventArgs e)
        {
			// 1. If the frame are officially hidden (either by timer or tray), wake them up!
			if (Framemanager._areFramesAutoHidden)
            {
                Framemanager.WakeUpFrames();
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, "Tray Double-Click: Woke up frames.");
            }
            // 2. Otherwise, they are visible, so force them into the official hidden state.
            else
            {
                Framemanager.ForceHideFrames();
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, "Tray Double-Click: Forced frames to hide.");
            }

            UpdateTrayIcon();
        }


        /// <summary>
        /// Handles single click on tray icon - checks for special key combination CTRL+ALT+SHIFT
        /// </summary>
        private void OnTrayIconClick(object sender, System.Windows.Forms.MouseEventArgs e)
        {
            try
            {
                // Only handle left click
                if (e.Button != MouseButtons.Left) return;

                // Check if CTRL+ALT+SHIFT are all pressed
                bool isCtrlPressed = (System.Windows.Forms.Control.ModifierKeys & Keys.Control) == Keys.Control;
                bool isAltPressed = (System.Windows.Forms.Control.ModifierKeys & Keys.Alt) == Keys.Alt;
                bool isShiftPressed = (System.Windows.Forms.Control.ModifierKeys & Keys.Shift) == Keys.Shift;

                if (isCtrlPressed && isAltPressed && isShiftPressed)
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                        "TrayIcon: CTRL+ALT+SHIFT+Click detected - Exporting registry values");

                    // Execute the registry export function
                    bool success = RegistryHelper.ExportProgramManagementValues();

                    if (success)
                    {
                        // Show notification that export was successful
                        _trayIcon.BalloonTipTitle = Strings.TrayExportDoneTitle;
                        _trayIcon.BalloonTipText = Strings.TrayExportDoneText;
                        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
                        _trayIcon.ShowBalloonTip(3000); // Show for 3 seconds

                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                            "TrayIcon: Registry values export completed successfully");
                    }
                    else
                    {
                        // Show error notification
                        _trayIcon.BalloonTipTitle = Strings.TrayExportFailedTitle;
                        _trayIcon.BalloonTipText = Strings.TrayExportFailedText;
                        _trayIcon.BalloonTipIcon = ToolTipIcon.Error;
                        _trayIcon.ShowBalloonTip(3000);

                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General,
                            "TrayIcon: Registry values export failed");
                    }
                }
                else
                {
                    // Log debug info about key states (only if at least one modifier is pressed)
                    if (isCtrlPressed || isAltPressed || isShiftPressed)
                    {
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI,
                            $"TrayIcon: Single click with modifiers - Ctrl:{isCtrlPressed}, Alt:{isAltPressed}, Shift:{isShiftPressed}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General,
                    $"TrayIcon: Error in click handler: {ex.Message}");
            }
        }

        private string GetFocusFrameHotkeyString()
        {
            try
            {
                string mod = SettingsManager.FocusFrameModifier ?? "";
                int key = SettingsManager.FocusFrameKey;

                if (string.IsNullOrWhiteSpace(mod) && key == 0) return "Not Set";

                List<string> parts = new List<string>();

                if (!string.IsNullOrWhiteSpace(mod))
                {
                    // Clean up the string to match standard UI format
                    string formattedMod = mod.Replace("Control", "Ctrl").Replace(", ", "+");
                    parts.Add(formattedMod);
                }

                if (key != 0)
                {
                    // FIX: Use System.Windows.Forms.Keys because it perfectly maps to Win32 Virtual Key codes
                    string keyStr = ((System.Windows.Forms.Keys)key).ToString();

                    // Clean up default enum names (converts "D1" to "1")
                    if (keyStr.StartsWith("D") && keyStr.Length == 2 && char.IsDigit(keyStr[1]))
                        keyStr = keyStr.Substring(1);

                    parts.Add(keyStr);
                }

                return string.Join("+", parts);
            }
            catch
            {
                return "Ctrl+Alt+Z"; // Safe fallback
            }
        }

        public void InitializeTray()
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;

            // Dispose old icon if re-initializing to prevent ghosting
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }

            _trayIcon = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(exePath),
                Visible = true,
                Text = $"Desktop Frames ({ProfileManager.CurrentProfileName})"
            };

            _trayIcon.DoubleClick += OnTrayIconDoubleClick;
            _trayIcon.MouseClick += OnTrayIconClick;

            // Explicitly detach and clear any existing context menu to prevent duplication
            if (_trayIcon.ContextMenuStrip != null)
            {
                var oldMenu = _trayIcon.ContextMenuStrip;
                _trayIcon.ContextMenuStrip = null;
                oldMenu.Dispose();
            }

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(Strings.MenuAbout, null, (s, e) => AboutFormManager.ShowAboutForm());
            trayMenu.Items.Add(Strings.MenuOptions, null, (s, e) => OptionsFormManager.ShowOptionsFormFromMenu(
                (System.Windows.Forms.Control.ModifierKeys & Keys.Control) != 0));
            trayMenu.Items.Add(new ToolStripSeparator());

            // Profiles Submenu
            _profilesMenuItem = new ToolStripMenuItem(Strings.TrayProfiles);
            trayMenu.Items.Add(_profilesMenuItem);

            // Standalone Automation Toggle with explicit Save
            _automationMenuItem = new ToolStripMenuItem(Strings.LblEnableProfileAutomation) { CheckOnClick = true };
            _automationMenuItem.Checked = SettingsManager.EnableProfileAutomation;
            _automationMenuItem.Click += (s, e) => {
                SettingsManager.EnableProfileAutomation = _automationMenuItem.Checked;
                try { SettingsManager.SaveSettings(); } catch { }
                if (SettingsManager.EnableProfileAutomation) AutomationManager.Start();
            };
            trayMenu.Items.Add(_automationMenuItem);

            trayMenu.Items.Add(new ToolStripSeparator());

            // --- SMART DESKTOP OPTIONS ---
            trayMenu.Items.Add(Strings.BtnSmartDesktopRules, null, (s, e) =>
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    new AutoOrganizeForm().ShowDialog();
                }));
            });

            _autoOrganizeMenuItem = new ToolStripMenuItem(Strings.OptAutoOrganize) { CheckOnClick = true };
            _autoOrganizeMenuItem.Checked = SettingsManager.EnableAutoOrganize;
            _autoOrganizeMenuItem.Click += (s, e) =>
            {
                SettingsManager.EnableAutoOrganize = _autoOrganizeMenuItem.Checked;
                try { SettingsManager.SaveSettings(); } catch { }

                if (SettingsManager.EnableAutoOrganize)
                    AutoOrganizeManager.Start();
                else
                    AutoOrganizeManager.Stop();
            };
            trayMenu.Items.Add(_autoOrganizeMenuItem);

            trayMenu.Items.Add(new ToolStripSeparator());
            // --- END SMART DESKTOP OPTIONS ---

            trayMenu.Items.Add(Strings.TrayReloadAllFrames, null, async (s, e) => { await reloadallFrames(); });

            trayMenu.Items.Add(new ToolStripSeparator());

            _showHiddenFramesItem = new ToolStripMenuItem(Strings.TrayShowHiddenFrames) { Enabled = false };
            trayMenu.Items.Add(_showHiddenFramesItem);
            var noteAlerts = new ToolStripMenuItem(Strings.Get("AlarmTray"));
            trayMenu.Items.Add(noteAlerts);
            trayMenu.Opening += (_, _) =>
            {
                foreach (var old in noteAlerts.DropDownItems.Cast<ToolStripItem>().ToArray())
                    old.Dispose();
                noteAlerts.DropDownItems.Clear();
                foreach (string id in NoteAlarms.AlertIds)
                {
                    string title = NoteAlarms.FrameSetting(NoteAlarms.FindNote(id), "Title");
                    noteAlerts.DropDownItems.Add(title, null, (_, _) =>
                    {
                        NoteAlarms.Acknowledge(id);
                        NoteAlarmWindow.Open(id);
                    });
                }
                noteAlerts.Visible = noteAlerts.DropDownItems.Count > 0;
            };

            string focusHotkeyStr = GetFocusFrameHotkeyString();
            trayMenu.Items.Add(Strings.Get("TrayFocusFrame", focusHotkeyStr), null, (s, e) =>
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    FrameFocusFormManager focusManager = new FrameFocusFormManager();
                    focusManager.ShowDialog();
                }));
            });

            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(Strings.MenuExit, null, (s, e) => App.RequestShutdown());

            _trayIcon.ContextMenuStrip = trayMenu;

            UpdateProfilesMenu();
            UpdateHiddenFramesMenu();
            UpdateTrayIcon();
        }


        public static async Task reloadallFrames()
        {
            var waitWindow = new System.Windows.Window
            {
                Title = "Desktop Frames +",
                Width = 300,
                Height = 150,
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
                WindowStyle = System.Windows.WindowStyle.None,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 249, 250)),
                AllowsTransparency = true,
                Topmost = true
            };

            var mainBorder = new System.Windows.Controls.Border
            {
                Background = System.Windows.Media.Brushes.White,
                CornerRadius = new System.Windows.CornerRadius(8),
                Margin = new System.Windows.Thickness(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = System.Windows.Media.Colors.Black,
                    Direction = 270,
                    ShadowDepth = 4,
                    Opacity = 0.15,
                    BlurRadius = 8
                }
            };

            var waitStack = new System.Windows.Controls.StackPanel
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Orientation = System.Windows.Controls.Orientation.Vertical
            };

            var titleText = new System.Windows.Controls.TextBlock
            {
                Text = "Desktop Frames +",
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 16,
                FontWeight = System.Windows.FontWeights.Medium,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(32, 33, 36)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new System.Windows.Thickness(0, 0, 0, 10)
            };
            waitStack.Children.Add(titleText);

            var logoImage = new System.Windows.Controls.Image
            {
                Width = 32,
                Height = 32,
                Margin = new System.Windows.Thickness(0, 0, 0, 10),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };

            // FIX 1: Properly dispose the extracted GDI Icon to prevent memory leaks
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var resourceStream = assembly.GetManifestResourceStream("Desktop_Frames.Resources.logo1.png");
                if (resourceStream != null)
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit();
                    bitmap.StreamSource = resourceStream;
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; // Important for stream closing
                    bitmap.EndInit();
                    bitmap.Freeze(); // Make it efficient
                    logoImage.Source = bitmap;
                    resourceStream.Dispose(); // Close stream
                }
                else
                {
                    string exePath = Assembly.GetEntryAssembly().Location;
                    using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (icon != null)
                            logoImage.Source = icon.ToImageSource();
                    }
                }
            }
            catch
            {
                // Fallback
                try
                {
                    string exePath = Assembly.GetEntryAssembly().Location;
                    using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (icon != null) logoImage.Source = icon.ToImageSource();
                    }
                }
                catch { }
            }
            waitStack.Children.Add(logoImage);

            var waitText = new System.Windows.Controls.TextBlock
            {
                Text = Strings.TrayReloadingFrames,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(95, 99, 104)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            waitStack.Children.Add(waitText);

            mainBorder.Child = waitStack;
            waitWindow.Content = mainBorder;
            waitWindow.Show();

            try
            {
                await Task.Run(async () =>
                {
                    // Allow UI to render the wait window
                    await Task.Delay(100);

                    await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        Framemanager.ReloadFrames();

                        // FIX 2: Force Garbage Collection
                        // Since we just closed heavy WPF windows, we force a collection to release 
                        // the memory immediately before loading new ones.
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                    });
                });
            }
            catch (Exception ex)
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxFormStatic(Strings.Get("MsgReloadFramesFailed", ex.Message), Strings.DlgError);
            }
            finally
            {
                waitWindow.Close();
                // Ensure the wait window itself is collected
                waitWindow = null;
                GC.Collect();
            }
        }


        internal static event Action? WorkspaceVisibilityChanged;

        internal static void SyncWorkspaceHiddenFrame(NonActivatingWindow frame, bool hidden) =>
            SyncWorkspaceHiddenFrames([frame], hidden, respectGlobalHide: false);

        internal static void SyncWorkspaceHiddenFrames(IEnumerable<NonActivatingWindow> frames, bool hidden,
            bool respectGlobalHide = true, bool animate = false)
        {
            foreach (var frame in frames)
            {
                bool interruptedPeek = FramePeek.Cancel(frame);
                string id = frame.Tag?.ToString();
                HiddenFrames.RemoveAll(entry => entry.Window.Tag?.ToString() == id);
                bool show = !hidden && (!respectGlobalHide || !Framemanager.AreFramesGloballyHidden);
                if (interruptedPeek)
                    FrameVisibilityTransition.Run(frame, show: false, FrameVisibilityEffect.Instant);
                if (hidden)
                {
                    HiddenFrames.Add(new HiddenFrame { Title = frame.Title, Window = frame });
                    if (animate && frame.IsVisible)
                        FrameVisibilityTransition.Run(frame, show: false, SettingsManager.TrayFrameVisibilityEffect);
                    else
                        frame.Visibility = Visibility.Hidden;
                }
                else if (show)
                {
                    if (animate)
                        FrameVisibilityTransition.Run(frame, show: true, SettingsManager.TrayFrameVisibilityEffect,
                            completed: () => Framemanager.RestoreWidgetTintAfterReveal(frame));
                    else
                    {
                        if ((respectGlobalHide || interruptedPeek) && frame.Opacity == 0) frame.Opacity = 1;
                        frame.Visibility = Visibility.Visible;
                    }
                }
            }
            Instance?.UpdateHiddenFramesMenu();
            Instance?.UpdateTrayIcon();
            WorkspaceVisibilityChanged?.Invoke();
        }

        internal static void ForgetDeletedFrame(NonActivatingWindow frame)
        {
            HiddenFrames.RemoveAll(entry => ReferenceEquals(entry.Window, frame));
            Instance?._tempHiddenFrames.Remove(frame);
            Instance?.UpdateHiddenFramesMenu();
            Instance?.UpdateTrayIcon();
        }

        public static void AddHiddenFrame(NonActivatingWindow frame)
        {
            if (frame == null) return;
            frame.Dispatcher.Invoke(() => SyncWorkspaceHiddenFrame(frame, hidden: true));
        }

        public static void ShowHiddenFrame(string title)
        {
            var entry = HiddenFrames.FirstOrDefault(f => f.Title == title);
            if (entry != null) ShowHiddenFrame(entry);
        }

        private static void ShowHiddenFrame(HiddenFrame entry)
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                var id = entry.Window.Tag?.ToString();
                if (string.IsNullOrEmpty(id) || !HiddenFrames.Contains(entry) || !Framemanager.RestoreHiddenFrame(id))
                    return;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Restored frame '{entry.Title}' from the tray");
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        public void UpdateHiddenFramesMenu()
        {
            if (_showHiddenFramesItem == null) return;

            _showHiddenFramesItem.DropDownItems.Clear();
            _showHiddenFramesItem.Enabled = HiddenFrames.Count > 0;

            foreach (var frame in HiddenFrames)
            {
                var menuItem = new ToolStripMenuItem(frame.Title);
                menuItem.Click += (s, e) => ShowHiddenFrame(frame);
                _showHiddenFramesItem.DropDownItems.Add(menuItem);
            }
        }


        public void UpdateProfilesMenu()
        {
            if (_profilesMenuItem == null) return;

            _profilesMenuItem.DropDownItems.Clear();
            string currentProfile = ProfileManager.CurrentProfileName;

            // Get sorted list of profiles
            var profiles = ProfileManager.GetProfiles();

            // 1. List Existing Profiles
            foreach (var profile in profiles)
            {
                // Format: "Default [0]" or "Work [1]"
                string label = $"{profile.Name} [{profile.Id}]";
                var item = new ToolStripMenuItem(label);

                if (string.Equals(profile.Name, currentProfile, StringComparison.OrdinalIgnoreCase))
                {
                    item.Checked = true;
                    item.Enabled = false; // Disable clicking the active one
                }
                else
                {
                    item.Click += (s, e) =>
                    {
                        ProfileManager.SwitchToProfile(profile.Name);
                        // Update the 'Home' profile so automation reverts to this manual choice later
                        ProfileManager.SetManualBaseProfile(profile.Name);
                        _trayIcon.Text = $"Desktop Frames ({profile.Name})";
                        UpdateProfilesMenu();
                    };
                }
                _profilesMenuItem.DropDownItems.Add(item);
            }

            _profilesMenuItem.DropDownItems.Add(new ToolStripSeparator());

            // 2. Quick Action: Create New Profile (Keep this for speed)
            var createItem = new ToolStripMenuItem(Strings.TrayCreateNewProfile);
            createItem.Click += (s, e) =>
            {
                string newName = Microsoft.VisualBasic.Interaction.InputBox("Enter name for new profile:", "New Profile");

                if (!string.IsNullOrWhiteSpace(newName))
                {
                    if (ProfileManager.CreateProfile(newName))
                    {
                        UpdateProfilesMenu();
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgProfileCreated", newName), Strings.DlgSuccess);
                    }
                    else
                    {
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgCreateProfileFailed, Strings.DlgError);
                    }
                }
            };
            _profilesMenuItem.DropDownItems.Add(createItem);

            // 3. Full UI: Manage Profiles (The new form)
            var manageItem = new ToolStripMenuItem(Strings.TrayManageProfiles);
            manageItem.Click += (s, e) =>
            {
                // Open the new Manager Window
                var form = new ProfileManagerForm();
                form.ShowDialog();

                // Refresh menu immediately after closing the manager
                // This ensures renames/reorders/deletes are reflected in the tray instantly
                UpdateProfilesMenu();
            };
            _profilesMenuItem.DropDownItems.Add(manageItem);
        }


        public void Dispose()
        {
            if (_disposed) return;
            _trayIcon?.Dispose();
            _disposed = true;
        }

        private Icon GenerateIconWithNumber(int count)
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            using (var baseIcon = Icon.ExtractAssociatedIcon(exePath))

            using (var bitmap = baseIcon.ToBitmap())
            using (var graphics = Graphics.FromImage(bitmap))
            {
                int circleDiameter = 24;
                int circleX = -4;
                int circleY = -1;

                var circleBrush = new SolidBrush(Color.FromArgb(230, 255, 153, 53));
                graphics.FillEllipse(circleBrush, circleX, circleY, circleDiameter, circleDiameter);

                var font = new Font("Calibri", 26, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
                var textBrush = new SolidBrush(Color.Navy);

                string text = count.ToString();
                var textSize = graphics.MeasureString(text, font);
                float textX = circleX + (circleDiameter - textSize.Width) / 2;
                float textY = circleY + (circleDiameter - textSize.Height) / 2;

                graphics.DrawString(text, font, textBrush, textX, textY);

                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        internal void ShowNoteAlarm()
        {
            var id = NoteAlarms.AlertIds.FirstOrDefault(id => NoteAlarmWindow.VisibleNote(id) == null);
            if (id != null)
                NoteAlarmWindow.Open(id, activate: false);
        }

        internal void ApplyTrayVisibility()
        {
            Showintray = SettingsManager.ShowInTray;
            UpdateTrayIcon();
        }

        public void UpdateTrayIcon()
        {
            if (Showintray == true)
            {
                // FIX: Update the tooltip text to match the current profile
                _trayIcon.Text = $"Desktop Frames + ({ProfileManager.CurrentProfileName})";

                if (HiddenFrames.Count > 0)
                {
                    _trayIcon.Icon = GenerateIconWithNumber(HiddenFrames.Count + _tempHiddenFrames.Count);
                }
                else
                {
                    string exePath = Process.GetCurrentProcess().MainModule.FileName;
                    _trayIcon.Icon = Icon.ExtractAssociatedIcon(exePath);
                }
                _trayIcon.Visible = true;
            }
            else
            {
                _trayIcon.Visible = false; // Properly hide the icon
            }
        }

		/// <summary>
		/// Clears all references to hidden frames. 
		/// Call this when switching profiles or reloading frames to prevent "Zombie" windows.
		/// </summary>
		// Add inside TrayManager class
		public void ClearHiddenFrames()
        {
            HiddenFrames.Clear();
            _tempHiddenFrames.Clear();
            _areFramesTempHidden = false;
            UpdateHiddenFramesMenu();
            UpdateTrayIcon();
        }



    }
}
