using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        /// <summary>
        /// Exports all icons from a Data frames to the desktop
        /// </summary>
        /// <param name="frame">The frame to export icons from</param>
        /// <param name="showConfirmation">If true, shows a message box on completion. False for silent automation.</param>
        private static void ExportAllIconsToDesktop(dynamic frame, bool showConfirmation = true)
        {
            try
            {
                string? frameId = ReadFrameSetting((object)frame, "Id");
                // Tab edits replace the stored object while the menu retains the original frame.
                object? current = string.IsNullOrEmpty(frameId) ? (object)frame : FrameDataManager.FindFrameById(frameId);
                if (current == null) return;
                string? itemsType = ReadFrameSetting(current, "ItemsType");
                if (itemsType != "Data")
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                        $"Export all icons attempted on non-Data frame: {itemsType}");
                    return;
                }

                int exportedCount = 0;
                int totalCount = 0;

                foreach (JObject item in GetDesktopExportItems(current))
                {
                    totalCount++;
                    if (CopyPasteManager.TrySendToDesktop(item)) exportedCount++;
                }

                // Show result message after a brief delay to allow desktop refresh
                string resultMessage = $"Exported {exportedCount} of {totalCount} icons to desktop.";
                if (exportedCount != totalCount)
                {
                    resultMessage += $" {totalCount - exportedCount} items failed to export.";
                }

                // Use DispatcherTimer for UI thread delay
                var delayTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1700) // 1.7 second delay
                };
                delayTimer.Tick += (s, e) =>
                {
                    delayTimer.Stop();

                    // FIX: Check flag before showing message
                    if (showConfirmation)
                    {
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(resultMessage, "Export Complete");
                    }
                };
                delayTimer.Start();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.IconHandling,
                    $"Export all icons completed for frame '{ReadFrameSetting(current, "Title")}': {exportedCount}/{totalCount} successful");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error in ExportAllIconsToDesktop: {ex.Message}");

                // Always show errors, even in silent mode, so user knows why it failed
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgExportIconsFailed", ex.Message), Strings.DlgExportError);
            }
        }

        private static IEnumerable<JObject> GetDesktopExportItems(object frame)
        {
            var data = frame as JObject ?? JObject.FromObject(frame);
            bool tabsEnabled = string.Equals(data["TabsEnabled"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase);
            // The main list can mirror the first tab. Use exactly one source to avoid duplicate copies.
            IEnumerable<JToken> items = tabsEnabled && data["Tabs"] is JArray { Count: > 0 } tabs
                ? tabs.OfType<JObject>().SelectMany(tab => tab["Items"] as JArray ?? Enumerable.Empty<JToken>())
                : data["Items"] as JArray ?? Enumerable.Empty<JToken>();

            return items.OfType<JObject>().Where(item => !FrameCommandItem.IsInternal(item["Filename"]?.ToString()));
        }

    }
}
