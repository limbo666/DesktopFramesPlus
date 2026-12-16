using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using Desktop_Frames;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static readonly string[] Colors = ["Gray", "Black", "White", "Beige", "Green", "Purple",
        "Fuchsia", "Yellow", "Orange", "Red", "Blue", "Bismark", "Teal"];
    private static readonly string[] FrameColors = ["Default", .. Colors];
    private static readonly Dictionary<string, (string Group, string[] Choices)> AppearanceChoices =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["CustomColor"] = ("common", FrameColors),
            ["FrameBorderColor"] = ("common", FrameColors),
            ["TitleTextColor"] = ("common", FrameColors),
            ["TitleTextSize"] = ("common", ["Default", "Small", "Medium", "Large"]),
            ["IconSize"] = ("data", ["Default", "Tiny", "Small", "Medium", "Large", "Huge"]),
            ["TextColor"] = ("dataOrNote", FrameColors),
            ["NoteFontFamily"] = ("note", ["Default", .. TextFormatFormManager.FontFamilies]),
            ["NoteFontSize"] = ("note", ["Default", .. TextFormatFormManager.FontSizes]),
            [NoteFramemanager.MarkdownProperty] = ("note", [NoteFramemanager.PlainNoteMode, NoteFramemanager.MarkdownMode]),
            ["CustomLaunchEffect"] = ("data", ["Default", .. Enum.GetNames<LaunchEffectsManager.LaunchEffect>()])
        };
    private static readonly Dictionary<string, (string Group, int Maximum)> AppearanceNumbers =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["FrameBorderThickness"] = ("common", 5), ["IconSpacing"] = ("data", 20)
        };
    private static readonly Dictionary<string, string> AppearanceFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BoldTitleText"] = "common", ["DisableTextShadow"] = "data", ["GrayscaleIcons"] = "data",
        ["WordWrap"] = "note", ["SpellCheck"] = "note"
    };

    private static object AppearanceSchema() => new
    {
        Choices = AppearanceChoices.Select(field => new { Name = field.Key, AppliesTo = field.Value.Group, Values = field.Value.Choices }),
        Integer = AppearanceNumbers.Select(field => new { Name = field.Key, AppliesTo = field.Value.Group, Min = 0, Max = field.Value.Maximum }),
        Boolean = AppearanceFlags.Select(field => new { Name = field.Key, AppliesTo = field.Value })
    };

    private static bool IsAppearanceApplicable(string group, string type) => group switch
    {
        "common" => true,
        "data" => type == "Data",
        "note" => type == "Note",
        "dataOrNote" => type is "Data" or "Note",
        _ => false
    };

    private static Dictionary<string, object?> AppearanceValues(FrameRecord frame)
    {
        var values = new Dictionary<string, object?>();
        foreach (var field in AppearanceChoices.Where(field => IsAppearanceApplicable(field.Value.Group, frame.Type)))
            values[field.Key] = frame.Data[field.Key]?.ToString();
        foreach (var field in AppearanceNumbers.Where(field => IsAppearanceApplicable(field.Value.Group, frame.Type)))
            values[field.Key] = Number(frame.Data[field.Key]);
        foreach (var field in AppearanceFlags.Where(field => IsAppearanceApplicable(field.Value, frame.Type)))
            values[field.Key] = True(frame.Data[field.Key]);
        if (frame.Type == "Note")
        {
            values["NoteFontFamily"] = NoteChoiceOrDefault(frame, "NoteFontFamily", "Segoe UI");
            values["NoteFontSize"] = NoteChoiceOrDefault(frame, "NoteFontSize", "Medium");
            values[NoteFramemanager.MarkdownProperty] = NoteMarkupMode(frame);
            values["TextColor"] = NoteChoiceOrDefault(frame, "TextColor", "Default");
            values["WordWrap"] = !string.Equals(frame.Data["WordWrap"]?.ToString(), "false", StringComparison.OrdinalIgnoreCase);
            values["SpellCheck"] = !string.Equals(frame.Data["SpellCheck"]?.ToString(), "false", StringComparison.OrdinalIgnoreCase);
        }
        return values;
    }

    private static string NoteMarkupMode(FrameRecord frame) =>
        NoteFramemanager.IsMarkdown(frame.Raw) ? NoteFramemanager.MarkdownMode : NoteFramemanager.PlainNoteMode;

    private static string NoteChoiceOrDefault(FrameRecord frame, string name, string fallback)
    {
        string? value = frame.Data[name]?.ToString();
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static object AppearanceResult(FrameRecord frame) => new
    {
        Profile = ActiveProfile, frame.Id, frame.Type, frame.Revision, Appearance = AppearanceValues(frame),
        Runtime = ReadRuntime(frame.Id)
    };

    private static Dictionary<string, object?> ValidateAppearance(string type, Dictionary<string, JsonElement> input)
    {
        if (input.Count == 0) throw new ArgumentException("Supply at least one appearance field.");
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in input)
        {
            string key;
            string group;
            object? parsed;
            if (AppearanceChoices.TryGetValue(name, out var choice))
            {
                key = AppearanceChoices.Keys.First(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));
                group = choice.Group;
                parsed = Choice(value, name, choice.Choices);
                if (Equals(parsed, "Default"))
                    parsed = key switch { "NoteFontFamily" => "Segoe UI", "NoteFontSize" => "Medium", _ => null };
            }
            else if (AppearanceNumbers.TryGetValue(name, out var range))
            {
                key = AppearanceNumbers.Keys.First(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));
                group = range.Group;
                parsed = Integer(value, name, 0, range.Maximum);
            }
            else if (AppearanceFlags.TryGetValue(name, out var flag))
            {
                key = AppearanceFlags.Keys.First(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));
                group = flag;
                parsed = Boolean(value, name) ? "true" : "false";
            }
            else throw new ArgumentException($"Unknown appearance field '{name}'. Use frame appearance schema.");

            if (!IsAppearanceApplicable(group, type))
                throw new ArgumentException($"'{key}' does not apply to {type} Frames. See frame appearance schema.");
            if (!result.TryAdd(key, parsed))
                throw new ArgumentException($"Supply '{key}' only once.");
        }
        return result;
    }

    private static string Choice(JsonElement value, string name, IEnumerable<string> choices) =>
        value.ValueKind == JsonValueKind.String &&
        choices.FirstOrDefault(choice => choice.Equals(value.GetString(), StringComparison.OrdinalIgnoreCase)) is { } selected
            ? selected : throw new ArgumentException($"'{name}' must be one of: {string.Join(", ", choices)}.");

    private static CliResponse SetAppearance(CliRequest request, string id)
    {
        var input = Input<AppearanceChange>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        if (Application.Current.Windows.OfType<CustomizeFrameFormManager>().Any(dialog => dialog.IsVisible))
            throw new OrganizerRuleConflictException("Close the Customize Frame window before changing appearance through the CLI.");
        if (frame.Type == "Note" && Application.Current.Windows.OfType<TextFormatFormManager>().Any(dialog => dialog.IsEditingFrame(id)))
            throw new OrganizerRuleConflictException("Close the Note Text Format window before changing that Note through the CLI.");
        var changes = ValidateAppearance(frame.Type, input.Appearance ?? throw new ArgumentException("Supply appearance."));
        var rollback = new Stack<Action>();
        try
        {
            foreach (var (key, value) in changes)
                FrameDataManager.SetFrameValue(frame.Raw as JObject, frame.Raw as IDictionary<string, object>, key, value, rollback);
            if (rollback.Count > 0) FrameDataManager.SaveFrameData();
        }
        catch
        {
            while (rollback.TryPop(out var restore)) restore();
            throw;
        }
        if (FindWindow(id) is { } window)
            CustomizeFrameFormManager.ApplyRuntimeChanges(window, frame.Raw, false,
                changes.Keys.Any(key => AppearanceChoices.TryGetValue(key, out var choice) && choice.Group is "data" or "dataOrNote" ||
                    AppearanceNumbers.TryGetValue(key, out var number) && number.Group == "data" ||
                    AppearanceFlags.TryGetValue(key, out var group) && group == "data"));
        return Ok(AppearanceResult(FindFrame(id)));
    }

    private sealed class AppearanceChange : RevisionScope
    {
        public Dictionary<string, JsonElement>? Appearance { get; set; }
    }
}
