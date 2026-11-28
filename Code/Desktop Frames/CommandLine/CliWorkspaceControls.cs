using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows.Controls;
using Desktop_Frames;
using Desktop_Frames.Layouts;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static readonly Dictionary<string, (int Min, int Max)> NumericSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TintValue"] = (0, 100), ["MenuTintValue"] = (0, 100), ["AutoRollTime"] = (1, 100)
    };
    private static readonly string[] BooleanSettings = { "EnableSounds", "EnableChameleonMode",
        "SingleClickToLaunch", "DisableFrameScrollbars", "EnableAutoOrganizeNotifications" };
    private static readonly string[] Colors = { "Gray", "Black", "White", "Beige", "Green", "Purple",
        "Fuchsia", "Yellow", "Orange", "Red", "Blue", "Bismark", "Teal" };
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
        var options = SettingsManager.GetCurrentPropertiesAsObject();
        string file = SettingsManager.ActiveOptionsPath;
        return new
        {
            Profile = ActiveProfile, Source = file, Scope = SettingsScope(), ApplicationSource = SettingsManager.SharedOptionsPath,
            Revision = Hash(JsonSerializer.Serialize(options, CliProtocol.Json)), Options = options
        };
    }

    private static string SettingsScope() => string.Equals(Path.GetFileName(SettingsManager.ActiveOptionsPath),
        "MasterOptions.json", StringComparison.OrdinalIgnoreCase) ? "shared" : "profile";

    private static CliResponse SettingsSchema(CliRequest request)
    {
        NoInput(request);
        return Ok(new
        {
            Boolean = BooleanSettings, Colors,
            Integer = NumericSettings.Select(setting => new { Name = setting.Key, setting.Value.Min, setting.Value.Max })
        });
    }

    private static CliResponse SetSetting(CliRequest request)
    {
        var input = Input<SettingChange>(request);
        RequireProfile(input);
        if (!string.Equals(input.Scope, SettingsScope(), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use the scope returned by settings get.");
        if (OptionsFormManager.IsOptionsOpen)
            throw new OrganizerRuleConflictException("Close the Options window before changing a setting through the CLI.");

        object options = SettingsManager.GetCurrentPropertiesAsObject();
        RequireRevision(input.Revision, Hash(JsonSerializer.Serialize(options, CliProtocol.Json)));
        string name = RequiredText(input.Name, "name");
        string property;
        object value;
        if (NumericSettings.TryGetValue(name, out var range))
        {
            property = NumericSettings.Keys.Single(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));
            value = Integer(input.Value, name, range.Min, range.Max);
        }
        else if (BooleanSettings.FirstOrDefault(key => key.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } flag)
        {
            property = flag;
            value = Boolean(input.Value, name);
        }
        else if (name.Equals("SelectedColor", StringComparison.OrdinalIgnoreCase))
        {
            property = "SelectedColor";
            value = input.Value.ValueKind == JsonValueKind.String ?
                Colors.FirstOrDefault(color => color.Equals(input.Value.GetString(), StringComparison.OrdinalIgnoreCase)) ??
                throw new ArgumentException("Choose a color from settings schema.") :
                throw new ArgumentException("SelectedColor must be a color name.");
        }
        else
            throw new ArgumentException("Use a writable setting from settings schema.");

        PropertyInfo target = typeof(SettingsManager).GetProperty(property)!;
        object? previous = target.GetValue(null);
        target.SetValue(null, value);
        try { SettingsManager.SaveSettingsStrict(); }
        catch { target.SetValue(null, previous); throw; }

        switch (property)
        {
            case "AutoRollTime":
                Framemanager.RefreshAutoRollSettings();
                break;
            case "SingleClickToLaunch":
                Framemanager.UpdateOptionsAndClickEvents();
                break;
            case "TintValue": case "MenuTintValue": case "SelectedColor": case "EnableChameleonMode": case "DisableFrameScrollbars":
                Utility.UpdateFrameVisuals();
                break;
        }
        return Ok(SettingsSnapshot());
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
            Settings = JsonSerializer.Deserialize<JsonElement>(data.ToString(Newtonsoft.Json.Formatting.None)),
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
        if (path.StartsWith("INTERNAL_BLANK_", StringComparison.Ordinal) ||
            True(item["AlwaysRunAsAdmin"]) || True(item["AlwaysRunAsDifferentUser"]))
            throw new ArgumentException("This entry is a spacer or requires an alternate logon or elevation. Launch it from the app.");

        if (FindWindow(id) is not { } window || FrameUtilities.FindWrapPanel(window) is not { } panel ||
            panel.Children.OfType<System.Windows.Controls.StackPanel>().ElementAtOrDefault(index) is not { } tile ||
            tile.Tag?.GetType().GetProperty("FilePath")?.GetValue(tile.Tag)?.ToString() != path)
            throw new OrganizerRuleConflictException("The live shortcut changed. Read the current item list and retry.");

        Framemanager.LaunchItem(tile, path, True(item["IsFolder"]), item["Arguments"]?.ToString());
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
