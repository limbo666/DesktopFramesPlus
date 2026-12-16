using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal sealed class AppOptionsStore
{
    private const int SchemaVersion = 1;
    internal static AppOptionsStore Current { get; } = new(AppContext.BaseDirectory);
    internal static IReadOnlyList<string> SharedKeys { get; } = Array.AsReadOnly(new[]
    {
        "DisableSingleInstance", "Language", "ShowInTray", "EnableContextMenu", "EnableProfileAutomation",
        "EnableProfileHotkeys", "ProfileSwitchModifier", "ProfileSwitchKeys", "ProfilePrevModifier",
        "ProfilePrevKey", "ProfileNextModifier", "ProfileNextKey", "EnableFocusFrameHotkey",
        "FocusFrameModifier", "FocusFrameKey", "EnableSpotSearchHotkey", "SpotSearchModifier",
        "SpotSearchKey", "AltGrWarningShown", "IsLogEnabled", "MinLogLevel", "EnabledLogCategories",
        "DeletePreviousLogOnStart", "EnableBackgroundValidationLogging", "LogCategoryVersion"
    });

    internal sealed record Snapshot(JObject Application, JObject Profiles, bool CanWrite, string? RecoveryNotice, JObject? MasterOptions)
    {
        internal bool AllowsMultipleInstances =>
            bool.TryParse((MasterOptions ?? Application)["DisableSingleInstance"]?.ToString(), out bool allowed) && allowed;
    }

    private readonly string directory;
    private readonly string path;
    private readonly string backupPath;
    private readonly string mutexName;
    internal string FilePath => path;
    internal string MasterFilePath => Path.Combine(directory, "MasterOptions.json");

    internal AppOptionsStore(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        path = Path.Combine(this.directory, "AppOptions.json");
        backupPath = path + ".bak";
        var normalized = Path.TrimEndingDirectorySeparator(this.directory).ToUpperInvariant();
        mutexName = @"Global\DesktopFrames_AppOptions_" +
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    internal Snapshot Load()
    {
        try
        {
            // A valid primary is safe to read while another process replaces it atomically.
            var primary = ReadOptional(path);
            if (IsSupported(primary) && primary != null)
                return ToSnapshot(primary, true, null);
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            // The locked path below can recover from the last good copy.
        }

        try
        {
            return WithLock(() =>
            {
                var root = LoadWritable(out string? notice);
                return ToSnapshot(root, true, notice);
            });
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            string message = ex.Message;
            var primary = ReadTolerant(path);
            if (IsSupported(primary) && primary != null)
                return ToSnapshot(primary, false, message);
            var backup = HasFutureSchema(primary) ? null : ReadTolerant(backupPath);
            if (IsSupported(backup) && backup != null)
                return ToSnapshot(backup, false, message);
            var legacy = ReadLegacy(tolerant: true);
            return ToSnapshot(legacy, false, message);
        }
    }

    internal void UpdateApplication(JObject changes) => Update("Application", changes, null);
    internal void UpdateProfiles(JObject changes, string? removeKey) => Update("Profiles", changes, removeKey);
    internal void UpdateMasterOptions(JObject changes)
    {
        WithLock(() =>
        {
            var master = ReadOptional(MasterFilePath) ?? throw new FileNotFoundException(null, MasterFilePath);
            if (MergeChanges(master, changes)) WriteAtomic(MasterFilePath, master);
            return true;
        });
    }

    /// <summary>
    /// Writes profile and application patches under the same settings mutex.
    /// If the application write fails, the store attempts to undo the profile write.
    /// </summary>
    /// <param name="profileFile">The active profile's options file.</param>
    /// <param name="profileChanges">The settings to merge into the profile.</param>
    /// <param name="appChanges">The settings to merge into AppOptions.</param>
    /// <param name="hydrate">Whether to fill only missing profile keys.</param>
    internal void UpdateSettings(string profileFile, JObject profileChanges, JObject appChanges, bool hydrate)
    {
        WithLock(() =>
        {
            var previousProfile = profileChanges.HasValues ? ReadOptional(profileFile) : null;
            var profile = previousProfile ?? new JObject();
            bool writeProfile = profileChanges.HasValues && (MergeChanges(profile, profileChanges, hydrate) || previousProfile == null);
            // Resolve shared recovery data without writing it before the profile save.
            string? recoveredFrom = null;
            var root = appChanges.HasValues ? LoadWritable(out recoveredFrom, persistRecovery: false) : null;
            bool writeShared = root?["Application"] is JObject application && MergeChanges(application, appChanges);
            string? recovery = writeShared && writeProfile && previousProfile != null
                ? $"{profileFile}.{Guid.NewGuid():N}.rollback" : null;

            bool profileWritten = false;
            try
            {
                if (writeProfile)
                {
                    WriteAtomic(profileFile, profile, recovery);
                    profileWritten = true;
                }
                if (writeShared) WriteAtomic(path, root!, recoveredFrom == null ? backupPath : null);
            }
            catch (Exception saveError)
            {
                if (profileWritten)
                {
                    try
                    {
                        // Keep any intervening edit from outside Desktop Frames.
                        if (!JToken.DeepEquals(ReadOptional(profileFile), profile))
                            throw new IOException(recovery ?? profileFile);
                        if (recovery == null) File.Delete(profileFile);
                        else File.Replace(recovery, profileFile, null);
                    }
                    catch (Exception rollbackError) when (IsStorageError(rollbackError))
                    {
                        throw new AggregateException(saveError, rollbackError);
                    }
                }
                throw;
            }

            if (recovery != null)
            {
                try { File.Delete(recovery); }
                catch (Exception ex) when (IsStorageError(ex))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Could not remove settings recovery file {recovery}: {ex.Message}");
                }
            }
            return true;
        });
    }

    private void Update(string section, JObject changes, string? removeKey)
    {
        WithLock(() =>
        {
            var root = LoadWritable(out _);
            var target = (JObject)root[section]!;
            bool changed = removeKey != null && target.Remove(removeKey);
            changed |= MergeChanges(target, changes);
            if (changed) WriteAtomic(path, root, backupPath);
            return true;
        });
    }

    private static bool MergeChanges(JObject target, JObject changes, bool onlyMissing = false)
    {
        bool changed = false;
        foreach (var change in changes.Properties())
        {
            if ((onlyMissing && target.ContainsKey(change.Name)) ||
                JToken.DeepEquals(target[change.Name], change.Value)) continue;
            target[change.Name] = change.Value.DeepClone();
            changed = true;
        }
        return changed;
    }

    private JObject LoadWritable(out string? notice, bool persistRecovery = true)
    {
        notice = null;
        JObject? primary = null;
        Exception? unreadable = null;
        try { primary = ReadOptional(path); }
        catch (JsonException ex) { unreadable = ex; }

        if (IsSupported(primary) && primary != null) return primary;
        if (HasFutureSchema(primary))
            throw new InvalidDataException(path);

        JObject? backup = ReadOptional(backupPath);
        if (IsSupported(backup) && backup != null)
        {
            if (persistRecovery) WriteAtomic(path, backup);
            notice = backupPath;
            return backup;
        }
        if (primary != null || unreadable != null || backup != null)
            throw new InvalidDataException(path, unreadable);

        JObject migrated = ReadLegacy(tolerant: false);
        if (persistRecovery) WriteAtomic(path, migrated);
        return migrated;
    }

    private JObject ReadLegacy(bool tolerant)
    {
        JObject? Read(string file)
        {
            try { return ReadOptional(file); }
            catch (Exception ex) when (tolerant && IsStorageError(ex)) { return null; }
        }

        var profiles = Read(Path.Combine(directory, "ProfileOptions.json")) ?? new JObject();
        var application = new JObject();
        var options = Read(MasterFilePath);
        if (options == null)
        {
            string? profile = ResolveLegacyProfile(profiles, tolerant);
            options = profile == null
                ? Read(Path.Combine(directory, "options.json"))
                : Read(Path.Combine(directory, "Profiles", profile, "options.json"));
        }
        foreach (string key in SharedKeys)
            if (options?[key] is { } value) application[key] = value.DeepClone();
        return new JObject { ["SchemaVersion"] = SchemaVersion, ["Application"] = application, ["Profiles"] = profiles };
    }

    private string? ResolveLegacyProfile(JObject metadata, bool tolerant)
    {
        string[] folders;
        try
        {
            folders = Directory.GetDirectories(Path.Combine(directory, "Profiles"))
                .Select(Path.GetFileName).Where(name => !string.IsNullOrEmpty(name)).Select(name => name!).ToArray();
        }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (tolerant && IsStorageError(ex)) { return null; }

        if (metadata["ActiveProfile"]?.Type == JTokenType.String)
        {
            var active = folders.FirstOrDefault(name => name.Equals((string?)metadata["ActiveProfile"], StringComparison.OrdinalIgnoreCase));
            if (active != null) return active;
        }

        if (metadata["Profiles"] is JArray list)
        {
            var first = list.OfType<JObject>()
                .Where(item => item["Name"]?.Type == JTokenType.String &&
                    int.TryParse(item["Id"]?.ToString(), out int id) && id >= 0)
                .OrderBy(item => int.Parse(item["Id"]!.ToString()))
                .Select(item => folders.FirstOrDefault(name => name.Equals((string?)item["Name"], StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault(name => name != null);
            if (first != null) return first;
        }
        return folders.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    private Snapshot ToSnapshot(JObject root, bool canWrite, string? notice) =>
        new((JObject)root["Application"]!, (JObject)root["Profiles"]!, canWrite, notice, ReadTolerant(MasterFilePath));

    private static bool IsSupported(JObject? root) =>
        HasSchema(root, out BigInteger version) && version == SchemaVersion && root!["Application"] is JObject && root["Profiles"] is JObject;

    private static bool HasFutureSchema(JObject? root) =>
        HasSchema(root, out BigInteger version) && version > SchemaVersion;

    private static bool HasSchema(JObject? root, out BigInteger version)
    {
        var token = root?["SchemaVersion"];
        version = 0;
        return token?.Type == JTokenType.Integer && BigInteger.TryParse(token.ToString(), out version);
    }

    internal T WithLock<T>(Func<T> operation)
    {
        using var mutex = new Mutex(false, mutexName);
        bool locked;
        try { locked = mutex.WaitOne(TimeSpan.FromMilliseconds(500)); }
        catch (AbandonedMutexException) { locked = true; }
        if (!locked) throw new IOException(path);
        try { return operation(); }
        finally { mutex.ReleaseMutex(); }
    }

    internal static JObject? ReadOptional(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return JsonData.ReadObject(reader);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static JObject? ReadTolerant(string file)
    {
        try { return ReadOptional(file); }
        catch (Exception ex) when (IsStorageError(ex)) { return null; }
    }

    internal static void WriteAtomic(string file, JObject data, string? backup = null)
    {
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(data.ToString(Formatting.Indented, Array.Empty<Newtonsoft.Json.JsonConverter>()));
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(file)) File.Replace(temporary, file, backup);
            else File.Move(temporary, file);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (IsStorageError(ex)) { }
        }
    }

    internal static bool IsStorageError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or System.Security.SecurityException or WaitHandleCannotBeOpenedException;
}
