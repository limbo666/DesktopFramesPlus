using IWshRuntimeLibrary;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    
    
    
    /// <summary>
    /// Manages all icon operations including extraction, caching, rendering, and updates
    /// Extracted from Framemanager for better code organization and maintainability
    /// Handles icon lifecycle from extraction to display with advanced caching and Unicode support
    /// </summary>
    public static class IconManager
    {
        #region DLL Imports - Windows Icon API
        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern uint ExtractIconEx(string szFileName, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);
        #endregion

        #region Private Fields - Icon Cache
        // Icon cache for performance optimization - moved from Framemanager
        // FIX: Made case-insensitive to survive FileSystemWatcher string mutations
        private static readonly Dictionary<string, ImageSource> iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        #endregion

        #region Public Properties - Cache Access
        /// <summary>
        /// Provides access to icon cache for performance monitoring and cleanup
        /// Used by: Framemanager (for compatibility), debugging operations
        /// Category: Cache Management
        /// </summary>
        public static Dictionary<string, ImageSource> IconCache => iconCache;
        #endregion

        #region Async Thread-Safe Helpers
        /// <summary>
        /// Safely creates a frozen BitmapImage that can be passed across background threads without crashing WPF.
        /// </summary>
        public static BitmapImage CreateFrozenBitmap(string uriString)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // CRITICAL: Forces synchronous load
            bmp.UriSource = new Uri(uriString);
            bmp.EndInit();
            bmp.Freeze(); // CRITICAL: Makes cross-thread safe
            return bmp;
        }

        private static ImageSource FreezeIcon(ImageSource source)
        {
            if (source != null && source.CanFreeze && !source.IsFrozen)
            {
                source.Freeze();
            }
            return source;
        }
        #endregion

        #region Main Icon Operations - Used by: Framemanager, PortalFramemanager, IconDragDropManager
        public static ImageSource GetIconForFile(string targetPath, string filePath, bool isFolder = false,
                            bool isLink = false, bool isShortcut = false, IDictionary<string, object> iconDict = null)
        {
            try
            {
                // --- ULTIMATE SAFETY NET: Filename Fallback ---
                // If the file is locked and we can't read the target, but the file is literally named "Spotify", force the icon.
                string fileLower = Path.GetFileName(filePath).ToLower();
                if (fileLower.Contains("spotify"))
                {
                    var spotIcon = CreateFrozenBitmap("pack://application:,,,/Resources/spotify-White.png");
                    lock (iconCache) { iconCache[filePath] = spotIcon; }
                    return spotIcon;
                }
                if (fileLower.Contains("steam") && isShortcut)
                {
                    var steamIcon = CreateFrozenBitmap("pack://application:,,,/Resources/steam-White.png");
                    lock (iconCache) { iconCache[filePath] = steamIcon; }
                    return steamIcon;
                }

                // Check cache first (Thread-safe)
                lock (iconCache)
                {
                    if (iconCache.ContainsKey(filePath)) return iconCache[filePath];
                }

                ImageSource extractedIcon = null;

                // ==========================================
                // 1. RESOLVE THE TRUE TARGET OF .URL FILES
                // ==========================================
                string actualTarget = targetPath ?? "";

                if (Path.GetExtension(filePath)?.ToLower() == ".url" && System.IO.File.Exists(filePath))
                {
                    // For .url files, 'targetPath' is just the file path. We MUST extract the true destination.
                    string extractedUrl = CoreUtilities.ExtractUrlFromFile(filePath);
                    if (!string.IsNullOrEmpty(extractedUrl))
                    {
                        actualTarget = extractedUrl;
                    }
                    else
                    {
                        // Failsafe: Manually scrape the URL= line if the utility fails
                        try
                        {
                            string[] lines = System.IO.File.ReadAllLines(filePath);
                            foreach (string line in lines)
                            {
                                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                                {
                                    actualTarget = line.Substring(4).Trim();
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }

                string targetLower = actualTarget.ToLower();

                // ==========================================
                // 2. SCAN THE TRUE TARGET FOR CUSTOM PROTOCOLS
                // ==========================================
                if (targetLower.Contains("spotify:") || targetLower.Contains("spotify.com"))
                {
                    extractedIcon = CreateFrozenBitmap("pack://application:,,,/Resources/spotify-White.png");
                }
                else if (targetLower.Contains("steam://"))
                {
                    extractedIcon = CreateFrozenBitmap("pack://application:,,,/Resources/steam-White.png");
                }

                // ==========================================
                // 3. EXTRACT CUSTOM ICONS (Epic Games, etc.)
                // ==========================================
                if (extractedIcon == null && Path.GetExtension(filePath)?.ToLower() == ".url")
                {
                    extractedIcon = ExtractCustomIconFromUrl(filePath);
                    if (extractedIcon == null) extractedIcon = FreezeIcon(Utility.GetShellIcon(filePath, false));
                }

                // ==========================================
                // 4. STANDARD FALLBACKS
                // ==========================================
                if (extractedIcon == null)
                {
                    if (isLink || Path.GetExtension(filePath)?.ToLower() == ".url" || targetLower.StartsWith("http"))
                    {
                        extractedIcon = CreateFrozenBitmap("pack://application:,,,/Resources/link-White.png"); // check
                    }
                    else if (isShortcut)
                    {
                        extractedIcon = ExtractShortcutIcon(filePath, targetPath);
                    }
                    else if (isFolder)
                    {
                        extractedIcon = GetFolderIcon(targetPath);
                    }
                    else
                    {
                        extractedIcon = GetFileIcon(targetPath);
                    }
                }

                // Cache and return (Thread-safe)
                if (extractedIcon != null)
                {
                    lock (iconCache)
                    {
                        iconCache[filePath] = extractedIcon;
                    }
                }
                return extractedIcon;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error extracting icon for {filePath}: {ex.Message}");
                var fallbackIcon = CreateFrozenBitmap("pack://application:,,,/Resources/file-WhiteX.png");
                lock (iconCache) { iconCache[filePath] = fallbackIcon; }
                return fallbackIcon;
            }
        }

        #endregion

        #region Icon Extraction Helpers - Internal Methods

        /// <summary>
        /// Extracts icon from shortcut files with custom icon handling
        /// Used by: GetIconForFile
        /// Category: Shortcut Processing
        /// </summary>
        private static ImageSource ExtractShortcutIcon(string filePath, string targetPath)
        {
            try
            {
                WshShell shell = new WshShell();
                IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(filePath);

                // Handle custom IconLocation with index - but prioritize missing folder icons
                if (!string.IsNullOrEmpty(shortcut.IconLocation))
                {
                    string[] iconParts = shortcut.IconLocation.Split(',');
                    string iconPath = iconParts[0];
                    int iconIndex = 0;

                    if (iconParts.Length == 2 && int.TryParse(iconParts[1], out int parsedIndex))
                    {
                        iconIndex = parsedIndex;
                    }

                    // Check if this is a folder shortcut with missing target
                    bool isTargetMissing = string.IsNullOrEmpty(targetPath) ||
                                         (!System.IO.File.Exists(targetPath) && !Directory.Exists(targetPath));
                    bool isFolderShortcut = (!string.IsNullOrEmpty(targetPath) && Directory.Exists(targetPath)) ||
                                          (shortcut.TargetPath?.ToLower().Contains("explorer.exe") == true);

                    // If it's a missing folder shortcut with system folder icon, use our custom missing icon
                    if (isTargetMissing && isFolderShortcut && iconPath.ToLower().Contains("shell32.dll"))
                    {
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                            $"Using folder-WhiteX.png for missing Unicode folder shortcut {filePath} instead of system icon");
                        return new BitmapImage(new Uri("pack://application:,,,/Resources/folder-WhiteX.png"));
                    }

                    if (System.IO.File.Exists(iconPath))
                    {
                        var customIcon = ExtractIconFromFile(iconPath, iconIndex);
                        if (customIcon != null)
                        {
                            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                                $"Extracted custom icon at index {iconIndex} from {iconPath} for {filePath}");
                            return customIcon;
                        }
                    }
                }

                // Fallback to target icon
                if (!string.IsNullOrEmpty(targetPath))
                {
                    if (System.IO.File.Exists(targetPath))
                    {
                        return System.Drawing.Icon.ExtractAssociatedIcon(targetPath).ToImageSource();
                    }
                    else if (Directory.Exists(targetPath))
                    {
                        return new BitmapImage(new Uri("pack://application:,,,/Resources/folder-White.png"));
                    }
                }

                // Final fallback
                return new BitmapImage(new Uri("pack://application:,,,/Resources/file-WhiteX.png"));
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error extracting shortcut icon for {filePath}: {ex.Message}");
                return new BitmapImage(new Uri("pack://application:,,,/Resources/file-WhiteX.png"));
            }
        }

        /// <summary>
        /// Extracts icon from file using Windows API
        /// Used by: ExtractShortcutIcon
        /// Category: Windows API
        /// </summary>
        public static ImageSource ExtractIconFromFile(string iconPath, int iconIndex)
        {
            try
            {
                IntPtr[] hIcon = new IntPtr[1];
                uint result = ExtractIconEx(iconPath, iconIndex, hIcon, null, 1);

                if (result > 0 && hIcon[0] != IntPtr.Zero)
                {
                    try
                    {
                        return Imaging.CreateBitmapSourceFromHIcon(
                            hIcon[0],
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions()
                        );
                    }
                    finally
                    {
                        DestroyIcon(hIcon[0]);
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error extracting icon from {iconPath} at index {iconIndex}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Gets appropriate folder icon based on existence
        /// Used by: GetIconForFile
        /// Category: Folder Icons
        /// </summary>
        private static ImageSource GetFolderIcon(string folderPath)
        {
            return Directory.Exists(folderPath) ?
                CreateFrozenBitmap("pack://application:,,,/Resources/folder-White.png") :
                CreateFrozenBitmap("pack://application:,,,/Resources/folder-WhiteX.png");
        }

        /// <summary>
        /// Gets file icon with fallback handling
        /// Used by: GetIconForFile
        /// Category: File Icons
        /// </summary>
        //private static ImageSource GetFileIcon(string filePath)
        //{
        //    try
        //    {
        //        if (System.IO.File.Exists(filePath))
        //        {
        //            return System.Drawing.Icon.ExtractAssociatedIcon(filePath).ToImageSource();
        //        }
        //        else
        //        {
        //            return new BitmapImage(new Uri("pack://application:,,,/Resources/file-WhiteX.png"));
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
        //            $"Error extracting file icon for {filePath}: {ex.Message}");
        //        return new BitmapImage(new Uri("pack://application:,,,/Resources/file-WhiteX.png"));
        //    }
        //}


        private static ImageSource GetFileIcon(string filePath)
        {
            try
            {
                if (System.IO.File.Exists(filePath))
                {
                    return FreezeIcon(System.Drawing.Icon.ExtractAssociatedIcon(filePath).ToImageSource());
                }
                else
                {
                    return CreateFrozenBitmap("pack://application:,,,/Resources/file-WhiteX.png");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error extracting file icon for {filePath}: {ex.Message}");

                // FIX: Office/AppX Icon Crash (.pptx, .docx). Fallback to Shell API
                ImageSource shellIcon = Utility.GetShellIcon(filePath, false);
                if (shellIcon != null) return FreezeIcon(shellIcon);

                return CreateFrozenBitmap("pack://application:,,,/Resources/file-WhiteX.png");
            }
        }

        #endregion

        /// <summary>
        /// Rips open a .url file and manually extracts the exact, game-specific icon 
        /// (Solves Epic Games, Steam, and Spotify custom shortcut icons)
        /// </summary>
        private static ImageSource ExtractCustomIconFromUrl(string urlFilePath)
        {
            try
            {
                if (!System.IO.File.Exists(urlFilePath)) return null;

                string[] lines = System.IO.File.ReadAllLines(urlFilePath);
                string iconFile = null;
                int iconIndex = 0;

                foreach (string line in lines)
                {
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    {
                        iconFile = line.Substring(9).Trim();
                    }
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(line.Substring(10).Trim(), out iconIndex);
                    }
                }

                // If we found a specific custom icon path inside the file
                if (!string.IsNullOrEmpty(iconFile) && System.IO.File.Exists(iconFile))
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Found exact game/app IconFile in URL: {iconFile}");

                    // Extract it directly from the source .ico or .exe
                    var customIcon = ExtractIconFromFile(iconFile, iconIndex);
                    if (customIcon != null) return customIcon;

                    // Fallback to standard extraction if ExtractIconFromFile fails
                    return System.Drawing.Icon.ExtractAssociatedIcon(iconFile).ToImageSource();
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Custom URL icon scraper failed: {ex.Message}");
            }
            return null;
        }

        #region Utility Methods - Helper Functions

        /// <summary>
        /// Applies safe hardware acceleration to existing panels without breaking drag/drop logic.
        /// Category: UI Optimization
        /// </summary>
        //public static void OptimizeFramePanel(WrapPanel panel, ScrollViewer scrollViewer)
        //{
        //    if (panel == null) return;

        //    panel.CacheMode = new BitmapCache { EnableClearType = false, RenderAtScale = 1.0, SnapsToDevicePixels = true };
        //    panel.UseLayoutRounding = true;

        //    if (scrollViewer != null)
        //    {
        //        VirtualizingPanel.SetScrollUnit(scrollViewer, ScrollUnit.Pixel);
        //        RenderOptions.SetBitmapScalingMode(scrollViewer, BitmapScalingMode.HighQuality);
        //    }
        //}

        public static void OptimizeFramePanel(WrapPanel panel, ScrollViewer scrollViewer)
        {
            if (panel == null) return;

            // BUG FIX: Temporarily disable BitmapCache. WPF BitmapCache corrupts visuals 
            // if the visual tree updates (async icon load) while the parent is animating or collapsed (Rolled up).
            // panel.CacheMode = new BitmapCache { EnableClearType = false, RenderAtScale = 1.0, SnapsToDevicePixels = true };
            panel.UseLayoutRounding = true;

            if (scrollViewer != null)
            {
                VirtualizingPanel.SetScrollUnit(scrollViewer, ScrollUnit.Pixel);
                RenderOptions.SetBitmapScalingMode(scrollViewer, BitmapScalingMode.HighQuality);
            }
        }


        #endregion

        #region Cache Management - Used by: System cleanup, debugging
        /// <summary>
        /// Clears icon cache for memory management
        /// Used by: System cleanup, debugging operations
        /// Category: Cache Management
        /// </summary>
        public static void ClearIconCache()
        {
            lock (iconCache) iconCache.Clear();
            FrameIconArtwork.ClearCache();
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                "Icon cache cleared");
        }

        /// <summary>
        /// Gets cache statistics for monitoring
        /// Used by: Debugging, performance monitoring
        /// Category: Cache Management
        /// </summary>
        public static int GetCacheSize()
        {
            return iconCache.Count;
        }
        #endregion
    }
}