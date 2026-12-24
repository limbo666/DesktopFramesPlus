using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using Desktop_Frames;
using Desktop_Frames.Layouts;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static readonly Dictionary<string, (int Min, int Max)> NumericSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TintValue"] = (0, 100), ["MenuTintValue"] = (0, 100), ["AutoRollTime"] = (1, 300),
        ["AutoHideTime"] = (1, 300), ["FadeOutTime"] = (1, 300),
        ["ScreenEdgeGap"] = (0, SettingsManager.MaximumSnapGap), ["FrameSnapGap"] = (0, SettingsManager.MaximumSnapGap),
        ["MenuIcon"] = (0, 3), ["LockIcon"] = (0, 3), ["PortalBackgroundOpacity"] = (0, 100)
    };
    private static readonly string[] BooleanSettings = [
        "EnableSounds", "EnableChameleonMode", "SingleClickToLaunch", "DisableFrameScrollbars", "EnableDesktopFrameDrawing",
        "EnableAutoOrganizeNotifications", "IsLogEnabled", "EnableBackgroundValidationLogging",
        "IsSnapEnabled", "EnableDimensionSnap", "AllowAutoReposition", "ApplyTintToIcons",
        "AutoHideFrames", "AutoResetHideTimer", "HideFlashEffect", "FramesFadeOutFx", "AnimateFramesOnStartup",
        "UseRecycleBin", "EnableAutoBackup", "SuppressLaunchWarnings", "DisableSingleInstance",
        "HideDesktopElementsOnStart", "HideDesktopElementsOnAllFramesHide", "ShowDesktopDot",
        "ShowInTray", "EnableContextMenu", "ShowBackgroundImageOnPortalFrames", "EnableAutoOrganize",
        "DeletePreviousLogOnStart", "EnableProfileHotkeys", "EnableFocusFrameHotkey", "EnableSpotSearchHotkey"
    ];
    private static readonly string[] RestartRequiredSettings =
        ["DisableSingleInstance", "EnableProfileHotkeys", "EnableFocusFrameHotkey", "EnableSpotSearchHotkey"];
    private const string LogCategoriesSetting = "EnabledLogCategories";
    private const string FadeAlphaSetting = "FadeOutFxTargetAlpha";
    private const string SurfacePresetSetting = "FrameSurfacePreset";
    private static readonly Dictionary<string, string[]> ChoiceSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DataFrameIconAlignment"] = ["Left", "Center", "Right"],
        ["IconHoverEffect"] = Enum.GetNames<IconHoverEffect>(),
        ["IdleFrameHeaders"] = Enum.GetNames<IdleFrameHeaderMode>(),
        ["DesktopFrameDrawModifier"] = Enum.GetNames<DesktopDrawModifier>(),
        ["IconDragModifier"] = Enum.GetNames<IconDragModifier>(),
        ["ShortcutDropAction"] = Enum.GetNames<ShortcutDropAction>(),
        ["TrayFrameVisibilityEffect"] = FrameVisibilityTransition.SelectableEffects.Select(effect => effect.ToString()).ToArray(),
        ["IdleFrameVisibilityEffect"] = FrameVisibilityTransition.SelectableEffects.Select(effect => effect.ToString()).ToArray(),
        ["FrameSurface"] = [nameof(FrameSurfaceStyle.Classic), nameof(FrameSurfaceStyle.Crystal)],
        ["DefaultPortalView"] = ["Icons", "Details"],
        ["LaunchEffect"] = Enum.GetNames<LaunchEffectsManager.LaunchEffect>(),
        ["NotificationSound"] = Enum.GetNames<NotificationSound>().Where(name => name != nameof(NotificationSound.NadaAlert)).ToArray(),
        ["MinLogLevel"] = Enum.GetNames<LogManager.LogLevel>()
    };
    private static readonly string[] LogCategories = LogManager.Categories.Select(category => category.ToString()).ToArray();

    private static IEnumerable<string> WritableSettings =>
        BooleanSettings.Concat(NumericSettings.Keys).Concat(ChoiceSettings.Keys)
            .Concat(["SelectedColor", LogCategoriesSetting, FadeAlphaSetting, SurfacePresetSetting]);
    private static readonly Dictionary<string, string[]> PluginFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Calculator"] = ["ShowVirtualKeypad", "ShowHistoryTape", "ClearAfterEquals", "ShowOperationLabel"],
        ["PictureSlideshow"] = ["IntervalSeconds", "AutoRescan"],
        ["VuMeter"] = ["Gain", "AttackMs", "DecayMs"],
        ["IPInfo"] = ["ShowDisconnected", "ShowPublicIp"],
        ["SystemPerformancePlugin"] = ["UseDynamicColors", "RefreshRateMs"],
        ["SystemQueueSaturation"] = ["ShowTitle", "ShowNumerics", "ShowCores", "UseDynamicColors", "RefreshRateMs"]
    };

    internal static object SettingsSnapshot()
    {
        var current = SettingsManager.GetCurrentPropertiesAsObject();
        var options = JsonSerializer.SerializeToNode(current, CliProtocol.Json)!.AsObject();
        var preset = GlassPresetStore.Find(SettingsManager.FrameSurfacePreset);
        if (preset != null) options["frameSurfacePreset"] = GlassPresetStore.IsBuiltIn(preset) ? preset.Key : preset.Name;
        else options.Remove("frameSurfacePreset");
        string file = SettingsManager.ActiveOptionsPath;
        return new
        {
            Profile = ActiveProfile, Source = file, Scope = SettingsScope(), ApplicationSource = SettingsManager.SharedOptionsPath,
            ApplicationScope = SettingsScope() == "shared" ? "shared" : "application",
            Revision = Hash(JsonSerializer.Serialize(current, CliProtocol.Json)), Options = options,
            Appearance = new { Surface = GlassTuning.Style.ToString(), Engine = GlassTuning.Engine.ToString() },
            RestartRequiredSettings
        };
    }

    private static string SettingsScope() => string.Equals(Path.GetFileName(SettingsManager.ActiveOptionsPath),
        "MasterOptions.json", StringComparison.OrdinalIgnoreCase) ? "shared" : "profile";

    private static string ScopeFor(string name) => SettingsScope() == "shared" ? "shared"
        : AppOptionsStore.SharedKeys.Contains(name) ? "application" : "profile";

    private static string[] GlassPresetChoices(IReadOnlyList<SavedGlassPreset> presets) =>
        presets.Select(preset => preset.Name).Concat(presets.Select(preset => preset.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static CliResponse SettingsSchema(CliRequest request)
    {
        NoInput(request);
        return Ok(new
        {
            Boolean = BooleanSettings, Colors,
            Integer = NumericSettings.Select(setting => new { Name = setting.Key, setting.Value.Min, setting.Value.Max }),
            Choice = ChoiceSettings.Select(setting => new { Name = setting.Key, Values = setting.Value })
                .Append(new { Name = SurfacePresetSetting, Values = GlassPresetChoices(GlassPresetStore.Available()) }),
            Number = new[] { new { Name = FadeAlphaSetting, Min = 0.0, Max = 1.0 } },
            List = new[] { new { Name = LogCategoriesSetting, Values = LogCategories } },
            Scopes = WritableSettings.ToDictionary(name => name, ScopeFor),
            Nullable = new[] { SurfacePresetSetting }, RestartRequiredSettings,
            ReadOnly = SettingsManager.GetCurrentPropertiesAsObject().GetType().GetProperties().Select(property => property.Name)
                .Except(WritableSettings, StringComparer.OrdinalIgnoreCase).OrderBy(name => name)
        });
    }

    private static CliResponse SetSetting(CliRequest request)
    {
        var input = Input<SettingChange>(request);
        RequireProfile(input);
        if (OptionsFormManager.IsOptionsOpen)
            throw new OrganizerRuleConflictException("Close the Options window before changing a setting through the CLI.");

        object options = SettingsManager.GetCurrentPropertiesAsObject();
        RequireRevision(input.Revision, Hash(JsonSerializer.Serialize(options, CliProtocol.Json)));
        string name = RequiredText(input.Name, "name");
        string property = WritableSettings.FirstOrDefault(key => key.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Use a writable setting from settings schema.");
        string scope = ScopeFor(property);
        if (!string.Equals(input.Scope, scope, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Use scope '{scope}' for '{property}'. See settings schema.");
        PropertyInfo target = typeof(SettingsManager).GetProperty(property)!;
        object? value;
        SavedGlassPreset? preset = null;
        if (NumericSettings.TryGetValue(property, out var range))
            value = Integer(input.Value, name, range.Min, range.Max);
        else if (BooleanSettings.Contains(property))
            value = Boolean(input.Value, name);
        else if (ChoiceSettings.TryGetValue(property, out var choices))
        {
            string selected = Choice(input.Value, property, choices);
            value = target.PropertyType.IsEnum ? Enum.Parse(target.PropertyType, selected) : selected;
        }
        else if (property == "SelectedColor")
            value = Choice(input.Value, property, Colors);
        else if (property == LogCategoriesSetting)
            value = ReadLogCategories(input.Value);
        else if (property == SurfacePresetSetting)
        {
            if (input.Value.ValueKind != JsonValueKind.Null)
            {
                var presets = GlassPresetStore.Available();
                string selected = Choice(input.Value, property, GlassPresetChoices(presets));
                preset = presets.FirstOrDefault(item => string.Equals(item.Key, selected, StringComparison.OrdinalIgnoreCase))
                    ?? presets.OrderBy(GlassPresetStore.IsBuiltIn)
                        .First(item => string.Equals(item.Name, selected, StringComparison.OrdinalIgnoreCase));
            }
            value = preset?.Key;
        }
        else
            value = input.Value.ValueKind == JsonValueKind.Number && input.Value.TryGetDouble(out double alpha) &&
                double.IsFinite(alpha) && alpha >= 0 && alpha <= 1
                    ? alpha : throw new ArgumentException($"'{FadeAlphaSetting}' must be a number from 0 to 1.");

        object? previous = target.GetValue(null);
        var previousSurface = SettingsManager.FrameSurface;
        string? previousPreset = SettingsManager.FrameSurfacePreset;
        target.SetValue(null, value);
        if (property == "FrameSurface") SettingsManager.FrameSurfacePreset = null;
        if (property == SurfacePresetSetting) SettingsManager.FrameSurface = preset?.Style ??
            (previousSurface == FrameSurfaceStyle.Frosted ? FrameSurfaceStyle.Crystal : previousSurface);
        try { SettingsManager.SaveSettingsStrict(); }
        catch
        {
            target.SetValue(null, previous);
            SettingsManager.FrameSurface = previousSurface;
            SettingsManager.FrameSurfacePreset = previousPreset;
            throw;
        }

        switch (property)
        {
            case "HideDesktopElementsOnStart":
                DesktopIconManager.SetDesktopIconsVisible(!SettingsManager.HideDesktopElementsOnStart &&
                    !(SettingsManager.HideDesktopElementsOnAllFramesHide && Framemanager.AreFramesGloballyHidden));
                break;
            case "HideDesktopElementsOnAllFramesHide":
                if (Framemanager.AreFramesGloballyHidden)
                    DesktopIconManager.SetDesktopIconsVisible(!SettingsManager.HideDesktopElementsOnStart &&
                        !SettingsManager.HideDesktopElementsOnAllFramesHide);
                break;
            case "ShowDesktopDot":
                DesktopIconManager.UpdateDotVisibility();
                break;
            case "ShowInTray":
                TrayManager.Instance?.ApplyTrayVisibility();
                break;
            case "EnableContextMenu":
                RegistryHelper.ToggleContextMenu(SettingsManager.EnableContextMenu);
                break;
            case "ShowBackgroundImageOnPortalFrames":
            case "PortalBackgroundOpacity":
                Framemanager.RefreshPortalWatermarks();
                break;
            case "EnableAutoOrganize":
                TrayManager.Instance?.UpdateAutoOrganizeMenuCheck(SettingsManager.EnableAutoOrganize);
                if (SettingsManager.EnableAutoOrganize) AutoOrganizeManager.Start();
                else AutoOrganizeManager.Stop();
                break;
            case "AutoRollTime":
                Framemanager.RefreshAutoRollSettings();
                break;
            case "SingleClickToLaunch":
                Framemanager.UpdateOptionsAndClickEvents();
                break;
            case "DisableFrameScrollbars":
            case "DataFrameIconAlignment":
                Framemanager.RefreshScrollbarSettings();
                break;
            case "IconHoverEffect":
                IconHoverAnimation.Reset();
                break;
            case "AutoHideTime":
            case "AutoHideFrames":
                Framemanager.ResetAutoHideTimer();
                break;
            case "FramesFadeOutFx":
            case "FadeOutFxTargetAlpha":
            case "FadeOutTime":
                foreach (var window in System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>())
                    window.RefreshIdleSettings();
                break;
            case "FrameSnapGap":
                if (!Equals(previous, value)) LayoutManager.RepositionDockedChildren();
                break;
            case "ApplyTintToIcons":
                Framemanager.RefreshAllIconsTint();
                break;
            case "TintValue":
                Framemanager.RefreshAllIconsTint();
                goto case "SelectedColor";
            case "FrameSurface":
            case SurfacePresetSetting:
                GlassTuning.ReloadConfiguredPreset();
                goto case "SelectedColor";
            case "MenuTintValue": case "SelectedColor": case "EnableChameleonMode":
            case "IdleFrameHeaders": case "MenuIcon": case "LockIcon":
                Utility.UpdateFrameVisuals();
                break;
        }
        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings,
            $"CLI updated '{property}' in {scope} settings for profile '{ActiveProfile}'.");
        return Ok(SettingsSnapshot());
    }

    private static List<LogManager.LogCategory> ReadLogCategories(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array)
            throw new ArgumentException($"'{LogCategoriesSetting}' must be an array of category names.");
        var choices = LogCategories.Append(nameof(LogManager.LogCategory.Error)).ToArray();
        var categories = value.EnumerateArray().Select(category => Choice(category, LogCategoriesSetting, choices));
        return LogManager.ReadSelection(categories, legacy: false, legacyValidation: false);
    }

    private static object LogStatus()
    {
        var (dropped, writeFailures, lastWriteError) = LogManager.Diagnostics;
        return new
        {
            Application = new
            {
                Enabled = SettingsManager.IsLogEnabled, MinimumLevel = SettingsManager.MinLogLevel.ToString(),
                Categories = SettingsManager.EnabledLogCategories.Select(category => category.ToString()),
                BackgroundValidation = SettingsManager.EnableBackgroundValidationLogging, ErrorsAlwaysRecordedWhenEnabled = true,
                Path = LogManager.GetLogFilePath(), Exists = File.Exists(LogManager.GetLogFilePath()), Scope = ScopeFor("IsLogEnabled"),
                MaxFileBytes = LogManager.MaxFileSize, LogManager.RetainedArchives, Dropped = dropped, WriteFailures = writeFailures, LastWriteError = lastWriteError
            },
            CliAudit = new
            {
                Path = CliIntegration.LogPath, Exists = CliIntegration.HasLog,
                RecoveredPath = CliIntegration.RecoveredLogPath, RecoveredExists = CliIntegration.HasRecoveredLog
            },
            Cleanup = new { Path = WorkspaceCleanup.LogPath, Exists = File.Exists(WorkspaceCleanup.LogPath) }
        };
    }

    private static CliResponse FrameBounds(CliRequest request, string id, bool resize)
    {
        var input = Input<BoundsChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        if (True(frame.Data["IsLocked"]) || True(frame.Data["IsRolled"]) || Framemanager.IsFrameAutoRolled(id))
            throw new OrganizerRuleConflictException("Unlock and expand the frame before changing its bounds.");

        if (resize)
        {
            if (input.X.HasValue || input.Y.HasValue || input.MonitorId != null ||
                input.Width is not double width || !double.IsFinite(width) || width < 120 || width > 10000 ||
                input.Height is not double height || !double.IsFinite(height) || height < 72 || height > 10000)
                throw new ArgumentException("Resize requires width (120–10000) and height (72–10000).");
            LayoutManager.SetFrameBounds(id, null, null, null, width, height);
        }
        else
        {
            if (input.Width.HasValue || input.Height.HasValue ||
                input.X is not double x || !double.IsFinite(x) || x < 0 || x > 20000 ||
                input.Y is not double y || !double.IsFinite(y) || y < 0 || y > 20000)
                throw new ArgumentException("Move requires nonnegative x and y relative to the monitor work area.");
            LayoutManager.SetFrameBounds(id, input.MonitorId, x, y, null, null);
        }
        return Ok(FrameResult(FindFrame(id)));
    }

    private static CliResponse GetPortalItems(CliRequest request, string id)
    {
        NoInput(request);
        _ = FindPortal(id);
        var portal = PortalManager(id);
        return Ok(new { Profile = ActiveProfile, Id = id, portal.Availability, Folder = portal.CurrentFolder,
            Items = portal.WorkspaceItems() });
    }

    private static object PluginResult(FrameRecord frame)
    {
        string id = frame.Data["PluginId"]?.ToString() ?? "";
        var data = frame.Data["PluginSettings"] as JObject ?? new JObject();
        return new { Profile = ActiveProfile, frame.Id, PluginId = id, frame.Revision,
            Settings = JsonSerializer.Deserialize<JsonElement>(data.ToString(Newtonsoft.Json.Formatting.None, Array.Empty<Newtonsoft.Json.JsonConverter>())),
            Writable = PluginFields.GetValueOrDefault(id) ?? Array.Empty<string>() };
    }

    private static CliResponse SetPlugin(CliRequest request, string id)
    {
        var input = Input<PluginChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = WithType(id, "Plugin");
        RequireRevision(input.Revision, frame.Revision);
        string plugin = frame.Data["PluginId"]?.ToString() ?? "";
        if (!PluginFields.TryGetValue(plugin, out var keys))
            throw new ArgumentException("This plugin has no writable CLI settings.");
        if (input.Settings is not { Count: > 0 })
            throw new ArgumentException("Supply a nonempty settings object.");

        var updated = (JObject?)frame.Data["PluginSettings"]?.DeepClone() ?? new JObject();
        foreach (var (name, element) in input.Settings)
        {
            string key = keys.FirstOrDefault(field => field.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                throw new ArgumentException($"'{name}' is not a writable setting for this plugin.");
            updated[key] = key switch
            {
                "IntervalSeconds" => Integer(element, key, 1, 3600),
                "AttackMs" => Integer(element, key, 1, 1000),
                "DecayMs" => Integer(element, key, 10, 3000),
                "RefreshRateMs" => Integer(element, key, 250, 60000),
                "Gain" when element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double gain)
                    && gain is >= 0.1 and <= 10 => gain,
                "Gain" => throw new ArgumentException("Gain must be between 0.1 and 10."),
                _ => Boolean(element, key)
            };
        }
        Persist(frame, "PluginSettings", updated);
        RefreshFrames(id);
        return Ok(PluginResult(FindFrame(id)));
    }

    private static CliResponse LaunchShortcut(CliRequest request, string id)
    {
        var input = Input<LaunchChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var items = ReadItems(DataFrame(id));
        RequireRevision(input.Revision, items.Revision);
        if (!input.Confirmed) throw new ArgumentException("Launching a shortcut requires confirmed: true.");
        if (input.Index is not int index || index < 0 || index >= items.Items.Count)
            throw new ArgumentException("Index is outside the item list.");
        var item = items.Items[index];
        string path = RequiredText(item["Filename"]?.ToString(), "shortcut path");
        if (FrameCommandItem.IsInternal(path) ||
            True(item["AlwaysRunAsAdmin"]) || True(item["AlwaysRunAsDifferentUser"]))
            throw new ArgumentException("This entry is an in-app command or spacer, or requires an alternate logon or elevation. Launch it from the app.");

        if (FindWindow(id) is not { } window || FrameUtilities.FindWrapPanel(window) is not { } panel ||
            panel.Children.OfType<System.Windows.Controls.StackPanel>().ElementAtOrDefault(index) is not { } tile ||
            tile.Tag?.GetType().GetProperty("FilePath")?.GetValue(tile.Tag)?.ToString() != path)
            throw new OrganizerRuleConflictException("The live shortcut changed. Read the current item list and retry.");

        Framemanager.LaunchItemFromCli(tile, path, item["Arguments"]?.ToString());
        return Ok(new { Profile = ActiveProfile, Id = id, Index = index, LaunchRequested = true });
    }

    private static bool Boolean(JsonElement input, string key) =>
        input.ValueKind is JsonValueKind.True or JsonValueKind.False ? input.GetBoolean() :
            throw new ArgumentException($"{key} must be a boolean.");

    private static int Integer(JsonElement input, string key, int min, int max) =>
        input.ValueKind == JsonValueKind.Number && input.TryGetInt32(out int value) && value >= min && value <= max ?
            value : throw new ArgumentException($"{key} must be an integer between {min} and {max}.");

    private sealed class SettingChange : RevisionScope
    {
        public string? Scope { get; set; }
        public string? Name { get; set; }
        public JsonElement Value { get; set; }
    }

    private sealed class BoundsChange : RevisionScope
    {
        public string? MonitorId { get; set; }
        public double? X { get; set; }
        public double? Y { get; set; }
        public double? Width { get; set; }
        public double? Height { get; set; }
    }

    private sealed class PluginChange : RevisionScope
    {
        public Dictionary<string, JsonElement>? Settings { get; set; }
    }

    private sealed class LaunchChange : RevisionScope
    {
        public int? Index { get; set; }
        public bool Confirmed { get; set; }
    }
}
