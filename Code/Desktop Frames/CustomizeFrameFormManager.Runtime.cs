using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public partial class CustomizeFrameFormManager
    {
        internal static void ApplyRuntimeChanges(NonActivatingWindow win, dynamic frame, bool portalChanged, bool iconsChanged)
        {
            ApplyFrameBorderSettings(win, (object)frame);
            ApplyTitleSettings(win, (object)frame);
            Framemanager.RefreshRolledFrameHeight(win, (object)frame);
            Utility.ApplyTintAndColorToFrame(win, Framemanager.ReadFrameSetting((object)frame, "CustomColor"));

            switch ((string)frame.ItemsType?.ToString())
            {
                case "Data" when iconsChanged:
                    var wrap = Framemanager.FindFrameIconPanel(win);
                    if (wrap != null)
                    {
                        foreach (var tile in wrap.Children.OfType<StackPanel>())
                            Framemanager.ApplyIconAppearance(tile, (object)frame);
                    }
                    break;
                case "Note":
                    if (win.Content is Border { Child: DockPanel dock })
                    {
                        var note = dock.Children.OfType<TextBox>().FirstOrDefault();
                        if (note != null) NoteFramemanager.ApplyTextFormat((object)frame, note);
                    }
                    break;
                case "Portal" when portalChanged:
                    string id = (string)frame.Id.ToString();
                    var manager = Framemanager.GetPortalFrames().FirstOrDefault(entry => entry.Key.Id?.ToString() == id).Value;
                    manager?.SetViewMode((string)frame.ViewMode?.ToString());
                    break;
            }
        }

        private static void ApplyFrameBorderSettings(NonActivatingWindow win, object frame)
        {
            try
            {
                string borderColor = Framemanager.ReadFrameSetting(frame, "FrameBorderColor");
                int.TryParse(Framemanager.ReadFrameSetting(frame, "FrameBorderThickness"), out int borderThickness);

                if (win.Content is System.Windows.Controls.Border frameBorder)
                {
                    if (!string.IsNullOrEmpty(borderColor) && borderColor != "Default")
                    {
                        var color = Utility.GetColorFromName(borderColor);
						frameBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(color);
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Applied border color '{borderColor}' to frame");
                    }
                    else if (borderThickness > 0)
                    {
						frameBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.Gray);
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Applied default border color with thickness {borderThickness}");
                    }
                    else
                    {
						frameBorder.BorderBrush = null;
                    }

					frameBorder.BorderThickness = new System.Windows.Thickness(borderThickness);
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Applied border thickness {borderThickness} to frame");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error applying frame border settings: {ex.Message}");
            }
        }

        private static void ApplyTitleSettings(NonActivatingWindow win, object frame)
        {
            try
            {
                string titleColor = Framemanager.ReadFrameSetting(frame, "TitleTextColor");
                string titleSize = Framemanager.ReadFrameSetting(frame, "TitleTextSize");
                bool.TryParse(Framemanager.ReadFrameSetting(frame, "BoldTitleText"), out bool boldTitle);

                var titleLabel = FindVisualChild<Label>(win, "FrameTitleLabel");
                if (titleLabel != null)
                {
                    titleLabel.Foreground = string.IsNullOrEmpty(titleColor)
                        ? Brushes.White : new SolidColorBrush(Utility.GetColorFromName(titleColor));
                    double fontSize = Framemanager.GetTitleFontSize(titleSize);
                    titleLabel.FontSize = fontSize;
                    titleLabel.FontWeight = boldTitle ? System.Windows.FontWeights.Bold : System.Windows.FontWeights.Normal;

                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error applying title settings: {ex.Message}");
            }
        }

        private static T FindVisualChild<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match && match.Name == name) return match;
                var nested = FindVisualChild<T>(child, name);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
