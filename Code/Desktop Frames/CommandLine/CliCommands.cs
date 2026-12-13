using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Desktop_Frames;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static class CliCommands
{
    internal static async Task<CliResponse> ExecuteAsync(CliRequest request, Dispatcher dispatcher, CancellationToken cancellation)
    {
        if (request.Version != CliProtocol.Version)
            return CliResponse.Failure("protocol_version", "This CLI and app use different protocol versions.");
        if (request.Args is not { Length: > 0 and <= 4 })
            throw new ArgumentException("Specify a valid Desktop Frames command.");

        if (request.Args is ["item", "add", var frameId])
            return await CliWorkspaceCommands.AddItemAsync(request, frameId, dispatcher, cancellation).ConfigureAwait(false);
        if (request.Args is ["item", var transfer, var itemFrame] && transfer is "export" or "set-arguments")
            return await CliWorkspaceCommands.TransferShortcutAsync(request, itemFrame, transfer == "export", dispatcher, cancellation)
                .ConfigureAwait(false);

        if (request.Args is ["organizer", "preview"])
        {
            var input = ReadInput<PreviewInput>(request.Input, optional: true);
            var snapshot = await dispatcher.InvokeAsync(() => PreparePreview(input),
                DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
            var moves = AutoOrganizeManager.Preview(snapshot, input.Files, cancellation);
            return CliResponse.Success(new
            {
                Profile = Path.GetFileName(snapshot.ProfileDirectory),
                snapshot.Revision,
                Mode = input.Files == null ? "desktop" : "supplied-filenames",
                Moves = moves
            });
        }

        return await dispatcher.InvokeAsync(() => ExecuteOnUi(request),
            DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
    }

    private static CliResponse ExecuteOnUi(CliRequest request)
    {
        switch (request.Args)
        {
            case ["capabilities"]:
                RequireNoInput(request);
                return CliResponse.Success(new
                {
                    Protocol = CliProtocol.Version,
                    Groups = new
                    {
                        General = new[] { "capabilities", "status", "status visible" },
                        Profile = new[] { "list", "get", "create", "rename", "switch" },
                        Settings = new[] { "get", "schema", "set" },
                        Appearance = new[] { "list", "status" },
                        Desktop = new[] { "icons status", "icons show", "icons hide", "frames status", "frames show", "frames hide" },
                        Frame = new[] { "list", "get", "verify", "verify fit", "create", "rename", "show", "hide", "roll", "unroll", "lock", "unlock", "move", "resize",
                            "appearance schema", "appearance get", "appearance set", "auto-roll status", "auto-roll enable", "auto-roll disable",
                            "delete-preview", "delete" },
                        Log = new[] { "status" },
                        Usage = new[] { "status", "summary", "list", "list <frame-id>" },
                        Note = new[] { "read", "append", "replace", "alarm list", "alarm status", "alarm set", "alarm reset",
                            "alarm snooze", "alarm postpone", "alarm disable", "alarm dismiss", "alarm clear" },
                        Sound = new[] { "list", "play" },
                        Tab = new[] { "list", "add", "select", "rename", "move", "remove" },
                        Item = new[] { "list", "add", "rename", "reorder", "move", "remove", "launch", "export", "set-arguments" },
                        Portal = new[] { "status", "list", "navigate", "home", "refresh", "set-path", "filter", "view" },
                        Layout = new[] { "list", "monitors", "get", "preview", "save", "apply", "pin", "unpin" },
                        Plugin = new[] { "list", "get", "set" },
                        Organizer = new[] { "status", "preview", "rule list", "rule get", "rule create", "rule update",
                            "rule enable", "rule disable", "rule delete" }
                    }
                });
            case ["status"]:
            case ["status", "visible"]:
                RequireNoInput(request);
                var desktop = CliDesktopVisibility.ReadDesktop();
                int visibleFrames = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>()
                    .Count(window => window.Tag is string id && !string.IsNullOrWhiteSpace(id) &&
                        CliDesktopVisibility.ReadFrame(desktop, window).VisibleOnDesktop);
                var status = new
                {
                    AppVersion = typeof(App).Assembly.GetName().Version?.ToString(),
                    Protocol = CliProtocol.Version,
                    Profile = ProfileManager.CurrentProfileName,
                    Installation = AppContext.BaseDirectory,
                    Integration = new { CliIntegration.Enabled, CliIntegration.Listening, ClientPresent = CliIntegration.HasClient },
                    Desktop = new { desktop.State, desktop.IsOnInputDesktop, VisibleFrames = visibleFrames },
                    Organizer = OrganizerStatus()
                };
                return request.Args.Length == 1 || visibleFrames > 0
                    ? CliResponse.Success(status)
                    : new CliResponse(false, status, new("frames_not_visible",
                        "No Desktop Frames+ frames are visible on the current Windows input desktop."));
            case ["profile", "list"]:
                RequireNoInput(request);
                var profiles = ProfileManager.GetProfiles().OrderBy(profile => profile.Id)
                    .Select(profile => new
                    {
                        profile.Id, profile.Name,
                        Active = string.Equals(profile.Name, ProfileManager.CurrentProfileName, StringComparison.OrdinalIgnoreCase)
                    }).ToArray();
                return CliResponse.Success(profiles);
            case ["settings", "get"]:
                RequireNoInput(request);
                return CliResponse.Success(CliWorkspaceCommands.SettingsSnapshot());
            case ["frame", "list"]:
                RequireNoInput(request);
                return CliResponse.Success(new
                {
                    Profile = ProfileManager.CurrentProfileName,
                    Frames = Framemanager.GetFrameData().Cast<object>().Select(FrameSummary).ToArray()
                });
            case ["organizer", "status"]:
                RequireNoInput(request);
                return CliResponse.Success(OrganizerStatus());
            case ["organizer", "rule", "list"]:
                RequireNoInput(request);
                return CliResponse.Success(RulesResult(CurrentRules()));
            case ["organizer", "rule", "get", var id]:
                RequireNoInput(request);
                var snapshot = CurrentRules();
                return CliResponse.Success(new
                {
                    Profile = ProfileManager.CurrentProfileName,
                    snapshot.Revision,
                    Rule = RuleSummary(snapshot.Rules[FindRule(snapshot.Rules, id)])
                });
            case ["organizer", "rule", "create"]:
                return ChangeRules(request, "create", null);
            case ["organizer", "rule", var action, var ruleId] when action is "update" or "delete" or "enable" or "disable":
                return ChangeRules(request, action, ruleId);
            default:
                return CliWorkspaceCommands.Execute(request) ??
                    CliResponse.Failure("unknown_command", "Use dfp --help for the available commands.");
        }
    }

    private static OrganizerRulesSnapshot CurrentRules()
    {
        var snapshot = AutoOrganizeManager.ReadRules();
        if (!string.Equals(snapshot.ProfileDirectory, ProfileManager.CurrentProfileDir, StringComparison.OrdinalIgnoreCase))
            throw new OrganizerRuleConflictException("The active profile is changing. Retry when it is ready.");
        if (snapshot.LoadError != null)
            throw new InvalidDataException(snapshot.LoadError);
        return snapshot;
    }

    private static object OrganizerStatus()
    {
        var snapshot = AutoOrganizeManager.ReadRules();
        return new { Enabled = SettingsManager.EnableAutoOrganize, Watching = AutoOrganizeManager.IsWatching,
            RuleCount = snapshot.Rules.Count, snapshot.LoadError };
    }

    private static object FrameSummary(object data)
    {
        var frame = data as JObject ?? JObject.FromObject(data);
        return new
        {
            Id = frame["Id"]?.ToString(),
            Title = frame["Title"]?.ToString(),
            Type = frame["ItemsType"]?.ToString(),
            Hidden = IsTrue(frame["IsHidden"]),
            Rolled = IsTrue(frame["IsRolled"]),
            AutoRoll = IsTrue(frame["AutoRoll"]),
            Locked = IsTrue(frame["IsLocked"]),
            PortalPath = frame["ItemsType"]?.ToString() == "Portal" ? PortalPaths.Home(frame) : null,
            PluginId = frame["PluginId"]?.ToString()
        };
    }

    private static bool IsTrue(JToken? value) =>
        string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    private static CliResponse ChangeRules(CliRequest request, string action, string? id)
    {
        var snapshot = CurrentRules();
        var rules = snapshot.Rules.ToList();
        if (action is "create" or "update")
        {
            var input = ReadInput<RuleWrite>(request.Input);
            RequireRevision(snapshot, input.Profile, input.Revision);

            if (action == "create")
            {
                var rule = new OrganizeRule { IsEnabled = false };
                ApplyFields(rule, input);
                Insert(rules, rule, input.Position ?? rules.Count);
            }
            else
            {
                int index = FindRule(rules, id!);
                UpdateRule(rules, index, input);
            }
        }
        else
        {
            var input = ReadInput<WriteRevision>(request.Input);
            RequireRevision(snapshot, input.Profile, input.Revision);
            int index = FindRule(rules, id!);
            if (action == "delete")
                rules.RemoveAt(index);
            else
                rules[index].IsEnabled = action == "enable";
        }

        return CliResponse.Success(RulesResult(
            AutoOrganizeManager.ReplaceRules(snapshot.ProfileDirectory, snapshot.Revision, rules)));
    }

    private static OrganizerRulesSnapshot PreparePreview(PreviewInput input)
    {
        var snapshot = CurrentRules();
        if (input.Draft == null)
        {
            if (input.ReplaceId != null)
                throw new ArgumentException("replaceId requires a draft rule.");
            if (input.Profile != null || input.Revision != null)
                RequireRevision(snapshot, input.Profile, input.Revision);
            return snapshot;
        }

        RequireRevision(snapshot, input.Profile, input.Revision);
        var rules = snapshot.Rules.ToList();
        if (input.ReplaceId == null)
        {
            var rule = new OrganizeRule { Id = "draft" };
            ApplyFields(rule, input.Draft);
            Insert(rules, rule, input.Draft.Position ?? rules.Count);
        }
        else
        {
            UpdateRule(rules, FindRule(rules, input.ReplaceId), input.Draft);
        }
        return snapshot with { Rules = rules };
    }

    private static void ApplyFields(OrganizeRule rule, RuleFields fields)
    {
        if (fields.Name != null) rule.Name = fields.Name;
        if (fields.Extensions != null)
        {
            if (fields.Extensions.Any(value => string.IsNullOrWhiteSpace(value)))
                throw new ArgumentException("Extensions must contain nonblank patterns.");
            rule.Extensions = string.Join("; ", fields.Extensions);
        }
        if (fields.NameContains != null) rule.NameContains = fields.NameContains;
        if (fields.Destination != null) rule.TargetFolderPath = fields.Destination;
        if (fields.Enabled.HasValue) rule.IsEnabled = fields.Enabled.Value;
        if (fields.AutoCreatePortal.HasValue) rule.AutoCreateFrame = fields.AutoCreatePortal.Value;
        if (fields.Conflict != null)
        {
            rule.ConflictAction = fields.Conflict.ToLowerInvariant() switch
            {
                "rename" => RuleConflictAction.Rename,
                "skip" => RuleConflictAction.Skip,
                "overwrite" => RuleConflictAction.Overwrite,
                _ => throw new ArgumentException("Conflict must be rename, skip, or overwrite.")
            };
        }

        OrganizerRuleStore.Normalize(rule);
    }

    private static void UpdateRule(List<OrganizeRule> rules, int index, RuleFields input)
    {
        var rule = rules[index];
        ApplyFields(rule, input);
        if (input.Position.HasValue)
        {
            rules.RemoveAt(index);
            Insert(rules, rule, input.Position.Value);
        }
    }

    private static void Insert(List<OrganizeRule> rules, OrganizeRule rule, int index)
    {
        if (index < 0 || index > rules.Count)
            throw new ArgumentException($"Position must be between 0 and {rules.Count}.");
        rules.Insert(index, rule);
    }

    private static void RequireRevision(OrganizerRulesSnapshot snapshot, string? profile, string? revision)
    {
        if (string.IsNullOrWhiteSpace(profile) || string.IsNullOrWhiteSpace(revision))
            throw new ArgumentException("Specify profile and revision from organizer rule list.");
        if (!string.Equals(profile, ProfileManager.CurrentProfileName, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(revision, snapshot.Revision, StringComparison.Ordinal))
            throw new OrganizerRuleConflictException("The organizer rules or active profile changed. Read the current rules and retry.");
    }

    private static int FindRule(IReadOnlyList<OrganizeRule> rules, string id)
    {
        for (int index = 0; index < rules.Count; index++)
            if (string.Equals(rules[index].Id, id, StringComparison.OrdinalIgnoreCase)) return index;
        throw new ArgumentException($"Organizer rule '{id}' was not found.");
    }

    private static object RulesResult(OrganizerRulesSnapshot snapshot) => new
    {
        Profile = Path.GetFileName(snapshot.ProfileDirectory),
        snapshot.Revision,
        Rules = snapshot.Rules.Select(RuleSummary).ToArray()
    };

    private static object RuleSummary(OrganizeRule rule) => new
    {
        rule.Id, rule.Name,
        Extensions = (rule.Extensions ?? "").Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries),
        rule.NameContains,
        Destination = rule.TargetFolderPath,
        Conflict = rule.ConflictAction.ToString().ToLowerInvariant(),
        AutoCreatePortal = rule.AutoCreateFrame,
        Enabled = rule.IsEnabled,
        Position = rule.Priority,
        rule.LastRun
    };

    internal static void RequireNoInput(CliRequest request)
    {
        if (request.Input.HasValue)
            throw new ArgumentException("This command takes no JSON input.");
    }

    internal static T ReadInput<T>(JsonElement? input, bool optional = false) where T : class, new()
    {
        if (!input.HasValue)
        {
            if (optional) return new T();
            throw new ArgumentException("This command requires JSON input. Use --input <file> or --input -.");
        }
        if (input.Value.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("The JSON input must be an object.");
        return input.Value.Deserialize<T>(CliProtocol.Json) ?? throw new JsonException("Missing command input.");
    }

    private class RuleFields
    {
        public string? Name { get; set; }
        public string[]? Extensions { get; set; }
        public string? NameContains { get; set; }
        public string? Destination { get; set; }
        public string? Conflict { get; set; }
        public bool? AutoCreatePortal { get; set; }
        public bool? Enabled { get; set; }
        public int? Position { get; set; }
    }

    private sealed class RuleWrite : RuleFields
    {
        public string? Profile { get; set; }
        public string? Revision { get; set; }
    }

    private class WriteRevision
    {
        public string? Profile { get; set; }
        public string? Revision { get; set; }
    }

    private sealed class PreviewInput : WriteRevision
    {
        public string[]? Files { get; set; }
        public RuleFields? Draft { get; set; }
        public string? ReplaceId { get; set; }
    }
}
