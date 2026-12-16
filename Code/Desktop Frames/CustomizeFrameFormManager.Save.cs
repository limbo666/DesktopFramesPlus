using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Desktop_Frames
{
    public partial class CustomizeFrameFormManager
    {
        private void SaveButton_Click(object sender, RoutedEventArgs e) => CommitFromButton(closeAfterSave: true);

        private void ApplyButton_Click(object sender, RoutedEventArgs e) => CommitFromButton(closeAfterSave: false);

        private void CommitFromButton(bool closeAfterSave)
        {
            try
            {
                ApplyChanges((Keyboard.Modifiers & ModifierKeys.Control) != 0);
                if (closeAfterSave) Close();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error saving customization: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                    Strings.Get(closeAfterSave ? "MsgSaveSettingsFailed" : "MsgApplySettingsFailed", ex.Message),
                    closeAfterSave ? Strings.DlgSaveError : Strings.DlgApplyError);
            }
        }

        #region Saving and Applying Values
        private void ApplyChanges(bool allFrames)
        {
            string sourceId = _frame.Id?.ToString();
            dynamic source = FrameDataManager.FindFrameById(sourceId);
            if (source == null) throw new InvalidOperationException(Strings.DlgLoadError);

            string sourceType = source.ItemsType?.ToString();
            var commonSettings = new Dictionary<string, object>
            {
                ["CustomColor"] = GetDropdownValue(_cmbCustomColor),
                ["FrameBorderColor"] = GetDropdownValue(_cmbframeBorderColor),
                ["FrameBorderThickness"] = _nudframeBorderThickness.Value,
                ["TitleTextColor"] = GetDropdownValue(_cmbTitleTextColor),
                ["TitleTextSize"] = GetDropdownValue(_cmbTitleTextSize),
                ["BoldTitleText"] = (_chkBoldTitleText.IsChecked == true) ? "true" : "false"
            };
            var iconSettings = new Dictionary<string, object>();
            if (sourceType == "Data" && _cmbIconSize.IsEnabled)
            {
                iconSettings["CustomLaunchEffect"] = GetDropdownValue(_cmbCustomLaunchEffect);
                iconSettings["IconSize"] = GetDropdownValue(_cmbIconSize);
                iconSettings["IconSpacing"] = _nudIconSpacing.Value;
                iconSettings["TextColor"] = GetDropdownValue(_cmbTextColor);
                iconSettings["DisableTextShadow"] = _chkDisableTextShadow.IsChecked == true ? "true" : "false";
                iconSettings["GrayscaleIcons"] = _chkGrayscaleIcons.IsChecked == true ? "true" : "false";
            }
            string portalView = sourceType == "Portal" && _cmbPortalView.IsEnabled
                ? GetDropdownValue(_cmbPortalView) ?? SettingsManager.DefaultPortalView : null;

            var rollback = new Stack<Action>();
            var windows = Application.Current.Windows.OfType<NonActivatingWindow>().ToList();
            var updates = new List<(NonActivatingWindow Window, object Frame, bool PortalViewChanged, bool IconAppearanceChanged)>();
            try
            {
                foreach (object target in FrameDataManager.FrameData)
                {
                    var json = target as JObject;
                    var fields = target as IDictionary<string, object>;
                    if (json == null && fields == null) continue;

                    object Read(string key)
                    {
                        if (json != null) return json[key];
                        return fields.TryGetValue(key, out var value) ? value : null;
                    }

                    string id = Read("Id")?.ToString();
                    if (string.IsNullOrEmpty(id) || (!allFrames && id != sourceId)) continue;

                    string type = Read("ItemsType")?.ToString();
                    bool portalChanged = false;
                    foreach (var entry in commonSettings)
                        FrameDataManager.SetFrameValue(json, fields, entry.Key, entry.Value, rollback);
                    int beforeIcons = rollback.Count;
                    if (type == "Data")
                    {
                        foreach (var entry in iconSettings)
                            FrameDataManager.SetFrameValue(json, fields, entry.Key, entry.Value, rollback);
                    }
                    bool iconsChanged = rollback.Count != beforeIcons;
                    if (type == "Portal" && portalView != null)
                    {
                        string previous = Read("ViewMode")?.ToString();
                        if (string.IsNullOrEmpty(previous)) previous = SettingsManager.DefaultPortalView;
                        portalChanged = !string.Equals(previous, portalView, StringComparison.OrdinalIgnoreCase);
                        FrameDataManager.SetFrameValue(json, fields, "ViewMode", portalView, rollback);
                    }
                    var window = windows.FirstOrDefault(w => w.Tag?.ToString() == id);
                    if (window != null) updates.Add((window, target, portalChanged, iconsChanged));
                }
                if (rollback.Count != 0) FrameDataManager.SaveFrameData();
            }
            catch
            {
                while (rollback.TryPop(out var restore)) restore();
                throw;
            }

            _frame = source;
            foreach (var update in updates)
                ApplyRuntimeChanges(update.Window, update.Frame, update.PortalViewChanged, update.IconAppearanceChanged);
            _result = true;
        }

        private string GetDropdownValue(ComboBox comboBox)
        {
            try
            {
                string tag = (comboBox.SelectedItem as ComboBoxItem)?.Tag as string;
                if (comboBox.SelectedIndex <= 0 || tag == null || tag == "Default")
                {
                    return null; // Return null for "Default" to match existing JSON structure
                }
                return tag;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error getting dropdown value: {ex.Message}");
                return null;
            }
        }
        #endregion
    }
}
