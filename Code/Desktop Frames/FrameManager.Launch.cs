using Desktop_Frames.Localization;
using IWshRuntimeLibrary;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void LaunchItem(StackPanel sp, string path, bool isFolder, string arguments = null)
            => LaunchItemCore(sp, path, arguments);

        internal static void LaunchItemFromCli(StackPanel sp, string path, string? arguments)
            => LaunchItemCore(sp, path, arguments, userInitiated: false);

        private static void LaunchItemCore(StackPanel sp, string path, string? arguments = null, string? explicitVerb = null,
            bool userInitiated = true)
        {
            try
            {
                // --- NEW: Ignore clicks on internal placeholders ---
                if (FrameCommandItem.IsInternal(path)) return;
                // 1. Visual Feedback
                NonActivatingWindow win = FindVisualParent<NonActivatingWindow>(sp);

                // FIX: Use ID (Tag) lookup instead of Title (Robust)
                string frameId = win?.Tag?.ToString();
                dynamic frame = null;

                if (!string.IsNullOrEmpty(frameId))
                {
                    frame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                }

                // Fallback to Title only if ID lookup failed
                if (frame == null)
                {
                    frame = FrameDataManager.FrameData.FirstOrDefault(f => f.Title == win?.Title);
                }

                // FIX: Read LIVE Global Setting directly from SettingsManager
                // This bypasses the stale _options cache.
                LaunchEffectsManager.LaunchEffect effect = SettingsManager.LaunchEffect;

                // Check for frame-Specific Override
                string customEffect = frame?.CustomLaunchEffect?.ToString();
                if (!string.IsNullOrEmpty(customEffect))
                {
                    try
                    {
                        effect = (LaunchEffectsManager.LaunchEffect)Enum.Parse(typeof(LaunchEffectsManager.LaunchEffect), customEffect, true);
                    }
                    catch { }
                }

                LaunchEffectsManager.ExecuteLaunchEffect(sp, effect);

                // 2. Path Resolution
                string profile = ProfileManager.CurrentProfileName;
                string? profileDirectory = null;
                string fullPath = path;
                try
                {
                    profileDirectory = ProfileManager.CurrentProfileDir;
                    fullPath = Path.GetFullPath(path, profileDirectory);
                }
                catch { }

                string extension = System.IO.Path.GetExtension(fullPath).ToLower();
                bool isUrlFile = extension == ".url";
                bool isLnk = extension == ".lnk";
                bool isStoreApp = isLnk && Utility.IsStoreAppShortcut(fullPath);
                bool isNativeLink = isLnk && (isStoreApp || ShellShortcutDrop.ReadShortcutTarget(fullPath) != null);

                string targetPath = fullPath;
                string workingDirectory = "";
                string finalArguments = arguments ?? "";

                // 3. Resolve Target
                if (isUrlFile)
                {
                    targetPath = ExtractUrlFromUrlFile(fullPath);
                    if (string.IsNullOrEmpty(targetPath))
                    {
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgInvalidUrlFile", path), Strings.DlgError);
                        return;
                    }
                }
                else if (isLnk && !isNativeLink)
                {
                    string resolved = FilePathUtilities.GetShortcutTargetUnicodeSafe(fullPath);
                    if (string.IsNullOrEmpty(resolved)) resolved = GetScrapedNetworkPath(fullPath);

                    if (!string.IsNullOrEmpty(resolved))
                    {
                        targetPath = resolved;
                        try
                        {
                            WshShell shell = new WshShell();
                            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(fullPath);
                            string rawTarget = shortcut.TargetPath?.ToLower() ?? "";
                            if (!rawTarget.EndsWith("explorer.exe"))
                            {
                                if (string.IsNullOrEmpty(finalArguments)) finalArguments = shortcut.Arguments;
                                workingDirectory = shortcut.WorkingDirectory;
                            }
                            else if (string.IsNullOrEmpty(finalArguments) &&
                                     string.Equals(System.IO.Path.GetFileName(rawTarget), "explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                                     shortcut.Arguments?.TrimStart().TrimStart('"').StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase) == true)
                            {
                                // Explorer's AppsFolder destination lives in the shortcut's arguments.
                                finalArguments = shortcut.Arguments;
                            }
                        }
                        catch { }
                    }
                }

                // 4. Classification
                bool isWebUrl = IsWebUrl(targetPath);
                bool isNetworkRoot = !string.IsNullOrEmpty(targetPath) && targetPath.StartsWith(@"\\") && !targetPath.Contains(@":\");
                bool isSpecialPath = IsSpecialWindowsPath(targetPath);

                bool isTargetFolder = false;
                bool targetExists = false;

                if (!isWebUrl && !isSpecialPath && !isNetworkRoot && !isNativeLink)
                {
                    isTargetFolder = System.IO.Directory.Exists(targetPath);
                    targetExists = isTargetFolder || System.IO.File.Exists(targetPath);
                }

                // 5. Validation Guard
                if (!targetExists && !isWebUrl && !isSpecialPath && !isNativeLink && !isNetworkRoot)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling, $"Target not found: {targetPath}");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgTargetNotFound", targetPath), Strings.DlgLaunchError);
                    return;
                }

                // 6. Admin & Different User Logic
                bool alwaysRunAsAdmin = false;
                bool alwaysRunAsDifferentUser = false;
                try
                {
                    if (frame != null && frame.ItemsType?.ToString() == "Data")
                    {
                        var items = frame.Items as JArray ?? new JArray();
                        bool tabsEnabled = frame.TabsEnabled?.ToString().ToLower() == "true";

                        if (tabsEnabled)
                        {
                            var tabs = frame.Tabs as JArray ?? new JArray();
                            int currentTabIndex = Convert.ToInt32(frame.CurrentTab?.ToString() ?? "0");
                            if (currentTabIndex >= 0 && currentTabIndex < tabs.Count)
                            {
                                var currentTab = tabs[currentTabIndex] as JObject;
                                items = currentTab?["Items"] as JArray ?? items;
                            }
                        }

                        var matchingItem = items.FirstOrDefault(i => string.Equals(
                            ShortcutCleanup.ResolvePath(i["Filename"]?.ToString(), ProfileManager.CurrentProfileDir),
                            fullPath, StringComparison.OrdinalIgnoreCase));

                        if (matchingItem != null)
                        {
                            alwaysRunAsAdmin = Convert.ToBoolean(matchingItem["AlwaysRunAsAdmin"] ?? false);
                            alwaysRunAsDifferentUser = Convert.ToBoolean(matchingItem["AlwaysRunAsDifferentUser"] ?? false);
                        }
                    }
                }
                catch { }

                // 7. Execution
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.UseShellExecute = true;

                if (!isWebUrl && !isSpecialPath && !isTargetFolder && !isNetworkRoot && (!isNativeLink || isStoreApp))
                {
                    if (explicitVerb != null)
                        psi.Verb = explicitVerb;
                    else if (alwaysRunAsAdmin)
                        psi.Verb = "runas";
                    else if (alwaysRunAsDifferentUser)
                        psi.Verb = "runasuser";
                }

                if (isStoreApp)
                {
                    psi.FileName = "explorer.exe";
                    psi.Arguments = $"\"{fullPath}\"";
                    psi.WorkingDirectory = "";
                }
                else if (isNativeLink)
                {
                    psi.FileName = fullPath;
                }
                else if (isWebUrl)
                {
                    psi.FileName = targetPath;
                }
                else if (isTargetFolder || isNetworkRoot)
                {
                    psi.FileName = "explorer.exe";
                    psi.Arguments = $"\"{targetPath}\"";
                }
                else
                {
                    psi.FileName = targetPath;
                    if (!string.IsNullOrEmpty(finalArguments)) psi.Arguments = finalArguments;
                    if (!isSpecialPath) psi.WorkingDirectory = ResolveLaunchWorkingDirectory(targetPath, workingDirectory);
                }

                using var process = Process.Start(psi);
                if (userInitiated && UsageStatistics.Collect && profileDirectory != null && win != null &&
                    frame?.ItemsType?.ToString() == "Data")
                    UsageStatistics.RecordShortcut(profile, fullPath, profileDirectory);
                if (isWebUrl || isSpecialPath || isNativeLink)
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                        $"Sent shortcut '{Path.GetFileName(fullPath)}' to Windows.");
                else
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                        $"Opened '{targetPath}' (Start in: '{psi.WorkingDirectory}', verb: '{psi.Verb}').");
            }
            catch (Exception ex)
            {
                if (!ex.Message.Contains("canceled"))
                {
                    LogManager.LogError(LogManager.LogCategory.IconHandling, $"Could not launch shortcut '{path}'", ex);
                    if (!SettingsManager.SuppressLaunchWarnings)
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgLaunchFailed", ex.Message), Strings.DlgLaunchError);
                }
            }
        }

        internal static string ResolveLaunchWorkingDirectory(string target, string? configured)
        {
            if (!Path.IsPathFullyQualified(target)) return "";
            string? parent = Path.GetDirectoryName(target);
            if (string.IsNullOrEmpty(parent)) return "";
            if (!string.IsNullOrWhiteSpace(configured))
            {
                string path = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));
                try
                {
                    if (Path.IsPathFullyQualified(path) && Directory.Exists(path)) return Path.GetFullPath(path);
                    if (!Path.IsPathRooted(path))
                    {
                        // Relative Start in entries follow the target executable, independent of the app or profile folder.
                        string relative = Path.GetFullPath(path, parent);
                        if (Directory.Exists(relative)) return relative;
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
            }
            return Directory.Exists(parent) ? parent : "";
        }


        //// Determines if a path is a web URL
        //private static bool IsWebUrl(string path)
        //{
        //    if (string.IsNullOrEmpty(path)) return false;

        //    return path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        //           path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        //           path.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase) ||
        //           path.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
        //   path.StartsWith("steam://", StringComparison.OrdinalIgnoreCase);
        //}

        // Determines if a path is a web URL
        private static bool IsWebUrl(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            if (Uri.TryCreate(path, UriKind.Absolute, out Uri uriResult))
            {
                string scheme = uriResult.Scheme.ToLower();
                return scheme == Uri.UriSchemeHttp ||
                       scheme == Uri.UriSchemeHttps ||
                       scheme == Uri.UriSchemeFtp ||
                       scheme == Uri.UriSchemeMailto;
            }
            return false;
        }


        //// Determines if a path is a special Windows path
        //private static bool IsSpecialWindowsPath(string path)
        //{
        //    if (string.IsNullOrEmpty(path)) return false;

        //    return path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
        //           path.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
        //           path.StartsWith("ms-", StringComparison.OrdinalIgnoreCase) ||
        //           path.Contains("::") ||
        //           path.StartsWith("control", StringComparison.OrdinalIgnoreCase);
        //}


        // Determines if a path is a special Windows path
        private static bool IsSpecialWindowsPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            // Support Custom App Protocols globally (steam://, spotify:, discord:, etc.)
            if (Uri.TryCreate(path, UriKind.Absolute, out Uri uriResult))
            {
                string scheme = uriResult.Scheme.ToLower();
                if (scheme != Uri.UriSchemeFile &&
                    scheme != Uri.UriSchemeHttp &&
                    scheme != Uri.UriSchemeHttps &&
                    scheme != Uri.UriSchemeFtp &&
                    scheme != Uri.UriSchemeMailto)
                {
                    return true;
                }
            }

            return path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("ms-", StringComparison.OrdinalIgnoreCase) ||
                   path.Contains("::") ||
                   path.StartsWith("control", StringComparison.OrdinalIgnoreCase);
        }



    }
}
