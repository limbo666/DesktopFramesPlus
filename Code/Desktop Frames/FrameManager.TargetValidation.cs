using IWshRuntimeLibrary;
using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static void BackupOrRestoreShortcut(string filePath, bool targetExists, string tempShortcutsDir)
        {
            string backupFileName = System.IO.Path.GetFileName(filePath);
            string backupPath = System.IO.Path.Combine(tempShortcutsDir, backupFileName);

            try
            {
                // Ensure TempShortcuts directory exists
                if (!Directory.Exists(tempShortcutsDir))
                {
                    Directory.CreateDirectory(tempShortcutsDir);
                }

                if (!targetExists)
                {
                    // Backup shortcut if target is missing and not already backed up
                    if (System.IO.File.Exists(filePath) && !System.IO.File.Exists(backupPath))
                    {
                        System.IO.File.Copy(filePath, backupPath, true);
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.BackgroundValidation, $"Backed up shortcut {filePath} to {backupPath}");
                    }
                }
                else
                {
                    // Restore shortcut from backup if target exists
                    if (System.IO.File.Exists(backupPath))
                    {
                        // Verify the backup has a custom icon before restoring
                        WshShell shell = new WshShell();
                        IWshShortcut backupShortcut = (IWshShortcut)shell.CreateShortcut(backupPath);
                        if (!string.IsNullOrEmpty(backupShortcut.IconLocation))
                        {
                            System.IO.File.Copy(backupPath, filePath, true);
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.BackgroundValidation, $"Restored shortcut {filePath} from {backupPath} with custom icon");
                        }
                        // Delete backup
                        System.IO.File.Delete(backupPath);
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.BackgroundValidation, $"Error in BackupOrRestoreShortcut for {filePath}: {ex.Message}");
            }
        }

        private static FrameIconImage FindTileImage(StackPanel tile)
        {
            return tile.Children.OfType<FrameIconImage>().FirstOrDefault()
                ?? tile.Children.OfType<Grid>().SelectMany(grid => grid.Children.OfType<FrameIconImage>()).FirstOrDefault();
        }

        private static void RegisterIconTargetCheck(TargetChecker checker, StackPanel tile, string path, bool isLink, bool isNetwork)
        {
            if (checker == null || isLink || string.IsNullOrWhiteSpace(path) ||
                FrameCommandItem.IsInternal(path)) return;

            bool allowNetwork = _options.CheckNetworkPaths ?? false;
            if (!allowNetwork && (isNetwork || path.StartsWith(@"\\", StringComparison.Ordinal))) return;

            FrameIconImage image = FindTileImage(tile);
            if (image == null) return;

            string profileFile = FrameDataManager.JsonFilePath;
            string profileDirectory = System.IO.Path.GetDirectoryName(profileFile) ?? Environment.CurrentDirectory;
            string file;
            try { file = System.IO.Path.GetFullPath(path, profileDirectory); }
            catch (ArgumentException) { return; }
            catch (NotSupportedException) { return; }
            string backupDirectory = System.IO.Path.Combine(profileDirectory, "Temp Shortcuts");
            bool isShortcut = string.Equals(System.IO.Path.GetExtension(file), ".lnk", StringComparison.OrdinalIgnoreCase);
            DateTime? shortcutWrite = null;
            DateTime nextResolveAttempt = DateTime.MinValue;
            string target = file;
            bool excluded = false;
            (DateTime Write, bool Broken)? lastCheck = null;
            bool? lastReportedBroken = null;

            checker.AddCheckAction(path, () =>
            {
                if (!string.Equals(profileFile, FrameDataManager.JsonFilePath, StringComparison.OrdinalIgnoreCase)) return;

                bool exists = System.IO.File.Exists(file) || Directory.Exists(file);
                if (!exists) return;

                DateTime write = System.IO.File.GetLastWriteTime(file);
                if (isShortcut && (shortcutWrite != write ||
                    (!excluded && string.IsNullOrEmpty(target) && DateTime.UtcNow >= nextResolveAttempt)))
                {
                    nextResolveAttempt = DateTime.UtcNow.AddSeconds(5);
                    excluded = (!allowNetwork && IsNetworkPath(file)) || Utility.IsStoreAppShortcut(file);
                    if (!excluded)
                    {
                        target = FilePathUtilities.GetShortcutTargetUnicodeSafe(file);
                        excluded = target?.StartsWith(@"\\", StringComparison.Ordinal) == true ||
                                   (Uri.TryCreate(target, UriKind.Absolute, out var uri) && !uri.IsFile) ||
                                   ((string.IsNullOrEmpty(target) || IsSpecialWindowsPath(target)) &&
                                    ShellShortcutDrop.ReadShortcutTarget(file) != null);
                    }
                    shortcutWrite = write;
                }
                if (excluded) return;

                bool valid = !isShortcut ||
                    (!string.IsNullOrEmpty(target) && (System.IO.File.Exists(target) || Directory.Exists(target)));
                var state = (write, !valid);
                if (lastCheck == state) return;

                if (isShortcut && string.Equals(profileFile, FrameDataManager.JsonFilePath, StringComparison.OrdinalIgnoreCase))
                {
                    BackupOrRestoreShortcut(file, valid, backupDirectory);
                    if (lastReportedBroken != !valid && (!valid || lastReportedBroken == true))
                        LogManager.Log(valid ? LogManager.LogLevel.Info : LogManager.LogLevel.Warn, LogManager.LogCategory.BackgroundValidation,
                            $"Profile '{System.IO.Path.GetFileName(profileDirectory)}': shortcut '{path}' {(valid ? "target is available again" : "target could not be reached")}.");
                    lastReportedBroken = !valid;
                }
                lastCheck = state;

                _ = image.Dispatcher.InvokeAsync(() =>
                {
                    if (!image.IsLoaded || !string.Equals(profileFile, FrameDataManager.JsonFilePath, StringComparison.OrdinalIgnoreCase)) return;
                    image.LastCheck = state;
                    _iconStates[path] = state;
                    image.RefreshArtwork();
                }, System.Windows.Threading.DispatcherPriority.Background);
            }, false);
        }
    }
}
