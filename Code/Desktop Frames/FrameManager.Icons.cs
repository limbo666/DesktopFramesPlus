using Desktop_Frames.Localization;
using IWshRuntimeLibrary;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
       /// <summary>
        /// Refresh frame using the same approach as CustomizeFrameForm
        /// This ensures consistent sizing and behavior
        /// </summary>
        public static void RefreshFrameUsingFormApproach(NonActivatingWindow win, dynamic frame)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, $"Refreshing frame using form approach for '{frame.Title}'");

                // Find the WrapPanel
                var wrapPanel = FindWrapPanel(win);
                if (wrapPanel == null)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, "Cannot find WrapPanel for frame refresh");
                    return;
                }

                // Clear existing icons
                wrapPanel.Children.Clear();

                // TABS FEATURE: Check if tabs are enabled and load from appropriate source
                bool tabsEnabled = frame.TabsEnabled?.ToString().ToLower() == "true";
                JArray items = null;

                if (tabsEnabled)
                {
                    // Load from current tab
                    var tabs = frame.Tabs as JArray ?? new JArray();
                    int currentTab = Convert.ToInt32(frame.CurrentTab?.ToString() ?? "0");

                    if (currentTab >= 0 && currentTab < tabs.Count)
                    {
                        var activeTab = tabs[currentTab] as JObject;
                        if (activeTab != null)
                        {
                            items = activeTab["Items"] as JArray ?? new JArray();
                            string tabName = activeTab["TabName"]?.ToString() ?? $"Tab {currentTab}";
                            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                                $"Refreshing icons from tab '{tabName}' for frame '{frame.Title}'");
                        }
                    }
                }
                else
                {
                    // Load from main Items array (existing behavior)
                    items = frame.Items as JArray;
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                        $"Refreshing icons from main Items for frame '{frame.Title}'");
                }

                if (items != null)
                {
                    // Sort items by DisplayOrder and add them (SAME AS FORM)
                    var sortedItems = items
                        .OfType<JObject>()
                        .OrderBy(item => item["DisplayOrder"]?.Value<int>() ?? 0)
                        .ToList();

                    foreach (dynamic item in sortedItems)
                    {
                        // Use the SAME method as the working form
                        AddIcon(item, wrapPanel);

                        // Add basic event handlers (SAME AS FORM)
                        if (wrapPanel.Children.Count > 0)
                        {
                            var sp = wrapPanel.Children[wrapPanel.Children.Count - 1] as StackPanel;
                            if (sp != null)
                            {
                                string filePath = item.Filename?.ToString() ?? "Unknown";
                                bool isFolder = item.IsFolder?.ToString().ToLower() == "true";
                                ClickEventAdder(sp, filePath, isFolder, ((JObject)item)["Arguments"]?.ToString());

                                // FIX: Attach the missing Context Menu
                                AttachIconContextMenu(sp, item, frame, win);
                            }
                        }

                    }

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                        $"Successfully refreshed {sortedItems.Count} icons for frame '{frame.Title}' using form approach");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error refreshing frame using form approach: {ex.Message}");
            }
        }

        /// <summary>
        /// Helper method to find WrapPanel in frame window
        /// </summary>
        private static WrapPanel FindWrapPanel(NonActivatingWindow win)
        {
            try
            {
                var border = win.Content as Border;
                var dockPanel = border?.Child as DockPanel;
                var scrollViewer = dockPanel?.Children.OfType<ScrollViewer>().FirstOrDefault();
                return scrollViewer?.Content as WrapPanel;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error finding WrapPanel: {ex.Message}");
                return null;
            }
        }



        internal static void AddMovedIcon(JObject item, WrapPanel panel, object frame, NonActivatingWindow window,
            int index, TargetChecker checker)
        {
            int previousCount = panel.Children.Count;
            AddIcon(item, panel, frame);
            if (panel.Children.Count <= previousCount || panel.Children[previousCount] is not StackPanel tile) return;
            string path = item["Filename"]?.ToString();
            if (string.IsNullOrEmpty(path)) return;
            bool folder = string.Equals(item["IsFolder"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase);
            ClickEventAdder(tile, path, folder, item["Arguments"]?.ToString());
            AttachIconContextMenu(tile, item, frame, window);

            panel.Children.RemoveAt(previousCount);
            panel.Children.Insert(Math.Clamp(index, 0, panel.Children.Count), tile);
            checker?.RemoveCheckAction(path);
            RegisterIconTargetCheck(checker, tile, path,
                string.Equals(item["IsLink"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase),
                string.Equals(item["IsNetwork"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase));
        }

        public static void AddIcon(dynamic icon, WrapPanel wpcont, dynamic frameContext = null)
        {
            // 1. EXTRACT DATA
            IDictionary<string, object> iconDict = icon is IDictionary<string, object> dict
                ? dict
                : ((JObject)icon).ToObject<IDictionary<string, object>>();

            string filePath = iconDict.ContainsKey("Filename") ? (string)iconDict["Filename"] : "Unknown";
            bool isFolder = iconDict.ContainsKey("IsFolder") && (bool)iconDict["IsFolder"];
            bool isLink = iconDict.ContainsKey("IsLink") && (bool)iconDict["IsLink"];

            bool isNetwork = filePath?.StartsWith(@"\\", StringComparison.Ordinal) == true ||
                (iconDict.TryGetValue("IsNetwork", out var networkFlag) && networkFlag is true);

            // --- STEP 1: Determine Settings Context ---
            dynamic settings = frameContext;
            if (settings == null)
            {
                try
                {
                    if (wpcont.Tag != null)
                    {
                        string frameId = wpcont.Tag.ToString();
                        settings = GetFrameData().FirstOrDefault(f => f.Id?.ToString() == frameId);
                    }
                    if (settings == null)
                    {
                        NonActivatingWindow win = FindVisualParent<NonActivatingWindow>(wpcont);
                        string frameId = win?.Tag?.ToString();
                        if (!string.IsNullOrEmpty(frameId))
                        {
                            settings = GetFrameData().FirstOrDefault(f => f.Id?.ToString() == frameId);
                        }
                    }
                }
                catch { }
            }

            // --- NEW: Identify frame Type (Portal vs Data) ---
            bool isPortal = false;
            if (settings != null)
            {
                try
                {
                    // Handle both JObject (JSON) and ExpandoObject (Runtime)
                    if (settings is JObject jObj)
                        isPortal = jObj["ItemsType"]?.ToString() == "Portal";
                    else
                        isPortal = settings.ItemsType?.ToString() == "Portal";
                }
                catch { }
            }

            StackPanel sp = wpcont is DataFrameIconPanel ? new DataFrameIconTile() : new StackPanel();

            if (!isPortal)
                IconDragDropManager.BindItem(sp, icon as JObject ?? JObject.FromObject((object)icon));

            FrameIconImage ico = new FrameIconImage
            {
                Margin = new Thickness(5),
                SnapsToDevicePixels = true
            };
            if (!isPortal && FrameCommandItem.IsInternal(filePath))
            {
                AddFrameCommandArtwork(sp, ico, icon as JObject ?? JObject.FromObject((object)icon), (object?)settings ?? new JObject());
                wpcont.Children.Add(sp);
                return;
            }


            // --- LAZY LOAD PREPARATION ---
            bool isShortcut = System.IO.Path.GetExtension(filePath).ToLower() == ".lnk";
            bool isUrlFile = System.IO.Path.GetExtension(filePath).ToLower() == ".url";

            // 2. Set an instant placeholder to prevent layout collapsing during load
            // OPTION A: We use your existing transparent 'empty.png' (or null).
            // This reserves the physical space for the grid and catches mouse clicks, 
            // but remains completely invisible until the real icon seamlessly fades in.
            ico.Source = new BitmapImage(new Uri("pack://application:,,,/Resources/placeholder.png", UriKind.Absolute));


            // 3. Assemble Network Overlay
            if (isNetwork)
            {
                Grid iconGrid = new Grid();
                iconGrid.Children.Add(ico);

                TextBlock networkIndicator = new TextBlock
                {
                    Text = "🔗",
                    FontSize = 14,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(65, 135, 225)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(2, 2, 0, 0),
                    Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 2, Opacity = 0.7 }
                };
                iconGrid.Children.Add(networkIndicator);
                sp.Children.Add(iconGrid);
            }
            else
            {
                sp.Children.Add(ico);
            }

            // 4. Assemble Text Label
            string displayName = (!iconDict.ContainsKey("DisplayName") || iconDict["DisplayName"] == null)
                ? System.IO.Path.GetFileNameWithoutExtension(filePath)
                : (string)iconDict["DisplayName"];

            if (string.IsNullOrWhiteSpace(displayName) && !string.IsNullOrWhiteSpace(filePath))
            {
                displayName = filePath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
                                      .Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
                                      .LastOrDefault();
                if (string.IsNullOrWhiteSpace(displayName)) displayName = "Unknown";
            }

            string originalDisplayName = displayName;
            if (displayName.Length > SettingsManager.MaxDisplayNameLength)
                displayName = displayName.Substring(0, SettingsManager.MaxDisplayNameLength) + "...";

            TextBlock lbl = new TextBlock
            {
                Text = displayName,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 70
            };

            sp.Children.Add(lbl);
            sp.Tag = new { FilePath = filePath, IsFolder = isFolder, Arguments = (string)(iconDict.ContainsKey("Arguments") ? iconDict["Arguments"] : null) };
            sp.ToolTip = new ToolTip { Content = originalDisplayName + "\nLoading target..." };

            wpcont.Children.Add(sp); // ADD TO UI INSTANTLY!

            // --- 5. BACKGROUND RESOLVER TASK ---
            // This offloads the 30-second WshShell and Directory.Exists network hangs!
            ico.LoadArtwork = (pixels, request, refresh) =>
            {
                bool folderItem = isFolder;
                ImageSource shortcutIcon = null;
                string targetPath = null;
                bool targetIsUncRoot = false;

                // Helper to safely create unfrozen background images for the UI
                BitmapImage CreateSafeBitmap(string uriPath)
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(uriPath);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze(); // CRITICAL FIX: Allows passing to UI thread
                    return bmp;
                }

                if (isShortcut || isLink || isUrlFile)
                {
                    if (isUrlFile || isLink)
                    {
                        var urlIcon = GetUrlCustomIcon(filePath);
                        if (urlIcon.Path != null) shortcutIcon = FrameIconArtwork.Resource(filePath, urlIcon.Path, urlIcon.Index, pixels, refresh);
                    }

                    if (shortcutIcon == null)
                    {
                        try
                        {
                            WshShell shell = new WshShell();
                            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(System.IO.Path.GetFullPath(filePath));
                            targetPath = shortcut.TargetPath;

                            if (!string.IsNullOrEmpty(shortcut.IconLocation) && shortcut.IconLocation != ",0")
                            {
                                shortcutIcon = FrameIconArtwork.ShortcutResource(filePath, shortcut.IconLocation, pixels, refresh);
                            }
                        }
                        catch { }
                    }
                }

                if (shortcutIcon == null)
                {
                    if (isLink || isUrlFile)
                    {
                        string urlTarget = targetPath;
                        if (string.IsNullOrEmpty(urlTarget))
                        {
                            try
                            {
                                var lines = System.IO.File.ReadAllLines(filePath);
                                var urlLine = lines.FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
                                if (urlLine != null) urlTarget = urlLine.Substring(4).Trim();
                            }
                            catch { }
                        }

                        if (!string.IsNullOrEmpty(urlTarget) && !urlTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !urlTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            shortcutIcon = IconManager.GetIconForFile(targetPath, filePath, folderItem, isLink, isShortcut, iconDict);
                        }

                        if (shortcutIcon == null) shortcutIcon = CreateSafeBitmap("pack://application:,,,/Resources/link-White.png");
                    }
                    else if (isShortcut)
                    {
                        try
                        {
                            if (string.IsNullOrEmpty(targetPath)) targetPath = FilePathUtilities.GetShortcutTargetUnicodeSafe(filePath);
                            if (string.IsNullOrEmpty(targetPath))
                            {
                                try { WshShell shell = new WshShell(); IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(System.IO.Path.GetFullPath(filePath)); targetPath = shortcut.TargetPath; } catch { }
                            }
                            if (IsUncRoot(targetPath)) { targetIsUncRoot = true; folderItem = true; }
                        }
                        catch { }

                        bool targetIsFolder = false;
                        bool targetExists = false;
                        if (!string.IsNullOrEmpty(targetPath))
                        {
                            targetIsFolder = System.IO.Directory.Exists(targetPath) || targetIsUncRoot;
                            targetExists = targetIsFolder || System.IO.File.Exists(targetPath);
                        }

                        if (!targetExists && ScrapeLnkForNetworkRoot(filePath))
                        {
                            targetIsFolder = true; folderItem = true; targetIsUncRoot = true;
                        }

                        if (!isPortal && (folderItem || targetIsFolder)) shortcutIcon = null;
                        else if (targetExists || ShellShortcutDrop.IsNativeShortcut(filePath))
                            shortcutIcon = FrameIconArtwork.Shell(filePath, pixels, refresh) ?? Utility.GetShellIcon(filePath, folderItem);
                    }
                    else
                    {
                        if (!isPortal && folderItem) shortcutIcon = null;
                        else shortcutIcon = FrameIconArtwork.Shell(filePath, pixels, refresh) ?? Utility.GetShellIcon(filePath, folderItem);
                    }
                }

                if (shortcutIcon == null)
                {
                    if (folderItem)
                    {
                        bool isUncRoot = targetIsUncRoot || IsUncRoot(filePath);
                        bool valid = isUncRoot || FilePathUtilities.DoesFolderExist(filePath, folderItem);
                        if (!valid && isShortcut && !string.IsNullOrEmpty(targetPath)) valid = IsUncRoot(targetPath) || System.IO.Directory.Exists(targetPath);
                        shortcutIcon = valid ? CreateSafeBitmap("pack://application:,,,/Resources/folder-White.png") : CreateSafeBitmap("pack://application:,,,/Resources/folder-WhiteX.png");
                    }
                    else shortcutIcon = CreateSafeBitmap("pack://application:,,,/Resources/file-WhiteX.png");
                }

                if (ico.Grayscale && shortcutIcon is BitmapSource coloredIcon)
                    shortcutIcon = FrameIconArtwork.ToGrayscale(coloredIcon);

                if (shortcutIcon != null && shortcutIcon.CanFreeze && !shortcutIcon.IsFrozen)
                {
                    shortcutIcon.Freeze();
                }

                // [Tooltip Parsing]
                string toolTipText = originalDisplayName;
                string resolvedTarget = filePath;

                if (System.IO.Path.GetExtension(filePath).ToLower() == ".lnk") resolvedTarget = FilePathUtilities.GetShortcutTargetUnicodeSafe(filePath);
                else if (System.IO.Path.GetExtension(filePath).ToLower() == ".url")
                {
                    try { string content = System.IO.File.ReadAllText(filePath); var match = System.Text.RegularExpressions.Regex.Match(content, @"URL=([^\r\n]+)"); if (match.Success) resolvedTarget = match.Groups[1].Value.Trim(); } catch { }
                }
                if (string.IsNullOrEmpty(resolvedTarget)) resolvedTarget = filePath;

                string displayTarget = resolvedTarget;
                if (!string.IsNullOrEmpty(displayTarget) && displayTarget.Contains("!") && !displayTarget.Contains(":\\"))
                {
                    string packageId = displayTarget.Split('!')[0]; int hashIndex = packageId.IndexOf('_'); if (hashIndex > 0) packageId = packageId.Substring(0, hashIndex); displayTarget = $"Windows App ({packageId})";
                }
                if (resolvedTarget != filePath) toolTipText += $"\nTarget: {displayTarget}"; else toolTipText += $"\nLocation: {displayTarget}";

                // 6. PUSH TO UI
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!ico.IsCurrent(request)) return;
                    if (shortcutIcon != null) ico.Source = shortcutIcon;
                    sp.ToolTip = new ToolTip { Content = toolTipText };
                }), System.Windows.Threading.DispatcherPriority.Background);
            };





            ApplyIconAppearance(sp, (object)settings);
            ico.StartLoading(isNetwork);
        }

        //    // --- ICON EXTRACTION LOGIC ---
        //    ImageSource shortcutIcon = null;
        //    bool isShortcut = System.IO.Path.GetExtension(filePath).ToLower() == ".lnk";
        //    bool isUrlFile = System.IO.Path.GetExtension(filePath).ToLower() == ".url";

        //    // Variables to track target state
        //    string targetPath = null;
        //    bool targetIsUncRoot = false;

        //    // FIX: Unified Custom Icon Extraction for Links AND Shortcuts
        //    // We check for a custom icon FIRST. If one exists, we use it immediately.
        //    if (isShortcut || isLink || isUrlFile)
        //    {
        //        // NEW: Special handling for .url files using manual parser
        //        if (isUrlFile || isLink)
        //        {
        //            var urlIcon = GetUrlCustomIcon(filePath);
        //            if (urlIcon.Path != null)
        //            {
        //                shortcutIcon = IconManager.ExtractIconFromFile(urlIcon.Path, urlIcon.Index);
        //            }
        //        }

        //        // Existing .lnk logic
        //        if (shortcutIcon == null)
        //        {


        //            try
        //            {
        //                WshShell shell = new WshShell();
        //                IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(System.IO.Path.GetFullPath(filePath));
        //                targetPath = shortcut.TargetPath;

        //                // 1. Try Custom Icon (Properties -> Change Icon)
        //                // Check if IconLocation is valid and NOT ",0" (which implies default)
        //                if (!string.IsNullOrEmpty(shortcut.IconLocation) && shortcut.IconLocation != ",0")
        //                {
        //                    string[] iconParts = shortcut.IconLocation.Split(',');
        //                    string iconPath = iconParts[0];
        //                    int iconIndex = 0;
        //                    if (iconParts.Length == 2 && int.TryParse(iconParts[1], out int parsedIndex))
        //                        iconIndex = parsedIndex;

        //                    if (System.IO.File.Exists(iconPath))
        //                    {
        //                        shortcutIcon = IconManager.ExtractIconFromFile(iconPath, iconIndex);
        //                    }
        //                }
        //            }


        //            catch { }
        //        }
        //        }

        //    // 2. Fallback: Determine Icon if no custom icon found
        //    if (shortcutIcon == null)
        //    {
        //        if (isLink || isUrlFile)
        //        {
        //            // --- NEW: Smart Protocol Detection ---
        //            string urlTarget = targetPath; // Inherit from .lnk extraction if available

        //            if (string.IsNullOrEmpty(urlTarget))
        //            {
        //                try
        //                {
        //                    // Extract the actual URL from the .url file
        //                    var lines = System.IO.File.ReadAllLines(filePath);
        //                    var urlLine = lines.FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
        //                    if (urlLine != null) urlTarget = urlLine.Substring(4).Trim();
        //                }
        //                catch { }
        //            }

        //            // If it's a custom app protocol (e.g., spotify:, steam:), let IconManager grab the specific internal icon
        //            if (!string.IsNullOrEmpty(urlTarget) &&
        //                !urlTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
        //                !urlTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        //            {
        //                shortcutIcon = IconManager.GetIconForFile(targetPath, filePath, isFolder, isLink, isShortcut, iconDict);
        //            }

        //            // If it's a standard web link, or the custom extraction failed, enforce the unified white theme
        //            if (shortcutIcon == null)
        //            {
        //                shortcutIcon = new BitmapImage(new Uri("pack://application:,,,/Resources/link-White.png")); //check
        //            }
        //        }
        //        else if (isShortcut)
        //        {
        //            try
        //            {
        //                // FIX: Use the robust Unicode-Safe reader (IShellLink)
        //                // This handles tricky paths better than WshShell
        //                if (string.IsNullOrEmpty(targetPath))
        //                    targetPath = FilePathUtilities.GetShortcutTargetUnicodeSafe(filePath);

        //                // Fallback to WshShell only if utility failed and we haven't tried yet
        //                if (string.IsNullOrEmpty(targetPath))
        //                {
        //                    try
        //                    {
        //                        WshShell shell = new WshShell();
        //                        IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(System.IO.Path.GetFullPath(filePath));
        //                        targetPath = shortcut.TargetPath;
        //                    }
        //                    catch { }
        //                }

        //                // FIX 1: RUNTIME CORRECTION (Server Root)
        //                // If target is \\192.168.1.10, force isFolder=true immediately.
        //                if (IsUncRoot(targetPath))
        //                {
        //                    targetIsUncRoot = true;
        //                    isFolder = true;   // Force folder treatment!
        //                    isNetwork = true;  // Force network flag
        //                }
        //            }
        //            catch { }

        //            // A. Standard Checks
        //            bool targetIsFolder = false;
        //            bool targetExists = false;

        //            if (!string.IsNullOrEmpty(targetPath))
        //            {
        //                targetIsFolder = System.IO.Directory.Exists(targetPath) || targetIsUncRoot;
        //                targetExists = targetIsFolder || System.IO.File.Exists(targetPath);
        //            }

        //            // B. SCRAPING FALLBACK
        //            // If standard checks failed, scan the file content for \\Server pattern
        //            if (!targetExists)
        //            {
        //                if (ScrapeLnkForNetworkRoot(filePath))
        //                {
        //                    targetIsFolder = true;
        //                    isNetwork = true;      // Network Symbol
        //                    isFolder = true;       // Folder Shape
        //                    targetIsUncRoot = true; // CRITICAL: Force Validity (No White X)
        //                }
        //            }

        //            // C. Icon Selection Logic
        //            if (!isPortal && (isFolder || targetIsFolder))
        //            {
        //                shortcutIcon = null; // Force fall-through to White Theme
        //            }
        //            else if (targetExists)
        //            {
        //                shortcutIcon = Utility.GetShellIcon(targetPath, targetIsFolder);
        //            }
        //            else
        //            {
        //                shortcutIcon = Utility.GetShellIcon(filePath, isFolder);
        //            }
        //        }
        //        else
        //        {
        //            // Standard File/Folder (Not a shortcut/link)
        //            if (!isPortal && isFolder)
        //            {
        //                shortcutIcon = null;
        //            }
        //            else
        //            {
        //                shortcutIcon = Utility.GetShellIcon(filePath, isFolder);
        //            }
        //        }
        //    }

        //    // Final Fallback (The White Theme Logic)
        //    if (shortcutIcon == null)
        //    {
        //        if (isFolder)
        //        {
        //            // FIX 2: VALIDATION OVERRIDE
        //            // If it is a UNC Root (either detected via shortcut target or direct path), consider it "Valid"
        //            bool isUncRoot = targetIsUncRoot || IsUncRoot(filePath);
        //            bool valid = isUncRoot || FilePathUtilities.DoesFolderExist(filePath, isFolder);

        //            // Double check target if shortcut
        //            if (!valid && isShortcut && !string.IsNullOrEmpty(targetPath))
        //            {
        //                valid = IsUncRoot(targetPath) || System.IO.Directory.Exists(targetPath);
        //            }

        //            if (valid)
        //                shortcutIcon = new BitmapImage(new Uri("pack://application:,,,/Resources/folder-White.png"));
        //            else
        //                shortcutIcon = new BitmapImage(new Uri("pack://application:,,,/Resources/folder-WhiteX.png"));
        //        }
        //        else
        //        {
        //            shortcutIcon = new BitmapImage(new Uri("pack://application:,,,/Resources/file-WhiteX.png"));
        //        }
        //    }

        //    ico.Source = shortcutIcon;










        //    // Apply Grayscale
        //    if (grayscale && shortcutIcon is BitmapSource bmp)
        //    {
        //        ico.Source = new FormatConvertedBitmap(bmp, PixelFormats.Gray8, BitmapPalettes.Gray256, 0);
        //    }
        //    else if (grayscale)
        //    {
        //        ico.Opacity = 0.6;
        //        ico.Effect = new DropShadowEffect { Color = Colors.Gray, BlurRadius = 0, ShadowDepth = 0 };
        //    }

        //    // --- NEW: Apply Icon Tint ---
        //    double targetIconOpacity = 1.0;
        //    if (SettingsManager.ApplyTintToIcons)
        //    {
        //        // Convert TintValue (0-100) to Opacity (0.0-1.0)
        //        // We use a slight offset because 0% tint would make icons invisible.
        //        // A minimum of 20% opacity ensures they remain clickable.
        //        targetIconOpacity = Math.Max(0.2, SettingsManager.TintValue / 100.0);
        //        ico.Opacity = targetIconOpacity;
        //    }

        //    // --- STEP 4: Network Overlay ---
        //    if (isNetwork)
        //    {
        //        Grid iconGrid = new Grid { Width = iconWidth + 8, Height = iconHeight + 8 };
        //        iconGrid.Children.Add(ico);

        //        TextBlock networkIndicator = new TextBlock
        //        {
        //            Text = "🔗",
        //            FontSize = 14,
        //            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(65, 135, 225)),
        //            HorizontalAlignment = HorizontalAlignment.Left,
        //            VerticalAlignment = VerticalAlignment.Top,
        //            Margin = new Thickness(2, 2, 0, 0),
        //            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 2, Opacity = 0.7 }
        //        };

        //        iconGrid.Children.Add(networkIndicator);
        //        sp.Children.Add(iconGrid);
        //    }
        //    else
        //    {
        //        sp.Children.Add(ico);
        //    }

        //    // --- STEP 5: Text Label ---
        //    string displayName = (!iconDict.ContainsKey("DisplayName") || iconDict["DisplayName"] == null)
        //        ? System.IO.Path.GetFileNameWithoutExtension(filePath)
        //        : (string)iconDict["DisplayName"];

        //    // --- BUG FIX: Recover missing names for UNC Roots and Drives ---
        //    if (string.IsNullOrWhiteSpace(displayName) && !string.IsNullOrWhiteSpace(filePath))
        //    {
        //        displayName = filePath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
        //                              .Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
        //                              .LastOrDefault();
        //        if (string.IsNullOrWhiteSpace(displayName)) displayName = "Unknown";
        //    }

        //    if (displayName.Length > SettingsManager.MaxDisplayNameLength)
        //        displayName = displayName.Substring(0, SettingsManager.MaxDisplayNameLength) + "...";

        //    System.Windows.Media.Brush textBrush = System.Windows.Media.Brushes.White;
        //    if (!string.IsNullOrEmpty(textColorName))
        //    {
        //        try { textBrush = new SolidColorBrush(Utility.GetColorFromName(textColorName)); } catch { }
        //    }

        //    TextBlock lbl = new TextBlock
        //    {
        //        Text = displayName,
        //        TextWrapping = TextWrapping.Wrap,
        //        TextAlignment = TextAlignment.Center,
        //        HorizontalAlignment = HorizontalAlignment.Center,
        //        Foreground = textBrush,
        //        MaxWidth = 70,
        //        Opacity = SettingsManager.ApplyTintToIcons ? Math.Max(0.2, SettingsManager.TintValue / 100.0) : 1.0
        //    };

        //    if (!disableShadow)
        //    {
        //        lbl.Effect = new DropShadowEffect { Color = Colors.Black, Direction = 315, ShadowDepth = 2, BlurRadius = 3, Opacity = 0.8 };
        //    }

        //    sp.Children.Add(lbl);
        //    sp.Tag = new { FilePath = filePath, IsFolder = isFolder, Arguments = (string)(iconDict.ContainsKey("Arguments") ? iconDict["Arguments"] : null) };

        //    // FIX: Show the final target in the tooltip instead of the internal shortcut path
        //    string toolTipText = displayName;
        //    string resolvedTarget = filePath;

        //    if (System.IO.Path.GetExtension(filePath).ToLower() == ".lnk")
        //    {
        //        resolvedTarget = FilePathUtilities.GetShortcutTargetUnicodeSafe(filePath);
        //    }
        //    else if (System.IO.Path.GetExtension(filePath).ToLower() == ".url")
        //    {
        //        try
        //        {
        //            // Try to extract the true web URL or protocol from the file
        //            string content = System.IO.File.ReadAllText(filePath);
        //            var match = System.Text.RegularExpressions.Regex.Match(content, @"URL=([^\r\n]+)");
        //            if (match.Success) resolvedTarget = match.Groups[1].Value.Trim();
        //        }
        //        catch { }
        //    }

        //    // Fallback in case extraction fails
        //    if (string.IsNullOrEmpty(resolvedTarget)) resolvedTarget = filePath;

        //    string displayTarget = resolvedTarget;

        //    // Clean up MS Store App AUMID targets (e.g. Microsoft.WindowsCalculator_8wekyb3d8bbwe!App)
        //    if (!string.IsNullOrEmpty(displayTarget) && displayTarget.Contains("!") && !displayTarget.Contains(":\\"))
        //    {
        //        string packageId = displayTarget.Split('!')[0];
        //        int hashIndex = packageId.IndexOf('_');
        //        if (hashIndex > 0) packageId = packageId.Substring(0, hashIndex);
        //        displayTarget = $"Windows App ({packageId})";
        //    }

        //    if (resolvedTarget != filePath)
        //    {
        //        toolTipText += $"\nTarget: {displayTarget}";
        //    }
        //    else
        //    {
        //        toolTipText += $"\nLocation: {displayTarget}";
        //    }

        //    sp.ToolTip = new ToolTip { Content = toolTipText };
        //    wpcont.Children.Add(sp);
        //}



    }
}
