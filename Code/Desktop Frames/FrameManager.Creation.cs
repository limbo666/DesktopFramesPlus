using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Windows;
using Desktop_Frames.Localization;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static DrawFrameOverlay? drawModeOverlay;
        private static bool drawPromptOpen;
        internal static bool IsDrawModeOpen => drawModeOverlay != null || drawPromptOpen;

        public static void StartDrawMode()
        {
            if (IsDrawModeOpen || DesktopFrameDraw.IsActive) return;
            drawModeOverlay = new DrawFrameOverlay();
            drawModeOverlay.Closed += (_, _) => drawModeOverlay = null;
            drawModeOverlay.Show();
        }

        public static void CreateFrameFromDraw(Rect r) => PromptForDrawnFrame(r, CoreUtilities.GetCursorPosition());

        internal static void PromptForDrawnFrame(Rect bounds, Point cursor, bool requireGestureEnabled = false)
        {
            if (drawPromptOpen) return;
            var profileFrames = FrameDataManager.FrameData;
            drawPromptOpen = true;
            try
            {
                var dialog = new DrawFramePrompt(CoreUtilities.GenerateUniqueFrameName(), cursor);
                if (dialog.ShowDialog() == true && ReferenceEquals(profileFrames, FrameDataManager.FrameData) &&
                    (!requireGestureEnabled || SettingsManager.EnableDesktopFrameDrawing))
                    OpenDrawnFrame(dialog.FrameName, dialog.FrameType, bounds);
            }
            finally { drawPromptOpen = false; }
        }

        private static void OpenDrawnFrame(string title, string type, Rect bounds)
        {
            try
            {
                var frame = JObject.FromObject(FrameDataManager.BuildFrame(title, type, bounds.X, bounds.Y));
                frame["Width"] = bounds.Width;
                frame["Height"] = bounds.Height;
                frame["UnrolledHeight"] = bounds.Height;
                if (type == "Note") frame["NoteContent"] = "";
                var frames = FrameDataManager.FrameData;
                frames.Add(frame);
                try { FrameDataManager.SaveFrameData(); }
                catch { frames.Remove(frame); throw; }
                OpenWorkspaceFrame(frame);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation, $"Drawn frame creation failed: {ex}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgGenericError", ex.Message), Strings.DlgError);
            }
        }




        private static void CreateNewFrame(string title, string itemsType, double x = 20, double y = 20, string customColor = null, string customLaunchEffect = null, string pluginId = null)
        {
            dynamic newFrame = new System.Dynamic.ExpandoObject();
            newFrame.Id = Guid.NewGuid().ToString();
            IDictionary<string, object> newframeDict = newFrame;
            if (itemsType != "Portal")
            {
                newframeDict["Title"] = itemsType == "Plugin" && !string.IsNullOrWhiteSpace(title)
                    ? title
                    : CoreUtilities.GenerateRandomName();
            }

            newframeDict["X"] = x;
            newframeDict["Y"] = y;
            newframeDict["Width"] = 230;
            newframeDict["Height"] = 130;
            newframeDict["ItemsType"] = itemsType;

            // --- NEW: Plugin Configuration ---
            if (itemsType == "Plugin")
            {
                newframeDict["PluginId"] = pluginId;
                newframeDict["PluginSettings"] = new JObject();
                newframeDict["Items"] = new JArray(); // Safe default
            }
            else
            {
                newframeDict["Items"] = itemsType == "Portal" ? "" : new JArray();
            }

            newframeDict["CustomColor"] = customColor; // Use passed value
            newframeDict["IsHidden"] = false; // Use passed value
            newframeDict["IsLocked"] = false; // Init ISLocked

            // Initialize ALL frame properties with defaults to match JSON structure
            newframeDict["IsLocked"] = "false";
            newframeDict["IsHidden"] = "false";
            newframeDict["CustomColor"] = customColor;
            newframeDict["CustomLaunchEffect"] = customLaunchEffect;
            newframeDict["IsRolled"] = "false";
            newframeDict["AutoRoll"] = "false"; // --- NEW ---
            newframeDict["AlwaysOnTop"] = "false"; // --- NEW ---
            newframeDict["UnrolledHeight"] = 130;
            newframeDict["TextColor"] = null;
            newframeDict["BoldTitleText"] = "false";
            newframeDict["TitleTextColor"] = null;
            newframeDict["DisableTextShadow"] = "false";
            newframeDict["IconSize"] = "Medium";
            newframeDict["GrayscaleIcons"] = "false";
            newframeDict["IconSpacing"] = 5;
            newframeDict["TitleTextSize"] = "Medium";
            newframeDict["FrameBorderColor"] = null;
            newframeDict["FrameBorderThickness"] = 2;
            // TABS FEATURE: Initialize tab properties for new frames
            newframeDict["TabsEnabled"] = "false";  // Default to no tabs
            newframeDict["CurrentTab"] = 0;         // Default to first tab
            newframeDict["Tabs"] = new JArray();    // Empty tabs array

            if (itemsType == "Portal")
                if (itemsType == "Portal")
                {
                    using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
                    {
                        dialog.Description = "Select the folder to monitor for this Portal Frame";
                        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        {
                            PortalPaths.Assign(newframeDict, dialog.SelectedPath);

                            // Get the folder name from the selected path
                            // should add and option to be checked for the below
                            // Set title to folder name for Portal frames
                            string folderName = System.IO.Path.GetFileName(dialog.SelectedPath);
                            newframeDict["Title"] = folderName;

                        }
                        else
                        {
                            return;
                        }
                    }
                }
            FrameDataManager.FrameData.Add(newFrame);
            FrameDataManager.SaveFrameData();
            CreateFrame(newFrame, new TargetChecker(1000));
        }


    }
}
