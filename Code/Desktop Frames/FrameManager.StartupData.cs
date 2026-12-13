using Desktop_Frames.Localization;
using Desktop_Frames.Plugins;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void LoadAndCreateFrames(TargetChecker targetChecker, bool animateStartup = false)
        {
            Layouts.LayoutManager.BeginLoad();
            // Get current program version from assembly
            string currentVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.0.0";

            // --- EXECUTABLE MIGRATION ---
            RegistryHelper.PerformRenameMigration();

            RegistryHelper.SetProgramManagementValues(currentVersion);

            // Refresh the active profile and shared preferences before constructing frames.
            FrameDataManager.Initialize();
            SettingsManager.LoadSettings();


            // --- NEW: Register internal plugins before loading frames ---
            PluginManager.Initialize();

            // --- ONE-TIME ALTGR KEYBOARD CONFLICT WARNING FOR EXISTING USERS ---
            if (!SettingsManager.AltGrWarningShown && SettingsManager.EnableProfileHotkeys)
            {
                // Check if they are actually using the problematic Ctrl+Alt combination
                string mods = SettingsManager.ProfileSwitchModifier?.ToLower() ?? "";
                if (mods.Contains("control") && mods.Contains("alt"))
                {
                    bool disableHotkeys = MessageBoxesManager.ShowCustomYesNoMessageBox(
                                  Strings.MsgConfirmDisableCtrlAltHotkeys,
                                  Strings.DlgKeyboardCheck,
                                  NotificationSound.NadaAlert); // Override the user's sound preference for this critical alert

                    if (disableHotkeys)
                    {
                        SettingsManager.EnableProfileHotkeys = false;
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings, "User opted to disable Ctrl+Alt profile hotkeys due to AltGr conflict.");
                    }
                }

                // Mark as shown so we never bother them again, regardless of their choice
                SettingsManager.AltGrWarningShown = true;
                SettingsManager.SaveSettings();
            }
            // -------------------------------------------------------------------

      
            // REMOVED: Legacy path override. 
            // FrameDataManager.Initialize() now sets the correct Profile path internally.

            // Below added for reload function
            _currentTargetChecker = targetChecker;


            InterCore.Initialize();

            _options = new
            {
                IsSnapEnabled = SettingsManager.IsSnapEnabled,
                ShowBackgroundImageOnPortalFences = SettingsManager.ShowBackgroundImageOnPortalFrames,
                Showintray = SettingsManager.ShowInTray,
                EnableSounds = SettingsManager.EnableSounds,
                TintValue = SettingsManager.TintValue,
                MenuTintValue = SettingsManager.MenuTintValue,
                MenuIcon = SettingsManager.MenuIcon,
                LockIcon = SettingsManager.LockIcon,
                SelectedColor = SettingsManager.SelectedColor,
                IsLogEnabled = SettingsManager.IsLogEnabled,
                singleClickToLaunch = SettingsManager.SingleClickToLaunch,
                LaunchEffect = SettingsManager.LaunchEffect,
                CheckNetworkPaths = false 
            };

            bool jsonLoadSuccessful = false;

            if (System.IO.File.Exists(FrameDataManager.JsonFilePath))
            {
                jsonLoadSuccessful = LoadFrameDataFromJson();
            }

            // If JSON loading failed or file doesn't exist, initialize with defaults
            if (!jsonLoadSuccessful || FrameDataManager.FrameData == null || FrameDataManager.FrameData.Count == 0)
            {
                InitializeDefaultFrame();
            }
            else
            {
                // Only migrate if we successfully loaded existing data
                MigrateLegacyJson();
            }

            // Clear any stuck transition states from previous session
            ClearAllTransitionStates();

            // Start emergency cleanup timer if not already running
            if (_transitionCleanupTimer == null)
            {
                _transitionCleanupTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(10) // Check every 10 seconds
                };
                _transitionCleanupTimer.Tick += (s, e) =>
                {
                    if (_framesInTransition.Count > 0)
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, $"Emergency cleanup: Found {_framesInTransition.Count} frames stuck in transition state");
                        ClearAllTransitionStates();
                    }
                };
                _transitionCleanupTimer.Start();
            }


            // ------------------------------------------------------------------
            // ORDER MATTERS. Do not swap these two calls back.
            //
            // LayoutManager.Initialize() runs ApplyData, which rewrites every
            // frame's X/Y/Width/UnrolledHeight from the saved layout snapshot.
            // Docked children are special: their Y is *derived* from their
            // parents' bottom edge (parent.Y + parent.Height + 10), not stored
            // independently. That derivation is the job of
            // FrameDataManager.RebuildDockingMap()'s self-heal pass.
            //
            // If RebuildDockingMap runs first, the self-heal uses the parent's
            // pre-layout UnrolledHeight, and then ApplyData clobbers the
            // child's freshly-healed Y with the snapshot's Y. When the
            // snapshot was captured while the parent was rolled up (the common
            // case when auto-roll is enabled), that snapshot Y is the *rolled*
            // Y — so the child renders inside the unrolled parent's body at
            // startup and only snaps into place once a cascade is triggered.
            //
            // Running RebuildDockingMap AFTER Initialize makes the self-heal
            // consume the layout's freshly-applied parent Y and UnrolledHeight,
            // so docked children start the session already sitting below their
            // parents' true bottom edges.
            // ------------------------------------------------------------------
            Layouts.LayoutManager.Initialize();

            // --- RESTORE PERSISTENT ACCORDION STACK LINKS FROM JSON ---
            FrameDataManager.RebuildDockingMap();

            var startupEffect = SettingsManager.TrayFrameVisibilityEffect;
            var reveal = animateStartup && SettingsManager.AnimateFramesOnStartup &&
                startupEffect != FrameVisibilityEffect.Instant && System.Windows.SystemParameters.ClientAreaAnimation
                    ? new FrameStartupReveal(startupEffect) : null;
            foreach (var frame in FrameDataManager.FrameData.ToList())
            {
                CreateFrameCore((object)frame, targetChecker, reveal);
            }
            Layouts.LayoutManager.CompleteLoad();
            reveal?.Start();

            // --- NEW: Initialize Auto-Hide Engine ---
            InitializeAutoHideTimer();

            // --- NEW: Initialize Desktop Icon Manager ---
            DesktopIconManager.Initialize();

            // --- BUG FIX: Enforce Profile Switching State ---
            // Strictly apply the incoming profile's setting. If false, we explicitly restore visibility!
            DesktopIconManager.SetDesktopIconsVisible(!SettingsManager.HideDesktopElementsOnStart);

            // Initialize Auto-Backup Timer
            BackupManager.InitializeAutoBackup();

        }


        private static void MigrateLegacyJson()
        {
            try
            {
                bool jsonModified = false;
                var validColors = new HashSet<string> { "Red", "Green", "Teal", "Blue", "Bismark", "White", "Beige", "Gray", "Black", "Purple", "Fuchsia", "Yellow", "Orange" };
                var validEffects = Enum.GetNames(typeof(LaunchEffectsManager.LaunchEffect)).ToHashSet();

                for (int i = 0; i < FrameDataManager.FrameData.Count; i++)
                {
                    dynamic frame = FrameDataManager.FrameData[i];
                    IDictionary<string, object> frameDict = frame is IDictionary<string, object> dict
                        ? dict : ((JObject)frame).ToObject<IDictionary<string, object>>();

                    // --- 1. CORE VALIDATION (VITAL) ---
                    // Add GUID if missing
                    if (!frameDict.ContainsKey("Id"))
                    {
                        frameDict["Id"] = Guid.NewGuid().ToString();
                        jsonModified = true;
                    }

                    // --- 2. PORTAL frame MIGRATION ---
                    if (frame.ItemsType?.ToString() == "Portal")
                    {
                        if (!frameDict.TryGetValue("IsFolder", out var folderFlag) ||
                            !string.Equals(folderFlag?.ToString(), "true", StringComparison.OrdinalIgnoreCase))
                        {
                            frameDict["IsFolder"] = true;
                            jsonModified = true;
                        }
                    }
                    else
                    {
                        var items = frame.Items as JArray ?? new JArray();
                        bool itemsModified = false;
                        foreach (var item in items)
                        {
                            var itemDict = item as JObject;
                            if (itemDict != null)
                            {
                                if (itemDict["IsFolder"] == null)
                                {
                                    string path = itemDict["Filename"]?.ToString();
                                    itemDict["IsFolder"] = System.IO.Directory.Exists(path);
                                    itemsModified = true;
                                }
                                // Ensure IsLink exists
                                if (!itemDict.ContainsKey("IsLink"))
                                {
                                    itemDict["IsLink"] = false;
                                    itemsModified = true;
                                }
                                // Ensure IsNetwork exists
                                if (!itemDict.ContainsKey("IsNetwork"))
                                {
                                    string fname = itemDict["Filename"]?.ToString() ?? "";
                                    itemDict["IsNetwork"] = IsNetworkPath(fname);
                                    itemsModified = true;
                                }
                                // Ensure AlwaysRunAsAdmin exists
                                if (!itemDict.ContainsKey("AlwaysRunAsAdmin"))
                                {
                                    itemDict["AlwaysRunAsAdmin"] = false;
                                    itemsModified = true;
                                }
                            }
                        }
                        if (itemsModified)
                        {
                            frameDict["Items"] = items;
                            jsonModified = true;
                        }
                    }

                    // --- 3. PROPERTY INITIALIZATION (DEFAULTS) ---
                    // Visuals
                    if (!frameDict.ContainsKey("IsLocked")) { frameDict["IsLocked"] = "false"; jsonModified = true; }
                    if (!frameDict.ContainsKey("IsRolled")) { frameDict["IsRolled"] = "false"; jsonModified = true; }
                    if (!frameDict.ContainsKey("AutoRoll")) { frameDict["AutoRoll"] = "false"; jsonModified = true; } // --- NEW ---
                    if (!frameDict.ContainsKey("AlwaysOnTop")) { frameDict["AlwaysOnTop"] = "false"; jsonModified = true; } // --- NEW ---
                    if (!frameDict.ContainsKey("UnrolledHeight"))
                    {
                        double height = frameDict.ContainsKey("Height") ? Convert.ToDouble(frameDict["Height"]) : 130;
                        frameDict["UnrolledHeight"] = height;
                        jsonModified = true;
                    }

                    if (!frameDict.ContainsKey("IconSize")) { frameDict["IconSize"] = "Medium"; jsonModified = true; }
                    if (!frameDict.ContainsKey("IconSpacing")) { frameDict["IconSpacing"] = 5; jsonModified = true; }
                    if (!frameDict.ContainsKey("CustomColor")) { frameDict["CustomColor"] = null; jsonModified = true; }
                    if (!frameDict.ContainsKey("CustomLaunchEffect")) { frameDict["CustomLaunchEffect"] = null; jsonModified = true; }
                    if (!frameDict.ContainsKey("IsHidden")) { frameDict["IsHidden"] = "false"; jsonModified = true; }

                    // Text
                    if (!frameDict.ContainsKey("TextColor")) { frameDict["TextColor"] = null; jsonModified = true; }
                    if (!frameDict.ContainsKey("TitleTextColor")) { frameDict["TitleTextColor"] = null; jsonModified = true; }
                    if (!frameDict.ContainsKey("TitleTextSize")) { frameDict["TitleTextSize"] = "Medium"; jsonModified = true; }
                    if (!frameDict.ContainsKey("BoldTitleText")) { frameDict["BoldTitleText"] = "false"; jsonModified = true; }
                    if (!frameDict.ContainsKey("DisableTextShadow")) { frameDict["DisableTextShadow"] = "false"; jsonModified = true; }
                    if (!frameDict.ContainsKey("GrayscaleIcons")) { frameDict["GrayscaleIcons"] = "false"; jsonModified = true; }

                    // Border
                    if (!frameDict.ContainsKey("FrameBorderColor")) { frameDict["FrameBorderColor"] = null; jsonModified = true; }
                    if (!frameDict.ContainsKey("FrameBorderThickness")) { frameDict["FrameBorderThickness"] = 2; jsonModified = true; }

                    // --- 4. TABS FEATURE (Structure Only, No Merge) ---
                    if (!frameDict.ContainsKey("TabsEnabled"))
                    {
                        frameDict["TabsEnabled"] = "false";
                        jsonModified = true;
                    }
                    if (!frameDict.ContainsKey("CurrentTab"))
                    {
                        frameDict["CurrentTab"] = 0;
                        jsonModified = true;
                    }
                    if (!frameDict.ContainsKey("Tabs"))
                    {
                        frameDict["Tabs"] = new JArray();
                        jsonModified = true;
                    }

                    // --- 5. TAB VALIDATION (Structure Repair) ---
                    // Ensure existing tabs have valid structure (Name, Items Array)
                    // but DO NOT move items around or merge lists.
                    var tabs = frameDict["Tabs"] as JArray ?? new JArray();
                    if (tabs.Count > 0)
                    {
                        bool tabsModified = false;
                        for (int t = 0; t < tabs.Count; t++)
                        {
                            var tab = tabs[t] as JObject;
                            if (tab == null) continue;

                            if (tab["TabName"] == null)
                            {
                                tab["TabName"] = $"Tab {t + 1}";
                                tabsModified = true;
                            }
                            if (tab["Items"] == null || !(tab["Items"] is JArray))
                            {
                                tab["Items"] = new JArray();
                                tabsModified = true;
                            }
                        }
                        if (tabsModified)
                        {
                            frameDict["Tabs"] = tabs;
                            jsonModified = true;
                        }
                    }

                    // Update Master List
                    FrameDataManager.FrameData[i] = JObject.FromObject(frameDict);
                }

                if (jsonModified)
                {
                    FrameDataManager.SaveFrameData();
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup, "Migrated fences.json with updated fields (Validations Only)");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Startup, $"Error migrating fences.json: {ex.Message}");
            }
        }


        private static bool LoadFrameDataFromJson()
        {
            try
            {
                string jsonContent = System.IO.File.ReadAllText(FrameDataManager.JsonFilePath);

                // Check if the file is empty or contains only whitespace
                if (string.IsNullOrWhiteSpace(jsonContent))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameCreation,
                        "JSON file is empty or contains only whitespace. Using default frame configuration.");
                    return false;
                }

                FrameDataManager.FrameData = JsonData.FrameList(jsonContent);
                return true;
            }
            catch (System.IO.IOException ioEx)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"IO error reading frames.json: {ioEx.Message}");
            }
            catch (UnauthorizedAccessException accessEx)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Access denied reading frames.json: {accessEx.Message}");
            }
            catch (JsonReaderException jsonEx)
            {
                // Handle malformed JSON (syntax errors, invalid characters, etc.)
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Malformed JSON detected in frames.json: {jsonEx.Message}");

                // Optionally, create a backup of the corrupted file
                CreateCorruptedFileBackup();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Unexpected error loading frames.json: {ex.Message}");
            }

            return false;
        }

        private static void CreateCorruptedFileBackup()
        {
            try
            {
                string backupPath = FrameDataManager.JsonFilePath + ".corrupted." + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                System.IO.File.Copy(FrameDataManager.JsonFilePath, backupPath, true);
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameCreation,
                    $"Created backup of corrupted JSON file: {backupPath}");
            }
            catch (Exception backupEx)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Failed to create backup of corrupted JSON file: {backupEx.Message}");
            }
        }




        private static void InitializeDefaultFrame()
        {
            try
            {
                // 1. Create the Standard Data Frames (For user icons)
                var dataFrame = new
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = Localization.Strings.NewFrameDefaultTitle,
                    X = 20.0,
                    Y = 20.0,
                    Width = 360.0,
                    Height = 180.0,
                    ItemsType = "Data",
                    Items = new JArray(),

                    // Defaults
                    IsLocked = "false",
                    IsHidden = "false",
                    IsRolled = "false",
                    AutoRoll = "false", // --- NEW: Auto Roll ---
                    AlwaysOnTop = "false", // --- NEW ---
                    UnrolledHeight = 130.0,
                    TabsEnabled = "false",
                    CurrentTab = 0,
                    Tabs = new JArray(),

                    // Visual Defaults
                    CustomColor = (string)null,
                    FrameBorderThickness = 2
                };


                // 2. Create the "Startup Tips" Note Frame
                const double startupNoteHeight = 390;
                var noteFrame = new
                {
                    Id = Guid.NewGuid().ToString(), // Unique ID
                    Title = "Desktop Frames + Startup Tips", // Explicit Name
                    X = 20.0,   // Positioned below the data frame
                    Y = 200.0,  // Data frame ends then this frame begins
                    Width = 555.0,
                    Height = startupNoteHeight,
                    ItemsType = "Note",
                    Items = new JArray(),

                    // Visuals from your spec
                    CustomColor = (string)null, // Default
                    TextColor = "Teal",         // Teal text

                    // Note Settings
                    NoteMarkup = NoteFramemanager.MarkdownMode,
                    NoteContent = """
                        ## WELCOME TO DESKTOP FRAMES +

                        *Give your shortcuts a home and keep a note close by.*

                        ### Get started

                        - [ ] **Drop a shortcut** into the frame above.
                        - [ ] **Name your frame.** `Ctrl+Click` its title, type a name, and press `Enter`.
                        - [ ] **Make a note.** Choose **New Note Frame** from the heart menu. To check off this task, click this note and change `- [ ]` to `- [x]`.

                        ### Handy gestures

                        - **Find a shortcut.** Triple-click empty space in a frame to open SpotSearch.
                        - **Save space.** Double-click a frame title to roll it up or open it again.
                        - **Set a reminder.** Choose **Alarm…** from this note’s title menu.

                        > **Tip:** Right-click a title to customize the frame. Right-click inside this note for **Markdown → Format**.
                        """,

                    NoteFontSize = "Medium",
                    NoteFontFamily = "Segoe UI",
                    WordWrap = "true",
                    SpellCheck = "false",

                    // Standard Properties
                    IsHidden = "false",
                    IsLocked = "false",
                    IsRolled = "false",
                    AutoRoll = "false", // --- NEW: Auto Roll ---
                    AlwaysOnTop = "false", // --- NEW ---
                    UnrolledHeight = startupNoteHeight,
                    BoldTitleText = "false",
                    DisableTextShadow = "false",
                    IconSize = "Medium",
                    IconSpacing = 5,
                    FrameBorderThickness = 2
                };

                // 3. Combine and Save
                var frames = new List<object> { dataFrame, noteFrame };
                string defaultJson = JsonConvert.SerializeObject(frames, Formatting.Indented);

                System.IO.File.WriteAllText(FrameDataManager.JsonFilePath, defaultJson);

                // Load into memory
                FrameDataManager.FrameData = JsonData.FrameList(defaultJson);

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameCreation,
                    "Initialized default configuration with Data Frame and Startup Tips");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Error initializing default frames: {ex.Message}");

                // Fallback to empty list if something explodes
                FrameDataManager.FrameData = new List<dynamic>();
            }
        }


    }
}
