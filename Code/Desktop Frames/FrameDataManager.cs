using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    /// <summary>
    /// Manages all frame data operations including JSON loading, saving, and basic migrations
    /// Extracted from Framemanager for better code organization and maintainability
    /// Handles core data persistence and simple validation/migration scenarios
    /// </summary>
    public static partial class FrameDataManager
    {
        #region Private Fields - Data Storage
        // Main frame data collection - moved from Framemanager
        private static List<dynamic> _frameData;

        // JSON file path - moved from Framemanager  
        private static string _jsonFilePath;

        // Key: ChildId, Value: List of ParentIds (Runtime 1-to-Many Accordion Snap Graph)
        public static Dictionary<string, List<string>> DockingMap = new Dictionary<string, List<string>>();
        #endregion

        #region Public Properties - Data Access
        /// <summary>
        /// Provides access to frame data collection
        /// Used by: Framemanager, TrayManager, CustomizeFrameForm, ItemMoveDialog
        /// Category: Data Access
        /// </summary>
        public static List<dynamic> FrameData
        {
            get => _frameData;
            set => _frameData = value;




        }

        /// <summary>
        /// Gets the JSON file path
        /// Used by: Framemanager, backup operations, debugging
        /// Category: File Management
        /// </summary>
        public static string JsonFilePath
        {
            get => _jsonFilePath;
            set => _jsonFilePath = value;
        }
        #endregion

        #region Initialization - Used by: Framemanager startup
        /// <summary>
        /// Initializes the data manager with JSON file path
        /// Used by: Framemanager during application startup
        /// Category: Initialization
        /// </summary>
        public static void Initialize()
        {
            try
            {
                // ====================================================================
                // [LEGACY "FENCES" MIGRATION - DO NOT REMOVE]
                // Self-Healing Logic: Checks for legacy fences.json and instantly 
                // renames it to frames.json upon profile load.
                // ====================================================================
                string legacyPath = ProfileManager.GetProfileFilePath("fences.json");
                string newPath = ProfileManager.GetProfileFilePath("frames.json");

                if (!File.Exists(newPath) && File.Exists(legacyPath))
                {
                    try
                    {
                        // KISS: Read raw text, replace strings, write new file, delete old file.
                        string rawJson = File.ReadAllText(legacyPath);

                        rawJson = rawJson.Replace("\"FenceBorderColor\"", "\"FrameBorderColor\"");
                        rawJson = rawJson.Replace("\"frameBorderColor\"", "\"FrameBorderColor\"");
                        rawJson = rawJson.Replace("\"FenceBorderThickness\"", "\"FrameBorderThickness\"");
                        rawJson = rawJson.Replace("\"frameBorderThickness\"", "\"FrameBorderThickness\"");

                        File.WriteAllText(newPath, rawJson);
                        File.Delete(legacyPath);

                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, "Auto-Migrated and scrubbed fences.json to frames.json");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Migration scrub failed: {ex.Message}");
                        newPath = legacyPath; // Fallback to old file if blocked
                    }
                }

                _jsonFilePath = newPath;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                    $"FrameDataManager initialized with path: {_jsonFilePath}");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Error initializing FrameDataManager: {ex.Message}");
                throw;
            }
        }
        #endregion

        #region Frame Creation - Used by: TrayManager, Framemanager
        /// <summary>
        /// Creates new frame with proper defaults - moved from Framemanager.CreateNewFrame
        /// Category: Frame Creation
        /// </summary>
        internal static System.Dynamic.ExpandoObject BuildFrame(string title, string itemsType, double x, double y,
            string customColor = null, string customLaunchEffect = null)
        {
            var frame = new System.Dynamic.ExpandoObject();
            IDictionary<string, object> properties = frame;
            properties["Id"] = Guid.NewGuid().ToString();
            properties["Title"] = title;
            properties["ItemsType"] = itemsType;
            properties["X"] = x;
            properties["Y"] = y;
            properties["Width"] = 230;
            properties["Height"] = 130;
            properties["Items"] = itemsType == "Portal" ? "" : new JArray();
            properties["IsLocked"] = "false";
            properties["AutoRoll"] = "false";
            ApplyFrameDefaults(properties, customColor, customLaunchEffect);
            return frame;
        }

        public static dynamic CreateNewFrame(string title, string itemsType, double x = 20, double y = 20,
            string customColor = null, string customLaunchEffect = null)
        {
            try
            {
                // Generate appropriate frame name
                string frameName = (itemsType != "Portal") ?
                    CoreUtilities.GenerateRandomName() : title;

                dynamic newFrame = BuildFrame(frameName, itemsType, x, y, customColor, customLaunchEffect);

                // Add to data collection and save
                _frameData.Add(newFrame);
                SaveFrameData();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameCreation,
                    $"Created new {itemsType} frame '{frameName}' with ID {newFrame.Id}");

                return newFrame;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                    $"Error creating new frame: {ex.Message}");
                throw;
            }
        }
        #endregion

        #region Data Access Helpers - Used by: Various managers
        internal static void SetFrameValue(JObject json, IDictionary<string, object> fields, string key,
            object value, Stack<Action> rollback)
        {
            if (json != null)
            {
                var previous = json[key];
                var next = value == null ? JValue.CreateNull() : JToken.FromObject(value);
                if (JToken.DeepEquals(previous, next)) return;
                rollback.Push(() =>
                {
                    if (previous == null) json.Remove(key);
                    else json[key] = previous;
                });
                json[key] = next;
            }
            else
            {
                bool existed = fields.TryGetValue(key, out var previous);
                if (existed && Equals(previous, value)) return;
                rollback.Push(() =>
                {
                    if (existed) fields[key] = previous;
                    else fields.Remove(key);
                });
                fields[key] = value;
            }
        }

        /// <summary>
        /// Finds frame by ID with null safety
        /// Used by: Framemanager, CustomizeFrameForm, various operations
        /// Category: Data Access
        /// </summary>
        public static dynamic FindFrameById(string frameId)
        {
            if (string.IsNullOrEmpty(frameId) || _frameData == null)
                return null;

            return _frameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
        }
        #endregion
    }
}
