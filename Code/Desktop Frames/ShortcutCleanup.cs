using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal static class ShortcutCleanup
{
    internal static JToken? Field(object frame, string name) =>
        frame is JObject json ? json[name] :
        frame is IDictionary<string, object> fields && fields.TryGetValue(name, out var value)
            ? value as JToken ?? (value == null ? null : JToken.FromObject(value)) : null;

    internal static IEnumerable<JArray> ItemLists(object frame, bool includeInactiveTabs)
    {
        if (Field(frame, "ItemsType")?.ToString() != "Data") yield break;
        if (Field(frame, "Items") is JArray items) yield return items;
        if ((includeInactiveTabs || Flag(Field(frame, "TabsEnabled"))) && Field(frame, "Tabs") is JArray tabs)
            foreach (var tab in tabs.OfType<JObject>())
                if (tab["Items"] is JArray tabItems) yield return tabItems;
    }

    internal static bool IsShortcut(string path) =>
        Path.GetExtension(path) is { } ext &&
        (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase));

    internal static string? ResolvePath(string? value, string profile)
    {
        if (string.IsNullOrWhiteSpace(value) || FrameCommandItem.IsInternal(value) ||
            (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value))) return null;
        try { return Path.GetFullPath(value, profile); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    internal static int Clear(object frame, string profile)
    {
        var rollback = new Stack<(JArray Items, int Index, JToken Item)>();
        try
        {
            foreach (var items in ItemLists(frame, includeInactiveTabs: false).Distinct<JArray>(ReferenceEqualityComparer.Instance))
            {
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (items[i] is not JObject item || !IsDead(item, profile)) continue;
                    items.RemoveAt(i);
                    rollback.Push((items, i, item));
                }
            }
            // Managed files can still be referenced by another frame or a recovery record.
            // The workspace cleanup scanner handles physical files and checks those references.
            if (rollback.Count > 0) FrameDataManager.SaveFrameData();
            return rollback.Count;
        }
        catch
        {
            while (rollback.TryPop(out var entry)) entry.Items.Insert(entry.Index, entry.Item);
            throw;
        }
    }

    private static bool Flag(JToken? value) => bool.TryParse(value?.ToString(), out bool parsed) && parsed;

    private static bool IsDead(JObject item, string profile)
    {
        if (Flag(item["IsNetwork"]) || Flag(item["IsLink"])) return false;
        string? path = ResolvePath(item["Filename"]?.ToString(), profile);
        if (path == null || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return false;
        var state = InspectLocalPath(path);
        if (state == Availability.Missing) return true;
        if (state != Availability.Present || !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            if (Framemanager.IsNetworkPath(path) || Utility.IsStoreAppShortcut(path)) return false;
            string? target = ShellShortcutDrop.ReadRawFileTarget(path);
            return target != null && InspectLocalPath(target) == Availability.Missing &&
                   !ShellShortcutDrop.IsNativeShortcut(path);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or
                                   UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private enum Availability { Unknown, Present, Missing }

    private static Availability InspectLocalPath(string path)
    {
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/') ||
            path.AsSpan(2).Contains(':')) return Availability.Unknown;
        string root = Path.GetPathRoot(path)!;
        try
        {
            if (new DriveInfo(root).DriveType != DriveType.Fixed) return Availability.Unknown;
            string current = root;
            foreach (string part in path[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                var attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    return Availability.Unknown;
            }
            return Availability.Present;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return Availability.Missing; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return Availability.Unknown; }
    }
}
