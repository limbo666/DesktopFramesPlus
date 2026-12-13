using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public static partial class FrameDataManager
    {
        #region Simple Migration and Validation - Internal Use



        /// <summary>
        /// Applies simple migrations and property defaults
        /// Used by: LoadFrameData during startup
        /// Category: Data Migration (Simple)
        /// </summary>
        private static void ApplySimpleMigrations()
        {
            bool jsonModified = false;

            for (int i = 0; i < _frameData.Count; i++)
            {
                try
                {
                    if (_frameData[i] is JObject frameObj)
                    {


                        // --- Run existing property/type validations ---
                        IDictionary<string, object> frameDict = frameObj.ToObject<IDictionary<string, object>>();
                        bool dictModified = false;

                        if (AddMissingBasicProperties(frameDict)) dictModified = true;
                        if (ValidateDataTypes(frameDict)) dictModified = true;

                        if (dictModified)
                        {
                            _frameData[i] = JObject.FromObject(frameDict);
                            jsonModified = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                        $"Error applying simple migration to frame: {ex.Message}");
                }
            }

            if (jsonModified)
            {
                SaveFrameData();
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                    "Applied simple migrations and saved updated frame data");
            }
        }

        /// <summary>
        /// Adds missing basic properties with defaults
        /// Used by: ApplySimpleMigrations
        /// Category: Property Validation
        /// </summary>
        private static bool AddMissingBasicProperties(IDictionary<string, object> frameDict)
        {
            bool modified = false;

            if (!frameDict.ContainsKey("Id") || string.IsNullOrEmpty(frameDict["Id"]?.ToString()))
            {
                frameDict["Id"] = Guid.NewGuid().ToString();
                modified = true;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                    $"Added missing ID to frame '{(frameDict.ContainsKey("Title") ? frameDict["Title"] : "Unknown")}'");
            }

            if (!frameDict.ContainsKey("TabsEnabled")) { frameDict["TabsEnabled"] = "false"; modified = true; }
            if (!frameDict.ContainsKey("CurrentTab")) { frameDict["CurrentTab"] = 0; modified = true; }
            if (!frameDict.ContainsKey("Tabs")) { frameDict["Tabs"] = new JArray(); modified = true; }
            if (!frameDict.ContainsKey("IsHidden")) { frameDict["IsHidden"] = "false"; modified = true; }
            if (!frameDict.ContainsKey("IsRolled")) { frameDict["IsRolled"] = "false"; modified = true; }

            return modified;
        }

        /// <summary>
        /// Validates and fixes data types for consistency
        /// Used by: ApplySimpleMigrations
        /// Category: Data Validation
        /// </summary>
        private static bool ValidateDataTypes(IDictionary<string, object> frameDict)
        {
            bool modified = false;

            if (frameDict.ContainsKey("UnrolledHeight"))
            {
                if (!double.TryParse(frameDict["UnrolledHeight"]?.ToString(), out double unrolledHeight) || unrolledHeight <= 0)
                {
                    double defaultHeight = frameDict.ContainsKey("Height") ?
                        Convert.ToDouble(frameDict["Height"]) : 130;
                    frameDict["UnrolledHeight"] = defaultHeight.ToString();
                    modified = true;
                }
            }

            // ContainsKey guards: a frame without Width/Height threw KeyNotFoundException here,
            // which aborted the whole validation pass for that frame.
            if (!frameDict.ContainsKey("Width") || !double.TryParse(frameDict["Width"]?.ToString(), out double width) || width <= 0)
            {
                frameDict["Width"] = 230;
                modified = true;
            }

            if (!frameDict.ContainsKey("Height") || !double.TryParse(frameDict["Height"]?.ToString(), out double height) || height <= 0)
            {
                frameDict["Height"] = 130;
                modified = true;
            }

            return modified;
        }

        /// <summary>
        /// Applies format consistency for JSON serialization
        /// Used by: SaveFrameData
        /// Category: Format Consistency
        /// </summary>
        private static void ApplyFormatConsistency(IDictionary<string, object> frameDict)
        {
            if (frameDict.ContainsKey("IsHidden"))
            {
                bool isHidden = false;
                if (frameDict["IsHidden"] is bool boolValue) isHidden = boolValue;
                else if (frameDict["IsHidden"] is string stringValue) isHidden = stringValue.ToLower() == "true";
                frameDict["IsHidden"] = isHidden.ToString().ToLower();
            }

            if (frameDict.ContainsKey("IsRolled"))
            {
                bool isRolled = false;
                if (frameDict["IsRolled"] is bool boolValue) isRolled = boolValue;
                else if (frameDict["IsRolled"] is string stringValue) isRolled = stringValue.ToLower() == "true";
                frameDict["IsRolled"] = isRolled.ToString().ToLower();
            }
        }

        /// <summary>
        /// Applies default properties to new frame
        /// Used by: CreateNewFrame
        /// Category: Frame Defaults
        /// </summary>
        private static void ApplyFrameDefaults(IDictionary<string, object> frameDict,
             string customColor, string customLaunchEffect)
        {
            frameDict["IsHidden"] = "false";
            frameDict["IsRolled"] = "false";
            frameDict["UnrolledHeight"] = frameDict["Height"].ToString();
            frameDict["TabsEnabled"] = "false";
            frameDict["CurrentTab"] = 0;
            frameDict["Tabs"] = new JArray();

            string itemsType = frameDict["ItemsType"]?.ToString();
            if (itemsType == "Note") NoteFramemanager.ApplyNoteDefaults(frameDict);

            if (!string.IsNullOrEmpty(customColor)) frameDict["CustomColor"] = customColor;
            if (!string.IsNullOrEmpty(customLaunchEffect)) frameDict["CustomLaunchEffect"] = customLaunchEffect;
        }
        #endregion
    }
}
