using IWshRuntimeLibrary;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Desktop_Frames
{
    /// <summary>
    /// Centralized file path and shortcut utilities with Unicode support
    /// Extracted from Framemanager for better code organization and reusability
    /// Handles complex Unicode path scenarios and shortcut resolution
    /// </summary>
    public static class FilePathUtilities
    {
        internal static void WriteShortcutFile(string shortcutPath, string targetPath, bool isFolder)
        {
            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            if (isFolder) shortcut.WorkingDirectory = targetPath;
            shortcut.Save();
        }

        internal static void SetShortcutArguments(string shortcutPath, string arguments)
        {
            if (arguments.IndexOf('\0') >= 0)
                throw new ArgumentException("Shortcut arguments cannot contain NUL characters.");
            if (ShellShortcutDrop.IsNativeShortcut(shortcutPath))
                throw new ArgumentException("Windows Shell shortcuts manage their own launch arguments.");

            try
            {
                var shell = new WshShell();
                var shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                if (!Path.IsPathFullyQualified(shortcut.TargetPath) ||
                    string.Equals(Path.GetFileName(shortcut.TargetPath), "explorer.exe", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Arguments can be edited on ordinary file-target shortcuts.");
                shortcut.Arguments = arguments;
                shortcut.Save();
                var saved = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                if (!string.Equals(saved.Arguments ?? "", arguments, StringComparison.Ordinal))
                    throw new ArgumentException("Windows could not store these shortcut arguments exactly.");
            }
            catch (COMException ex)
            {
                throw new IOException("Windows could not update the shortcut arguments.", ex);
            }
        }

        #region Unicode Shortcut Resolution - Used by: Framemanager (UpdateIcon, ClickEventAdder, LaunchItem)
        /// <summary>
        /// Enhanced shortcut target resolution with Unicode support
        /// Handles both direct shortcuts and explorer.exe-based folder shortcuts
        /// Used by: Framemanager.UpdateIcon, Framemanager.ClickEventAdder, Framemanager.LaunchItem
        /// Category: Unicode Path Resolution
        /// Moved from: Framemanager.GetShortcutTargetUnicodeSafe
        /// </summary>
        public static string GetShortcutTargetUnicodeSafe(string shortcutPath)
        {
            if (!File.Exists(shortcutPath)) return string.Empty;
            try
            {
                var shell = new WshShell();
                var shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                string target = shortcut.TargetPath?.Trim();
                if (target?.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) == true)
                {
                    string folder = shortcut.Arguments?.Trim('"', ' ', '\t');
                    if (Directory.Exists(folder)) return folder;
                }
                if (File.Exists(target) || Directory.Exists(target)) return target;
            }
            catch { }

            try
            {
                string target = ParseShortcutBinary(shortcutPath);
                if (!string.IsNullOrEmpty(target)) return target;
            }
            catch { }

            try { return Utility.GetShortcutTarget(shortcutPath) ?? string.Empty; }
            catch { return string.Empty; }
        }
        #endregion

        public static bool DoesFolderExist(string shortcutPath, bool isFolder)
        {
            if (!isFolder) return false;
            try
            {
                if (!Path.GetExtension(shortcutPath).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                    return Directory.Exists(shortcutPath);
                var shell = new WshShell();
                var shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                string target = shortcut.TargetPath?.Trim();
                string arguments = shortcut.Arguments?.Trim();
                if (target?.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) == true &&
                    !string.IsNullOrEmpty(arguments))
                    return Directory.Exists(arguments.Trim('"', ' ', '\t'));
                return Directory.Exists(target);
            }
            catch { return false; }
        }


        #region Unicode Folder Validation - Used by: Framemanager, Portal Frame operations
        /// <summary>
        /// Unicode-safe folder validation and processing
        /// Handles folders with Unicode characters in their names
        /// Used by: Framemanager.CreateFrame, Portal frame operations
        /// Category: Folder Validation
        /// Moved from: Framemanager.ValidateUnicodeFolderPath
        /// </summary>
        public static bool ValidateUnicodeFolderPath(string folderPath, out string sanitizedPath)
        {
            sanitizedPath = folderPath;

            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Validating Unicode folder path: {folderPath}");

                // Method 1: Direct validation
                if (Directory.Exists(folderPath))
                {
                    // Get the full path to normalize it
                    sanitizedPath = Path.GetFullPath(folderPath);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Unicode folder validation successful: {folderPath} -> {sanitizedPath}");
                    return true;
                }

                // Method 2: Try with different encoding approaches
                try
                {
                    var dirInfo = new DirectoryInfo(folderPath);
                    if (dirInfo.Exists)
                    {
                        sanitizedPath = dirInfo.FullName;
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                            $"Unicode folder validation via DirectoryInfo: {folderPath} -> {sanitizedPath}");
                        return true;
                    }
                }
                catch (Exception dirEx)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                        $"DirectoryInfo validation failed for {folderPath}: {dirEx.Message}");
                }

                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Unicode folder validation failed: {folderPath}");
                return false;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Critical error validating Unicode folder {folderPath}: {ex.Message}");
                sanitizedPath = folderPath; // Keep original on error
                return false;
            }
        }
        #endregion

        #region Path Validation Helpers - Used by: File operations throughout application

        #endregion

        public static int ClearDeadShortcutsFromFrame(dynamic frame) =>
            ShortcutCleanup.Clear((object)frame, ProfileManager.CurrentProfileDir);

        #region Binary Shortcut Parsing - Internal Helper
        /// <summary>
        /// Advanced binary parsing for Unicode shortcuts
        /// Used by: GetShortcutTargetUnicodeSafe as fallback method
        /// Category: Binary File Parsing
        /// </summary>
        private static string ParseShortcutBinary(string shortcutPath)
        {
            try
            {
                byte[] fileContent = System.IO.File.ReadAllBytes(shortcutPath);

                // Convert to both Unicode and ANSI for comprehensive searching
                string fileContentUnicode = System.Text.Encoding.Unicode.GetString(fileContent);
                string fileContentAnsi = System.Text.Encoding.Default.GetString(fileContent);
                string content = fileContentUnicode;

                // Look for explorer.exe with folder arguments (Unicode folder shortcuts)
                var explorerMatches = Regex.Matches(content,
                    @"explorer\.exe\s*""([^""]+)""",
                    RegexOptions.IgnoreCase);

                foreach (Match match in explorerMatches)
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Found explorer.exe match: '{match.Value}', Groups: {match.Groups.Count}");

                    if (match.Groups.Count > 1)
                    {
                        string candidatePath = match.Groups[1].Value.Trim('\0', ' ', '\t', '\r', '\n');
                        if (!string.IsNullOrEmpty(candidatePath) && Directory.Exists(candidatePath))
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                                $"Found Unicode folder path via explorer.exe method: {candidatePath}");
                            return candidatePath;
                        }
                    }
                }

                // Try ANSI encoding for explorer.exe shortcuts
                explorerMatches = Regex.Matches(fileContentAnsi,
                    @"explorer\.exe\s*""([^""]+)""",
                    RegexOptions.IgnoreCase);

                foreach (Match match in explorerMatches)
                {
                    if (match.Groups.Count > 1)
                    {
                        string candidatePath = match.Groups[1].Value.Trim('\0', ' ', '\t', '\r', '\n');
                        if (!string.IsNullOrEmpty(candidatePath) && Directory.Exists(candidatePath))
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                                $"Found folder path via explorer.exe method (ANSI): {candidatePath}");
                            return candidatePath;
                        }
                    }
                }

                // Look for regular folder paths
                var folderMatches = Regex.Matches(content,
                    @"[A-Za-z]:[\\\/][^<>:""|?*\x00-\x1f\x20]+",
                    RegexOptions.IgnoreCase);

                foreach (Match match in folderMatches)
                {
                    string candidatePath = match.Value.Trim('\0', ' ', '\t', '\r', '\n');
                    candidatePath = candidatePath.Replace("\0", "").Trim();

                    if (candidatePath.Length > 5 && candidatePath.Contains("\\"))
                    {
                        try
                        {
                            if (Directory.Exists(candidatePath))
                            {
                                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                                    $"Found valid folder path in binary: {candidatePath}");
                                return candidatePath;
                            }
                        }
                        catch
                        {
                            continue;
                        }
                    }
                }

                // Look for executable paths as final fallback
                var pathMatches = Regex.Matches(fileContentUnicode,
                    @"[A-Za-z]:\\[^<>:""|?*\x00-\x1f]*\.exe",
                    RegexOptions.IgnoreCase);

                foreach (Match match in pathMatches)
                {
                    string candidatePath = match.Value.Trim('\0', ' ', '\t', '\r', '\n');
                    if (System.IO.File.Exists(candidatePath))
                    {
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                            $"Found valid executable path in LNK binary: {candidatePath}");
                        return candidatePath;
                    }
                }

                return string.Empty;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Error parsing shortcut binary {shortcutPath}: {ex.Message}");
                return string.Empty;
            }
        }
        #endregion

        #region URL File Processing - Used by: FrameUtilities (can be enhanced)
        /// <summary>
        /// Enhanced URL extraction from .url files with error handling
        /// Used by: FrameUtilities.ExtractUrlFromFile (can replace existing implementation)
        /// Category: URL Processing
        /// </summary>
        public static string ExtractUrlFromFileAdvanced(string urlFilePath)
        {
            try
            {
                if (!CoreUtilities.SafeFileExists(urlFilePath))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                        $"URL file does not exist: {urlFilePath}");
                    return null;
                }

                string[] lines = System.IO.File.ReadAllLines(urlFilePath);
                foreach (string line in lines)
                {
                    if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    {
                        string url = line.Substring(4).Trim();

                        // Basic URL validation
                        if (Uri.TryCreate(url, UriKind.Absolute, out Uri validUri) &&
                            (validUri.Scheme == Uri.UriSchemeHttp || validUri.Scheme == Uri.UriSchemeHttps))
                        {
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                                $"Extracted and validated URL from {urlFilePath}: {url}");
                            return url;
                        }
                        else
                        {
                            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                                $"Invalid URL format extracted from {urlFilePath}: {url}");
                            return url; // Return anyway, let caller decide
                        }
                    }
                }

                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"No URL= line found in .url file: {urlFilePath}");
                return null;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error reading .url file {urlFilePath}: {ex.Message}");
                return null;
            }
        }
        #endregion
    }
}
