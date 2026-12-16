using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public partial class CustomizeFrameFormManager
    {
        private void LoadCurrentValues()
        {
            try
            {
                // --- BULLETPROOF DYNAMIC EXTRACTOR ---
                string GetSafeProp(string propName)
                {
                    try
                    {
                        if (_frame is Newtonsoft.Json.Linq.JObject jObj) return jObj[propName]?.ToString();
                        if (_frame is System.Collections.Generic.IDictionary<string, object> dict && dict.ContainsKey(propName)) return dict[propName]?.ToString();
                        return null;
                    }
                    catch { return null; }
                }
                // -------------------------------------

                string itemsType = GetSafeProp("ItemsType");
                bool isPortalFrame = itemsType == "Portal";

                // Load Frame Section properties
                LoadDropdownValue(_cmbCustomColor, GetSafeProp("CustomColor"), "CustomColor");
                LoadDropdownValue(_cmbCustomLaunchEffect, GetSafeProp("CustomLaunchEffect"), "CustomLaunchEffect");
                LoadDropdownValue(_cmbframeBorderColor, GetSafeProp("FrameBorderColor"), "FrameBorderColor");
                LoadNumericValue(_nudframeBorderThickness, GetSafeProp("FrameBorderThickness"), "FrameBorderThickness", 0);

                // Load Title Section properties
                LoadDropdownValue(_cmbTitleTextColor, GetSafeProp("TitleTextColor"), "TitleTextColor");
                LoadDropdownValue(_cmbTitleTextSize, GetSafeProp("TitleTextSize"), "TitleTextSize");
                LoadCheckboxValue(_chkBoldTitleText, GetSafeProp("BoldTitleText"), "BoldTitleText");

                // Load Icons Section properties
                if (itemsType != "Data")
                {
                    DisableIconControls();
                    if (isPortalFrame)
                    {
                        _cmbPortalView.IsEnabled = true;
                        _cmbPortalView.Background = SystemColors.WindowBrush;
                        _cmbPortalView.ToolTip = null;
                        LoadDropdownValue(_cmbPortalView, GetSafeProp("ViewMode"), "ViewMode");
                    }
                }
                else
                {
                    EnableIconControls();
                    LoadDropdownValue(_cmbIconSize, GetSafeProp("IconSize"), "IconSize");
                    LoadNumericValue(_nudIconSpacing, GetSafeProp("IconSpacing"), "IconSpacing", 5);
                    LoadDropdownValue(_cmbTextColor, GetSafeProp("TextColor"), "TextColor");
                    LoadCheckboxValue(_chkDisableTextShadow, GetSafeProp("DisableTextShadow"), "DisableTextShadow");
                    LoadCheckboxValue(_chkGrayscaleIcons, GetSafeProp("GrayscaleIcons"), "GrayscaleIcons");
                }

            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error loading current values: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgLoadFramePropertiesFailed", ex.Message), Strings.DlgLoadError);
            }
        }


        private void DisableIconControls()
        {
            try
            {
                _cmbIconSize.IsEnabled = false;
                _nudIconSpacing.IsEnabled = false;
                _cmbTextColor.IsEnabled = false;
                _chkDisableTextShadow.IsEnabled = false;
                _chkGrayscaleIcons.IsEnabled = false;
                _cmbCustomLaunchEffect.IsEnabled = false;

                _cmbIconSize.SelectedIndex = 0;
                _nudIconSpacing.Value = 5;
                _cmbTextColor.SelectedIndex = 0;
                _chkDisableTextShadow.IsChecked = false;
                _chkGrayscaleIcons.IsChecked = false;
                _cmbCustomLaunchEffect.SelectedIndex = 0;

                _cmbIconSize.Background = SystemColors.ControlBrush;
                _nudIconSpacing.Background = SystemColors.ControlBrush;
                _cmbTextColor.Background = SystemColors.ControlBrush;
                _cmbCustomLaunchEffect.Background = SystemColors.ControlBrush;

                string frameType = _frame.ItemsType?.ToString();
                string tooltipMessage = frameType == "Portal" ? "Icon appearance settings are not available for Portal Frames"
                                     : frameType == "Note" ? "Icon appearance settings are not available for Note Frames"
                                     : "Icon appearance settings are disabled";

                _cmbIconSize.ToolTip = tooltipMessage;
                _nudIconSpacing.ToolTip = tooltipMessage;
                _cmbTextColor.ToolTip = tooltipMessage;
                _chkDisableTextShadow.ToolTip = tooltipMessage;
                _chkGrayscaleIcons.ToolTip = tooltipMessage;
                _cmbCustomLaunchEffect.ToolTip = tooltipMessage;

            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error disabling icon controls: {ex.Message}");
            }
        }

        private void EnableIconControls()
        {
            try
            {
                _cmbIconSize.IsEnabled = true;
                _nudIconSpacing.IsEnabled = true;
                _cmbTextColor.IsEnabled = true;
                _chkDisableTextShadow.IsEnabled = true;
                _chkGrayscaleIcons.IsEnabled = true;
                _cmbCustomLaunchEffect.IsEnabled = true;

                _cmbIconSize.Background = SystemColors.WindowBrush;
                _nudIconSpacing.Background = SystemColors.WindowBrush;
                _cmbTextColor.Background = SystemColors.WindowBrush;
                _cmbCustomLaunchEffect.Background = SystemColors.WindowBrush;

                _cmbIconSize.ToolTip = null;
                _nudIconSpacing.ToolTip = null;
                _cmbTextColor.ToolTip = null;
                _chkDisableTextShadow.ToolTip = null;
                _chkGrayscaleIcons.ToolTip = null;
                _cmbCustomLaunchEffect.ToolTip = null;

            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error enabling icon controls: {ex.Message}");
            }
        }

        private void LoadDropdownValue(ComboBox comboBox, string currentValue, string propertyName)
        {
            try
            {
                if (string.IsNullOrEmpty(currentValue))
                {
                    comboBox.SelectedIndex = 0; // "Default" is always first item
                }
                else
                {
                    for (int i = 0; i < comboBox.Items.Count; i++)
                    {
                        if (string.Equals((comboBox.Items[i] as ComboBoxItem)?.Tag as string, currentValue, StringComparison.OrdinalIgnoreCase))
                        {
                            comboBox.SelectedIndex = i;
                            return;
                        }
                    }

                    comboBox.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error loading {propertyName}: {ex.Message}");
                comboBox.SelectedIndex = 0;
            }
        }

        private void LoadNumericValue(NumericTextBox numericTextBox, string currentValue, string propertyName, int defaultValue)
        {
            try
            {
                if (string.IsNullOrEmpty(currentValue))
                {
                    numericTextBox.Value = defaultValue;
                }
                else
                {
                    if (int.TryParse(currentValue, out int parsedValue))
                    {
                        if (parsedValue >= numericTextBox.Minimum && parsedValue <= numericTextBox.Maximum)
                        {
                            numericTextBox.Value = parsedValue;
                        }
                        else
                        {
                            numericTextBox.Value = defaultValue;
                        }
                    }
                    else
                    {
                        numericTextBox.Value = defaultValue;
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error loading {propertyName}: {ex.Message}");
                numericTextBox.Value = defaultValue;
            }
        }

        private void LoadCheckboxValue(CheckBox checkBox, string currentValue, string propertyName)
        {
            try
            {
                if (string.IsNullOrEmpty(currentValue))
                {
                    checkBox.IsChecked = false;
                }
                else
                {
                    bool parsedValue = currentValue.Equals("true", StringComparison.OrdinalIgnoreCase);
                    checkBox.IsChecked = parsedValue;
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error loading {propertyName}: {ex.Message}");
                checkBox.IsChecked = false;
            }
        }
    }
}
