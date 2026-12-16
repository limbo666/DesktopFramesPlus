using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Desktop_Frames.Layouts;
using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal sealed record FrameCommandTarget(string Id, string Label);

internal enum FrameCommandVisibility { Show, Hide, Toggle }
internal enum FrameCommandTargetType { Widgets, Data, Note, Portal }

internal sealed record FrameCommandDefinition(string Id, string LabelKey, string DefaultIcon,
    Action<string?>? Run = null, Func<IReadOnlyList<FrameCommandTarget>>? Targets = null,
    Func<string?, bool>? IsOn = null, FrameWebAction? Web = null, string GroupKey = "TabGeneral",
    FrameCommandVisibility? Visibility = null, SystemMeterKind? Meter = null)
{
    public string Label => Strings.Get(LabelKey);
    public string Group => Strings.Get(GroupKey);
    internal bool IsSpacer => Run == null && Web == null && Visibility == null && Meter == null;
}

internal sealed record FrameCommandItem(string Action, string Icon, string? Target, string Label, string? Body = null,
    bool? ShowResult = null, bool? ConfirmBeforeSending = null, string[]? FrameTargets = null,
    FrameCommandTargetType? FrameType = null, SystemMeterStyle MeterStyle = SystemMeterStyle.Auto)
{
    internal const string Prefix = "INTERNAL_COMMAND_";
    internal const string Blank = "spacer-blank";
    internal const string Dot = "spacer-dot";
    internal bool AllWidgets => FrameType == FrameCommandTargetType.Widgets;

    internal static bool IsCommand(string? filename) => filename?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static bool IsLegacySpacer(string? filename) => filename?.StartsWith("INTERNAL_BLANK_", StringComparison.Ordinal) == true;
    internal static bool IsInternal(string? filename) => IsCommand(filename) || IsLegacySpacer(filename);
    internal static string NewFilename() => Prefix + Guid.NewGuid().ToString("N");

    internal static FrameCommandItem Read(JObject item)
    {
        string? filename = Text(item, "Filename");
        if (IsLegacySpacer(filename))
        {
            string kind = filename!.StartsWith("INTERNAL_BLANK_DOT", StringComparison.Ordinal) ? Dot : Blank;
            return new FrameCommandItem(kind, "", null, "");
        }

        var command = item["CustomCommand"] as JObject;
        return new FrameCommandItem(Text(command, "Action") ?? "", Text(command, "Icon") ?? "",
            Text(command, "Target"), Text(item, "DisplayName") ?? "", Text(command, "Body"),
            Flag(command, "ShowResult"), Flag(command, "ConfirmBeforeSending"),
            (command?["FrameTargets"] as JArray)?.OfType<JValue>().Where(value => value.Type == JTokenType.String)
                .Select(value => (string)value!).Where(id => !string.IsNullOrWhiteSpace(id)).ToArray(),
            Flag(command, "AllWidgets") == true ? FrameCommandTargetType.Widgets : Text(command, "FrameType") switch
            {
                nameof(FrameCommandTargetType.Data) => FrameCommandTargetType.Data,
                nameof(FrameCommandTargetType.Note) => FrameCommandTargetType.Note,
                nameof(FrameCommandTargetType.Portal) => FrameCommandTargetType.Portal,
                _ => null
            }, Enum.TryParse(Text(command, "MeterStyle"), out SystemMeterStyle style) && Enum.IsDefined(style)
                ? style : SystemMeterStyle.Auto);
    }

    internal JObject ToItem(string filename)
    {
        var command = new JObject
        {
            ["Action"] = Action, ["Icon"] = Icon, ["Target"] = Target, ["Body"] = Body,
            ["ShowResult"] = ShowResult, ["ConfirmBeforeSending"] = ConfirmBeforeSending
        };
        if (FrameTargets != null) command["FrameTargets"] = new JArray(FrameTargets);
        if (AllWidgets) command["AllWidgets"] = true;
        else if (FrameType is { } type) command["FrameType"] = type.ToString();
        if (MeterStyle != SystemMeterStyle.Auto) command["MeterStyle"] = MeterStyle.ToString();
        return new JObject
        {
            ["Filename"] = filename, ["DisplayName"] = Label, ["IsFolder"] = false,
            ["IsLink"] = false, ["IsNetwork"] = false, ["AlwaysRunAsAdmin"] = false,
            ["AlwaysRunAsDifferentUser"] = false, ["CustomCommand"] = command
        };
    }

    private static string? Text(JObject? item, string key) =>
        item?[key] is JValue { Type: JTokenType.String, Value: string text } ? text : null;

    private static bool? Flag(JObject? item, string key) =>
        item?[key] is JValue { Type: JTokenType.Boolean, Value: bool enabled } ? enabled : null;
}

internal static class CustomFrameCommands
{
    private const string Classic = "classic";
    private const string Crystal = "crystal";
    private const string Preset = "preset/";

    internal static IReadOnlyList<FrameCommandDefinition> Available { get; } = Array.AsReadOnly<FrameCommandDefinition>(
    [
        new(FrameCommandItem.Blank, "MenuSpacerBlank", ""),
        new(FrameCommandItem.Dot, "MenuSpacerDot", ""),
        new("spot-search", "SearchTitle", "general/search", _ => SearchFormManager.ToggleSearch()),
        new("options", "MenuOptions", "general/settings", _ => OptionsFormManager.ShowOptionsForm()),
        new("desktop-icons", "CommandDesktopIcons", "states/display",
            _ => ToggleDesktopIcons(), IsOn: _ => DesktopIconManager.ReadDesktopIconVisibility() == true),
        new("show-frame", "CommandShowFrame", "utilities/eye", Targets: Frames, GroupKey: "TabFrame", Visibility: FrameCommandVisibility.Show),
        new("hide-frame", "MenuHideFrame", "general/toggle-off", Targets: Frames, GroupKey: "TabFrame", Visibility: FrameCommandVisibility.Hide),
        new("toggle-frame", "CommandToggleFrame", "states/display", Targets: Frames, GroupKey: "TabFrame", Visibility: FrameCommandVisibility.Toggle),
        new("backup", "BtnBackup", "utilities/save", _ => BackupManager.BackupData(), GroupKey: "SecMaintenance"),
        new("backup-folder", "BtnOpenBackupsFolder", "utilities/folder", _ => BackupManager.OpenBackupsFolder(), GroupKey: "SecMaintenance"),
        new("snapshot", "LayoutSaveSnapshot", "general/layers", _ => SaveSnapshot(), GroupKey: "SecMaintenance"),
        new("snapshots", "LayoutSnapshotsButton", "general/layers", _ => SavedLayoutsWindow.ShowWindow(), GroupKey: "SecMaintenance"),
        new("app-log", "BtnOpenLog", "utilities/clipboard", _ => OptionsFormManager.OpenLogFile(), GroupKey: "SecMaintenance"),
        new("profile", "CommandSwitchProfile", "devices/users", SwitchProfile, Profiles,
            name => ProfileManager.CurrentProfileName == name, GroupKey: "TabProfiles"),
        new("appearance", "CommandAppearance", "general/sliders", SetAppearance, Appearances,
            IsAppearanceSelected, GroupKey: "SecAppearance"),
        new("meter-cpu", "MeterCpu", "", GroupKey: "MeterGroup", Meter: SystemMeterKind.Cpu),
        new("meter-memory", "MeterMemory", "", GroupKey: "MeterGroup", Meter: SystemMeterKind.Memory),
        new("meter-disk-space", "MeterDiskSpace", "", Targets: SystemMeterSampler.FixedDrives,
            GroupKey: "MeterGroup", Meter: SystemMeterKind.DiskSpace),
        new("meter-gpu", "MeterGpu", "", GroupKey: "MeterGroup", Meter: SystemMeterKind.Gpu),
        new("meter-gpu-memory", "MeterGpuMemory", "", GroupKey: "MeterGroup", Meter: SystemMeterKind.GpuMemory),
        new("meter-disk-busy", "MeterDiskBusy", "", Targets: SystemMeterSampler.FixedDrives, GroupKey: "MeterGroup", Meter: SystemMeterKind.DiskBusy),
        new("meter-disk-read", "MeterDiskRead", "", Targets: SystemMeterSampler.FixedDrives, GroupKey: "MeterGroup", Meter: SystemMeterKind.DiskRead),
        new("meter-disk-write", "MeterDiskWrite", "", Targets: SystemMeterSampler.FixedDrives, GroupKey: "MeterGroup", Meter: SystemMeterKind.DiskWrite),
        new("meter-download", "MeterDownload", "", Targets: SystemMeterSampler.NetworkAdapters, GroupKey: "MeterGroup", Meter: SystemMeterKind.Download),
        new("meter-upload", "MeterUpload", "", Targets: SystemMeterSampler.NetworkAdapters, GroupKey: "MeterGroup", Meter: SystemMeterKind.Upload),
        new("meter-battery", "MeterBattery", "", GroupKey: "MeterGroup", Meter: SystemMeterKind.Battery),
        new("open-web", "CommandWebOpen", "general/open-external", Web: FrameWebAction.Open, GroupKey: "CommandGroupWeb"),
        new("http-get", "CommandWebGet", "general/download", Web: FrameWebAction.Get, GroupKey: "CommandGroupWeb"),
        new("http-post", "CommandWebPost", "general/upload", Web: FrameWebAction.Post, GroupKey: "CommandGroupWeb")
    ]);

    internal static FrameCommandDefinition? Find(string? id) => Available.FirstOrDefault(command => command.Id == id);

    internal static bool HasValidTarget(FrameCommandDefinition definition, FrameCommandItem command) =>
        definition.Web is { } web ? FrameWebCommands.Address(command.Target, web) != null &&
            (web != FrameWebAction.Post || FrameWebCommands.IsValidBody(command.Body))
        : definition.Meter is { } meter && SystemMeterSampler.IsDisk(meter) ? SystemMeterSampler.IsDriveRoot(command.Target)
        : definition.Meter is { } network && SystemMeterSampler.IsNetwork(network) ? Guid.TryParse(command.Target, out _)
        : definition.Visibility != null ? command.FrameType != null || ResolveFrames(command).Length > 0
        : definition.Targets == null || definition.Targets().Any(choice => choice.Id == command.Target);

    private static IReadOnlyList<FrameCommandTarget> Frames() => FrameDataManager.FrameData
        .Cast<object>()
        .Select(frame => new FrameCommandTarget(Framemanager.ReadFrameSetting(frame, "Id"), Framemanager.ReadFrameSetting(frame, "Title")))
        .Where(frame => !string.IsNullOrWhiteSpace(frame.Id))
        .OrderBy(frame => frame.Label, StringComparer.CurrentCultureIgnoreCase)
        .GroupBy(frame => frame.Label, StringComparer.CurrentCultureIgnoreCase)
        .SelectMany(group => group.Count() == 1 ? group
            : group.Select(frame => frame with { Label = $"{frame.Label} ({frame.Id[..Math.Min(8, frame.Id.Length)]})" }))
        .ToArray();

    private static bool IsFrameShown(object frame) =>
        !string.Equals(Framemanager.ReadFrameSetting(frame, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase);

    private static object[] ResolveFrames(FrameCommandItem command)
    {
        var frames = FrameDataManager.FrameData.Cast<object>();
        if (command.FrameType is { } type)
        {
            string itemsType = type == FrameCommandTargetType.Widgets ? "Plugin" : type.ToString();
            return frames.Where(frame => Framemanager.ReadFrameSetting(frame, "ItemsType") == itemsType)
                .Where(frame => !string.IsNullOrWhiteSpace(Framemanager.ReadFrameSetting(frame, "Id"))).ToArray();
        }
        if (command.FrameTargets != null)
        {
            var targets = command.FrameTargets.ToHashSet(StringComparer.Ordinal);
            return frames.Where(frame => targets.Contains(Framemanager.ReadFrameSetting(frame, "Id"))).ToArray();
        }
        return command.Target != null && FrameDataManager.FindFrameById(command.Target) is object single ? [single] : [];
    }

    internal static bool AreTargetFramesShown(FrameCommandItem command)
    {
        var frames = ResolveFrames(command);
        return frames.Length > 0 && frames.All(IsFrameShown);
    }

    internal static void SetFrameVisibility(FrameCommandVisibility action, FrameCommandItem command)
    {
        var frames = ResolveFrames(command);
        if (frames.Length == 0)
        {
            if (command.FrameType != null) return;
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        }
        // A mixed group becomes fully visible on the first toggle.
        bool hidden = action == FrameCommandVisibility.Hide ||
            (action == FrameCommandVisibility.Toggle && frames.All(IsFrameShown));
        var windows = Application.Current.Windows.OfType<NonActivatingWindow>().ToArray();
        var changes = new List<(object Frame, NonActivatingWindow Window)>();
        foreach (var frame in frames.Where(frame => IsFrameShown(frame) == hidden))
        {
            string id = Framemanager.ReadFrameSetting(frame, "Id");
            var window = windows.FirstOrDefault(w => w.Tag as string == id);
            if (window == null)
                throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
            // A running visibility effect can reverse. Leave queued startup, roll, and global hides in charge.
            if (Framemanager.IsFrameInTransition(id) || (window.IsGlobalVisibilityTransitionActive &&
                (Framemanager.AreFramesGloballyHidden || !FrameVisibilityTransition.IsRunning(window))))
                return;
            changes.Add((frame, window));
        }
        if (changes.Count == 0) return;

        var rollback = new Stack<Action>();
        try
        {
            foreach (var change in changes)
                FrameDataManager.SetFrameValue(change.Frame as JObject, change.Frame as IDictionary<string, object>,
                    "IsHidden", hidden ? "true" : "false", rollback);
            FrameDataManager.SaveFrameData();
        }
        catch
        {
            while (rollback.TryPop(out var restore)) restore();
            throw;
        }
        TrayManager.SyncWorkspaceHiddenFrames(changes.Select(change => change.Window), hidden, animate: true);
    }

    private static IReadOnlyList<FrameCommandTarget> Profiles() =>
        ProfileManager.GetProfiles().OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(profile => new FrameCommandTarget(profile.Name, profile.Name)).ToArray();

    private static IReadOnlyList<FrameCommandTarget> Appearances() =>
        new[] { new FrameCommandTarget(Classic, Strings.Get("OptFrameSurfaceClassic")),
                new FrameCommandTarget(Crystal, Strings.Get("OptFrameSurfaceCrystal")) }
            .Concat(GlassPresetStore.Available().Select(preset =>
                new FrameCommandTarget(Preset + preset.Key, GlassPresetStore.DisplayName(preset)))).ToArray();

    private static void ToggleDesktopIcons()
    {
        if (DesktopIconManager.ReadDesktopIconVisibility() is not bool visible)
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        DesktopIconManager.SetDesktopIconsVisible(!visible);
    }

    private static void SaveSnapshot()
    {
        if (!LayoutManager.Ready || LayoutManager.Paused)
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        LayoutManager.SaveManual(Strings.LayoutSavedName);
        MessageBoxesManager.ShowAutoClosingMessageBoxForm(Strings.Get("CommandSnapshotSaved"), Strings.LayoutSnapshots, 1800);
    }

    private static void SwitchProfile(string? name)
    {
        if (name == null || ProfileManager.CurrentProfileName == name) return;
        ProfileManager.SwitchToProfile(name, runEnterHook: false, userInitiated: true);
        if (ProfileManager.CurrentProfileName != name)
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        ProfileManager.SetManualBaseProfile(name);
    }

    private static bool IsAppearanceSelected(string? id) => id switch
    {
        Classic => SettingsManager.FrameSurface == FrameSurfaceStyle.Classic && SettingsManager.FrameSurfacePreset == null,
        Crystal => SettingsManager.FrameSurface == FrameSurfaceStyle.Crystal && SettingsManager.FrameSurfacePreset == null,
        _ => SettingsManager.FrameSurfacePreset is { } name && id == Preset + name
    };

    private static void SetAppearance(string? id)
    {
        if (id == null || IsAppearanceSelected(id)) return;
        var preset = id.StartsWith(Preset, StringComparison.Ordinal)
            ? GlassPresetStore.Find(id[Preset.Length..]) : null;
        if (id != Classic && id != Crystal && preset == null)
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));

        var oldStyle = SettingsManager.FrameSurface;
        var oldPreset = SettingsManager.FrameSurfacePreset;
        SettingsManager.FrameSurface = preset?.Style ?? (id == Classic ? FrameSurfaceStyle.Classic : FrameSurfaceStyle.Crystal);
        SettingsManager.FrameSurfacePreset = preset?.Key;
        try { SettingsManager.SaveSettingsStrict(); }
        catch
        {
            SettingsManager.FrameSurface = oldStyle;
            SettingsManager.FrameSurfacePreset = oldPreset;
            throw;
        }
        GlassTuning.ReloadConfiguredPreset();
        Utility.UpdateFrameVisuals();
    }
}
