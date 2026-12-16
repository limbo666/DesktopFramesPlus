using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Desktop_Frames.Localization;

namespace Desktop_Frames
{
    /// <summary>
    /// Manages copy/paste operations for frame items, similar to BackupManager patterns
    /// Allows copying items between frames with temporary storage and cleanup
    /// </summary>
    public static class CopyPasteManager
    {
        #region Private Fields - State Management (BackupManager pattern)
        // Manage copied item state - similar to _lastDeletedFrame pattern
        private static dynamic _copiedItem;
        private static bool _isCopyAvailable;
        private static string _copiedItemFolderPath;
        #endregion

        #region Send to Desktop Operations - Send shortcuts to user's desktop
        /// <summary>
        /// Sends a shortcut to the user's desktop with duplicate handling
        /// Uses BackupManager patterns for file operations and desktop detection
        /// </summary>
        /// <param name="icon">The icon/item to send to desktop</param>
        public static void SendToDesktop(dynamic icon) => TrySendToDesktop((object)icon);

        internal static bool TrySendToDesktop(object icon, string? desktopPath = null)
        {
            try
            {

                // Extract item properties - similar to Copy functionality
                IDictionary<string, object> iconDict = icon is IDictionary<string, object> dict ?
                    dict : ((JObject)icon).ToObject<IDictionary<string, object>>();

                string filePath = iconDict.ContainsKey("Filename") ? (string)iconDict["Filename"] : "Unknown";
                string displayName = iconDict.ContainsKey("DisplayName") ? (string)iconDict["DisplayName"] :
                    System.IO.Path.GetFileNameWithoutExtension(filePath);

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Sending to desktop: {displayName} from {filePath}");

                // Verify source shortcut exists
                if (string.IsNullOrEmpty(filePath) || FrameCommandItem.IsInternal(filePath) || !File.Exists(filePath))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                        $"Source file not found or invalid: {filePath}");
                    return false;
                }

                // Get desktop path - BackupManager environment detection pattern
                desktopPath ??= Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Desktop path detected: {desktopPath}");

                if (string.IsNullOrEmpty(desktopPath) || !Directory.Exists(desktopPath))
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                        "Could not detect or access desktop folder");
                    return false;
                }

                string newFileName = Path.GetFileName(CopyWithUniqueName(filePath, desktopPath, Path.GetFileName(filePath)));
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Successfully copied shortcut to desktop: {newFileName}");

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                    $"Item '{displayName}' sent to desktop successfully");

                // No user notification required per user specification
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error sending item to desktop: {ex.Message}");
                // Silent failure - no user notification required
                return false;
            }
        }

        internal static string CopyWithUniqueName(string source, string directory, string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName);
            for (int suffix = 0; ; suffix++)
            {
                string candidate = Path.Combine(directory, suffix == 0 ? fileName : $"{stem} ({suffix}){extension}");
                if (Path.Exists(candidate)) continue;
                try
                {
                    File.Copy(source, candidate, overwrite: false);
                    return candidate;
                }
                catch (IOException ex) when ((ex.HResult & 0xFFFF) is 80 or 183)
                {
                    // A concurrent export or Explorer operation claimed this name.
                }
            }
        }
        #endregion

        #region Public Properties - State Access
        /// <summary>
        /// Gets whether a copy operation is available for pasting
        /// Similar to BackupManager.IsRestoreAvailable pattern
        /// </summary>
        public static bool IsCopyAvailable => _isCopyAvailable;

        /// <summary>
        /// Gets the path to the copied item backup folder
        /// Similar to BackupManager.LastDeletedFolderPath pattern
        /// </summary>
        public static string CopiedItemFolderPath => _copiedItemFolderPath;
        #endregion

        #region 

        /// <summary>
        /// Copies an item to temporary storage for pasting to other frames
        /// Uses BackupManager patterns for file operations and JSON serialization
        /// </summary>
        /// <param name="icon">The icon/item to copy</param>
        /// <param name="frame">The source frame</param>
        public static void CopyItem(dynamic icon, dynamic frame)
        {
            try
            {

                // Extract item properties - similar to BackupManager item handling
                IDictionary<string, object> iconDict = icon is IDictionary<string, object> dict ?
                    dict : ((JObject)icon).ToObject<IDictionary<string, object>>();

                string filePath = iconDict.ContainsKey("Filename") ? (string)iconDict["Filename"] : "Unknown";
                string displayName = iconDict.ContainsKey("DisplayName") ? (string)iconDict["DisplayName"] :
                    System.IO.Path.GetFileNameWithoutExtension(filePath);

                bool isInternal = FrameCommandItem.IsInternal(filePath);
                if (isInternal && string.IsNullOrWhiteSpace(displayName))
                {
                    var command = FrameCommandItem.Read(icon as JObject ?? JObject.FromObject((object)icon));
                    displayName = CustomFrameCommands.Find(command.Action)?.Label ?? Strings.Get("CommandUnavailable");
                }
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Copying item: {displayName} from {filePath}");

                // Set up copy folder path - similar to BackupManager._lastDeletedFolderPath pattern
                string exeDir = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                _copiedItemFolderPath = Path.Combine(exeDir, "CopiedItem");

                // Ensure the copy folder exists - BackupManager pattern
                if (!Directory.Exists(_copiedItemFolderPath))
                {
                    Directory.CreateDirectory(_copiedItemFolderPath);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Created CopiedItem directory: {_copiedItemFolderPath}");
                }

                // Clear previous copied files - BackupManager cleanup pattern
                foreach (var file in Directory.GetFiles(_copiedItemFolderPath))
                {
                    File.Delete(file);
                }
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    "Cleared previous copied item files");

                // Copy the shortcut file if it exists - BackupManager file copy pattern
                if (!isInternal && !string.IsNullOrEmpty(filePath))
                    filePath = Path.GetFullPath(filePath, ProfileManager.CurrentProfileDir);

                if (!isInternal && !string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    string sourceFileName = Path.GetFileName(filePath);
                    string destPath = Path.Combine(_copiedItemFolderPath, sourceFileName);

                    File.Copy(filePath, destPath, true);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Copied shortcut file: {sourceFileName}");
                }
                else if (!isInternal)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                        $"Source file not found or invalid: {filePath}");
                }

                // Store item data - BackupManager JSON serialization pattern
                _copiedItem = icon;
                _isCopyAvailable = true;

                // Save item info to JSON for complete restoration - BackupManager JSON export pattern
                string itemJsonPath = Path.Combine(_copiedItemFolderPath, "CopiedItem.json");
                File.WriteAllText(itemJsonPath, JsonConvert.SerializeObject(icon, Formatting.Indented));

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                    $"Item '{displayName}' copied successfully for pasting");

                // Show auto-closing success notification - MessageDialogs pattern
                MessageBoxesManager.ShowAutoClosingMessageBoxForm(Strings.Get("MsgItemCopiedReady", displayName), Strings.DlgCopyItem, 2000);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error copying item: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgCopyItemFailed", ex.Message), Strings.DlgCopyError);

                // Reset state on error
                _isCopyAvailable = false;
                _copiedItem = null;
            }
        }
        #endregion

        #region
        /// <summary>
        /// Pastes the copied item to a target frame
        /// Uses BackupManager patterns for file operations and frame data updates
        /// </summary>
        /// <param name="targetFrame">The frame to paste the item into</param>
        public static void PasteItem(dynamic targetFrame)
        {
            try
            {
                if (!_isCopyAvailable || _copiedItem == null || string.IsNullOrEmpty(_copiedItemFolderPath))
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                        "No item available to paste");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgNoItemToPaste, Strings.DlgPasteItem);
                    return;
                }

                string? frameId = targetFrame.Id?.ToString();
                object? destination = string.IsNullOrEmpty(frameId) ? null : FrameDataManager.FindFrameById(frameId);
                dynamic liveFrame = destination;
                if (destination is null || liveFrame.ItemsType?.ToString() != "Data")
                    throw new InvalidOperationException("The destination data frame is unavailable.");

                int tab = IconDragDropManager.ActiveTab(liveFrame);
                string? tabsEnabled = liveFrame.TabsEnabled?.ToString();
                if (tab < 0 && string.Equals(tabsEnabled, "true", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The destination tab is unavailable.");

                JArray items = IconDragDropManager.Items(liveFrame, tab);
                if (items == null || items.Any(item => item is not JObject))
                    throw new InvalidOperationException("The destination item list is unavailable.");

                string copiedJson = Path.Combine(_copiedItemFolderPath, "CopiedItem.json");
                JObject pastedItem;
                using (var itemData = File.OpenText(copiedJson))
                    pastedItem = JsonData.ReadObject(itemData);
                string originalFileName = Path.GetFileName(pastedItem["Filename"]?.ToString());
                if (string.IsNullOrEmpty(originalFileName))
                    throw new InvalidOperationException("Invalid copied item - no filename");

                string? managedPath = null;
                try
                {
                    if (FrameCommandItem.IsInternal((string?)pastedItem["Filename"]))
                    {
                        pastedItem = FrameCommandItem.Read(pastedItem).ToItem(FrameCommandItem.NewFilename());
                    }
                    else
                    {
                        string source = Path.Combine(_copiedItemFolderPath, originalFileName);
                        string shortcutsDir = ProfileManager.GetProfileFilePath("Shortcuts");
                        Directory.CreateDirectory(shortcutsDir);
                        managedPath = CopyWithUniqueName(source, shortcutsDir, originalFileName);
                        pastedItem["Filename"] = Path.Combine("Shortcuts", Path.GetFileName(managedPath));
                    }
                    var order = IconDragDropManager.Ordered(items);
                    order.Add(pastedItem);
                    if (!IconDragDropManager.SaveItemOrder(destination!, tab, order))
                        throw new InvalidOperationException("The destination item list changed before paste could finish.");
                }
                catch
                {
                    if (managedPath != null) File.Delete(managedPath);
                    throw;
                }

                CleanCopiedItem();

                var targetWindow = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>()
                    .FirstOrDefault(window => window.Tag?.ToString() == frameId);
                if (targetWindow != null)
                {
                    if (tab >= 0)
                        Framemanager.RefreshFrameContentSimple(targetWindow, liveFrame, tab);
                    else
                        Framemanager.RefreshFrameUsingFormApproach(targetWindow, liveFrame);
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                    $"Item '{originalFileName}' pasted successfully to frame '{liveFrame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error pasting item: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgPasteItemFailed", ex.Message), Strings.DlgPasteError);
            }
        }




        #endregion

        #region Cleanup Operations - Adapted from BackupManager.CleanLastDeletedFolder
        /// <summary>
        /// Cleans the copied item folder and resets availability state
        /// Uses BackupManager cleanup patterns
        /// </summary>
        public static void CleanCopiedItem()
        {
            try
            {
                string exeDir = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                _copiedItemFolderPath = Path.Combine(exeDir, "CopiedItem");

                if (Directory.Exists(_copiedItemFolderPath))
                {
                    // Clear all files in the copy folder - BackupManager cleanup pattern
                    foreach (var file in Directory.GetFiles(_copiedItemFolderPath))
                    {
                        File.Delete(file);
                    }

                    // Remove the directory itself
                    Directory.Delete(_copiedItemFolderPath);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        "Cleaned copied item folder");
                }

                // Reset state - BackupManager reset pattern
                _isCopyAvailable = false;
                _copiedItem = null;
                _copiedItemFolderPath = null;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    "Reset copy/paste state");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error cleaning copied item: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks if there's a copied item available for pasting
        /// Uses BackupManager availability checking patterns
        /// </summary>
        public static bool HasCopiedItem()
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Checking copied item availability - _isCopyAvailable: {_isCopyAvailable}, _copiedItem: {(_copiedItem != null ? "exists" : "null")}");

                if (!_isCopyAvailable || _copiedItem == null)
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        "No copied item available - flags not set");
                    return false;
                }

                // Verify files still exist - BackupManager validation pattern
                string exeDir = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                string copiedItemPath = Path.Combine(exeDir, "CopiedItem");
                string jsonPath = Path.Combine(copiedItemPath, "CopiedItem.json");

                bool folderExists = Directory.Exists(copiedItemPath);
                bool jsonExists = File.Exists(jsonPath);
                bool hasValidCopy = folderExists && jsonExists;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"File validation - Folder exists: {folderExists}, JSON exists: {jsonExists}, Path: {copiedItemPath}");

                if (!hasValidCopy)
                {
                    // Reset state if files are missing - BackupManager consistency pattern
                    _isCopyAvailable = false;
                    _copiedItem = null;
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        "Reset copy state - files no longer exist");
                }

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"HasCopiedItem result: {hasValidCopy}");
                return hasValidCopy;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error checking copied item availability: {ex.Message}");
                return false;
            }
        }
        #endregion
    }
}
