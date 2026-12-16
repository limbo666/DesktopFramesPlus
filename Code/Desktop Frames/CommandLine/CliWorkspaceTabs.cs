using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Desktop_Frames;
using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static JObject[] ReadTabs(FrameRecord frame)
    {
        if (frame.Data["Tabs"] is not JArray tabs)
        {
            if (frame.Data["Tabs"]?.Type is null or JTokenType.Null) return [];
            throw new InvalidDataException("This frame's tab data is unavailable.");
        }
        var records = tabs.OfType<JObject>().ToArray();
        if (records.Length != tabs.Count || records.Any(tab => tab["Items"] is not JArray items ||
                items.Any(item => item is not JObject)))
            throw new InvalidDataException("This frame contains invalid tab data.");
        return records;
    }

    private static int TabIndex(int? index, int count, string field) =>
        index is int slot && slot >= 0 && slot < count ? slot
            : throw new ArgumentException($"'{field}' must be an existing zero-based tab index.");

    private static object TabsResult(FrameRecord frame) => new
    {
        Profile = ActiveProfile, frame.Id, frame.Revision,
        Enabled = True(frame.Data["TabsEnabled"]),
        ActiveIndex = IconDragDropManager.ActiveTab((dynamic)frame.Raw),
        Tabs = ReadTabs(frame).Select((tab, index) => new
        {
            Index = index, Name = tab["TabName"]?.ToString(), ItemCount = ((JArray)tab["Items"]!).Count
        }).ToArray()
    };

    private static CliResponse ChangeTabs(CliRequest request, string id, string operation)
    {
        var input = Input<TabEdit>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = DataFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        bool enabled = True(frame.Data["TabsEnabled"]);
        if (!enabled && operation != "add")
            throw new ArgumentException("This frame has no active tabs. Use tab add to enable tabs.");

        var tabs = ReadTabs(frame).Select(tab => (JObject)tab.DeepClone()).ToList();
        if (enabled && tabs.Count == 0)
            throw new InvalidDataException("This frame is marked as tabbed but has no tab records.");
        int activeIndex = int.TryParse(frame.Data["CurrentTab"]?.ToString(), out int current) &&
            current >= 0 && current < tabs.Count ? current : 0;
        JObject? active = tabs.ElementAtOrDefault(activeIndex);
        if (operation == "add")
        {
            if (input.Index.HasValue || input.DestinationIndex.HasValue)
                throw new ArgumentException("Tab add accepts a name. Use tab move to change order.");
            string name = RequiredText(input.Name, "name");
            if (!enabled)
            {
                if (frame.Data["Items"] is not JArray flat || flat.Any(item => item is not JObject))
                    throw new InvalidDataException("This frame's untabbed item list is unavailable.");
                if (active == null)
                    tabs.Add(NewTab(Strings.TabGeneral));
                AppendTabItems((JArray)tabs[activeIndex]["Items"]!, flat);
            }
            active = NewTab(name);
            tabs.Add(active);
        }
        else
        {
            int index = TabIndex(input.Index, tabs.Count, "index");
            var tab = tabs[index];
            switch (operation)
            {
                case "rename":
                    if (input.DestinationIndex.HasValue) throw new ArgumentException("Use tab move to change order.");
                    tab["TabName"] = RequiredText(input.Name, "name");
                    break;
                case "move":
                    if (input.Name != null) throw new ArgumentException("Use tab rename to change the title.");
                    int slot = TabIndex(input.DestinationIndex, tabs.Count, "destinationIndex");
                    tabs.RemoveAt(index);
                    tabs.Insert(slot, tab);
                    break;
                case "remove":
                    if (input.Name != null) throw new ArgumentException("Use tab rename to change the title.");
                    if (tabs.Count == 1) throw new ArgumentException("The last tab cannot be removed.");
                    var entries = (JArray)tab["Items"]!;
                    JObject? destination = input.DestinationIndex.HasValue
                        ? tabs[TabIndex(input.DestinationIndex, tabs.Count, "destinationIndex")]
                        : null;
                    if (ReferenceEquals(destination, tab)) throw new ArgumentException("Choose a different destination tab.");
                    if (entries.Count > 0 && destination == null)
                        throw new ArgumentException("This tab contains shortcuts. Supply destinationIndex to move them before removing it.");
                    if (destination != null)
                        AppendTabItems((JArray)destination["Items"]!, entries);
                    tabs.RemoveAt(index);
                    if (ReferenceEquals(tab, active)) active = destination ?? tabs[Math.Max(0, index - 1)];
                    break;
            }
        }

        var rollback = new Stack<Action>();
        var json = frame.Raw as JObject;
        var fields = frame.Raw as IDictionary<string, object>;
        try
        {
            FrameDataManager.SetFrameValue(json, fields, "Tabs", new JArray(tabs), rollback);
            FrameDataManager.SetFrameValue(json, fields, "CurrentTab", tabs.FindIndex(tab => ReferenceEquals(tab, active)), rollback);
            FrameDataManager.SetFrameValue(json, fields, "TabsEnabled", "true", rollback);
            FrameDataManager.SetFrameValue(json, fields, "Items", tabs[0]["Items"]!.DeepClone(), rollback);
            if (rollback.Count > 0) FrameDataManager.SaveFrameData();
        }
        catch
        {
            while (rollback.TryPop(out var restore)) restore();
            throw;
        }

        if (rollback.Count > 0) RefreshFrames(id);
        return Ok(TabsResult(DataFrame(id)));
    }

    private static JObject NewTab(string name) => new() { ["TabName"] = name, ["Items"] = new JArray() };

    private static void AppendTabItems(JArray destination, JArray source)
    {
        if (source.Count == 0) return;
        var ordered = IconDragDropManager.Ordered(destination).Concat(IconDragDropManager.Ordered(source)).ToArray();
        destination.RemoveAll();
        for (int index = 0; index < ordered.Length; index++)
        {
            var item = (JObject)ordered[index].DeepClone();
            item["DisplayOrder"] = index;
            destination.Add(item);
        }
    }

    private sealed class TabEdit : RevisionScope
    {
        public int? Index { get; set; }
        public int? DestinationIndex { get; set; }
        public string? Name { get; set; }
    }
}
