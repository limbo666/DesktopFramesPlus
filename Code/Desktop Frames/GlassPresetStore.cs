using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using System.Windows.Controls;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed record SavedGlassPreset(string Name, FrameSurfaceStyle Style, GlassEngine Engine,
    string Tint, int TintLevel, GlassParameters Values,
    [property: JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string? Id = null)
{
    [JsonIgnore]
    internal string Key => Id ?? Name;
}

/// <summary>Portable glass combinations, separate from the active profile and frame data.</summary>
internal static class GlassPresetStore
{
    private const int Version = 1;
    private const int Limit = 128;
    private const int MaximumBytes = 256 * 1024;
    private static string PathName => Path.Combine(AppContext.BaseDirectory, "GlassPresets.json");
    internal static event Action? Changed;
    private static JsonSerializer Serializer() => JsonSerializer.CreateDefault(new JsonSerializerSettings
    {
        Converters = [new StringEnumConverter { AllowIntegerValues = false }]
    });

    internal static IReadOnlyList<SavedGlassPreset> Load()
    {
        if (Read(PathName) is not { } root) return [];
        CheckVersion(root);
        if (root["Presets"] is not JArray entries || entries.Count > Limit)
            throw new InvalidDataException("Invalid glass preset library.");
        var records = entries.Select(ReadPreset).ToList();
        if (records.Select(record => record.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Count ||
            records.Select(record => record.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Count)
            throw new InvalidDataException("Duplicate preset names in the library.");
        return records;
    }

    internal static IReadOnlyList<SavedGlassPreset> Available()
    {
        try
        {
            return BuiltInGlassPresets.All.Concat(Load().Where(preset => !IsBuiltIn(preset))
                .OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)).ToArray();
        }
        catch (Exception ex) when (AppOptionsStore.IsStorageError(ex) || ex is ArgumentException or OverflowException)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Glass presets could not be loaded: {ex.Message}");
            return BuiltInGlassPresets.All;
        }
    }

    internal static SavedGlassPreset Add(SavedGlassPreset preset, bool renameDuplicates)
    {
        preset = preset with { Id = Guid.NewGuid().ToString("N") };
        Validate(preset);
        var saved = AppOptionsStore.Current.WithLock(() =>
        {
            var library = Load().ToList();
            if (library.Count == Limit) throw new InvalidDataException("Glass preset library is full.");
            bool Exists(string name) => BuiltInGlassPresets.HasName(name) ||
                library.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (!renameDuplicates && Exists(preset.Name)) throw new ArgumentException(Strings.Get("GlassCreatorDuplicate"));
            string original = preset.Name;
            for (int suffix = 2; Exists(preset.Name); suffix++)
            {
                string ending = $" ({suffix})";
                preset = preset with { Name = original[..Math.Min(original.Length, 64 - ending.Length)] + ending };
            }
            library.Add(preset);
            WriteLibrary(library);
            return preset;
        });
        Changed?.Invoke();
        return saved;
    }

    internal static bool IsBuiltIn(SavedGlassPreset preset) => BuiltInGlassPresets.Find(preset.Key) != null;

    internal static string DisplayName(SavedGlassPreset preset) =>
        !IsBuiltIn(preset) && BuiltInGlassPresets.HasName(preset.Name)
            ? $"{preset.Name} ({Strings.Get("GlassTuneCustom")})" : preset.Name;

    internal static SavedGlassPreset? Find(string? key) => key == null ? null : BuiltInGlassPresets.Find(key) ?? Available().FirstOrDefault(
        preset => string.Equals(preset.Key, key, StringComparison.OrdinalIgnoreCase));

    internal static void LoadChoices(ComboBox picker, string? presetKey, FrameSurfaceStyle style)
    {
        picker.Items.Clear();
        foreach (var builtIn in new[] { FrameSurfaceStyle.Classic, FrameSurfaceStyle.Crystal })
            picker.Items.Add(new ComboBoxItem { Content = Strings.Get("OptFrameSurface" + builtIn), Tag = builtIn });
        picker.SelectedValue = style == FrameSurfaceStyle.Classic ? FrameSurfaceStyle.Classic : FrameSurfaceStyle.Crystal;
        foreach (var preset in Available())
        {
            string label = DisplayName(preset);
            var choice = new ComboBoxItem { Content = label, Tag = preset, ToolTip = label };
            picker.Items.Add(choice);
            if (string.Equals(preset.Key, presetKey, StringComparison.OrdinalIgnoreCase))
                picker.SelectedItem = choice;
        }
    }

    internal static SavedGlassPreset? Change(SavedGlassPreset expected, string? name)
    {
        if (IsBuiltIn(expected)) throw new InvalidDataException(Strings.Get("GlassCreatorPresetChanged"));
        var result = AppOptionsStore.Current.WithLock(() =>
        {
            var library = Load().ToList();
            int index = library.IndexOf(expected);
            if (index < 0) throw new InvalidDataException(Strings.Get("GlassCreatorPresetChanged"));
            SavedGlassPreset? updated = null;
            if (name == null)
                library.RemoveAt(index);
            else
            {
                updated = expected with { Name = name, Id = expected.Key };
                Validate(updated);
                if (BuiltInGlassPresets.HasName(name) || library.Where((_, position) => position != index).Any(item =>
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException(Strings.Get("GlassCreatorDuplicate"));
                library[index] = updated;
            }
            WriteLibrary(library);
            return updated;
        });
        Changed?.Invoke();
        return result;
    }

    private static void WriteLibrary(List<SavedGlassPreset> library) =>
        AppOptionsStore.WriteAtomic(PathName, new JObject
        {
            ["Version"] = Version, ["Presets"] = JArray.FromObject(library, Serializer())
        });

    internal static void Export(string path, SavedGlassPreset preset)
    {
        Validate(preset);
        if (string.Equals(Path.GetFullPath(path), PathName, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different file for the exported preset.");
        AppOptionsStore.WriteAtomic(path, new JObject
        {
            ["Version"] = Version, ["Preset"] = JObject.FromObject(preset with { Id = null }, Serializer())
        });
    }

    internal static SavedGlassPreset Import(string path)
    {
        var root = Read(path) ?? throw new FileNotFoundException(null, path);
        CheckVersion(root);
        return Add(ReadPreset(root["Preset"]), renameDuplicates: true);
    }

    private static JObject? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > MaximumBytes) throw new InvalidDataException("The glass preset file is too large.");
            using var reader = new StreamReader(stream);
            return JsonData.ReadObject(reader);
        }
        catch (FileNotFoundException) { return null; }
    }

    private static void CheckVersion(JObject root)
    {
        if (root["Version"]?.Type != JTokenType.Integer || root.Value<int>("Version") != Version)
            throw new InvalidDataException("Unsupported glass preset version.");
    }

    private static SavedGlassPreset ReadPreset(JToken? value)
    {
        if (value is not JObject data || data["Name"]?.Type != JTokenType.String ||
            (data["Id"] is { } id && id.Type is not (JTokenType.String or JTokenType.Null)) ||
            data["Tint"]?.Type != JTokenType.String || data["Style"]?.Type != JTokenType.String ||
            data["Engine"]?.Type != JTokenType.String || data["TintLevel"]?.Type != JTokenType.Integer ||
            data["Values"] is not JObject material)
            throw new InvalidDataException("Invalid glass preset settings.");
        foreach (string field in new[] { "Blur", "Wallpaper", "Dim", "BodyTint", "ColorInfluence", "Rim",
            "Reflection", "HeaderShade", "NoteShade", "Grain", "CornerRadius" })
            if (material[field]?.Type != JTokenType.Integer) throw new InvalidDataException("Invalid glass material value.");
        if (material["HideBorder"]?.Type != JTokenType.Boolean)
            throw new InvalidDataException("Invalid glass border setting.");
        foreach (string field in new[] { "Shadow", "EdgeGlow" })
            if (material[field] is { } effect && effect.Type != JTokenType.Integer)
                throw new InvalidDataException("Invalid glass outline value.");
        var preset = data.ToObject<SavedGlassPreset>(Serializer()) ?? throw new InvalidDataException("Invalid glass preset.");
        Validate(preset);
        return preset;
    }

    private static void Validate(SavedGlassPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > 64 || preset.Name.Any(char.IsControl) ||
            (preset.Id != null && (string.IsNullOrWhiteSpace(preset.Id) || preset.Id.Length > 64 || preset.Id.Any(char.IsControl))) ||
            preset.Style is not (FrameSurfaceStyle.Frosted or FrameSurfaceStyle.Crystal) ||
            !Enum.IsDefined(preset.Engine) || string.IsNullOrWhiteSpace(preset.Tint) ||
            GlassTuning.ParseTint(preset.Tint).A == 0 || !Percent(preset.TintLevel) || preset.Values is not { } value ||
            value.CornerRadius is < 0 or > 32 ||
            !(new[] { value.Blur, value.Wallpaper, value.Dim, value.BodyTint, value.ColorInfluence, value.Rim,
                value.Reflection, value.HeaderShade, value.NoteShade, value.Grain, value.Shadow, value.EdgeGlow }).All(Percent))
            throw new InvalidDataException("Invalid glass preset values.");
    }

    private static bool Percent(int value) => value is >= 0 and <= 100;
}
