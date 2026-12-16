using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        /// <summary>
        /// Centralized method to attach the standard Context Menu to an icon.
        /// Layout: Edit/Move/Remove -> Copy -> Admin -> Path
        /// Includes LIVE data lookup to ensure Checkable items stay synced.
        /// </summary>
        public static void AttachIconContextMenu(StackPanel sp, dynamic item, dynamic frame, NonActivatingWindow window)
        {
            try
            {
                // Initial snapshot for static properties (Path, Folder status)
                IDictionary<string, object> iconDict = item is IDictionary<string, object> dict ?
                    dict : ((JObject)item).ToObject<IDictionary<string, object>>();

                string filePath = iconDict.ContainsKey("Filename") ? (string)iconDict["Filename"] : "Unknown";
                bool isFolder = iconDict.ContainsKey("IsFolder") && (bool)iconDict["IsFolder"];
                if (FrameCommandItem.IsInternal(filePath))
                {
                    var menu = new FrameContextMenu((object)frame);
                    var edit = new MenuItem { Header = Strings.MenuEdit };
                    var move = new MenuItem { Header = Strings.MenuMove };
                    var remove = new MenuItem { Header = Strings.MenuRemove };
                    var copy = new MenuItem { Header = Strings.MenuCopyItem };
                    edit.Click += (_, _) => EditFrameCommand(window, filePath, sp);
                    move.Click += (_, _) => ItemMoveDialog.ShowMoveDialog(item, frame, window.Dispatcher);
                    remove.Click += (_, _) => RemoveFrameCommand(window, filePath, sp);
                    copy.Click += (_, _) => CopyPasteManager.CopyItem(item, frame);
                    menu.Items.Add(edit);
                    menu.Items.Add(move);
                    menu.Items.Add(remove);
                    menu.Items.Add(new Separator());
                    menu.Items.Add(copy);
                    sp.ContextMenu = menu;
                    return;
                }

                // HELPER: Function to find the LIVE item in memory (Handles Tabs vs Main)
                // We need this because 'item' becomes stale after an update.
                Func<dynamic> GetLiveItem = () =>
                {
                    try
                    {
                        string frameId = frame.Id?.ToString();
                        var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                        if (liveFrame == null) return null;

                        JArray itemsArray = liveFrame.Items as JArray ?? new JArray();

                        // Handle Tabs
                        bool tabsEnabled = liveFrame.TabsEnabled?.ToString().ToLower() == "true";
                        if (tabsEnabled)
                        {
                            var tabs = liveFrame.Tabs as JArray ?? new JArray();
                            int currentTabIndex = Convert.ToInt32(liveFrame.CurrentTab?.ToString() ?? "0");
                            if (currentTabIndex >= 0 && currentTabIndex < tabs.Count)
                            {
                                var activeTab = tabs[currentTabIndex] as JObject;
                                itemsArray = activeTab?["Items"] as JArray ?? itemsArray;
                            }
                        }

                        // Find specific item by filename
                        return itemsArray.FirstOrDefault(i => string.Equals(
                            System.IO.Path.GetFullPath(i["Filename"]?.ToString() ?? ""),
                            System.IO.Path.GetFullPath(filePath),
                            StringComparison.OrdinalIgnoreCase));
                    }
                    catch { return null; }
                };

                ContextMenu iconContextMenu = new FrameContextMenu((object)frame);

                // --- GROUP 1: MANIPULATION ---
                MenuItem miEdit = new MenuItem { Header = Strings.MenuEdit };
                MenuItem miMove = new MenuItem { Header = Strings.MenuMove };
                MenuItem miRemove = new MenuItem { Header = Strings.MenuRemove };

                iconContextMenu.Items.Add(miEdit);
                iconContextMenu.Items.Add(miMove);
                iconContextMenu.Items.Add(miRemove);

                // --- GROUP 2: CLIPBOARD ---
                Separator sepClipboard = new Separator();
                MenuItem miCopyItem = new MenuItem { Header = Strings.MenuCopyItem };

                iconContextMenu.Items.Add(sepClipboard);
                iconContextMenu.Items.Add(miCopyItem);

                // --- GROUP 3: EXECUTION (Conditional) ---
                bool isEligibleForAdmin = !isFolder && !string.IsNullOrEmpty(filePath) &&
                    (System.IO.Path.GetExtension(filePath).ToLower() == ".lnk" || System.IO.Path.GetExtension(filePath).ToLower() == ".exe");

                MenuItem miAlwaysAdmin = null;
                MenuItem miRunAsDifferentUser = null;
                MenuItem miAlwaysRunAsDifferentUser = null;

                if (isEligibleForAdmin)
                {
                    iconContextMenu.Items.Add(new Separator());

                    MenuItem miRunAsAdmin = new MenuItem { Header = Strings.MenuRunAsAdmin };
                    miAlwaysAdmin = new MenuItem
                    {
                        Header = Strings.MenuAlwaysRunAsAdmin,
                        IsCheckable = true
                    };

                    iconContextMenu.Items.Add(miRunAsAdmin);
                    iconContextMenu.Items.Add(miAlwaysAdmin);

                 
                    // Run as Admin Logic
                    miRunAsAdmin.Click += (_, _) => LaunchItemCore(sp, filePath, explicitVerb: "runas");

                    // START- HERE

                    // Toggle Always Admin Logic
                    miAlwaysAdmin.Click += (sender, e) => {
                        var liveItem = GetLiveItem();
                        if (liveItem != null)
                        {
                            bool newVal = !Convert.ToBoolean(liveItem["AlwaysRunAsAdmin"] ?? false);
                            liveItem["AlwaysRunAsAdmin"] = newVal;
                            miAlwaysAdmin.IsChecked = newVal;

                            // Mutually exclusive: Uncheck Different User if Admin is checked
                            if (newVal)
                            {
                                liveItem["AlwaysRunAsDifferentUser"] = false;
                                if (miAlwaysRunAsDifferentUser != null) miAlwaysRunAsDifferentUser.IsChecked = false;
                            }

                            FrameDataManager.SaveFrameData();
                            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling, $"Toggled AlwaysRunAsAdmin to {newVal} for {filePath}");
                        }
                    };
                }

                // --- GROUP 4: PATH / TARGET ---
                Separator sepPath = new Separator();
                iconContextMenu.Items.Add(sepPath);

                MenuItem miCopyPathRoot = new MenuItem { Header = Strings.MenuCopyPath };
                MenuItem miCopyFolder = new MenuItem { Header = Strings.MenuFolderPath };
                MenuItem miCopyFullPath = new MenuItem { Header = Strings.MenuFullPath };

                miCopyPathRoot.Items.Add(miCopyFolder);
                miCopyPathRoot.Items.Add(miCopyFullPath);

                MenuItem miFindTarget = new MenuItem { Header = Strings.MenuOpenTargetFolder };

                iconContextMenu.Items.Add(miCopyPathRoot);
                iconContextMenu.Items.Add(miFindTarget);

                // --- EVENT HANDLERS ---
                miEdit.Click += (s, e) => EditItem(item, frame, window);
                miMove.Click += (s, e) => ItemMoveDialog.ShowMoveDialog(item, frame, window.Dispatcher);

                miRemove.Click += (s, e) =>
                {
                    try
                    {
                        // Use the LIVE lookup to find the item to remove
                        var liveItem = GetLiveItem(); // Returns the JObject from the array

                        // We need the Array itself to remove the item
                        string frameId = frame.Id?.ToString();
                        var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);

                        if (liveFrame != null && liveItem != null)
                        {
                            // Logic to locate the array containing liveItem
                            JArray targetArray = liveFrame.Items as JArray; // Default to main

                            bool tabsEnabled = liveFrame.TabsEnabled?.ToString().ToLower() == "true";
                            if (tabsEnabled)
                            {
                                var tabs = liveFrame.Tabs as JArray;
                                int tabIdx = Convert.ToInt32(liveFrame.CurrentTab?.ToString() ?? "0");
                                if (tabs != null && tabIdx < tabs.Count)
                                {
                                    targetArray = tabs[tabIdx]["Items"] as JArray;
                                }
                            }

                            if (targetArray != null)
                            {
                                targetArray.Remove(liveItem);
                                FrameDataManager.SaveFrameData();
                                var wp = VisualTreeHelper.GetParent(sp) as WrapPanel;
                                if (wp != null) wp.Children.Remove(sp);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error removing: {ex.Message}");
                    }
                };

                miCopyItem.Click += (s, e) => CopyPasteManager.CopyItem(item, frame);

                miFindTarget.Click += (s, e) => {
                    string target = Utility.GetShortcutTarget(filePath);
                    if (!string.IsNullOrEmpty(target) && (System.IO.File.Exists(target) || System.IO.Directory.Exists(target)))
                        Process.Start("explorer.exe", $"/select,\"{target}\"");
                };

                miCopyFolder.Click += async (_, _) => await PathClipboard.CopyAsync(filePath, PathClipboard.PathKind.TargetFolder);
                miCopyFullPath.Click += async (_, _) => await PathClipboard.CopyAsync(filePath, PathClipboard.PathKind.Target);

                // --- DYNAMIC UPDATES (On Open) ---
                MenuItem miSendToDesktop = null;


                iconContextMenu.Opened += (s, e) => {
                    // Fetch live item ONCE per open to prevent variable shadowing errors
                    var currentLiveItem = GetLiveItem();
                    bool isAlwaysDiffUser = currentLiveItem != null && Convert.ToBoolean(currentLiveItem["AlwaysRunAsDifferentUser"] ?? false);

                    bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

                    // Clear dynamic items
                    if (miSendToDesktop != null && iconContextMenu.Items.Contains(miSendToDesktop))
                        iconContextMenu.Items.Remove(miSendToDesktop);
                    if (miRunAsDifferentUser != null && iconContextMenu.Items.Contains(miRunAsDifferentUser))
                        iconContextMenu.Items.Remove(miRunAsDifferentUser);
                    if (miAlwaysRunAsDifferentUser != null && iconContextMenu.Items.Contains(miAlwaysRunAsDifferentUser))
                        iconContextMenu.Items.Remove(miAlwaysRunAsDifferentUser);

                    // 1. Send to Desktop (Ctrl only)
                    if (isCtrl)
                    {
                        miSendToDesktop = new MenuItem { Header = Strings.MenuSendToDesktop };
                        miSendToDesktop.Click += (sender, args) => CopyPasteManager.SendToDesktop(item);
                        int idxCopy = iconContextMenu.Items.IndexOf(miCopyItem);
                        if (idxCopy != -1) iconContextMenu.Items.Insert(idxCopy + 1, miSendToDesktop);
                    }

                    // 2. Different User Options (Ctrl OR if setting is already checked)
                    if (isEligibleForAdmin && (isCtrl || isAlwaysDiffUser))
                    {
                        miRunAsDifferentUser = new MenuItem { Header = Strings.MenuRunAsDifferentUser };
                        miAlwaysRunAsDifferentUser = new MenuItem { Header = Strings.MenuAlwaysRunAsDifferentUser, IsCheckable = true };

                        miRunAsDifferentUser.Click += (_, _) => LaunchItemCore(sp, filePath, explicitVerb: "runasuser");

                        miAlwaysRunAsDifferentUser.Click += (sender, args) => {
                            var liveItem = GetLiveItem();
                            if (liveItem != null)
                            {
                                bool newVal = !Convert.ToBoolean(liveItem["AlwaysRunAsDifferentUser"] ?? false);
                                liveItem["AlwaysRunAsDifferentUser"] = newVal;
                                miAlwaysRunAsDifferentUser.IsChecked = newVal;

                                // Mutually exclusive: Uncheck Admin if Different User is checked
                                if (newVal && miAlwaysAdmin != null)
                                {
                                    liveItem["AlwaysRunAsAdmin"] = false;
                                    miAlwaysAdmin.IsChecked = false;
                                }
                                FrameDataManager.SaveFrameData();
                            }
                        };

                        int idxAdmin = iconContextMenu.Items.IndexOf(miAlwaysAdmin);
                        if (idxAdmin != -1)
                        {
                            iconContextMenu.Items.Insert(idxAdmin + 1, miRunAsDifferentUser);
                            iconContextMenu.Items.Insert(idxAdmin + 2, miAlwaysRunAsDifferentUser);
                        }
                    }

                    // 3. REFRESH CHECK STATES
                    if (currentLiveItem != null)
                    {
                        if (miAlwaysAdmin != null)
                            miAlwaysAdmin.IsChecked = Convert.ToBoolean(currentLiveItem["AlwaysRunAsAdmin"] ?? false);

                        if (miAlwaysRunAsDifferentUser != null && iconContextMenu.Items.Contains(miAlwaysRunAsDifferentUser))
                            miAlwaysRunAsDifferentUser.IsChecked = Convert.ToBoolean(currentLiveItem["AlwaysRunAsDifferentUser"] ?? false);
                    }
                };


                sp.ContextMenu = iconContextMenu;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error attaching context menu: {ex.Message}");
            }
        }





    }
}
