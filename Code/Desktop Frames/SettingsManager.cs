using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public enum IconVisibilityEffect
    {
        None, Glow, Shadow, Outline, AngelGlow, ColoredGlow, StrongShadow
    }

    public enum IdleFrameHeaderMode
    {
        AlwaysVisible, DimTitles, HideTitles
    }

    public enum NotificationSound
    {
        DefaultSound,
        DoubleDing,
        SmoothTickle,
        MessageDing,
        GentleDing,
        SoftDing,
        NadaAlert // Hidden sound for special events
    }

    /// <summary>
    /// Manages application settings with Strict "Hard Switch" Master support.
    /// </summary>
    public static class SettingsManager
    {
        // --- Properties ---
        public static bool EnableAutoBackup { get; set; } = true;
        public static DateTime LastAutoBackupDate { get; set; } = DateTime.MinValue;
        public static bool ShowPortalExtensions { get; set; } = false;
        public static bool NoWildcardsOnPortalFilter { get; set; } = false;
        public static bool IsSnapEnabled { get; set; } = true;
        internal const int MaximumSnapGap = 16;
        private const int DefaultFrameSnapGap = 10;
        public static int ScreenEdgeGap { get; set; }
        public static int FrameSnapGap { get; set; } = DefaultFrameSnapGap;
        public static bool ShowBackgroundImageOnPortalFrames { get; set; } = true;
        public static bool UseRecycleBin { get; set; } = true;
        public static bool ShowInTray { get; set; } = true;
        public static bool EnableSounds { get; set; } = true;
        public static bool EnableDesktopFrameDrawing { get; set; } = true;
        public static DesktopDrawModifier DesktopFrameDrawModifier { get; set; } = DesktopDrawModifier.ControlShift;
        public static NotificationSound NotificationSound { get; set; } = NotificationSound.DefaultSound;
        public static int TintValue { get; set; } = 85;
        public static int MenuTintValue { get; set; } = 30;
        public static IdleFrameHeaderMode IdleFrameHeaders { get; set; }
        public static int MenuIcon { get; set; } = 0;
        public static int LockIcon { get; set; } = 0;
        public static string SelectedColor { get; set; } = "Gray";
        public static FrameSurfaceStyle FrameSurface { get; set; } = FrameSurfaceStyle.Classic;
        public static string? FrameSurfacePreset { get; set; }
        public static bool IsLogEnabled { get; set; } = false;
        public static int MaxDisplayNameLength { get; set; } = 20;
        public static int PortalBackgroundOpacity { get; set; } = 30;
        public static bool EnableIconGlowEffect { get; set; } = true;
        public static bool DisableSingleInstance { get; set; } = false;
        public static bool DeletePreviousLogOnStart { get; set; } = false;
        public static bool EnableBackgroundValidationLogging
        {
            get => EnabledLogCategories.Contains(LogManager.LogCategory.BackgroundValidation);
            set => EnabledLogCategories = value
                ? EnabledLogCategories.Append(LogManager.LogCategory.BackgroundValidation).Distinct().ToList()
                : EnabledLogCategories.Where(category => category != LogManager.LogCategory.BackgroundValidation).ToList();
        }
        public static bool SuppressLaunchWarnings { get; set; } = false;
        public static System.Windows.HorizontalAlignment DataFrameIconAlignment { get; set; } = System.Windows.HorizontalAlignment.Center;
        public static IconHoverEffect IconHoverEffect { get; set; } = IconHoverEffect.Off;
        public static bool DisableFrameScrollbars { get; set; } = false;

        public static bool EnableChameleonMode { get; set; } = false;
        public static bool EnableProfileAutomation { get; set; } = false;

        public static bool EnableAutoOrganize { get; set; } = false;

        public static bool EnableAutoOrganizeNotifications { get; set; } = true;

        // --- NEW: Hidden Option for Manual Repositioning ---
        public static bool AllowAutoReposition { get; set; } = true;

        // --- NEW: Hidden Option for Square Corners ---
        public static bool FramesWithNoRoundCorners { get; set; } = false;

        // --- NEW: Icon Tint Option ---
        public static bool ApplyTintToIcons { get; set; } = false;

        // --- NEW: Context Menu Option ---
        public static bool EnableContextMenu { get; set; } = false;

        // Interface language. Empty means "follow Windows", which is what a
        // fresh installation does. Stored as a culture name ("it", "pt-BR").
        public static string Language { get; set; } = "";

        // --- NEW: Portal Details View Defaults ---
        public static string DefaultPortalView { get; set; } = "Icons"; // "Icons" or "Details"
        public static string GlobalFontFamily { get; set; } = "Segoe UI";
        public static int DefaultItemFontSize { get; set; } = 12;

        // --- NEW: Hidden Plugin Tier System ---
        // 0 = Disabled, 1 = Finalized, 2 = Experimental, 3 = In Development
        public static int PluginAvailabilityLevel { get; set; } = 1;

        // --- NEW: Auto-Hide Frames Options ---
        public static bool AutoHideFrames { get; set; } = false;
        public static FrameVisibilityEffect TrayFrameVisibilityEffect { get; set; } = FrameVisibilityEffect.Fade;
        public static bool AnimateFramesOnStartup { get; set; }
        public static FrameVisibilityEffect IdleFrameVisibilityEffect { get; set; } = FrameVisibilityEffect.Fade;
        public static int AutoHideTime { get; set; } = 60;
        public static bool AutoResetHideTimer { get; set; } = true;
        public static bool HideFlashEffect { get; set; } = true;

        // --- NEW: Desktop Icon Visibility ---
        public static bool HideDesktopElementsOnStart { get; set; } = false;
        public static bool HideDesktopElementsOnAllFramesHide { get; set; } = false;
        public static bool ShowDesktopDot { get; set; } = true;

        // --- NEW: Idle Fade-Out Settings ---
        public static bool FramesFadeOutFx { get; set; } = false;
        public static double FadeOutFxTargetAlpha { get; set; } = 0.3;
        public static int FadeOutTime { get; set; } = 5;

        // --- NEW: Hidden Auto-Roll Settings ---
        public static int AutoRollTime { get; set; } = 2;
        public static IconVisibilityEffect IconVisibilityEffect { get; set; } = IconVisibilityEffect.None;
        public static bool ExportShortcutsOnFrameDeletion { get; set; } = false;
        public static bool DeleteOriginalShortcutsOnDrop { get; set; } = false;
        public static bool EnableSpotSearchHotkey { get; set; } = true;

        public static bool EnableProfileHotkeys { get; set; } = false;
        public static bool AltGrWarningShown { get; set; } = false;
        public static bool EnableFocusFrameHotkey { get; set; } = true;
        public static int SpotSearchKey { get; set; } = 192;

        public static string SpotSearchModifier { get; set; } = "Control";
        public static bool EnableDimensionSnap { get; set; } = false;
        public static bool SingleClickToLaunch { get; set; } = true;
        public static IconDragModifier IconDragModifier { get; set; } = IconDragModifier.Control;
        public static ShortcutDropAction ShortcutDropAction { get; set; } = ShortcutDropAction.Copy;

      

        public static LaunchEffectsManager.LaunchEffect LaunchEffect { get; set; } = LaunchEffectsManager.LaunchEffect.Zoom;
        public static LogManager.LogLevel MinLogLevel { get; set; } = LogManager.LogLevel.Info;
        public static List<LogManager.LogCategory> EnabledLogCategories { get; set; } =
            LogManager.ReadSelection(null, legacy: false, legacyValidation: false);

        private static string _activeOptionsPath;

        private static JObject? _sharedBaseline;
        private static JObject? _profileBaseline;
        private static bool _usingMasterOptions;
        internal static string? SharedOptionsPath { get; private set; }

        public static void LoadSettings()
        {
            var store = AppOptionsStore.Current;
            var app = store.Load();
            string profilePath = ProfileManager.GetProfileFilePath("options.json");
            _usingMasterOptions = app.MasterOptions != null;
            _activeOptionsPath = _usingMasterOptions ? store.MasterFilePath : profilePath;
            JObject? profileOptions = app.MasterOptions;
            bool hydrate = !_usingMasterOptions;
            if (!_usingMasterOptions)
            {
                if (File.Exists(store.MasterFilePath))
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Could not read {store.MasterFilePath}. Using profile settings.");
                try { profileOptions = AppOptionsStore.ReadOptional(profilePath); }
                catch (Exception ex) when (AppOptionsStore.IsStorageError(ex))
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Could not read {profilePath}: {ex.Message}");
                    hydrate = false;
                }
            }

            SharedOptionsPath = _usingMasterOptions ? store.MasterFilePath : app.CanWrite ? store.FilePath : null;
            var effective = profileOptions == null ? new JObject() : (JObject)profileOptions.DeepClone();
            if (!_usingMasterOptions)
                foreach (string key in AppOptionsStore.SharedKeys)
                    effective[key] = app.Application[key]?.DeepClone();
            ApplyJsonToProperties(effective);
            GlassTuning.ReloadConfiguredPreset();
            DisableSingleInstance = app.AllowsMultipleInstances;
            _profileBaseline = JObject.FromObject(GetCurrentPropertiesAsObject());
            if (!int.TryParse(effective["LogCategoryVersion"]?.ToString(), out int logVersion) || logVersion < LogManager.CategoryVersion)
            {
                // Compare the migrated selection against what was actually stored, so the first save
                // writes the new version and can distinguish an explicit empty category selection.
                foreach (string key in new[] { "LogCategoryVersion", "EnabledLogCategories", "EnableBackgroundValidationLogging" })
                    _profileBaseline[key] = effective[key]?.DeepClone();
            }
            _sharedBaseline = _usingMasterOptions ? null : _profileBaseline;

            if (hydrate && app.CanWrite && (profileOptions == null || profileOptions.Count == 0))
            {
                try { SaveSettingsCore(hydrate: true); }
                catch (Exception ex) when (AppOptionsStore.IsStorageError(ex))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Could not initialize profile options: {ex.Message}");
                }
            }
        }

        public static void SaveSettings()
        {
            try { SaveSettingsStrict(); }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Failed to save settings: {ex.Message}");
            }
        }

        internal static void SaveSettingsStrict() => SaveSettingsCore(hydrate: false);

        private static void SaveSettingsCore(bool hydrate)
        {
            if (string.IsNullOrEmpty(_activeOptionsPath))
                _activeOptionsPath = ProfileManager.GetProfileFilePath("options.json");

            var current = JObject.FromObject(GetCurrentPropertiesAsObject());
            var sharedChanges = new JObject();
            var profileChanges = new JObject();
            foreach (var property in current.Properties())
            {
                if (_sharedBaseline != null && AppOptionsStore.SharedKeys.Contains(property.Name))
                {
                    if (!JToken.DeepEquals(_sharedBaseline[property.Name], property.Value))
                        sharedChanges[property.Name] = property.Value.DeepClone();
                    continue;
                }

                if (hydrate || _profileBaseline == null || !JToken.DeepEquals(_profileBaseline[property.Name], property.Value))
                    profileChanges[property.Name] = property.Value.DeepClone();
            }
            if (_usingMasterOptions)
            {
                if (!profileChanges.HasValues) return;
                AppOptionsStore.Current.UpdateMasterOptions(profileChanges);
                _profileBaseline = current;
                return;
            }

            if (!sharedChanges.HasValues && !profileChanges.HasValues) return;
            AppOptionsStore.Current.UpdateSettings(_activeOptionsPath, profileChanges, sharedChanges, hydrate);
            if (sharedChanges.HasValues)
            {
                _sharedBaseline = current;
                SharedOptionsPath = AppOptionsStore.Current.FilePath;
            }
            if (profileChanges.HasValues) _profileBaseline = current;
        }

        // --- Helpers ---

        internal static string ActiveOptionsPath => _activeOptionsPath;
        internal static object GetCurrentPropertiesAsObject()
        {
            return new
            {
                IsSnapEnabled,
                ScreenEdgeGap,
                FrameSnapGap,
                ShowBackgroundImageOnPortalFrames,
                ShowInTray,
                EnableSounds,
                EnableDesktopFrameDrawing,
                DesktopFrameDrawModifier = DesktopFrameDrawModifier.ToString(),
                NotificationSound = NotificationSound.ToString(),
                UseRecycleBin,
                TintValue,
                MenuTintValue,
                IdleFrameHeaders = IdleFrameHeaders.ToString(),
                MenuIcon,
                LockIcon,
                SelectedColor,
                FrameSurface = FrameSurface.ToString(),
                FrameSurfacePreset,
                IsLogEnabled,
                SingleClickToLaunch,
                EnableDimensionSnap,
                PortalBackgroundOpacity,
                MaxDisplayNameLength,
                EnableIconGlowEffect,
                IconVisibilityEffect = IconVisibilityEffect.ToString(),
                LaunchEffect = LaunchEffect.ToString(),
                MinLogLevel = MinLogLevel.ToString(),
                LogCategoryVersion = LogManager.CategoryVersion,
                EnabledLogCategories = EnabledLogCategories.Select(c => c.ToString()).ToList(),
                DeletePreviousLogOnStart,
                SuppressLaunchWarnings,
                EnableBackgroundValidationLogging,
                DisableSingleInstance,
                DisableFrameScrollbars,
                DataFrameIconAlignment = DataFrameIconAlignment.ToString(),
                IconHoverEffect = IconHoverEffect.ToString(),
                ExportShortcutsOnFrameDeletion,
                DeleteOriginalShortcutsOnDrop,
                IconDragModifier = IconDragModifier.ToString(),
                ShortcutDropAction = ShortcutDropAction.ToString(),
                EnableSpotSearchHotkey,
                SpotSearchKey,
                SpotSearchModifier,
                NoWildcardsOnPortalFilter,
                ShowPortalExtensions,
                EnableAutoBackup,
                LastAutoBackupDate,
                AutoRollTime,

                AllowAutoReposition,
                FramesWithNoRoundCorners,
                EnableProfileAutomation,
                EnableChameleonMode, 
                EnableAutoOrganize,
                EnableAutoOrganizeNotifications,
                // NEW
                ApplyTintToIcons,
                EnableContextMenu,
                DefaultPortalView,
                Language,
                GlobalFontFamily,
                DefaultItemFontSize,
                PluginAvailabilityLevel,

                // Auto-Hide
                AutoHideFrames,
                TrayFrameVisibilityEffect = TrayFrameVisibilityEffect.ToString(),
                AnimateFramesOnStartup,
                IdleFrameVisibilityEffect = IdleFrameVisibilityEffect.ToString(),
                AutoHideTime,
                AutoResetHideTimer,
                HideFlashEffect,
                // Desktop Icon Visibility
                HideDesktopElementsOnStart,
                HideDesktopElementsOnAllFramesHide,
                ShowDesktopDot,
                // Idle Fade-Out
                FramesFadeOutFx,
                FadeOutFxTargetAlpha,
                FadeOutTime,

                // Global Hotkeys
                EnableProfileHotkeys,
                AltGrWarningShown, // --- NEW ---
                EnableFocusFrameHotkey,
                ProfileSwitchModifier,
                ProfileSwitchKeys,
                ProfilePrevModifier,
                ProfilePrevKey,
                ProfileNextModifier,
                ProfileNextKey,
                FocusFrameModifier,
                FocusFrameKey
            };
        }

        private static void ApplyJsonToProperties(dynamic data)
        {
            try { EnableAutoBackup = data.EnableAutoBackup ?? false; } catch { EnableAutoBackup = false; }
            try { LastAutoBackupDate = data.LastAutoBackupDate ?? DateTime.MinValue; } catch { LastAutoBackupDate = DateTime.MinValue; }
            try { IsSnapEnabled = data.IsSnapEnabled ?? true; } catch { IsSnapEnabled = true; }
            try { ScreenEdgeGap = Math.Clamp((int?)data.ScreenEdgeGap ?? 0, 0, MaximumSnapGap); }
            catch { ScreenEdgeGap = 0; }
            try { FrameSnapGap = Math.Clamp((int?)data.FrameSnapGap ?? DefaultFrameSnapGap, 0, MaximumSnapGap); }
            catch { FrameSnapGap = DefaultFrameSnapGap; }
            try { ShowBackgroundImageOnPortalFrames = data.ShowBackgroundImageOnPortalFrames ?? true; } catch { ShowBackgroundImageOnPortalFrames = true; }
            try { ShowInTray = data.ShowInTray ?? true; } catch { ShowInTray = true; }
            try { EnableSounds = data.EnableSounds ?? true; } catch { EnableSounds = true; }
            try { EnableDesktopFrameDrawing = data.EnableDesktopFrameDrawing ?? true; } catch { EnableDesktopFrameDrawing = true; }
            DesktopFrameDrawModifier = ((JObject)data)["DesktopFrameDrawModifier"] is JValue { Type: JTokenType.String } drawModifier &&
                Enum.TryParse<DesktopDrawModifier>((string?)drawModifier, true, out var modifier) &&
                string.Equals((string?)drawModifier, modifier.ToString(), StringComparison.OrdinalIgnoreCase)
                    ? modifier : DesktopDrawModifier.ControlShift;

            // --- Notification Sound with Failsafe Logic ---
            try
            {
                string soundConfig = data.NotificationSound?.ToString();
                if (string.IsNullOrWhiteSpace(soundConfig)) soundConfig = "DefaultSound";

                string normalizedConfig = soundConfig.ToLower().Trim();

                // Allow "soundX" syntax and gracefully migrate old config names
                if (normalizedConfig == "sound0" || normalizedConfig == "classicwarning") NotificationSound = NotificationSound.DefaultSound;
                else if (normalizedConfig == "sound1" || normalizedConfig == "modernpop") NotificationSound = NotificationSound.DoubleDing;
                else if (normalizedConfig == "sound2" || normalizedConfig == "smoothsimple") NotificationSound = NotificationSound.SmoothTickle;
                else if (normalizedConfig == "sound3" || normalizedConfig == "studionotification") NotificationSound = NotificationSound.MessageDing;
                else if (normalizedConfig == "sound4") NotificationSound = NotificationSound.GentleDing;
                else if (normalizedConfig == "sound5") NotificationSound = NotificationSound.SoftDing;
                else if (Enum.TryParse<NotificationSound>(soundConfig, true, out NotificationSound parsedSound))
                    NotificationSound = parsedSound;
                else
                    NotificationSound = NotificationSound.DefaultSound;
            }
            catch { NotificationSound = NotificationSound.DefaultSound; }

            try { UseRecycleBin = data.UseRecycleBin ?? true; } catch { UseRecycleBin = true; }
            try { TintValue = data.TintValue ?? 85; } catch { TintValue = 85; }
            try { MenuTintValue = data.MenuTintValue ?? 30; } catch { MenuTintValue = 30; }
            try
            {
                IdleFrameHeaders = data.IdleFrameHeaders?.ToString() switch
                {
                    nameof(IdleFrameHeaderMode.DimTitles) => IdleFrameHeaderMode.DimTitles,
                    nameof(IdleFrameHeaderMode.HideTitles) => IdleFrameHeaderMode.HideTitles,
                    _ => IdleFrameHeaderMode.AlwaysVisible
                };
            }
            catch { IdleFrameHeaders = IdleFrameHeaderMode.AlwaysVisible; }
            try { MenuIcon = data.MenuIcon ?? 0; } catch { MenuIcon = 0; }
            try { LockIcon = data.LockIcon ?? 0; } catch { LockIcon = 0; }
            try { SelectedColor = data.SelectedColor ?? "Gray"; } catch { SelectedColor = "Gray"; }
            JToken? surface = ((JObject)data)["FrameSurface"];
            JToken? preset = ((JObject)data)["FrameSurfacePreset"];
            FrameSurfacePreset = preset?.Type == JTokenType.String ? (string?)preset : null;
            FrameSurface = (surface?.Type == JTokenType.String ? (string?)surface : null) switch
            {
                nameof(FrameSurfaceStyle.Frosted) => FrameSurfacePreset == null ? FrameSurfaceStyle.Crystal : FrameSurfaceStyle.Frosted,
                nameof(FrameSurfaceStyle.Crystal) => FrameSurfaceStyle.Crystal,
                _ => FrameSurfaceStyle.Classic
            };
            try { IsLogEnabled = data.IsLogEnabled ?? false; } catch { IsLogEnabled = false; }
            try { SingleClickToLaunch = data.SingleClickToLaunch ?? true; } catch { SingleClickToLaunch = true; }
            try { EnableDimensionSnap = data.EnableDimensionSnap ?? false; } catch { EnableDimensionSnap = false; }
            try { PortalBackgroundOpacity = data.PortalBackgroundOpacity ?? 30; } catch { PortalBackgroundOpacity = 30; }
            try { EnableIconGlowEffect = data.EnableIconGlowEffect ?? true; } catch { EnableIconGlowEffect = true; }
            JToken? iconAlignment = ((JObject)data)["DataFrameIconAlignment"];
            JToken? iconHover = ((JObject)data)["IconHoverEffect"];
            IconHoverEffect = (iconHover?.Type == JTokenType.String ? (string?)iconHover : null) switch
            {
                nameof(IconHoverEffect.Lift) => IconHoverEffect.Lift,
                nameof(IconHoverEffect.Zoom) => IconHoverEffect.Zoom,
                nameof(IconHoverEffect.Tilt) => IconHoverEffect.Tilt,
                nameof(IconHoverEffect.Bounce) => IconHoverEffect.Bounce,
                nameof(IconHoverEffect.Sway) => IconHoverEffect.Sway,
                nameof(IconHoverEffect.Pulse) => IconHoverEffect.Pulse,
                _ => IconHoverEffect.Off
            };
            DataFrameIconAlignment = (iconAlignment?.Type == JTokenType.String ? (string?)iconAlignment : null) switch
            {
                "Left" => System.Windows.HorizontalAlignment.Left,
                "Right" => System.Windows.HorizontalAlignment.Right,
                _ => System.Windows.HorizontalAlignment.Center
            };
            try { DisableFrameScrollbars = data.DisableFrameScrollbars ?? false; } catch { DisableFrameScrollbars = false; }
            try { ExportShortcutsOnFrameDeletion = data.ExportShortcutsOnFrameDeletion ?? false; } catch { ExportShortcutsOnFrameDeletion = false; }
            try { DeleteOriginalShortcutsOnDrop = data.DeleteOriginalShortcutsOnDrop ?? false; } catch { DeleteOriginalShortcutsOnDrop = false; }
            IconDragModifier = IconDragOptions.Parse(((JObject)data)["IconDragModifier"], IconDragModifier.Control);
            ShortcutDropAction = IconDragOptions.Parse(((JObject)data)["ShortcutDropAction"], ShortcutDropAction.Copy);
            try { EnableSpotSearchHotkey = data.EnableSpotSearchHotkey ?? true; } catch { EnableSpotSearchHotkey = true; }
            try { SpotSearchModifier = data.SpotSearchModifier?.ToString() ?? "Control"; } catch { SpotSearchModifier = "Control"; }
            try { ShowPortalExtensions = data.ShowPortalExtensions ?? false; } catch { ShowPortalExtensions = false; }
            try { NoWildcardsOnPortalFilter = data.NoWildcardsOnPortalFilter ?? false; } catch { NoWildcardsOnPortalFilter = false; }
            try { AutoRollTime = data.AutoRollTime ?? 2; } catch { AutoRollTime = 2; }

            try { AllowAutoReposition = data.AllowAutoReposition ?? true; } catch { AllowAutoReposition = true; }
            try { FramesWithNoRoundCorners = data.FramesWithNoRoundCorners ?? false; } catch { FramesWithNoRoundCorners = false; }
            try { EnableProfileAutomation = data.EnableProfileAutomation ?? false; } catch { EnableProfileAutomation = false; }
            try { EnableChameleonMode = data.EnableChameleonMode ?? false; } catch { EnableChameleonMode = false; } // 
            try { EnableAutoOrganize = data.EnableAutoOrganize ?? false; } catch { EnableAutoOrganize = false; }
            try { EnableAutoOrganizeNotifications = data.EnableAutoOrganizeNotifications ?? true; } catch { EnableAutoOrganizeNotifications = true; }

            // NEW
            try { ApplyTintToIcons = data.ApplyTintToIcons ?? false; } catch { ApplyTintToIcons = false; }
            try { EnableContextMenu = data.EnableContextMenu ?? false; } catch { EnableContextMenu = false; }
            try { DefaultPortalView = data.DefaultPortalView?.ToString() ?? "Icons"; } catch { DefaultPortalView = "Icons"; }
            try { Language = data.Language?.ToString() ?? ""; } catch { Language = ""; }
            try { GlobalFontFamily = data.GlobalFontFamily?.ToString() ?? "Segoe UI"; } catch { GlobalFontFamily = "Segoe UI"; }
            try { DefaultItemFontSize = data.DefaultItemFontSize ?? 12; } catch { DefaultItemFontSize = 12; }
            try { PluginAvailabilityLevel = data.PluginAvailabilityLevel ?? 1; } catch { PluginAvailabilityLevel = 1; }

            // Auto-Hide
            try { AutoHideFrames = data.AutoHideFrames ?? false; } catch { AutoHideFrames = false; }
            TrayFrameVisibilityEffect = ReadVisibilityEffect(((JObject)data)["TrayFrameVisibilityEffect"]);
            try { AnimateFramesOnStartup = data.AnimateFramesOnStartup ?? false; } catch { AnimateFramesOnStartup = false; }
            IdleFrameVisibilityEffect = ReadVisibilityEffect(((JObject)data)["IdleFrameVisibilityEffect"]);
            try { AutoHideTime = data.AutoHideTime ?? 60; } catch { AutoHideTime = 60; }
            try { AutoResetHideTimer = data.AutoResetHideTimer ?? true; } catch { AutoResetHideTimer = true; }
            try { HideFlashEffect = data.HideFlashEffect ?? true; } catch { HideFlashEffect = true; }

            // Desktop Icon Visibility
            try { HideDesktopElementsOnStart = data.HideDesktopElementsOnStart ?? false; } catch { HideDesktopElementsOnStart = false; }
            try { HideDesktopElementsOnAllFramesHide = data.HideDesktopElementsOnAllFramesHide ?? false; } catch { HideDesktopElementsOnAllFramesHide = false; }
            try { ShowDesktopDot = data.ShowDesktopDot ?? true; } catch { ShowDesktopDot = true; }

            // Idle Fade-Out
            try { FramesFadeOutFx = data.FramesFadeOutFx ?? false; } catch { FramesFadeOutFx = false; }
            try { FadeOutFxTargetAlpha = data.FadeOutFxTargetAlpha ?? 0.3; } catch { FadeOutFxTargetAlpha = 0.3; }
            try { FadeOutTime = data.FadeOutTime ?? 5; } catch { FadeOutTime = 5; }

            try { SpotSearchKey = ParseKey(data.SpotSearchKey); } catch { SpotSearchKey = 192; }

      

            try
            {
                int value = data.MaxDisplayNameLength ?? 20;
                MaxDisplayNameLength = Math.Max(5, Math.Min(50, value));
            }
            catch { MaxDisplayNameLength = 20; }

            try { DisableSingleInstance = data.DisableSingleInstance ?? false; } catch { DisableSingleInstance = false; }

            try
            {
                string effectName = data.IconVisibilityEffect?.ToString() ?? "None";
                if (Enum.TryParse<IconVisibilityEffect>(effectName, true, out IconVisibilityEffect parsedEffect))
                    IconVisibilityEffect = parsedEffect;
                else
                    IconVisibilityEffect = IconVisibilityEffect.None;
            }
            catch { IconVisibilityEffect = IconVisibilityEffect.None; }

            try
            {
                LaunchEffect = data.LaunchEffect != null
                    ? Enum.Parse(typeof(LaunchEffectsManager.LaunchEffect), data.LaunchEffect.ToString())
                    : LaunchEffectsManager.LaunchEffect.Zoom;
            }
            catch { LaunchEffect = LaunchEffectsManager.LaunchEffect.Zoom; }

            try { DeletePreviousLogOnStart = data.DeletePreviousLogOnStart ?? false; } catch { DeletePreviousLogOnStart = false; }
            try { SuppressLaunchWarnings = data.SuppressLaunchWarnings ?? false; } catch { SuppressLaunchWarnings = false; }
            MinLogLevel = Enum.TryParse((string?)data.MinLogLevel?.ToString(), ignoreCase: true, out LogManager.LogLevel level)
                && Enum.IsDefined(level) ? level : LogManager.LogLevel.Info;
            bool legacy = !int.TryParse((string?)data.LogCategoryVersion?.ToString(), out int version) || version < LogManager.CategoryVersion;
            bool legacyValidation = legacy && bool.TryParse((string?)data.EnableBackgroundValidationLogging?.ToString(), out bool validation) && validation;
            var selection = data.EnabledLogCategories as JArray;
            EnabledLogCategories = LogManager.ReadSelection(selection?.Where(entry => entry.Type == JTokenType.String)
                .Select(entry => entry.ToString()).ToArray(), legacy, legacyValidation);


            // Global Hotkeys
            // --- FIX: Read existing, but default to false for fresh installs ---
            try { EnableProfileHotkeys = data.EnableProfileHotkeys ?? false; } catch { EnableProfileHotkeys = false; }
            try { AltGrWarningShown = data.AltGrWarningShown ?? false; } catch { AltGrWarningShown = false; }
            try { EnableFocusFrameHotkey = data.EnableFocusFrameHotkey ?? true; } catch { EnableFocusFrameHotkey = true; }
            try { if (data.ProfileSwitchModifier != null) ProfileSwitchModifier = data.ProfileSwitchModifier.ToString(); } catch { }
            try { if (data.ProfileSwitchKeys != null) ProfileSwitchKeys = ((JArray)data.ProfileSwitchKeys).Select(x => (int)x).ToArray(); } catch { }
            try { if (data.ProfilePrevModifier != null) ProfilePrevModifier = data.ProfilePrevModifier.ToString(); } catch { }
            try { if (data.ProfilePrevKey != null) ProfilePrevKey = (int)data.ProfilePrevKey; } catch { }
            try { if (data.ProfileNextModifier != null) ProfileNextModifier = data.ProfileNextModifier.ToString(); } catch { }
            try { if (data.ProfileNextKey != null) ProfileNextKey = (int)data.ProfileNextKey; } catch { }
            try { if (data.FocusFrameModifier != null) FocusFrameModifier = data.FocusFrameModifier.ToString(); } catch { }
            try { if (data.FocusFrameKey != null) FocusFrameKey = (int)data.FocusFrameKey; } catch { }

            SanitizeHotkeys(); // Ensure nulls or invalid manual edits are safely overwritten
        }

        private static FrameVisibilityEffect ReadVisibilityEffect(JToken? value)
        {
            string? name = value?.Type == JTokenType.String ? (string?)value : null;
            return Enum.TryParse<FrameVisibilityEffect>(name, true, out var effect) &&
                effect != FrameVisibilityEffect.Origami3D &&
                string.Equals(name, effect.ToString(), StringComparison.OrdinalIgnoreCase)
                    ? effect : FrameVisibilityEffect.Fade;
        }

        private static int ParseKey(dynamic value)
        {
            if (value == null) return 192;
            if (int.TryParse(value.ToString(), out int code)) return code;
            string keyName = value.ToString().ToLower().Trim();
            return keyName switch { "~" => 192, "tilde" => 192, "space" => 32, "q" => 81, "f1" => 112, _ => 192 };
        }

        public static void SetMinLogLevel(LogManager.LogLevel level)
        {
            MinLogLevel = level;
            SaveSettings();
        }

        public static void SetEnabledLogCategories(List<LogManager.LogCategory> categories)
        {
            EnabledLogCategories = categories;
            SaveSettingsStrict();
        }

        #region Global Hotkey Configurations
        public static string ProfileSwitchModifier { get; set; } = "Control, Alt";
        public static int[] ProfileSwitchKeys { get; set; } = new int[] { 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39 }; // Defaults to standard 0-9

        public static string ProfilePrevModifier { get; set; } = "Control, Alt";
        public static int ProfilePrevKey { get; set; } = 0xBC; // Default: VK_OEM_COMMA

        public static string ProfileNextModifier { get; set; } = "Control, Alt";
        public static int ProfileNextKey { get; set; } = 0xBE; // Default: VK_OEM_PERIOD

        public static string FocusFrameModifier { get; set; } = "Control, Alt";
        public static int FocusFrameKey { get; set; } = 0x5A; // Default: VK_Z

        /// <summary>
        /// Validates and repairs hotkey configuration to prevent hook crashes from manual JSON edits.
        /// </summary>
        public static void SanitizeHotkeys()
        {
            // Ensure modifiers aren't completely blank or null
            if (string.IsNullOrWhiteSpace(ProfileSwitchModifier)) ProfileSwitchModifier = "Control, Alt";
            if (string.IsNullOrWhiteSpace(ProfilePrevModifier)) ProfilePrevModifier = "Control, Alt";
            if (string.IsNullOrWhiteSpace(ProfileNextModifier)) ProfileNextModifier = "Control, Alt";
            if (string.IsNullOrWhiteSpace(FocusFrameModifier)) FocusFrameModifier = "Control, Alt";

            // Fallback for missing or broken Profile Switch Array
            if (ProfileSwitchKeys == null || ProfileSwitchKeys.Length < 10)
                ProfileSwitchKeys = new int[] { 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39 };

            // Fallback for totally invalid Virtual Key codes (must be within 0x01 and 0xFE)
            if (ProfilePrevKey <= 0 || ProfilePrevKey > 254) ProfilePrevKey = 0xBC;
            if (ProfileNextKey <= 0 || ProfileNextKey > 254) ProfileNextKey = 0xBE;
            if (FocusFrameKey <= 0 || FocusFrameKey > 254) FocusFrameKey = 0x5A;
        }

        #endregion

    }


}
