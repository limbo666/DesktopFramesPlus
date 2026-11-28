using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames;
using Desktop_Frames.Layouts;
using Desktop_Frames.Plugins;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    internal static CliResponse? Execute(CliRequest request)
    {
        switch (request.Args)
        {
            case ["settings", "schema"]:
                return SettingsSchema(request);
            case ["settings", "set"]:
                return SetSetting(request);
            case ["frame", var bounds, var id] when bounds is "move" or "resize":
                return FrameBounds(request, id, bounds == "resize");
            case ["item", "launch", var id]:
                return LaunchShortcut(request, id);
            case ["portal", "list", var id]:
                return GetPortalItems(request, id);
            case ["layout", "monitors"]:
                NoInput(request);
                return Ok(new { Profile = ActiveProfile, Monitors = LayoutManager.Intended.Monitors });
            case ["plugin", "get", var id]:
                NoInput(request);
                return Ok(PluginResult(WithType(id, "Plugin")));
            case ["plugin", "set", var id]:
                return SetPlugin(request, id);
            case ["profile", "get", var profile]:
                NoInput(request);
                return Ok(ProfileResult(FindProfile(profile).Name));
            case ["profile", "create", var profile]:
                NoInput(request);
                ValidateProfileName(profile);
                if (!ProfileManager.CreateProfile(profile)) throw new ArgumentException("The profile could not be created.");
                return Ok(ProfileResult(profile));
            case ["profile", "rename", var from, var to]:
                NoInput(request);
                ValidateProfileName(to);
                if (!ProfileManager.RenameProfile(FindProfile(from).Name, to))
                    throw new ArgumentException("The profile could not be renamed. Switch away from an active profile first.");
                return Ok(ProfileResult(to));
            case ["profile", "switch", var profile]:
                return SwitchProfile(request, profile);
            case ["frame", "get", var id]:
                NoInput(request);
                return Ok(FrameResult(FindFrame(id)));
            case ["frame", "create"]:
                return CreateFrame(request);
            case ["frame", "rename", var id]:
                return RenameFrame(request, id);
            case ["frame", var visibility, var id] when visibility is "show" or "hide":
                return SetVisibility(request, id, visibility == "hide");
            case ["frame", var state, var id] when state is "roll" or "unroll" or "lock" or "unlock":
                return SetFrameState(request, id, state);
            case ["note", "read", var id]:
                NoInput(request);
                return Ok(NoteResult(FindNote(id)));
            case ["note", var operation, var id] when operation is "append" or "replace":
                return WriteNote(request, id, operation == "append");
            case ["tab", "list", var id]:
                NoInput(request);
                return Ok(TabsResult(DataFrame(id)));
            case ["tab", "select", var id]:
                return SelectTab(request, id);
            case ["item", "list", var id]:
                NoInput(request);
                return Ok(ItemsResult(DataFrame(id)));
            case ["item", "remove", var id]:
                return RemoveItem(request, id);
            case ["item", "move"]:
                return MoveItem(request);
            case ["portal", "status", var id]:
                NoInput(request);
                return Ok(PortalResult(FindPortal(id)));
            case ["portal", var operation, var id] when operation is "navigate" or "home" or "refresh" or "filter" or "view" or "set-path":
                return ChangePortal(request, id, operation);
            case ["layout", "list"]:
                NoInput(request);
                return Ok(new { Profile = ActiveProfile, Snapshots = LayoutManager.Store.List() });
            case ["layout", "get", var id]:
                NoInput(request);
                return Ok(new { Profile = ActiveProfile, Id = id, Layout = GetLayout(id) });
            case ["layout", "preview", var id]:
                NoInput(request);
                return Ok(LayoutPreview(id));
            case ["layout", "save"]:
                return SaveLayout(request);
            case ["layout", "apply", var id]:
                return ApplyLayout(request, id);
            case ["layout", var action, var id] when action is "pin" or "unpin":
                var input = Input<ProfileScope>(request);
                RequireProfile(input);
                _ = GetLayout(id);
                LayoutManager.Store.Pin(id, action == "pin");
                return Ok(new { Profile = ActiveProfile, Id = id, Pinned = action == "pin" });
            case ["plugin", "list"]:
                NoInput(request);
                return Ok(PluginManager.GetAvailablePlugins().OrderBy(plugin => plugin.Key)
                    .Select(plugin => new { Id = plugin.Key, Name = plugin.Value }).ToArray());
            default:
                return null;
        }
    }

    private static string ActiveProfile => ProfileManager.CurrentProfileName;
    private static CliResponse Ok(object result) => CliResponse.Success(result);
    private static T Input<T>(CliRequest request) where T : class, new() => CliCommands.ReadInput<T>(request.Input);
    private static void NoInput(CliRequest request) => CliCommands.RequireNoInput(request);

    private static void RequireProfile(ProfileScope input)
    {
        if (string.IsNullOrWhiteSpace(input.Profile))
            throw new ArgumentException("Supply profile from status or the preceding read.");
        if (!string.Equals(input.Profile, ActiveProfile, StringComparison.OrdinalIgnoreCase))
            throw new OrganizerRuleConflictException("The active profile changed. Read the current profile and retry.");
    }

    private static void RequireRevision(string? expected, string revision)
    {
        if (string.IsNullOrWhiteSpace(expected))
            throw new ArgumentException("Supply revision from the preceding read.");
        if (!string.Equals(expected, revision, StringComparison.Ordinal))
            throw new OrganizerRuleConflictException("The data changed. Read the current revision and retry.");
    }

    private static ProfileManager.ProfileInfo FindProfile(string name) =>
        ProfileManager.GetProfiles().FirstOrDefault(profile =>
            string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Profile '{name}' was not found.");

    private static object ProfileResult(string name)
    {
        var profile = FindProfile(name);
        return new { profile.Name, profile.Id, Active = profile.Name == ActiveProfile };
    }

    private static void ValidateProfileName(string name)
    {
        string stem = name.Split('.')[0].ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            (stem is "CON" or "PRN" or "AUX" or "NUL") ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3])))
            throw new ArgumentException("Use a valid Windows folder name for the profile.");
    }

    private static CliResponse SwitchProfile(CliRequest request, string name)
    {
        var input = Input<ProfileScope>(request);
        RequireProfile(input);
        var profile = FindProfile(name);
        EnsureWorkspaceIdle();
        ProfileManager.SwitchToProfile(profile.Name, runEnterHook: false);
        if (ActiveProfile != profile.Name)
            throw new IOException("The app could not switch profiles.");
        ProfileManager.SetManualBaseProfile(profile.Name);
        return Ok(ProfileResult(profile.Name));
    }

    private sealed record FrameRecord(object Raw, JObject Data)
    {
        internal string Id => Data["Id"]!.ToString();
        internal string Type => Data["ItemsType"]?.ToString() ?? "";
        internal string Revision => Hash(Data.ToString(Newtonsoft.Json.Formatting.None));
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static FrameRecord FindFrame(string id)
    {
        var frames = Framemanager.GetFrameData();
        for (int index = 0; index < frames.Count; index++)
        {
            object raw = frames[index];
            var data = raw as JObject ?? JObject.FromObject(raw);
            if (data["Id"]?.ToString() == id) return new(raw, data);
        }
        throw new ArgumentException($"Frame '{id}' was not found in the active profile.");
    }

    private static FrameRecord WithType(string id, string type)
    {
        var frame = FindFrame(id);
        if (frame.Type != type) throw new ArgumentException($"Frame '{id}' must be a {type} frame.");
        return frame;
    }

    private static FrameRecord DataFrame(string id) => WithType(id, "Data");
    private static FrameRecord FindNote(string id) => WithType(id, "Note");
    private static FrameRecord FindPortal(string id) => WithType(id, "Portal");

    private static object FrameResult(FrameRecord frame)
    {
        var json = frame.Data;
        return new
        {
            Profile = ActiveProfile,
            frame.Revision,
            frame.Id,
            frame.Type,
            Title = json["Title"]?.ToString(),
            X = Number(json["X"]),
            Y = Number(json["Y"]),
            Width = Number(json["Width"]),
            Height = Number(json["Height"]),
            UnrolledHeight = Number(json["UnrolledHeight"]),
            Hidden = True(json["IsHidden"]),
            Rolled = True(json["IsRolled"]),
            Locked = True(json["IsLocked"]),
            PortalPath = json["Path"]?.ToString(),
            PluginId = json["PluginId"]?.ToString()
        };
    }

    private static double? Number(JToken? value) =>
        double.TryParse(value?.ToString(Newtonsoft.Json.Formatting.None).Trim('"'),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) &&
            double.IsFinite(parsed) ? parsed : null;

    private static bool True(JToken? value) => string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase);
    private static string RequiredText(string? value, string field) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException($"{field} is required.");

    private static void EnsureWorkspaceIdle(string? frameId = null)
    {
        if (IconDragDropManager.IsDragging ||
            (frameId != null && (Framemanager.IsFrameInTransition(frameId) ||
                (FindWindow(frameId) is { } window && LayoutManager.IsEditing(window)))))
            throw new OrganizerRuleConflictException("A frame is being edited. Wait for the edit to finish and retry.");
        if (!NoteFramemanager.TryFlushPendingNotes())
            throw new IOException("Pending Note edits could not be saved.");
    }

    private static NonActivatingWindow? FindWindow(string id) =>
        Application.Current.Windows.OfType<NonActivatingWindow>().FirstOrDefault(window => window.Tag?.ToString() == id);

    private static void Persist(FrameRecord frame, string property, JToken value)
    {
        // Preserve the identity used by the live frame and its event handlers.
        if (frame.Raw is JObject json)
        {
            JToken? previous = json[property];
            json[property] = value;
            try { FrameDataManager.SaveFrameData(); }
            catch
            {
                if (previous == null) json.Remove(property);
                else json[property] = previous;
                throw;
            }
            return;
        }

        var properties = (IDictionary<string, object>)frame.Raw;
        bool existed = properties.TryGetValue(property, out var oldValue);
        properties[property] = value is JValue scalar ? scalar.Value! : value;
        try { FrameDataManager.SaveFrameData(); }
        catch
        {
            if (existed) properties[property] = oldValue!;
            else properties.Remove(property);
            throw;
        }
    }

    private static CliResponse CreateFrame(CliRequest request)
    {
        var input = Input<NewFrame>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle();
        string title = RequiredText(input.Title, "title");
        string type = input.Type?.ToLowerInvariant() switch
        {
            "data" => "Data", "note" => "Note", "portal" => "Portal", "plugin" => "Plugin",
            _ => throw new ArgumentException("Type must be data, note, portal, or plugin.")
        };
        if (type != "Portal" && input.Path != null || type != "Plugin" && input.PluginId != null)
            throw new ArgumentException("Path belongs to Portal frames and pluginId belongs to Plugin frames.");

        var frame = JObject.FromObject(FrameDataManager.BuildFrame(title, type, input.X ?? 20, input.Y ?? 20));
        if (type == "Portal") frame["Path"] = OrganizerRuleStore.NormalizePath(input.Path!);
        if (type == "Plugin")
        {
            string plugin = RequiredText(input.PluginId, "pluginId");
            if (!PluginManager.GetAvailablePlugins().ContainsKey(plugin))
                throw new ArgumentException($"Plugin '{plugin}' is unavailable.");
            frame["PluginId"] = plugin;
            frame["PluginSettings"] = new JObject();
        }

        var frames = Framemanager.GetFrameData();
        frames.Add(frame);
        try { FrameDataManager.SaveFrameData(); }
        catch { frames.RemoveAt(frames.Count - 1); throw; }
        Framemanager.OpenWorkspaceFrame(frame);
        return Ok(FrameResult(FindFrame(frame["Id"]!.ToString())));
    }

    private static CliResponse RenameFrame(CliRequest request, string id)
    {
        var input = Input<TitleChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        string title = RequiredText(input.Title, "title");
        string actual = InterCore.ProcessTitleChange(frame.Raw, title, frame.Data["Title"]?.ToString() ?? "");
        Persist(frame, "Title", new JValue(actual));
        if (FindWindow(id) is { } window)
        {
            window.Title = actual;
            if (window.Content is Border { Child: DockPanel dock } &&
                dock.Children.OfType<Grid>().SelectMany(grid => grid.Children.OfType<Label>())
                    .FirstOrDefault(label => label.Name == "FrameTitleLabel") is { } label)
                label.Content = actual;
            TrayManager.SyncWorkspaceHiddenFrame(window, True(frame.Data["IsHidden"]));
        }
        return Ok(FrameResult(FindFrame(id)));
    }

    private static CliResponse SetVisibility(CliRequest request, string id, bool hidden)
    {
        var input = Input<RevisionScope>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        Persist(frame, "IsHidden", new JValue(hidden ? "true" : "false"));
        if (FindWindow(id) is { } window) TrayManager.SyncWorkspaceHiddenFrame(window, hidden);
        return Ok(FrameResult(FindFrame(id)));
    }

    private static CliResponse SetFrameState(CliRequest request, string id, string operation)
    {
        var input = Input<RevisionScope>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        bool rollOperation = operation is "roll" or "unroll";
        if (rollOperation && Framemanager.IsFrameAutoRolled(id))
            throw new OrganizerRuleConflictException("The frame is auto-rolled. Expand it before changing its manual roll state.");
        string property = rollOperation ? "IsRolled" : "IsLocked";
        bool enabled = operation is "roll" or "lock";
        if (True(frame.Data[property]) != enabled)
        {
            Persist(frame, property, new JValue(enabled ? "true" : "false"));
            RefreshFrames(id);
            if (FindWindow(id) is { } window)
                TrayManager.SyncWorkspaceHiddenFrame(window, True(frame.Data["IsHidden"]));
        }
        return Ok(FrameResult(FindFrame(id)));
    }

    private static string NoteText(FrameRecord frame) =>
        NoteFramemanager.FindEditor(frame.Id)?.Text ?? frame.Data["NoteContent"]?.ToString() ?? "";

    private static object NoteResult(FrameRecord frame)
    {
        string text = NoteText(frame);
        return new { Profile = ActiveProfile, frame.Id, Text = text, Revision = Hash(text) };
    }

    private static CliResponse WriteNote(CliRequest request, string id, bool append)
    {
        var input = Input<NoteChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindNote(id);
        string current = NoteText(frame);
        RequireRevision(input.Revision, Hash(current));
        if (input.Text == null) throw new ArgumentException("Provide text. An empty string clears a Note with replace.");
        string next = append ? current + input.Text : input.Text;
        Persist(frame, "NoteContent", new JValue(next));
        NoteFramemanager.ApplySavedText(NoteFramemanager.FindEditor(id), next);
        return Ok(NoteResult(FindNote(id)));
    }

    private static object TabsResult(FrameRecord frame) => new
    {
        Profile = ActiveProfile,
        frame.Id,
        frame.Revision,
        Enabled = True(frame.Data["TabsEnabled"]),
        ActiveIndex = IconDragDropManager.ActiveTab((dynamic)frame.Raw),
        Tabs = (frame.Data["Tabs"] as JArray ?? new JArray()).OfType<JObject>()
            .Select((tab, index) => new { Index = index, Name = tab["TabName"]?.ToString() }).ToArray()
    };

    private static CliResponse SelectTab(CliRequest request, string id)
    {
        var input = Input<TabChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = DataFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        if (!True(frame.Data["TabsEnabled"]) || frame.Data["Tabs"] is not JArray tabs ||
            input.Index is not int index || index < 0 || index >= tabs.Count)
            throw new ArgumentException("Select an existing tab index.");
        Persist(frame, "CurrentTab", new JValue(index));
        RefreshFrames(id);
        return Ok(TabsResult(FindFrame(id)));
    }

    private sealed record ItemList(FrameRecord Frame, int Tab, string Revision, List<JObject> Items);

    private static ItemList ReadItems(FrameRecord frame)
    {
        int tab = IconDragDropManager.ActiveTab((dynamic)frame.Raw);
        JArray data = IconDragDropManager.Items((dynamic)frame.Raw, tab);
        if (data == null || data.Any(item => item is not JObject))
            throw new InvalidDataException("The active item list is unavailable.");
        return new(frame, tab, Hash($"{tab}:{data.ToString(Newtonsoft.Json.Formatting.None)}"),
            IconDragDropManager.Ordered(data));
    }

    private static object ItemsResult(FrameRecord frame)
    {
        var list = ReadItems(frame);
        return new
        {
            Profile = ActiveProfile, frame.Id, list.Tab, list.Revision,
            Items = list.Items.Select((item, index) => new
            {
                Index = index,
                Name = item["DisplayName"]?.ToString(),
                Path = item["Filename"]?.ToString(),
                IsFolder = True(item["IsFolder"])
            }).ToArray()
        };
    }

    private static CliResponse MoveItem(CliRequest request)
    {
        var input = Input<ItemMove>(request);
        RequireProfile(input);
        string from = RequiredText(input.SourceFrame, "sourceFrame");
        string to = RequiredText(input.DestinationFrame, "destinationFrame");
        EnsureWorkspaceIdle(from);
        if (from != to) EnsureWorkspaceIdle(to);
        var source = ReadItems(DataFrame(from));
        var destination = from == to ? source : ReadItems(DataFrame(to));
        RequireRevision(input.SourceRevision, source.Revision);
        RequireRevision(input.DestinationRevision, destination.Revision);
        int remaining = destination.Items.Count - (from == to ? 1 : 0);
        if (input.SourceIndex is not int sourceIndex || sourceIndex < 0 || sourceIndex >= source.Items.Count ||
            input.DestinationIndex is not int destinationIndex || destinationIndex < 0 || destinationIndex > remaining)
            throw new ArgumentException("Source or destination index is outside the item list.");

        var moved = source.Items[sourceIndex];
        if (from == to)
        {
            if (destinationIndex != sourceIndex)
            {
                var remainingItems = source.Items.Where(item => !ReferenceEquals(item, moved)).ToArray();
                bool before = destinationIndex < remainingItems.Length;
                var anchor = before ? remainingItems[destinationIndex] : remainingItems[^1];
                if (!IconDragDropManager.ReorderItem(source.Frame.Raw, source.Tab, moved, anchor, before))
                    throw new OrganizerRuleConflictException("The item list changed before it could be reordered.");
                RefreshFrames(from);
            }
        }
        else
        {
            var anchor = destinationIndex < destination.Items.Count ? destination.Items[destinationIndex] : null;
            if (!IconDragDropManager.MoveItem(source.Frame.Raw, source.Tab, destination.Frame.Raw, destination.Tab,
                moved, anchor, before: true))
                throw new OrganizerRuleConflictException("The item lists changed before the item could be moved.");
            RefreshFrames(from, to);
        }

        return Ok(new { Source = ItemsResult(DataFrame(from)), Destination = ItemsResult(DataFrame(to)) });
    }

    private static void RefreshFrames(string first, string? second = null)
    {
        object a = FindFrame(first).Raw;
        object b = second == null ? a : FindFrame(second).Raw;
        Framemanager.ReloadSpecificFrames(a, b);
    }

    private static PortalFramemanager PortalManager(string id) =>
        Framemanager.GetPortalFrames().FirstOrDefault(pair =>
            (string?)((dynamic)pair.Key).Id?.ToString() == id).Value
        ?? throw new OrganizerRuleConflictException("The Portal window is unavailable.");

    private static object PortalResult(FrameRecord frame)
    {
        var manager = PortalManager(frame.Id);
        return new
        {
            Profile = ActiveProfile, frame.Id, frame.Revision, manager.Availability,
            Home = frame.Data["Path"]?.ToString(), Folder = manager.CurrentFolder,
            View = manager.IsDetailsView ? "details" : "icons", Filter = frame.Data["FilterString"]?.ToString()
        };
    }

    private static CliResponse ChangePortal(CliRequest request, string id, string operation)
    {
        var input = Input<PortalChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindPortal(id);
        var manager = PortalManager(id);
        if (operation is "set-path" or "view" or "filter")
            RequireRevision(input.Revision, frame.Revision);
        switch (operation)
        {
            case "navigate":
                Framemanager.NavigatePortalFrame(frame.Raw, OrganizerRuleStore.NormalizePath(input.Path!));
                break;
            case "home":
                Framemanager.NavigatePortalFrame(frame.Raw, OrganizerRuleStore.NormalizePath(frame.Data["Path"]?.ToString()!));
                break;
            case "refresh":
                manager.RequestRefresh();
                break;
            case "set-path":
                string path = OrganizerRuleStore.NormalizePath(input.Path!);
                Persist(frame, "Path", new JValue(path));
                Framemanager.NavigatePortalFrame(FindFrame(id).Raw, path);
                break;
            case "filter":
                if (input.Filter == null) throw new ArgumentException("Provide filter, or an empty string to clear it.");
                Persist(frame, "FilterString", new JValue(input.Filter));
                manager.ApplyFilter(input.Filter);
                break;
            case "view":
                string view = input.View?.ToLowerInvariant() switch
                {
                    "icons" => "Icons", "details" => "Details",
                    _ => throw new ArgumentException("View must be icons or details.")
                };
                Persist(frame, "ViewMode", new JValue(view));
                manager.SetViewMode(view);
                break;
        }
        return Ok(PortalResult(FindFrame(id)));
    }

    private static SavedLayout GetLayout(string id)
    {
        if (!LayoutManager.Store.List().Any(entry => entry.FileName == id))
            throw new ArgumentException("Use a snapshot ID from layout list.");
        return LayoutManager.Store.Read(id);
    }

    private static object LayoutPreview(string id)
    {
        var snapshot = GetLayout(id);
        var current = LayoutManager.Intended;
        return new
        {
            Profile = ActiveProfile, Id = id, snapshot.Name,
            Revision = Hash(current.Fingerprint() + snapshot.Fingerprint()),
            Compatible = LayoutResolver.CanRestore(snapshot, LayoutManager.ReadDisplays()),
            MatchCount = snapshot.Frames.Count(frame => current.Frames.Any(existing => existing.Id == frame.Id))
        };
    }

    private static CliResponse SaveLayout(CliRequest request)
    {
        var input = Input<TitleChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle();
        LayoutManager.SaveManual(RequiredText(input.Title, "title"));
        return Ok(new { Profile = ActiveProfile, Snapshots = LayoutManager.Store.List() });
    }

    private static CliResponse ApplyLayout(CliRequest request, string id)
    {
        var input = Input<RevisionScope>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle();
        var snapshot = GetLayout(id);
        LayoutManager.FlushWindowEdits();
        RequireRevision(input.Revision, Hash(LayoutManager.Intended.Fingerprint() + snapshot.Fingerprint()));
        return Ok(new { Profile = ActiveProfile, Id = id, RestoredFrames = LayoutManager.Restore(snapshot) });
    }

    private class ProfileScope { public string? Profile { get; set; } }
    private class RevisionScope : ProfileScope { public string? Revision { get; set; } }
    private sealed class TitleChange : RevisionScope { public string? Title { get; set; } }
    private sealed class NoteChange : RevisionScope { public string? Text { get; set; } }
    private sealed class TabChange : RevisionScope { public int? Index { get; set; } }

    private sealed class NewFrame : ProfileScope
    {
        public string? Type { get; set; }
        public string? Title { get; set; }
        public string? Path { get; set; }
        public string? PluginId { get; set; }
        public double? X { get; set; }
        public double? Y { get; set; }
    }

    private sealed class ItemMove : ProfileScope
    {
        public string? SourceFrame { get; set; }
        public int? SourceIndex { get; set; }
        public string? SourceRevision { get; set; }
        public string? DestinationFrame { get; set; }
        public int? DestinationIndex { get; set; }
        public string? DestinationRevision { get; set; }
    }

    private sealed class PortalChange : RevisionScope
    {
        public string? Path { get; set; }
        public string? Filter { get; set; }
        public string? View { get; set; }
    }
}
