using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using Desktop_Frames.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal sealed class FramePackageImport
{
    private const int MaxPackageBytes = 64 * 1024 * 1024;
    private const int MaxEntries = 4096;
    private const int MaxMetadataBytes = 8 * 1024 * 1024;
    private const int MaxShortcutBytes = 4 * 1024 * 1024;
    private static readonly string[] ImportableWidgets =
        ["PictureSlideshow", "VuMeter", "IPInfo", "SystemPerformancePlugin", "SystemQueueSaturation", "Calculator"];

    private readonly JObject frame;
    private readonly Dictionary<string, byte[]> shortcuts;
    internal string Title => frame.Value<string>("Title")!;
    internal string? PortalTarget => frame.Value<string>("ItemsType") == "Portal" ? PortalPaths.Home(frame) : null;

    private FramePackageImport(JObject frame, Dictionary<string, byte[]> shortcuts)
    {
        this.frame = frame;
        this.shortcuts = shortcuts;
    }

    internal static bool IsPackagePath(string path) =>
        Path.GetExtension(path).Equals(".frame", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(path).Equals(".fence", StringComparison.OrdinalIgnoreCase);

    internal static FramePackageImport Read(string path)
    {
        if (!IsPackagePath(path)) throw InvalidPackage();
        using var file = File.OpenRead(path);
        if (file.Length > MaxPackageBytes) throw InvalidPackage();
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (zip.Entries.Count > MaxEntries) throw InvalidPackage();

        JObject? metadata = null;
        var assets = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = MaxPackageBytes;
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (!entries.Add(name) || entry.Length > remaining || (entry.ExternalAttributes >> 16 & 0xF000) == 0xA000)
                throw InvalidPackage();
            remaining -= entry.Length;
            if (name.Equals("Shortcuts/", StringComparison.OrdinalIgnoreCase) && entry.Length == 0) continue;
            if (name.Equals("frame.json", StringComparison.OrdinalIgnoreCase) || name.Equals("fence.json", StringComparison.OrdinalIgnoreCase))
            {
                if (metadata != null) throw InvalidPackage();
                using var buffer = new MemoryStream(ReadEntry(entry, MaxMetadataBytes), writable: false);
                using var reader = new JsonTextReader(new StreamReader(buffer)) { MaxDepth = 48, DateParseHandling = DateParseHandling.None };
                metadata = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw InvalidPackage();
                continue;
            }
            if (!name.StartsWith("Shortcuts/", StringComparison.OrdinalIgnoreCase) || !IsShortcutName(name[10..]))
                throw InvalidPackage();
            assets.Add(name[10..], ReadEntry(entry, MaxShortcutBytes));
        }

        if (metadata == null) throw InvalidPackage();
        return new FramePackageImport(PrepareFrame(metadata), assets);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length is < 1 || entry.Length > limit) throw InvalidPackage();
        using var stream = entry.Open();
        var bytes = new byte[(int)entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw InvalidPackage();
        return bytes;
    }

    private static JObject PrepareFrame(JObject metadata)
    {
        string? title = (metadata["Title"] as JValue)?.Value as string;
        string? type = metadata.Value<string>("ItemsType");
        if (string.IsNullOrWhiteSpace(title) || title.Length > 250 || title.Any(char.IsControl) ||
            type is not ("Data" or "Note" or "Portal" or "Plugin")) throw InvalidPackage();
        if (type == "Plugin" && !ImportableWidgets.Contains(metadata.Value<string>("PluginId"), StringComparer.Ordinal))
            throw new InvalidDataException(Strings.Get("FrameImportUnsupportedWidget"));
        if (type == "Portal" && !PortalPaths.IsValidPackageTarget(metadata))
            throw InvalidPackage();

        var frame = JObject.FromObject(FrameDataManager.BuildFrame(title, type,
            ReadNumber(metadata, "X", 20), ReadNumber(metadata, "Y", 20)));
        frame.Merge(metadata, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
        frame.Remove("DockedParentId");
        frame["IsHidden"] = "false";
        frame["IsRolled"] = "false";
        frame["Width"] = ReadNumber(metadata, "Width", 230, 1, 10000);
        frame["Height"] = ReadBool(metadata["IsRolled"]) ? ReadNumber(metadata, "UnrolledHeight", 130, 1, 10000)
            : ReadNumber(metadata, "Height", 130, 1, 10000);
        frame["UnrolledHeight"] = frame["Height"]!.DeepClone();
        PromoteLegacyField(frame, "FrameBorderColor", "FenceBorderColor", "frameBorderColor");
        PromoteLegacyField(frame, "FrameBorderThickness", "FenceBorderThickness", "frameBorderThickness");
        frame["FrameBorderThickness"] = (int)ReadNumber(frame, "FrameBorderThickness", 2, 0, 100);

        if (type == "Data")
        {
            int currentTab = (int)ReadNumber(frame, "CurrentTab", 0, 0, MaxEntries);
            foreach (var item in DataItems(frame))
            {
                if (item["Filename"]?.Type != JTokenType.String) throw InvalidPackage();
                foreach (string flag in new[] { "IsFolder", "IsLink", "IsNetwork", "AlwaysRunAsAdmin", "AlwaysRunAsDifferentUser" })
                    item[flag] = ReadBool(item[flag]);
            }
            frame["CurrentTab"] = Math.Min(currentTab, Math.Max(0, ((JArray)frame["Tabs"]!).Count - 1));
        }
        else if (type == "Portal") frame["SortMode"] = (int)ReadNumber(frame, "SortMode", 0, 0, 3);
        return frame;
    }

    private static void PromoteLegacyField(JObject frame, string current, params string[] aliases)
    {
        foreach (string alias in aliases)
        {
            if (frame[current] == null && frame[alias] is { } value) frame[current] = value.DeepClone();
            frame.Remove(alias);
        }
    }

    private static bool ReadBool(JToken? value) => bool.TryParse(value?.ToString(), out bool parsed) && parsed;

    private static double ReadNumber(JObject value, string name, double fallback, double min = -1_000_000, double max = 1_000_000)
    {
        JToken? token = value[name];
        if (token == null || token.Type == JTokenType.Null) return fallback;
        if (double.TryParse(token.ToString(Formatting.None, Array.Empty<Newtonsoft.Json.JsonConverter>()).Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) &&
            double.IsFinite(result) && result >= min && result <= max) return result;
        throw InvalidPackage();
    }

    private static IEnumerable<JObject> DataItems(JObject record)
    {
        static IEnumerable<JObject> ReadItems(JToken? value)
        {
            if (value is not JArray items || items.Any(item => item is not JObject)) throw InvalidPackage();
            return items.Cast<JObject>();
        }

        if (record["Tabs"] is not JArray tabs || tabs.Any(tab => tab is not JObject)) throw InvalidPackage();
        return ReadItems(record["Items"]).Concat(tabs.SelectMany(tab => ReadItems(tab["Items"])));
    }

    private static bool IsShortcutName(string name) => name.Length > 0 && name.Length <= 240 &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".url", StringComparison.OrdinalIgnoreCase));

    internal static Rect RestoreBounds(Rect saved, IReadOnlyList<Rect> workAreas, Rect fallback)
    {
        foreach (var area in workAreas)
        {
            if (area.Contains(saved)) return saved;
        }

        Rect target = fallback;
        double bestOverlap = 0;
        foreach (var area in workAreas)
        {
            var overlap = Rect.Intersect(area, saved);
            if (overlap.IsEmpty || overlap.Width * overlap.Height <= bestOverlap) continue;
            bestOverlap = overlap.Width * overlap.Height;
            target = area;
        }

        double width = Math.Min(saved.Width, target.Width);
        double height = Math.Min(saved.Height, target.Height);
        return new Rect(Math.Clamp(saved.X, target.Left, Math.Max(target.Left, target.Right - width)),
            Math.Clamp(saved.Y, target.Top, Math.Max(target.Top, target.Bottom - height)), width, height);
    }

    internal JObject Save(string profile, IReadOnlyList<Rect> workAreas, Rect fallback)
    {
        // Create a fresh record on every import, even if the package is reused by a caller.
        var imported = (JObject)frame.DeepClone();
        string id = Guid.NewGuid().ToString("N");
        imported["Id"] = id;
        var saved = new Rect(imported.Value<double>("X"), imported.Value<double>("Y"),
            imported.Value<double>("Width"), imported.Value<double>("Height"));
        Rect bounds = RestoreBounds(saved, workAreas, fallback);
        imported["Width"] = bounds.Width;
        imported["UnrolledHeight"] = imported["Height"] = bounds.Height;
        imported["X"] = bounds.X;
        imported["Y"] = bounds.Y;

        var created = new List<string>();
        var frames = FrameDataManager.FrameData;
        try
        {
            if (imported.Value<string>("ItemsType") == "Data") MaterializeShortcuts(imported, profile, created);
            if (imported.Value<string>("ItemsType") == "Portal" && PortalPaths.Home(imported) is { } home)
                PortalPaths.Assign(imported, home);
            frames.Add(imported);
            FrameDataManager.SaveFrameData();
            return imported;
        }
        catch
        {
            frames.Remove(imported);
            foreach (string path in created)
            {
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.ImportExport,
                        $"Could not remove shortcut after failed frame import: {ex.Message}");
                }
            }
            throw;
        }
    }

    private void MaterializeShortcuts(JObject imported, string profile, List<string> created)
    {
        string folder = Path.Combine(profile, "Shortcuts");
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in DataItems(imported))
        {
            string original = item.Value<string>("Filename")!;
            if (FrameCommandItem.IsInternal(original) && Path.GetFileName(original) == original &&
                original.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) continue;
            string name = Path.GetFileName(original);
            if (!names.TryGetValue(name, out string? stored))
            {
                stored = IsShortcutName(name) && shortcuts.TryGetValue(name, out var bytes)
                    ? CreateShortcut(folder, name, bytes, created)
                    : $"Missing import shortcut {Guid.NewGuid():N}.lnk";
                names.Add(name, stored);
            }
            item["Filename"] = Path.Combine("Shortcuts", stored);
        }
    }

    private static string CreateShortcut(string folder, string name, byte[] bytes, List<string> created)
    {
        var directory = Directory.CreateDirectory(folder);
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw InvalidPackage();
        for (int suffix = 0; ; suffix++)
        {
            string candidate = suffix == 0 ? name : $"{Path.GetFileNameWithoutExtension(name)} ({suffix}){Path.GetExtension(name)}";
            string path = Path.Combine(folder, candidate);
            if (File.Exists(path) || Directory.Exists(path)) continue;
            FileStream stream;
            try { stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 80 or 183) { continue; }
            created.Add(path);
            using (stream) stream.Write(bytes);
            return candidate;
        }
    }

    private static InvalidDataException InvalidPackage() => new(Strings.Get("FrameImportInvalidPackage"));
}
