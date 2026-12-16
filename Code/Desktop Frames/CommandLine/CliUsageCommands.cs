using System;
using System.Linq;
using Desktop_Frames;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static CliResponse ReadUsage(CliRequest request, string mode, string? id = null)
    {
        NoInput(request);
        if (mode == "status")
            return Ok(new { UsageStatistics.Available, UsageStatistics.Collect, UsageStatistics.AllowCli,
                UsageStatistics.WindowDays });
        if (!UsageStatistics.Available)
            return CliResponse.Failure("usage_unavailable", "The local usage statistics store is unavailable.");
        if (!UsageStatistics.AllowCli)
            return CliResponse.Failure("usage_access_disabled",
                "Enable CLI access to usage statistics in Options > Integration & Privacy > Usage statistics.");
        if (mode == "summary")
            return Ok(UsageStatistics.ShareableSummary());

        string profile = ActiveProfile;
        if (id == null)
        {
            return Ok(new
            {
                UsageStatistics.ObservedSince, UsageStatistics.WindowDays,
                Profiles = ProfileManager.GetProfiles().Select(p => new
                {
                    p.Id, Active = string.Equals(p.Name, profile, StringComparison.OrdinalIgnoreCase),
                    Switches = UsageStatistics.ProfileUses(p.Name)
                }).ToArray(),
                Frames = Framemanager.GetFrameData().Cast<object>().Select(raw => raw as JObject ?? JObject.FromObject(raw))
                    .Where(data => !string.IsNullOrEmpty(data["Id"]?.ToString()))
                    .Select(data => new
                    {
                        Id = data["Id"]!.ToString(),
                        Interactions = UsageStatistics.FrameUses(profile, data["Id"]!.ToString(), data["ItemsType"]?.ToString())
                    }).ToArray()
            });
        }

        var frame = FindFrame(id);
        string directory = ProfileManager.CurrentProfileDir;
        int[] tabs = frame.Type != "Data" ? [] : True(frame.Data["TabsEnabled"])
            ? Enumerable.Range(0, ReadTabs(frame).Length).ToArray() : [-1];
        return Ok(new
        {
            frame.Id, UsageStatistics.ObservedSince, UsageStatistics.WindowDays,
            Interactions = UsageStatistics.FrameUses(profile, frame.Id, frame.Type),
            Tabs = tabs.Select(tab =>
            {
                var list = ReadItems(frame, tab);
                return new
                {
                    list.Tab, list.Revision,
                    Items = list.Items.Select((item, index) => new { Path = (string?)item["Filename"], Index = index })
                        .Where(item => !string.IsNullOrEmpty(item.Path) && !FrameCommandItem.IsInternal(item.Path))
                        .Select(item => new { item.Index, Launches = UsageStatistics.ShortcutUses(profile, item.Path!, directory) })
                        .ToArray()
                };
            }).ToArray()
        });
    }
}
