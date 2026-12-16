using Desktop_Frames.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Desktop_Frames
{
	/// <summary>
	/// Manages backup operations for Desktop Frames data, including the frames configuration file
	/// and associated shortcut files. Backups are stored in timestamped folders for easy recovery.
	/// Refactored to centralize all backup/restore functionality and support Multi-Profile.
	/// </summary>
	public static class BackupManager
    {
        #region Private Fields
        // Track active legendary effects to allow cleanup/reversion
        private static readonly Dictionary<string, Storyboard> _legendaryEffects = new Dictionary<string, Storyboard>();
        private static readonly Dictionary<string, Brush> _originalBorders = new Dictionary<string, Brush>();
        private static readonly Dictionary<string, Thickness> _originalBorderThicknesses = new Dictionary<string, Thickness>();
        private static readonly Dictionary<string, Effect> _originalEffects = new Dictionary<string, Effect>();

        private static System.Windows.Threading.DispatcherTimer _autoBackupTimer;
        #endregion

        public static bool IsRestoreAvailable =>
            File.Exists(DeletedFrameRecovery.ManifestPath(ProfileManager.CurrentProfileDir));

        internal static JToken? SnapshotPendingDeletedFrame(string profile) =>
            DeletedFrameRecovery.ReadFrame(profile);

        #region Public UI Helpers (NEW)

        /// <summary>
        /// Opens the "Backups" folder for the CURRENT ACTIVE PROFILE in File Explorer.
        /// </summary>
        public static void OpenBackupsFolder()
        {
            try
            {
                string path = ProfileManager.GetProfileFilePath("Backups");
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                using var explorer = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Failed to open backups folder: {ex.Message}");
            }
        }

        /// <summary>
        /// Returns the full path to the "Backups" folder for the CURRENT ACTIVE PROFILE.
        /// Useful for initializing OpenFileDialogs.
        /// </summary>
        public static string GetBackupsFolderPath()
        {
            string path = ProfileManager.GetProfileFilePath("Backups");
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            return path;
        }

        #endregion

        #region Existing Backup Method (Enhanced)

        // Replaces existing BackupData to use the new shared helper
        public static void BackupData()
        {
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, "Starting manual backup");
            // Standard format: [datetime]_backup
            string backupName = DateTime.Now.ToString("yyMMddHHmmss") + "_backup";
            CreateBackup(backupName, silent: false);
        }

        #endregion

        #region Restore Operations
        public static void RestoreLastDeletedFrame()
        {
            try
            {
                var restored = DeletedFrameRecovery.Restore(ProfileManager.CurrentProfileDir);
                if (restored == null)
                {
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgNoFrameToRestore, Strings.DlgRestore);
                    return;
                }
                Framemanager.OpenWorkspaceFrame(restored);
                Framemanager.UpdateAllHeartContextMenus();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Error restoring last deleted frame: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreFrameFailed", ex.Message), Strings.DlgRestoreError);
            }
        }
        #endregion

        #region Frame Export/Import Operations

        public static void ExportFrame(dynamic frame)
        {
            Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = Cursors.Wait);
            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Starting export of frame: {frame.Title}");

                string exeDir = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                string frameTitle = frame.Title.ToString();

                // Sanitize folder name
                foreach (char c in Path.GetInvalidFileNameChars())
                {
                    frameTitle = frameTitle.Replace(c, '_');
                }

                // --- BUG FIX: Windows prohibits trailing spaces and dots in folder names ---
                frameTitle = frameTitle.TrimEnd(' ', '.');

                // Fallback in case the name was completely stripped
                if (string.IsNullOrWhiteSpace(frameTitle))
                {
                    frameTitle = "ExportedFrame_" + Guid.NewGuid().ToString().Substring(0, 8);
                }
                // ---------------------------------------------------------------------------

                // Exports go to GLOBAL "Exports" folder (shared between profiles)
                string exportFolder = Path.Combine(exeDir, "Exports", frameTitle);
                string framePath = Path.Combine(exeDir, "Exports", $"{frameTitle}.frame"); // NEW FORMAT

                // Ensure exports directory exists
                string exportsDir = Path.Combine(exeDir, "Exports");
                if (!Directory.Exists(exportsDir)) Directory.CreateDirectory(exportsDir);

                // Cleanup previous runs
                if (Directory.Exists(exportFolder)) Directory.Delete(exportFolder, true);
                if (File.Exists(framePath)) File.Delete(framePath);

                Directory.CreateDirectory(exportFolder);

                // 1. Save Metadata
                var exportRecord = JObject.FromObject((object)frame);
                if (exportRecord.Value<string>("ItemsType") == "Portal" && PortalPaths.Home(exportRecord) is { } home)
                    PortalPaths.Assign(exportRecord, home);
                string frameJson = exportRecord.ToString(Formatting.Indented, Array.Empty<Newtonsoft.Json.JsonConverter>());
                File.WriteAllText(Path.Combine(exportFolder, "frame.json"), frameJson);

                // 2. Copy Shortcuts (TAB-AWARE FIX)
                if (frame.ItemsType?.ToString() == "Data")
                {
                    string shortcutsDestDir = Path.Combine(exportFolder, "Shortcuts");
                    Directory.CreateDirectory(shortcutsDestDir);
                    int copiedShortcuts = 0;

                    // Helper to copy a list of items
                    void CopyItems(JArray items)
                    {
                        if (items == null) return;
                        foreach (var item in items)
                        {
                            string filename = item["Filename"]?.ToString();
                            if (!string.IsNullOrEmpty(filename) && !FrameCommandItem.IsInternal(filename))
                            {
                                // FIX: Resolve source path from Profile
                                string sourcePath = Path.Combine(ProfileManager.CurrentProfileDir, filename);

                                if (File.Exists(sourcePath))
                                {
                                    string destName = Path.GetFileName(filename);
                                    string destPath = Path.Combine(shortcutsDestDir, destName);

                                    // Avoid duplicate copy crashes
                                    if (!File.Exists(destPath))
                                    {
                                        File.Copy(sourcePath, destPath);
                                        copiedShortcuts++;
                                    }
                                }
                            }
                        }
                    }

                    // A. Copy Main Items
                    var mainItems = frame.Items as JArray;
                    if (mainItems != null) CopyItems(mainItems);

                    // Include saved tab items even if tabs are currently off.
                    object? savedTabs = frame is JObject json ? json["Tabs"] :
                        frame is IDictionary<string, object> fields && fields.TryGetValue("Tabs", out var value) ? value : null;
                    if (savedTabs is JArray tabs)
                    {
                        foreach (var tab in tabs) CopyItems(tab["Items"] as JArray);
                    }

                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.ImportExport, $"Copied {copiedShortcuts} total shortcuts to export");
                }

                // 3. Zip It
                ZipFile.CreateFromDirectory(exportFolder, framePath);
                Directory.Delete(exportFolder, true);

				LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Frame exported successfully: {framePath}");
				MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgFrameExportedTo", framePath), Strings.DlgExportSuccessful);
			}
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Export failed: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgExportFailed", ex.Message), Strings.DlgError);
            }
            finally
            {
                Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = null);
            }
        }

        internal static bool IsImportingFrame { get; private set; }

        public static async void ImportFrame()
        {
            if (IsImportingFrame) return;
            try
            {
                string exportsDir = Path.Combine(AppContext.BaseDirectory, "Exports");
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "Frame Files|*.frame;*.fence",
                    DefaultExt = ".frame",
                    InitialDirectory = Directory.Exists(exportsDir) ? exportsDir : AppContext.BaseDirectory,
                    Title = Strings.BackupSelectExportFile
                };
                if (dialog.ShowDialog() == true) await ImportFrameFileAsync(dialog.FileName, null);
            }
            catch (Exception ex) { ReportFrameImportError(ex); }
        }

        internal static async Task ImportFrameFileAsync(string path, NonActivatingWindow? dropTarget)
        {
            if (IsImportingFrame) return;
            IsImportingFrame = true;
            var dispatcher = Application.Current.Dispatcher;
            try
            {
                var destinationFrames = FrameDataManager.FrameData;
                string profile = ProfileManager.CurrentProfileDir;
                string profileName = ProfileManager.CurrentProfileName;
                var package = await Task.Run(() => FramePackageImport.Read(path)).ConfigureAwait(false);
                await dispatcher.InvokeAsync(() =>
                {
                    void CheckProfile()
                    {
                        if (!ReferenceEquals(destinationFrames, FrameDataManager.FrameData) ||
                            !ProfileBackupStorage.SameDirectory(profile, ProfileManager.CurrentProfileDir))
                            throw new InvalidOperationException(Strings.Get("FrameImportProfileChanged"));
                    }

                    CheckProfile();
                    if (dropTarget != null)
                    {
                        string message = Strings.Get("FrameImportConfirm", package.Title, profileName);
                        if (package.PortalTarget is { } folder) message += Environment.NewLine + Environment.NewLine + folder;
                        if (!MessageBoxesManager.ShowActionConfirmation(message, Strings.DlgConfirmImport,
                            Strings.Get("FrameImportAction"))) return;
                        CheckProfile();
                    }
                    if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;

                    double scale = Framemanager.GetDesktopDpiScale();
                    static Rect ToFrameUnits(System.Drawing.Rectangle area, double scale) =>
                        new(area.Left / scale, area.Top / scale, area.Width / scale, area.Height / scale);

                    var screens = System.Windows.Forms.Screen.AllScreens;
                    var workAreas = screens.Select(screen => ToFrameUnits(screen.WorkingArea, scale)).ToArray();
                    var fallback = screens.FirstOrDefault(screen => screen.Primary);
                    if (dropTarget is { IsVisible: true })
                    {
                        var handle = new System.Windows.Interop.WindowInteropHelper(dropTarget).Handle;
                        if (handle != IntPtr.Zero) fallback = System.Windows.Forms.Screen.FromHandle(handle);
                    }
                    Rect fallbackArea = fallback == null ? SystemParameters.WorkArea : ToFrameUnits(fallback.WorkingArea, scale);
                    var frame = package.Save(profile, workAreas, fallbackArea);
                    try { Framemanager.OpenWorkspaceFrame(frame); }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Imported frame was saved but could not display: {ex}");
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("FrameImportSavedButClosed"), Strings.DlgImportError);
                        return;
                    }
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgFrameImported, Strings.DlgImportComplete);
                }).Task.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (dispatcher.HasShutdownStarted) { }
            catch (Exception ex)
            {
                if (!dispatcher.HasShutdownStarted)
                    await dispatcher.InvokeAsync(() => ReportFrameImportError(ex)).Task.ConfigureAwait(false);
            }
            finally
            {
                if (!dispatcher.HasShutdownStarted)
                    await dispatcher.InvokeAsync(() => IsImportingFrame = false).Task.ConfigureAwait(false);
            }
        }

        private static void ReportFrameImportError(Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Import failed: {ex.Message}");
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgImportFrameFailed", ex.Message), Strings.DlgImportError);
        }

        #endregion

        #region Helper Methods

        public static void CopyDirectory(string sourceDir, string destDir)
        {
            try
            {
                DirectoryInfo dir = new DirectoryInfo(sourceDir);
                DirectoryInfo[] dirs = dir.GetDirectories();

                Directory.CreateDirectory(destDir);

                foreach (FileInfo file in dir.GetFiles())
                {
                    string targetFilePath = Path.Combine(destDir, file.Name);
                    // FIX: Allow overwrite to prevent crashes on rapid consecutive backups
                    file.CopyTo(targetFilePath, true);
                }

                foreach (DirectoryInfo subDir in dirs)
                {
                    string newDestDir = Path.Combine(destDir, subDir.Name);
                    CopyDirectory(subDir.FullName, newDestDir);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Error copying directory {sourceDir}: {ex.Message}");
                throw;
            }
        }
        #endregion

        #region Auto-Backup & Core Logic

        // Called at startup to schedule the daily auto-backup
        public static void InitializeAutoBackup()
        {
            if (!SettingsManager.EnableAutoBackup) return;

            // Check if already ran today FOR THE CURRENT PROFILE
            if (SettingsManager.LastAutoBackupDate.Date == DateTime.Today)
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, "Auto-backup skipped: Already ran today.");
                return;
            }

            _autoBackupTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(5)
            };
            _autoBackupTimer.Tick += (s, e) =>
            {
                _autoBackupTimer.Stop();
                PerformAutoBackup();
            };
            _autoBackupTimer.Start();
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, "Auto-backup scheduled for 5 minutes from now.");
        }

        private static void PerformAutoBackup()
        {
            try
            {
                // Double-check setting (in case it changed since startup)
                if (!SettingsManager.EnableAutoBackup) return;

                string timestamp = DateTime.Now.ToString("yyMMddHHmmss");
                string backupFolderName = $"{timestamp}_backup_auto";

                // This calls CreateBackup which resolves Profile Path dynamically
                if (!TryCreateBackup(backupFolderName, silent: true)) return;

                // Update last run date (saves to Active Profile or Master)
                SettingsManager.LastAutoBackupDate = DateTime.Now;
                SettingsManager.SaveSettings();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Auto-backup completed: {backupFolderName}");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Auto-backup failed: {ex.Message}");
            }
        }

        public static void CreateBackup(string folderName, bool silent = false) =>
            TryCreateBackup(folderName, silent);

        internal static bool TryCreateBackup(string folderName, bool silent, bool showSuccess = true)
        {
            Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = Cursors.Wait);
            try
            {
                if (!NoteFramemanager.TryFlushPendingNotes(showError: !silent)) return false;
                Layouts.LayoutManager.FlushWindowEdits();
                string path = ProfileBackupStorage.Create(ProfileManager.CurrentProfileDir, folderName, LogBackupCleanupIssue);
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Backup completed: {path}");
                if (!silent && showSuccess)
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgBackupDone, Strings.DlgBackup);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"CreateBackup error: {ex}");
                if (!silent)
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgBackupFailed", ex.Message), Strings.DlgError);
                return false;
            }
            finally
            {
                Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = null);
            }
        }

        public static void RestoreFromBackup(string backupFolder) => TryRestoreFromBackup(backupFolder);

        internal static bool TryRestoreFromBackup(string backupFolder)
        {
            string profile = ProfileManager.CurrentProfileDir;
            bool restartRequired;
            Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = Cursors.Wait);
            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Starting restore from backup: {backupFolder}");
                ProfileBackupStorage.ReadFrames(backupFolder, profile);
                restartRequired = File.Exists(Path.Combine(backupFolder, "options.json")) &&
                    MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.MsgConfirmRestoreSettings, Strings.DlgRestoreSettings);

                if (!ProfileBackupStorage.SameDirectory(profile, ProfileManager.CurrentProfileDir))
                    throw new InvalidOperationException("The active profile changed while Restore was open. Try again in the intended profile.");
                if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return false;
                Layouts.LayoutManager.FlushWindowEdits();

                string? recovery = ProfileBackupStorage.Restore(profile, backupFolder, restartRequired, LogBackupCleanupIssue);
                Layouts.LayoutManager.InvalidateAfterBackupRestore();
                Framemanager.GetFrameData()?.Clear();
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, "Files restored successfully.");
                if (recovery != null)
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.ImportExport, $"Previous profile data retained in: {recovery}");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Restore failed: {ex}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreFailed", ex.Message), Strings.DlgRestoreError);
                return false;
            }
            finally
            {
                Application.Current?.Dispatcher.Invoke(() => Mouse.OverrideCursor = null);
            }

            if (restartRequired)
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgGlobalSettingsRestored, Strings.DlgRestartRequired);
                try
                {
                    string appPath = Process.GetCurrentProcess().MainModule.FileName;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c ping 127.0.0.1 -n 3 > nul & start \"\" \"{appPath}\"",
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                    Process.GetCurrentProcess().Kill();
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.ImportExport, $"Restart after restore failed: {ex}");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreFailed", ex.Message), Strings.DlgRestartRequired);
                }
            }
            else
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgRestoreDone, Strings.DlgRestore);
            }

            return true;
        }

        private static void LogBackupCleanupIssue(string message) =>
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.ImportExport, message);
        #endregion
    }
}
