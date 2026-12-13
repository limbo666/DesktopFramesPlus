using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    /// <summary>
    /// Tab strip UI, lifecycle (add/rename/delete/switch/move), Tab0 sync, and tab button styling.
    /// Extracted from Framemanager (cut #1 of the FrameManager decomposition roadmap).
    /// Pure move + call-site qualifier changes; no behavior change.
    /// </summary>
    public static partial class TabManager
    {
        // TABS FEATURE: Add new tab with random herb name
        public static void AddNewTab(dynamic frame, NonActivatingWindow frameWindow)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"AddNewTab called for frame '{frame.Title}'");

                // Get fresh frame data
                string frameId = frame.Id?.ToString();
                if (string.IsNullOrEmpty(frameId))
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, "Cannot add tab: frame ID missing");
                    return;
                }

                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (currentFrame == null)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Cannot add tab: frame with ID '{frameId}' not found");
                    return;
                }

                var tabs = currentFrame.Tabs as JArray ?? new JArray();

                // Generate random herb name with tab index
                string herbName = FrameUtilities.GenerateRandomHerbName();
                string newTabName = $"{tabs.Count}. {herbName}";

                // Create new tab object
                var newTab = new JObject();
                newTab["TabName"] = newTabName;
                newTab["Items"] = new JArray();

                // Add to tabs array
                tabs.Add(newTab);

                // Update frame data properly
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    IDictionary<string, object> frameDict = currentFrame is IDictionary<string, object> dict ?
                        dict : ((JObject)currentFrame).ToObject<IDictionary<string, object>>();

                    frameDict["Tabs"] = tabs; // Store JArray directly
                    frameDict["CurrentTab"] = tabs.Count - 1; // Switch to new tab

                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                    FrameDataManager.SaveFrameData();

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        $"Added new tab '{newTabName}' to frame '{currentFrame.Title}'");

                    // Get updated frame and refresh the display
                    var updatedFrame = FrameDataManager.FrameData[frameIndex];
                    int newTabIndex = tabs.Count - 1;

                    // Refresh content and styling
                    Framemanager.RefreshFrameContentSimple(frameWindow, updatedFrame, newTabIndex);
                    RefreshTabStyling(frameWindow, newTabIndex);

                    // Refresh the entire tab strip to show new tab
                    RefreshTabStripUI(frameWindow, updatedFrame);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, "New tab added successfully");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Error adding new tab: {ex.Message}");
            }
        }


        // TABS FEATURE: Delete tab with confirmation, Auto-Export, and Sync Fix
        public static void DeleteTab(dynamic frame, int tabIndex, NonActivatingWindow frameWindow)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"DeleteTab called for frame '{frame.Title}', tab {tabIndex}");

                // 1. Get Fresh Data
                string frameId = frame.Id?.ToString();
                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (currentFrame == null) return;

                var tabs = currentFrame.Tabs as JArray ?? new JArray();

                // 2. Validation: Don't allow deleting the last tab
                if (tabs.Count <= 1)
                {
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgCannotDeleteLastTab, Strings.DlgDeleteTab);
                    return;
                }

                if (tabIndex < 0 || tabIndex >= tabs.Count) return;

                var tab = tabs[tabIndex] as JObject;
                if (tab == null) return;

                string tabName = tab["TabName"]?.ToString() ?? $"Tab {tabIndex}";
                var items = tab["Items"] as JArray ?? new JArray();

                // 3. Confirmation
                if (items.Count > 0)
                {
                    bool result = MessageBoxesManager.ShowTabDeleteConfirmationForm(tabName, items.Count);
                    if (!result)
                    {
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, $"User cancelled tab deletion for '{tabName}'");
                        return;
                    }
                }

                // --- Auto-Export Logic (Tabs follow Frame Settings) ---
                if (SettingsManager.ExportShortcutsOnFrameDeletion && items.Count > 0)
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        $"Auto-exporting {items.Count} items from tab '{tabName}' before deletion.");

                    int exportCount = 0;
                    foreach (var item in items)
                    {
                        try
                        {
                            CopyPasteManager.SendToDesktop(item);
                            exportCount++;
                        }
                        catch (Exception ex)
                        {
                            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Failed to export item from tab: {ex.Message}");
                        }
                    }
                }
                // -----------------------------------------------------------

                // 4. Remove Tab
                tabs.RemoveAt(tabIndex);

                // 5. Calculate New Active Tab
                int currentTab = Convert.ToInt32(currentFrame.CurrentTab?.ToString() ?? "0");
                int newCurrentTab = currentTab;

                // Shift logic:
                // If we deleted the active tab -> Go to previous (or 0)
                // If we deleted a tab BEFORE the active one -> Active tab shifts down by 1
                // If we deleted a tab AFTER the active one -> Active index stays same
                if (tabIndex <= currentTab)
                {
                    newCurrentTab = Math.Max(0, currentTab - 1);
                }

                // 6. Save Data
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    IDictionary<string, object> frameDict = currentFrame is IDictionary<string, object> dict ?
                        dict : ((JObject)currentFrame).ToObject<IDictionary<string, object>>();

                    frameDict["Tabs"] = tabs;
                    frameDict["CurrentTab"] = newCurrentTab;

                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                    FrameDataManager.SaveFrameData();

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        $"Deleted tab '{tabName}' from frame '{currentFrame.Title}'. New Active Tab: {newCurrentTab}");

                    // --- BUG FIX: FORCE SYNC WITH MAIN ITEMS ---
                    // Now that the tabs have shifted, "Tab 0" might be different.
                    // We must force 'Main.Items' to mirror the NEW 'Tab 0' to prevent "Ghost Icons" 
                    // from appearing if the user later disables tabs.
                    if (tabs.Count > 0)
                    {
                        SynchronizeTab0Content(frameId, "tab0", "full");
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, "Forced Tab0 synchronization after deletion.");
                    }
                    // -------------------------------------------

                    // 7. REFRESH UI
                    var updatedFrame = FrameDataManager.FrameData[frameIndex];

                    // A. Refresh the Icons (Content)
                    Framemanager.RefreshFrameContentSimple(frameWindow, updatedFrame, newCurrentTab);

                    // B. Refresh the Tab Buttons (Strip)
                    RefreshTabStripUI(frameWindow, updatedFrame);

                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, "Tab deletion UI refresh complete");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Error deleting tab: {ex.Message}");
            }
        }


        // TABS FEATURE: Switch tab using frame ID
        // FIXED: Now calls RefreshTabStripUI instead of RefreshTabStyling to force a clean redraw.
        public static void SwitchTabByFrame(dynamic frame, int newTabIndex, NonActivatingWindow frameWindow)
        {
            try
            {
                // Get fresh frame data by ID to avoid stale references
                string frameId = frame.Id?.ToString();
                if (string.IsNullOrEmpty(frameId)) return;

                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (currentFrame == null) return;

                // Validate tab index
                var tabs = currentFrame.Tabs as JArray ?? new JArray();
                if (newTabIndex < 0 || newTabIndex >= tabs.Count) return;

                // Check current tab
                int currentTabIndex = Convert.ToInt32(currentFrame.CurrentTab?.ToString() ?? "0");
                if (currentTabIndex == newTabIndex) return; // Already there

                // Update Data
                IDictionary<string, object> frameDict = currentFrame as IDictionary<string, object> ??
                    ((JObject)currentFrame).ToObject<IDictionary<string, object>>();
                frameDict["CurrentTab"] = newTabIndex;

                // Save
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                    FrameDataManager.SaveFrameData();
                }

                var freshFrame = FrameDataManager.FrameData[frameIndex];

                // 1. Refresh Icons (Content)
                Framemanager.RefreshFrameContentSimple(frameWindow, freshFrame, newTabIndex);

                // 2. Refresh Tabs (UI Redraw) - THE FIX
                // We use RefreshTabStripUI instead of RefreshTabStyling.
                // This destroys the old buttons and creates new ones with the correct "Active" state baked in.
                RefreshTabStripUI(frameWindow, freshFrame);

                string tabName = tabs[newTabIndex]["TabName"]?.ToString() ?? $"Tab {newTabIndex}";
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate, $"Switched to tab '{tabName}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Error switching tab: {ex.Message}");
            }
        }







        // TABS FEATURE: Move Tab (Left/Right)
        public static void MoveTab(dynamic frame, int fromIndex, int direction, NonActivatingWindow frameWindow)
        {
            try
            {
                // Direction: -1 for Left, +1 for Right
                int toIndex = fromIndex + direction;

                // 1. Get Fresh Data
                string frameId = frame.Id?.ToString();
                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (currentFrame == null) return;

                var tabs = currentFrame.Tabs as JArray;
                if (tabs == null) return;

                // 2. Validate Bounds
                if (toIndex < 0 || toIndex >= tabs.Count) return;

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                    $"Moving tab {fromIndex} to {toIndex} for frame '{currentFrame.Title}'");

                // 3. Swap Tabs
                var tempTab = tabs[fromIndex];
                tabs[fromIndex] = tabs[toIndex];
                tabs[toIndex] = tempTab;

                // 4. Update CurrentTab Index if necessary
                // If we moved the active tab, follow it. 
                // If we moved a tab into the active slot, update the index to stay on the same content.
                int currentTabIdx = Convert.ToInt32(currentFrame.CurrentTab?.ToString() ?? "0");

                if (currentTabIdx == fromIndex)
                {
                    currentFrame.CurrentTab = toIndex; // Follow the moved tab
                }
                else if (currentTabIdx == toIndex)
                {
                    currentFrame.CurrentTab = fromIndex; // The other tab swapped into our slot
                }

                // 5. Save & Refresh
                int frameIndex = FrameDataManager.FrameData.FindIndex(f => f.Id?.ToString() == frameId);
                if (frameIndex >= 0)
                {
                    IDictionary<string, object> frameDict = currentFrame is IDictionary<string, object> dict ?
                        dict : ((JObject)currentFrame).ToObject<IDictionary<string, object>>();

                    frameDict["Tabs"] = tabs;
                    frameDict["CurrentTab"] = currentFrame.CurrentTab; // Updated index

                    FrameDataManager.FrameData[frameIndex] = JObject.FromObject(frameDict);
                    FrameDataManager.SaveFrameData();

                    // Refresh Strip (Buttons)
                    RefreshTabStripUI(frameWindow, FrameDataManager.FrameData[frameIndex]);

                    // Refresh Content (Icons) - just in case the active tab index changed logic
                    Framemanager.RefreshFrameContentSimple(frameWindow, FrameDataManager.FrameData[frameIndex], (int)frameDict["CurrentTab"]);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Error moving tab: {ex.Message}");
            }
        }
    }
}
