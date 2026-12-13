using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Desktop_Frames;

internal sealed class StartupRegistration(
    RegistryKey registry, string runPath, string startupFolder, string executable, string mutexName)
{
    private const string AppName = "Desktop Frames +";
    private static readonly string[] RunNames = [AppName, "Desktop Fences +", "DesktopFences", "Desktop Fences"];
    private static readonly string[] ShortcutNames = ["Desktop Frames +.lnk", "Desktop Fences.lnk"];
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal static StartupRegistration Current { get; } = new(
        Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.ProcessPath ?? "",
        @"Local\DesktopFrames.StartupRegistration");

    internal sealed record Entry(string Name, string? Command, string? Target, bool Shortcut);
    internal sealed record State(Entry[] Entries, bool RunsThisCopy, Entry? OtherCopy);

    internal State Read()
    {
        var entries = new List<Entry>();
        using (var key = registry.OpenSubKey(runPath))
        {
            if (key != null)
                foreach (string name in RunNames)
                {
                    if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } raw) continue;
                    string? command = raw as string;
                    string? target = ReadCommandTarget(command,
                        key.GetValueKind(name) == RegistryValueKind.ExpandString);
                    entries.Add(new(name, command, target, Shortcut: false));
                }
        }

        if (!string.IsNullOrEmpty(startupFolder))
            foreach (string name in ShortcutNames)
            {
                string path = Path.Combine(startupFolder, name);
                if (!File.Exists(path)) continue;
                string? target = null;
                try { target = NormalizeExecutable(ShellShortcutDrop.ReadRawFileTarget(path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Startup,
                        $"Could not read the startup shortcut '{path}': {ex.Message}");
                }
                entries.Add(new(path, null, target, Shortcut: true));
            }

        return new(entries.ToArray(), entries.Any(Owns), entries.FirstOrDefault(entry => !Owns(entry)));
    }

    /// <summary>Updates the registration only after an explicit Options change and a fresh ownership check.</summary>
    internal State Apply(bool enable, State expected, bool replaceOther)
    {
        using var mutex = new Mutex(false, mutexName);
        bool acquired;
        try { acquired = mutex.WaitOne(TimeSpan.FromMilliseconds(500)); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) throw Changed();
        try
        {
            var current = Read();
            if (!current.Entries.SequenceEqual(expected.Entries) ||
                (enable && current.OtherCopy != null && !current.RunsThisCopy && !replaceOther))
                throw Changed();
            if (enable == current.RunsThisCopy) return current;

            var localExe = NormalizeExecutable(executable) ?? throw Changed();
            using var key = enable ? registry.CreateSubKey(runPath) : registry.OpenSubKey(runPath, writable: true);
            var undo = new Stack<Action>();
            try
            {
                if (enable) ChangeRunValue(AppName, $"\"{localExe}\"");

                foreach (var entry in current.Entries)
                {
                    bool samePreviousTarget = enable && replaceOther && current.OtherCopy?.Target is { } previous &&
                                              Paths.Equals(previous, entry.Target);
                    if ((!Owns(entry) && !samePreviousTarget) ||
                        (enable && !entry.Shortcut && Paths.Equals(entry.Name, AppName))) continue;
                    if (entry.Shortcut)
                    {
                        using (var file = File.OpenRead(entry.Name))
                        {
                            if (file.Length > 1024 * 1024) throw new InvalidDataException(entry.Name);
                            byte[] contents = new byte[(int)file.Length];
                            file.ReadExactly(contents);
                            undo.Push(() =>
                            {
                                using var restored = new FileStream(entry.Name, FileMode.CreateNew, FileAccess.Write);
                                restored.Write(contents);
                            });
                        }
                        try { File.Delete(entry.Name); }
                        catch { undo.Pop(); throw; }
                    }
                    else ChangeRunValue(entry.Name, null);
                }
            }
            catch (Exception failure)
            {
                var errors = new List<Exception> { failure };
                while (undo.TryPop(out var revert))
                {
                    try { revert(); }
                    catch (Exception ex) { errors.Add(ex); }
                }
                if (errors.Count > 1) throw new AggregateException(errors);
                throw;
            }
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup,
                enable ? $"Windows startup now uses '{localExe}'. Previous target: '{current.OtherCopy?.Target ?? "(none)"}'."
                       : $"Removed Windows startup registration for '{localExe}'.");
            return Read();

            void ChangeRunValue(string name, string? value)
            {
                if (key == null) throw Changed();
                object? original = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var kind = original == null ? RegistryValueKind.None : key.GetValueKind(name);
                if (value == null) key.DeleteValue(name, throwOnMissingValue: false);
                else key.SetValue(name, value, RegistryValueKind.String);
                undo.Push(() =>
                {
                    if (original == null) key.DeleteValue(name, throwOnMissingValue: false);
                    else key.SetValue(name, original, kind);
                });
            }
        }
        finally { mutex.ReleaseMutex(); }
    }

    private bool Owns(Entry entry) => entry.Target != null && Paths.Equals(entry.Target, NormalizeExecutable(executable));

    internal static string? ReadCommandTarget(string? command, bool expandVariables)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        string value = (expandVariables ? Environment.ExpandEnvironmentVariables(command) : command).Trim();
        if (value.Length == 0) return null;
        if (value[0] == '"')
        {
            int quote = value.IndexOf('"', 1);
            return quote > 1 && (quote == value.Length - 1 || char.IsWhiteSpace(value[quote + 1]))
                ? NormalizeExecutable(value[1..quote]) : null;
        }
        int separator = value.AsSpan().IndexOfAny(' ', '\t');
        return NormalizeExecutable(separator < 0 ? value : value[..separator]);
    }

    private static string? NormalizeExecutable(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target) ||
            !".exe".Equals(Path.GetExtension(target), StringComparison.OrdinalIgnoreCase)) return null;
        try { return Path.GetFullPath(target); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    private static InvalidOperationException Changed() =>
        new(Desktop_Frames.Localization.Strings.Get("StartupRegistrationChanged"));
}
