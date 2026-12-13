using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Desktop_Frames.Localization;

namespace Desktop_Frames
{
    /// <summary>
    /// Manages multi-profile support, directory paths, and ID-based navigation.
    /// Acts as the central authority for where files are stored.
    /// </summary>
    public static class ProfileManager
    {
        private static List<AutomationRule> _automationRules = new List<AutomationRule>();
        private static string _manualBaseProfile = "Default";

        public static List<AutomationRule> AutomationRules => _automationRules;
        public static string ManualBaseProfile => _manualBaseProfile;

        // NEW OPTION: Display OSD on switch
        public static bool DisplayProfileNameOnSwitch { get; set; } = false;

        public static void SetManualBaseProfile(string name) => _manualBaseProfile = name;

        private static string _appBaseDir;
        private static string _profilesRootDir;
        private static string _currentProfileName = "Default";

        // System Files
        private const string MASTER_OPTIONS_FILE = "MasterOptions.json";

        // Internal cache of profile metadata
        private static List<ProfileInfo> _profileCache = new List<ProfileInfo>();
        private static JObject _savedMetadata = new JObject();

        public class ProfileInfo
        {
            public string Name { get; set; }
            public int Id { get; set; }
        }

        // Profile Specific Files/Folders to Migrate
        private static readonly string[] FILES_TO_MOVE = { "frames.json", "fences.json", "options.json" };
        private static readonly string[] FOLDERS_TO_MOVE = { "Shortcuts", "Temp Shortcuts", "Last Fence Deleted", "CopiedItem", "Backups" };

        public static string CurrentProfileName => _currentProfileName;

        public static string CurrentProfileDir
        {
            get
            {
                string path = Path.Combine(_profilesRootDir, _currentProfileName);
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                return path;
            }
        }

        static ProfileManager()
        {
            _appBaseDir = AppContext.BaseDirectory;
            _profilesRootDir = Path.Combine(_appBaseDir, "Profiles");
        }

        public static void Initialize()
        {
            try
            {
                // 1. Check Migration
                // ====================================================================
                // [LEGACY "FENCES" MIGRATION - DO NOT REMOVE]
                // ====================================================================
                bool legacyDataExists = File.Exists(Path.Combine(_appBaseDir, "fences.json")) || File.Exists(Path.Combine(_appBaseDir, "frames.json"));
                bool profilesDirExists = Directory.Exists(_profilesRootDir);

                if (legacyDataExists && !profilesDirExists)
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Profiles, "Legacy data detected. Migrating...");
                    MigrateLegacyData();
                }

                // 2. Ensure Root Exists
                if (!Directory.Exists(_profilesRootDir)) Directory.CreateDirectory(_profilesRootDir);

                // 3. Load & Sanitize
                LoadAndSanitizeConfig();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Profiles, $"Profile System Initialized. Active: {_currentProfileName} (ID: {GetProfileId(_currentProfileName)})");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Profile Init Failed: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgProfileSystemError", ex.Message), Strings.DlgCriticalError);
            }
        }

        // --- CORE LOGIC: ID & JSON MANAGEMENT ---
        private static void LoadAndSanitizeConfig()
        {
            JObject config = AppOptionsStore.Current.Load().Profiles;
            _savedMetadata = (JObject)config.DeepClone();
            bool saveNeeded = false;

            // 2. Get Physical Folders
            var actualFolders = Directory.GetDirectories(_profilesRootDir)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (actualFolders.Count == 0)
            {
                Directory.CreateDirectory(Path.Combine(_profilesRootDir, "Default"));
                actualFolders.Add("Default");
                File.WriteAllText(Path.Combine(_profilesRootDir, "Default", "frames.json"), "[]");
                File.WriteAllText(Path.Combine(_profilesRootDir, "Default", "options.json"), "{}");
            }

            // 3. Parse JSON Profiles
            _profileCache.Clear();
            var jsonProfiles = config["Profiles"] as JArray ?? new JArray();
            var usedIds = new HashSet<int>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var token in jsonProfiles)
            {
                if (token is not JObject item) { saveNeeded = true; continue; }
                string name = item["Name"]?.ToString();
                if (!int.TryParse(item["Id"]?.ToString(), out int id)) id = -1;

                if (!string.IsNullOrEmpty(name) && actualFolders.Contains(name) && usedNames.Add(name))
                {
                    if (id < 0 || usedIds.Contains(id)) { id = -1; saveNeeded = true; }
                    if (id >= 0) usedIds.Add(id);
                    _profileCache.Add(new ProfileInfo { Name = name, Id = id });
                }
                else saveNeeded = true;
            }

            // 4. Add Missing Folders
            foreach (string folder in actualFolders)
            {
                if (!_profileCache.Any(p => p.Name.Equals(folder, StringComparison.OrdinalIgnoreCase)))
                {
                    _profileCache.Add(new ProfileInfo { Name = folder, Id = -1 });
                    saveNeeded = true;
                }
            }

            // 5. Assign IDs
            int nextId = 0;
            foreach (var profile in _profileCache.Where(p => p.Id == -1).OrderBy(p => p.Name))
            {
                while (usedIds.Contains(nextId)) nextId++;
                profile.Id = nextId;
                usedIds.Add(nextId);
                saveNeeded = true;
            }

            // 6. Set Active Profile
            string active = config["ActiveProfile"]?.ToString();
            if (string.IsNullOrEmpty(active) || !actualFolders.Contains(active))
            {
                active = _profileCache.OrderBy(p => p.Id).FirstOrDefault()?.Name ?? "Default";
                saveNeeded = true;
            }
            _currentProfileName = active;

            _automationRules = new List<AutomationRule>();
            if (config["AutomationRules"] is JArray automationRules)
                foreach (var rule in automationRules.OfType<JObject>())
                {
                    try
                    {
                        if (rule.ToObject<AutomationRule>() is { } item &&
                            !string.IsNullOrWhiteSpace(item.ProcessName) && !string.IsNullOrWhiteSpace(item.TargetProfile))
                            _automationRules.Add(item);
                    }
                    catch (Newtonsoft.Json.JsonException) { }
                }
            _manualBaseProfile = _currentProfileName;

            // --- NEW: Sanitize Display Option ---
            if (!bool.TryParse(config["DisplayProfileNameOnSwitch"]?.ToString(), out bool displayName))
            {
                DisplayProfileNameOnSwitch = false; // Default off
                saveNeeded = true;
            }
            else
            {
                DisplayProfileNameOnSwitch = displayName;
            }

            if (saveNeeded) SaveConfigInternal();
        }

        public static void SaveConfigInternal()
        {
            try
            {
                JObject config = new JObject();
                config["ActiveProfile"] = _currentProfileName;
                config["DisplayProfileNameOnSwitch"] = DisplayProfileNameOnSwitch; // Save the option

                JArray profilesArr = new JArray();
                foreach (var p in _profileCache.OrderBy(x => x.Id))
                {
                    JObject pObj = new JObject();
                    pObj["Name"] = p.Name;
                    pObj["Id"] = p.Id;
                    profilesArr.Add(pObj);
                }
                config["Profiles"] = profilesArr;

                if (_automationRules != null && _automationRules.Count > 0)
                {
                    config["AutomationRules"] = JArray.FromObject(_automationRules);
                }

                var changes = new JObject();
                foreach (var property in config.Properties())
                    if (!JToken.DeepEquals(property.Value, _savedMetadata[property.Name]))
                        changes[property.Name] = property.Value.DeepClone();
                string remove = config["AutomationRules"] == null && _savedMetadata["AutomationRules"] != null
                    ? "AutomationRules" : null;
                if (!changes.HasValues && remove == null) return;
                changes["LastModified"] = DateTime.Now.ToString("o");
                AppOptionsStore.Current.UpdateProfiles(changes, remove);
                _savedMetadata = config;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Failed to save AppOptions profiles: {ex.Message}");
            }
        }

        // --- PUBLIC API ---

        public static List<ProfileInfo> GetProfiles()
        {
            return _profileCache.OrderBy(p => p.Id).ToList();
        }

        public static int GetProfileId(string name)
        {
            var p = _profileCache.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return p?.Id ?? -1;
        }

        public static bool CreateProfile(string profileName)
        {
            try
            {
                var invalid = Path.GetInvalidFileNameChars();
                if (profileName.Any(c => invalid.Contains(c))) return false;

                string newProfilePath = Path.Combine(_profilesRootDir, profileName);
                if (Directory.Exists(newProfilePath)) return false;

                Directory.CreateDirectory(newProfilePath);
                Directory.CreateDirectory(Path.Combine(newProfilePath, "Shortcuts"));

                File.WriteAllText(Path.Combine(newProfilePath, "frames.json"), "[]");
                File.WriteAllText(Path.Combine(newProfilePath, "options.json"), "{}");

                LoadAndSanitizeConfig();
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Profiles, $"Created new profile: {profileName}");
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Error creating profile: {ex.Message}");
                return false;
            }
        }


        // --- PHASE 4: PROFILE OPERATIONS (Rename, Delete, Reorder) ---
        public static bool RenameProfile(string oldName, string newName)
        {
            try
            {
                if (string.Equals(oldName, _currentProfileName, StringComparison.OrdinalIgnoreCase)) return false;

                var invalid = Path.GetInvalidFileNameChars();
                if (newName.Any(c => invalid.Contains(c))) return false;

                string oldDir = Path.Combine(_profilesRootDir, oldName);
                string newDir = Path.Combine(_profilesRootDir, newName);

                if (!Directory.Exists(oldDir)) return false;
                if (Directory.Exists(newDir)) return false;

                Directory.Move(oldDir, newDir);
                UsageStatistics.RenameProfile(oldName, newName);

                var pInfo = _profileCache.FirstOrDefault(p => p.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase));
                if (pInfo != null) pInfo.Name = newName;

                // Update Rules
                bool rulesChanged = false;
                foreach (var rule in _automationRules)
                {
                    if (string.Equals(rule.TargetProfile, oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        rule.TargetProfile = newName;
                        rulesChanged = true;
                    }
                }

                if (string.Equals(_manualBaseProfile, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    _manualBaseProfile = newName;
                }

                SaveConfigInternal();
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Rename failed: {ex.Message}");
                return false;
            }
        }

        public static bool DeleteProfile(string profileName)
        {
            try
            {
                if (string.Equals(profileName, _currentProfileName, StringComparison.OrdinalIgnoreCase)) return false;
                if (_profileCache.Count <= 1) return false;

                string targetDir = Path.Combine(_profilesRootDir, profileName);
                if (!Directory.Exists(targetDir)) return false;

                Directory.Delete(targetDir, true);
                UsageStatistics.RemoveProfile(profileName);

                var profile = _profileCache.FirstOrDefault(p => p.Name.Equals(profileName, StringComparison.OrdinalIgnoreCase));
                if (profile != null)
                {
                    _profileCache.Remove(profile);
                    SaveConfigInternal();
                }
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Delete failed: {ex.Message}");
                return false;
            }
        }


        public static void SwapProfileIds(string nameA, string nameB)
        {
            var pA = _profileCache.FirstOrDefault(p => p.Name.Equals(nameA, StringComparison.OrdinalIgnoreCase));
            var pB = _profileCache.FirstOrDefault(p => p.Name.Equals(nameB, StringComparison.OrdinalIgnoreCase));

            if (pA != null && pB != null)
            {
                int temp = pA.Id;
                pA.Id = pB.Id;
                pB.Id = temp;
                SaveConfigInternal();
            }
        }

        public static void SwitchToProfile(string profileName) =>
            SwitchToProfile(profileName, runEnterHook: true, userInitiated: true);

        internal static void SwitchToProfile(string profileName, bool runEnterHook, bool userInitiated = false)
        {
            if (string.Equals(_currentProfileName, profileName, StringComparison.OrdinalIgnoreCase)) return;

            string targetDir = Path.Combine(_profilesRootDir, profileName);
            if (!Directory.Exists(targetDir)) return;

            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Profiles, $"SWITCHING PROFILE: {_currentProfileName} -> {profileName}");

            // --- CRITICAL FIX: Close Ghost Windows ---
            // Close auxiliary windows to prevent them from persisting data from the previous profile
            try
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    // List of window types to close
                    var ghostWindows = new HashSet<string>
                    {
                        "TextFormatFormManager",
                        "SearchFormManager",
                        "IconPickerDialog",
                        "EditShortcutWindow",
                        nameof(CustomFrameCommandWindow),
                        "CustomizeFrameFormManager"
                    };

                    // Get all windows as a list to avoid enumeration errors during close
                    var openWindows = Application.Current.Windows.OfType<Window>().ToList();

                    foreach (var win in openWindows)
                    {
                        if (ghostWindows.Contains(win.GetType().Name))
                        {
                            try
                            {
                                win.Close();
                                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Profiles, $"Closed ghost window: {win.GetType().Name}");
                            }
                            catch { }
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Profiles, $"Error cleaning ghost windows: {ex.Message}");
            }
            // ----------------------------------------

            if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;
            Layouts.LayoutManager.FlushWindowEdits();
            AutoOrganizeManager.Stop();
            NoteAlarms.Stop();
            _currentProfileName = profileName;
            SaveConfigInternal();

            System.IO.Directory.SetCurrentDirectory(CurrentProfileDir);
            FrameDataManager.Initialize();
            SettingsManager.LoadSettings();

            // --- CRITICAL FIX: CLEAR BEFORE RELOAD ---
            // 1. Clear the old profile's hidden fences FIRST
            if (TrayManager.Instance != null)
            {
                TrayManager.Instance.ClearHiddenFrames();
            }



            // 2. NOW load the new fences (which will re-populate the list correctly)
            Framemanager.ReloadFrames();
            NoteAlarms.LoadActiveProfile();
            AutoOrganizeManager.Initialize();
            if (userInitiated) UsageStatistics.RecordProfile(profileName);
            // -----------------------------------------

            if (TrayManager.Instance != null)
            {
                // --- THE FIX IS HERE ---
                // Kill the zombies BEFORE updating the UI
               // TrayManager.Instance.ClearHiddenFrames();
                // -----------------------

                TrayManager.Instance.UpdateTrayIcon();
                TrayManager.Instance.UpdateProfilesMenu();
            }

            // --- Hook Trigger ---
            try
            {
                string hookScript = Path.Combine(targetDir, "on_enter.bat");
                if (runEnterHook && File.Exists(hookScript))
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = hookScript,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                    };
                    System.Diagnostics.Process.Start(psi);
                }
            }
            catch { }

            // --- NEW: OSD Popup ---
            if (DisplayProfileNameOnSwitch)
            {
                ShowProfileSwitchOSD(profileName);


            }
        }
        private static void ShowProfileSwitchOSD(string profileName)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                try
                {
                    Window osd = new Window
                    {
                        WindowStyle = WindowStyle.None,
                        AllowsTransparency = true,
                        Background = Brushes.Transparent,
                        Topmost = true,
                        ShowInTaskbar = false,
                        SizeToContent = SizeToContent.WidthAndHeight,
                        WindowStartupLocation = WindowStartupLocation.Manual,
                        Focusable = false,
                        IsHitTestVisible = false
                    };

                    // --- UNIFIED UI REPLACEMENT ---
                    // Replaced manual Border/TextBlock with the Centralized Factory
                    osd.Content = MessageBoxesManager.CreateUnifiedMessage($"Profile: {profileName}");
                    // -----------------------------

                    osd.Loaded += (s, e) =>
                    {
                        double screenWidth = SystemParameters.PrimaryScreenWidth;
                        double screenHeight = SystemParameters.PrimaryScreenHeight;
                        double windowWidth = osd.ActualWidth;
                        double windowHeight = osd.ActualHeight;

                        osd.Left = (screenWidth - windowWidth) / 2;
                        // Move up by 150px from center (Preserved your logic)
                        osd.Top = ((screenHeight - windowHeight) / 2) - 150;
                    };

                    osd.Show();

                    DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();
                        osd.Close();
                    };
                    timer.Start();
                }
                catch { }
            });
        }
        //private static void ShowProfileSwitchOSD(string profileName)
        //{
        //    Application.Current.Dispatcher.Invoke(() =>
        //    {
        //        try
        //        {
        //            Window osd = new Window
        //            {
        //                WindowStyle = WindowStyle.None,
        //                AllowsTransparency = true,
        //                Background = Brushes.Transparent,
        //                Topmost = true,
        //                ShowInTaskbar = false,
        //                SizeToContent = SizeToContent.WidthAndHeight,
        //                // CHANGED: Use Manual location to offset slightly up
        //                WindowStartupLocation = WindowStartupLocation.Manual,
        //                Focusable = false,
        //                IsHitTestVisible = false
        //            };

        //            Border border = new Border
        //            {
        //                Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)),
        //                CornerRadius = new CornerRadius(10),
        //                Padding = new Thickness(40, 20, 40, 20),
        //                Margin = new Thickness(20),
        //                Effect = new DropShadowEffect { BlurRadius = 15, ShadowDepth = 0, Color = Colors.Black, Opacity = 0.5 }
        //            };

        //            TextBlock text = new TextBlock
        //            {
        //                Text = $"Profile: {profileName}",
        //                Foreground = Brushes.White,
        //                FontSize = 24,
        //                FontFamily = new FontFamily("Segoe UI"),
        //                FontWeight = FontWeights.Bold,
        //                TextAlignment = TextAlignment.Center
        //            };

        //            border.Child = text;
        //            osd.Content = border;

        //            // Calculate Position: Center Horizontally, but Higher Vertically
        //            osd.Loaded += (s, e) =>
        //            {
        //                double screenWidth = SystemParameters.PrimaryScreenWidth;
        //                double screenHeight = SystemParameters.PrimaryScreenHeight;
        //                double windowWidth = osd.ActualWidth;
        //                double windowHeight = osd.ActualHeight;

        //                osd.Left = (screenWidth - windowWidth) / 2;
        //                // Move up by 150px from center
        //                osd.Top = ((screenHeight - windowHeight) / 2) - 150;
        //            };

        //            osd.Show();

        //            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        //            timer.Tick += (s, e) =>
        //            {
        //                timer.Stop();
        //                osd.Close();
        //            };
        //            timer.Start();
        //        }
        //        catch { }
        //    });
        //}

        public static void SwitchToNextProfile()
        {
            NavigateProfile(1);
        }

        public static void SwitchToPreviousProfile()
        {
            NavigateProfile(-1);
        }

        public static void SwitchToProfileById(int id)
        {
            var target = _profileCache.FirstOrDefault(p => p.Id == id);
            if (target != null)
            {
                SwitchToProfile(target.Name);
            }
            else
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Profiles, $"Hotkey ignored: No profile with ID {id}");
            }
        }

        private static void NavigateProfile(int direction)
        {
            var sorted = _profileCache.OrderBy(p => p.Id).ToList();
            if (sorted.Count <= 1) return;

            int currentIndex = sorted.FindIndex(p => p.Name.Equals(_currentProfileName, StringComparison.OrdinalIgnoreCase));
            if (currentIndex < 0) currentIndex = 0;

            int newIndex = currentIndex + direction;

            if (newIndex >= sorted.Count) newIndex = 0;
            if (newIndex < 0) newIndex = sorted.Count - 1;

            SwitchToProfile(sorted[newIndex].Name);
        }

        private static void MigrateLegacyData()
        {
            try
            {
                string defaultProfileDir = Path.Combine(_profilesRootDir, "Default");
                Directory.CreateDirectory(defaultProfileDir);

                foreach (string file in FILES_TO_MOVE)
                {
                    string source = Path.Combine(_appBaseDir, file);
                    string dest = Path.Combine(defaultProfileDir, file);
                    if (File.Exists(source)) File.Move(source, dest);
                }

                foreach (string folder in FOLDERS_TO_MOVE)
                {
                    string source = Path.Combine(_appBaseDir, folder);
                    string dest = Path.Combine(defaultProfileDir, folder);
                    if (Directory.Exists(source)) Directory.Move(source, dest);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Migration failed: {ex.Message}. Manual intervention required.");
            }
        }

        public static string GetProfileFilePath(string filename)
        {
            return Path.Combine(CurrentProfileDir, filename);
        }

        public static string GetMasterOptionsJson()
        {
            string masterPath = Path.Combine(_appBaseDir, MASTER_OPTIONS_FILE);
            if (File.Exists(masterPath))
            {
                try { return File.ReadAllText(masterPath); } catch { }
            }
            return null;
        }
    }


    public class AutomationRule
    {
        public string ProcessName { get; set; }
        public string TargetProfile { get; set; }
        public int DelaySeconds { get; set; } = 0;
        public bool IsPersisted { get; set; } = false;
    }
}
