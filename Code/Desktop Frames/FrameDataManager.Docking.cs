using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public static partial class FrameDataManager
    {
        /// <summary>
        /// Mutates the master JSON frame array directly to guarantee persistence across restarts
        /// </summary>
        public static void UpdateDockedRelationships(string childId, List<string> parentIds)
        {
            try
            {
                if (string.IsNullOrEmpty(childId) || _frameData == null) return;

                if (parentIds != null && parentIds.Count > 0) DockingMap[childId] = parentIds;
                else DockingMap.Remove(childId);

                int index = _frameData.FindIndex(f => f.Id?.ToString() == childId);
                if (index >= 0)
                {
                    dynamic actualFrame = _frameData[index];
                    string parents = parentIds == null ? "" : string.Join(",", parentIds);
                    if (actualFrame is JObject json)
                    {
                        if ((json.Value<string>("DockedParentId") ?? "") == parents) return;
                        if (parents.Length == 0) json.Remove("DockedParentId");
                        else json["DockedParentId"] = parents;
                    }
                    else if (actualFrame is IDictionary<string, object> fields)
                    {
                        fields.TryGetValue("DockedParentId", out var previous);
                        if ((previous?.ToString() ?? "") == parents) return;
                        if (parents.Length == 0) fields.Remove("DockedParentId");
                        else fields["DockedParentId"] = parents;
                    }
                    else return;
                    SaveFrameData();
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Layouts, $"Saved persistent multi-snap: '{childId}' -> '{string.Join(",", parentIds ?? new List<string>())}'");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Layouts, $"Error saving docked relationships: {ex.Message}");
            }
        }

        /// <summary>
        /// Scans loaded JSON frame dictionaries, populates multi-parent DockingMap, and self-heals overlapping child coordinates
        /// </summary>
        public static void RebuildDockingMap()
        {
            try
            {
                DockingMap.Clear();
                if (_frameData == null) return;

                // 1. Rebuild runtime snap graph from persistent JSON attributes
                foreach (dynamic frame in _frameData)
                {
                    IDictionary<string, object> dict = frame is IDictionary<string, object> d ?
                        d : ((JObject)frame).ToObject<IDictionary<string, object>>();

                    if (dict.ContainsKey("Id") && dict.ContainsKey("DockedParentId") && dict["DockedParentId"] != null)
                    {
                        string cId = dict["Id"].ToString();
                        string pIdStr = dict["DockedParentId"].ToString();
                        if (!string.IsNullOrEmpty(cId) && !string.IsNullOrEmpty(pIdStr))
                        {
                            var pIds = pIdStr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                            if (pIds.Count > 0) DockingMap[cId] = pIds;
                        }
                    }
                }

                // 2. SELF-HEALING STARTUP ALIGNMENT FOR MULTI-PARENTS
                bool layoutHealed = false;
                foreach (var kvp in DockingMap)
                {
                    string childId = kvp.Key;
                    List<string> parentIds = kvp.Value;

                    int childIdx = _frameData.FindIndex(f => f.Id?.ToString() == childId);
                    if (childIdx >= 0 && parentIds.Count > 0)
                    {
                        dynamic childFrame = _frameData[childIdx];
                        double maxExpectedMinY = 0;

                        foreach (string pId in parentIds)
                        {
                            int parentIdx = _frameData.FindIndex(f => f.Id?.ToString() == pId);
                            if (parentIdx >= 0)
                            {
                                dynamic parentFrame = _frameData[parentIdx];
                                double parentY = Convert.ToDouble(parentFrame.Y?.ToString() ?? "0");

                                // --- FIX: State-Aware Height Calculation ---
                                bool isParentRolled = false;
                                try { isParentRolled = parentFrame.IsRolled?.ToString().ToLower() == "true"; } catch { }

                                double activeParentHeight = isParentRolled
                                    ? Framemanager.GetRolledFrameHeight((object)parentFrame)
                                    : Convert.ToDouble(parentFrame.UnrolledHeight?.ToString() ?? "130");

                                double expectedMinY = parentY + activeParentHeight + SettingsManager.FrameSnapGap;

                                if (expectedMinY > maxExpectedMinY) maxExpectedMinY = expectedMinY;
                            }
                        }

                        double childY = Convert.ToDouble(childFrame.Y?.ToString() ?? "0");

                        // --- FIX: Strict Exact Alignment ---
                        // Math.Abs > 0.5 allows for tiny floating-point margins without endless saving,
                        // while ensuring frames are pulled UP to close gaps and pushed DOWN to clear overlaps.
                        if (maxExpectedMinY > 0 && Math.Abs(childY - maxExpectedMinY) > 0.5)
                        {
                            childFrame.Y = maxExpectedMinY;
                            layoutHealed = true;
                            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Layouts, $"Self-Healed coordinate for multi-docked child '{childFrame.Title}' from Y={childY:F1} to Y={maxExpectedMinY:F1}");
                        }
                    }
                }

                if (layoutHealed)
                {
                    SaveFrameData();
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Layouts, $"Restored {DockingMap.Count} persistent multi-snap links from JSON.");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Layouts, $"Error in RebuildDockingMap: {ex.Message}");
            }
        }
    }
}
