using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public static partial class FrameDataManager
    {
        #region Core Data Operations - Used by: Framemanager, TrayManager
        /// <summary>
        /// Main frame data loading method - moved from Framemanager.LoadFrameData
        /// Used by: Framemanager.LoadFrameData, application startup
        /// Category: Data Loading
        /// </summary>
        public static void LoadFrameData(TargetChecker targetChecker)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings,
                    "FrameDataManager: Starting frame data load");

                // Initialize frame data list
                _frameData = new List<dynamic>();

                // Check if JSON file exists
                if (!File.Exists(_jsonFilePath))
                {
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings,
                        "JSON file not found. Starting with empty frame configuration.");
                    return;
                }

                // Load and parse JSON data
                if (!LoadFrameDataFromJson())
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings,
                        "Failed to load JSON data. Starting with empty configuration.");
                    return;
                }

                // Apply simple migrations and validation
                ApplySimpleMigrations();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings,
                    $"Successfully loaded {_frameData?.Count ?? 0} frames from JSON");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings,
                    $"Critical error in LoadFrameData: {ex.Message}");
                _frameData = new List<dynamic>(); // Fallback to empty list
            }
        }

        /// <summary>
        /// JSON file parsing and loading - moved from Framemanager.LoadFrameDataFromJson
        /// Used by: LoadFrameData method
        /// Category: JSON Operations
        /// </summary>
        private static bool LoadFrameDataFromJson()
        {
            try
            {
                string jsonContent = File.ReadAllText(_jsonFilePath);

                // Check if the file is empty or contains only whitespace
                if (string.IsNullOrWhiteSpace(jsonContent))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings,
                        "JSON file is empty or contains only whitespace. Using default frame configuration.");
                    return false;
                }

                _frameData = JsonData.FrameList(jsonContent);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.LogError(LogManager.LogCategory.Settings, $"Could not load frames from '{_jsonFilePath}'", ex);
                return false;
            }
        }

        /// <summary>
        /// Saves frame data to JSON with consistent formatting - moved from Framemanager.SaveFrameData
        /// Used by: Framemanager operations, frame updates, position changes
        /// Category: JSON Operations
        /// </summary>
        public static void SaveFrameData()
        {
            try
            {
                var serializedData = new List<JObject>();

                foreach (dynamic frame in _frameData)
                {
                    IDictionary<string, object> frameDict = frame is IDictionary<string, object> dict ?
                        dict : ((JObject)frame).ToObject<IDictionary<string, object>>();

                    // ====================================================================
                    // [LEGACY "FENCES" MIGRATION - DO NOT REMOVE]
                    // The Ultimate Interceptor: Forces old or accidentally generated
                    // "Fence" keys into official "Frame" keys RIGHT BEFORE saving to disk.
                    // ====================================================================
                    // Copies a legacy key over to its official name and removes the legacy one.
                    // It must never touch the official key itself: this call used to pass the
                    // official key as one of its own "legacy" keys, so every save deleted the
                    // user's value and only put it back when the value happened to be non-null
                    // and not "". That is what let a border thickness of 0 (no border) disappear
                    // on save and come back as the hardcoded default on the next start, and it is
                    // also why the real legacy keys below were never migrated at all: the loop
                    // only ever looked at the official key.
                    void ConsolidateKey(string officialKey, params string[] legacyKeys)
                    {
                        foreach (string oldKey in legacyKeys)
                        {
                            if (string.Equals(oldKey, officialKey, StringComparison.Ordinal)) continue;
                            if (!frameDict.ContainsKey(oldKey)) continue;

                            bool officialIsEmpty = !frameDict.ContainsKey(officialKey)
                                                   || frameDict[officialKey] == null
                                                   || frameDict[officialKey].ToString() == "";

                            // 0 is a valid value (border thickness, X, Y) and is accepted here.
                            if (officialIsEmpty && frameDict[oldKey] != null && frameDict[oldKey].ToString() != "")
                            {
                                frameDict[officialKey] = frameDict[oldKey];
                            }

                            frameDict.Remove(oldKey); // Vacuum the legacy key out
                        }
                    }

                    ConsolidateKey("FrameBorderColor", "FenceBorderColor", "frameBorderColor");
                    ConsolidateKey("FrameBorderThickness", "FenceBorderThickness", "frameBorderThickness");

                    // Apply simple format consistency
                    ApplyFormatConsistency(frameDict);

                    serializedData.Add(JObject.FromObject(frameDict));
                }

                string formattedJson = JsonConvert.SerializeObject(serializedData, Formatting.Indented);
                string temporary = _jsonFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temporary, formattedJson);
                    if (File.Exists(_jsonFilePath)) File.Replace(temporary, _jsonFilePath, null);
                    else File.Move(temporary, _jsonFilePath);
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
                Layouts.LayoutManager.ConfigurationSaved();

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings,
                    $"Saved frames.json with consistent formatting for {serializedData.Count} frames");
            }
            catch (Exception ex)
            {
                LogManager.LogError(LogManager.LogCategory.Settings, $"Could not save frame changes to '{_jsonFilePath}'", ex);
                throw;
            }
        }
        #endregion
    }
}
