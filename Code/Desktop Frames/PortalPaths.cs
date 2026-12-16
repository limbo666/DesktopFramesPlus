using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal static class PortalPaths
{
    private const string RelativeProperty = "PortalRelativePath";

    internal static string? Home(object frame) =>
        Resolve(Read(frame, "Path"), Read(frame, RelativeProperty), AppContext.BaseDirectory, ProfileManager.CurrentProfileDir);

    internal static string? Resolve(string? stored, string? relative, string installation, string profile)
    {
        if (relative != null) return ResolveRelative(relative, installation);
        if (string.IsNullOrWhiteSpace(stored)) return null;
        try
        {
            // Older profiles can contain manually configured profile-relative paths.
            if (!Path.IsPathRooted(stored)) return NormalizeAbsolute(Path.GetFullPath(stored, profile));
            return NormalizeAbsolute(stored);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    internal static string NormalizeAbsolute(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            throw new ArgumentException("Specify an absolute Portal folder path.");

        string full = Path.GetFullPath(path);
        // Keep the separator on drive roots. Give UNC share roots one spelling.
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? full.TrimEnd('\\') : Path.TrimEndingDirectorySeparator(full);
    }

    internal static string? ResolveRelative(string path, string installation)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':')) return null;
        try
        {
            string absolute = NormalizeAbsolute(Path.GetFullPath(path, installation));
            return RelativeFor(absolute, installation) != null ? absolute : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    internal static string? RelativeFor(string absolute, string installation)
    {
        string relative = Path.GetRelativePath(installation, absolute);
        return Path.IsPathRooted(relative) || relative == ".." ||
               relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? null : relative;
    }

    internal static void Assign(object frame, string folder, bool save = false)
    {
        string absolute = NormalizeAbsolute(folder);
        string? relative = RelativeFor(absolute, AppContext.BaseDirectory);
        string? oldPath = Read(frame, "Path"), oldRelative = Read(frame, RelativeProperty);
        Set("Path", absolute);
        Set(RelativeProperty, relative);
        if (!save) return;
        try { FrameDataManager.SaveFrameData(); }
        catch
        {
            Set("Path", oldPath);
            Set(RelativeProperty, oldRelative);
            throw;
        }

        void Set(string key, string? value)
        {
            if (frame is JObject json)
            {
                if (value == null) json.Remove(key);
                else json[key] = value;
            }
            else if (frame is IDictionary<string, object> fields)
            {
                if (value == null) fields.Remove(key);
                else fields[key] = value;
            }
        }
    }

    internal static bool IsValidPackageTarget(JObject frame)
    {
        string? fallback = frame.Value<string>("Path");
        string? relative = frame.Value<string>(RelativeProperty);
        if (!Path.IsPathFullyQualified(fallback ?? "") || Resolve(fallback, null, AppContext.BaseDirectory, AppContext.BaseDirectory) == null)
            return false;
        return relative == null || ResolveRelative(relative, AppContext.BaseDirectory) != null;
    }

    private static string? Read(object frame, string key) =>
        frame is JObject json ? json[key]?.ToString() :
        frame is IDictionary<string, object> fields && fields.TryGetValue(key, out var value) ? value?.ToString() : null;
}
