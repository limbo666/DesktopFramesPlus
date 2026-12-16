using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void ReloadFrames()
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate, "Reloading all frames...");

                if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;
                Layouts.LayoutManager.FlushWindowEdits();
                NoteAlarmWindow.CloseCurrent();
                // 1. Life Support
                Window lifeSupport = MessageBoxesManager.CreateWaitWindow("Desktop Frames +", "Refreshing configuration...");
                lifeSupport.Show();
                System.Windows.Forms.Application.DoEvents();

                // 2. Clean up Old State
                if (TrayManager.Instance != null)
                {
                    TrayManager.Instance.ClearHiddenFrames(); // Ensure Tray is clean
                }

                var openFrames = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>().ToList();
                foreach (var win in openFrames) win.Close();

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                _heartTextBlocks.Clear();
                foreach (var portal in _portalFrames.Values) try { portal.Dispose(); } catch { }
                _portalFrames.Clear();
                FrameDataManager.FrameData?.Clear();
                _currentTargetChecker?.Stop();

                // Clear Auto Roll tracking to prevent memory leaks
                foreach (var timer in _autoRollTimers.Values) timer.Stop();
                _autoRollTimers.Clear();
                _autoRolledFrames.Clear();

                // 3. Re-Load
                _currentTargetChecker = new TargetChecker(1000);
                LoadAndCreateFrames(_currentTargetChecker);

                // Allow a brief moment for WPF to register the new windows
                System.Windows.Forms.Application.DoEvents();

                // ==================== DEBUG FIX START ====================

                if (FrameDataManager.FrameData != null)
                {
                    // Use 'dynamic' to bypass JValue compile errors
                    foreach (dynamic data in FrameDataManager.FrameData)
                    {
                        // A. Safe Title Extraction (Trim spaces)
                        string jsonTitle = (string)data.Title;
                        if (jsonTitle != null) jsonTitle = jsonTitle.Trim();

                        // B. Safe 'IsHidden' Extraction
                        // This handles: true (bool), "true" (string), 1 (int)
                        string rawHidden = (string)data.IsHidden?.ToString();
                        bool isHidden = false;
                        if (!string.IsNullOrEmpty(rawHidden))
                        {
                            bool.TryParse(rawHidden, out isHidden);
                        }

                        // C. Debug Log
                        if (isHidden)
                        {

                            // D. Find Window
                            var frameWindow = System.Windows.Application.Current.Windows
                                .OfType<NonActivatingWindow>()
                                .FirstOrDefault(w => w.Title != null && w.Title.Trim() == jsonTitle);

                            if (frameWindow != null)
                            {
                                TrayManager.AddHiddenFrame(frameWindow);
                            }
                            else
                            {
                                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, $"-> WARNING: Could not find open window for '{jsonTitle}'. Window list count: {System.Windows.Application.Current.Windows.Count}");
                            }
                        }
                    }
                }
                else
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, "FrameDataManager.FrameData is NULL after load.");
                }
                // ==================== DEBUG FIX END ====================

                lifeSupport.Close();
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate, "Frames reloaded successfully.");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate, $"Error reloading frames: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgReloadingFramesFailed", ex.Message), Strings.DlgError);
            }
        }
  





        /// <summary>
        /// Surgically reloads only specific frames by closing and recreating their windows
        /// Used by: ItemMoveDialog to prevent duplicate windows during move operations
        /// Category: Selective Window Management
        /// </summary>
        public static void ReloadSpecificFrames(dynamic sourceFrame, dynamic targetFrame) =>
            ReloadSpecificFramesCore((object?)sourceFrame, (object?)targetFrame);

        internal static bool RestoreHiddenFrame(string frameId)
        {
            object? frame = FrameDataManager.FindFrameById(frameId);
            if (frame == null || !string.Equals(ReadFrameSetting(frame, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase))
                return false;
            var app = Application.Current;
            var window = app.Windows.OfType<NonActivatingWindow>().FirstOrDefault(w => w.Tag?.ToString() == frameId);
            try
            {
                if (window == null)
                {
                    // A stale tray entry can outlive its window. Recreate it hidden before revealing it.
                    CreateFrameCore(frame, _currentTargetChecker ?? new TargetChecker(1000), null);
                    window = app.Windows.OfType<NonActivatingWindow>().FirstOrDefault(w => w.Tag?.ToString() == frameId)
                        ?? throw new InvalidOperationException(Strings.DlgRestoreError);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Could not restore hidden frame '{frameId}': {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreFrameFailed", ex.Message), Strings.DlgRestoreError);
                return false;
            }
            return SetIndividualFrameVisibility(window, hidden: false);
        }

        private static bool SetIndividualFrameVisibility(NonActivatingWindow window, bool hidden)
        {
            if (FrameDataManager.FindFrameById(window.Tag?.ToString()) is not object frame) return false;
            if (hidden && string.Equals(ReadFrameSetting(frame, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase))
                return true;
            var rollback = new Stack<Action>();
            try
            {
                FrameDataManager.SetFrameValue(frame as JObject, frame as IDictionary<string, object>, "IsHidden",
                    hidden ? "true" : "false", rollback);
                if (rollback.Count > 0) FrameDataManager.SaveFrameData();
            }
            catch (Exception ex)
            {
                while (rollback.TryPop(out var restore)) restore();
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Could not save visibility for '{window.Title}': {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                    hidden ? ex.Message : Strings.Get("MsgRestoreFrameFailed", ex.Message),
                    hidden ? Strings.DlgError : Strings.DlgRestoreError);
                return false;
            }

            IconHoverAnimation.Reset();
            TrayManager.SyncWorkspaceHiddenFrames([window], hidden, respectGlobalHide: false, animate: true);
            return true;
        }

        private static void ReloadSpecificFramesCore(dynamic? sourceFrame, dynamic? targetFrame)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                    $"Reloading specific frames: '{sourceFrame?.Title}' and '{targetFrame?.Title}'");

                if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;

                // Get frame IDs for identification
                string sourceframeId = sourceFrame?.Id?.ToString();
                string targetFrameId = targetFrame?.Id?.ToString();

                // Check if we're about to close all frames (which would terminate the app)
                bool isSourceTargetSame = sourceframeId == targetFrameId;
                int totalFrameCount = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>().Count();
                int framesToClose = isSourceTargetSame ? 1 : 2;
                bool needsLifeSupport = framesToClose >= totalFrameCount;

                Window lifeSupportWindow = null;

                // Show "life support" wait window if we're about to close all frames
                if (needsLifeSupport)
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        $"Creating life support window - about to close {framesToClose} of {totalFrameCount} total frames");

                    lifeSupportWindow = MessageBoxesManager.CreateWaitWindow("Desktop Frames +", "Refreshing frames, please wait...");
                    lifeSupportWindow.Show();
                }

                // Find and close only the specific frame windows
                var allWindows = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>().ToList();
                var windowsToClose = new List<NonActivatingWindow>();

                foreach (var window in allWindows)
                {
                    string windowframeId = window.Tag?.ToString();
                    if (!string.IsNullOrEmpty(windowframeId) &&
                        (windowframeId == sourceframeId || windowframeId == targetFrameId))
                    {
                        windowsToClose.Add(window);
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate,
                            $"Marking frame window for reload: {window.Title} (ID: {windowframeId})");
                    }
                }

                // Close the specific windows
                foreach (var window in windowsToClose)
                {
                    try
                    {
                        window.Close();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate,
                            $"Closed frame window: {window.Title}");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate,
                            $"Error closing window {window.Title}: {ex.Message}");
                    }
                }

                // Clean up portal frame managers for the specific frames
                var portalFramesToRemove = _portalFrames.Keys
                    .Where(frame => frame?.Id?.ToString() == sourceframeId || frame?.Id?.ToString() == targetFrameId)
                    .ToList();

                foreach (var frame in portalFramesToRemove)
                {
                    _portalFrames.Remove(frame);
                }

                // Recreate only the specific frames with proper TargetChecker
                var FrameData = FrameDataManager.FrameData;
                var framesToRecreate = FrameData.Where(f =>
                    f.Id?.ToString() == sourceframeId || f.Id?.ToString() == targetFrameId).ToList();

                foreach (var frame in framesToRecreate)
                {
                    try
                    {
                        CreateFrame(frame, _currentTargetChecker ?? new TargetChecker(1000));
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                            $"Recreated frame: {frame.Title}");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                            $"Error recreating frame {frame.Title}: {ex.Message}");
                    }
                }

                // Close life support window if we used it
                if (lifeSupportWindow != null)
                {
                    try
                    {
                        lifeSupportWindow.Close();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate,
                            "Closed life support window");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate,
                            $"Error closing life support window: {ex.Message}");
                    }
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                    "Specific frame reload completed successfully");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Error in ReloadSpecificFrames: {ex.Message}");
                throw;
            }
        }


    }
}
