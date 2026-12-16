using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void RefreshAllIconsTint()
        {
            // Calculate the target opacity exactly as we do in AddIcon
            double targetOpacity = SettingsManager.ApplyTintToIcons ? Math.Max(0.2, SettingsManager.TintValue / 100.0) : 1.0;

            var allFrames = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>();
            foreach (var win in allFrames)
            {
                // --- FIX: Update Plugin Frame Opacity instantly ---
                string frameId = win.Tag?.ToString();
                var currentFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);

                if (currentFrame != null && currentFrame.ItemsType?.ToString() == "Plugin")
                {
                    if (win.IsGlobalVisibilityTransitionActive) continue;
                    // CRITICAL: Release the WPF animation lock first, or the opacity change is ignored
                    win.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                    win.Opacity = targetOpacity;
                    continue; // Plugins don't use the WrapPanel, move to the next window
                }
                // --------------------------------------------------

                var wrapPanel = FindWrapPanel(win);
                if (wrapPanel != null)
                {
                    foreach (var sp in wrapPanel.Children.OfType<StackPanel>())
                    {
                        // 1. Update the Image (Checking direct child, then checking inside Grid for Network Icons)
                        var img = sp.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault();
                        if (img == null)
                        {
                            var grid = sp.Children.OfType<Grid>().FirstOrDefault();
                            img = grid?.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault();
                        }
                        if (img != null) img.Opacity = targetOpacity;

                        // 2. Update the TextLabel(s)
                        foreach (var txt in sp.Children.OfType<TextBlock>())
                        {
                            txt.Opacity = targetOpacity;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Resets visual customizations for all frames to default values.
        /// Preserves position, size, content, and system state (Locked/Rolled).
        /// </summary>
        public static void ResetAllCustomizations()
        {
            try
            {
                bool modificationsMade = false;

                // FIX: Use .ToList() to create a snapshot copy for iteration.
                // This prevents "Collection was modified" errors when we update the real list inside the loop.
                var framesSnapshot = FrameDataManager.FrameData.ToList();

                foreach (dynamic frame in framesSnapshot)
                {
                    // Convert to JObject/Dictionary for safe property access
                    IDictionary<string, object> frameDict = frame is IDictionary<string, object> dict
                        ? dict
                        : ((JObject)frame).ToObject<IDictionary<string, object>>();

                    // --- RESET VISUALS TO DEFAULTS ---

                    // Frame Appearance
                    frameDict["CustomColor"] = null;
                    frameDict["CustomLaunchEffect"] = null;
                    frameDict["FrameBorderColor"] = null;
                    frameDict["FrameBorderThickness"] = 2; // Default thickness

                    // Title Appearance
                    frameDict["TitleTextColor"] = null;
                    frameDict["TitleTextSize"] = "Medium";
                    frameDict["BoldTitleText"] = "false";

                    // Icon Appearance
                    frameDict["TextColor"] = null;
                    frameDict["DisableTextShadow"] = "false";
                    frameDict["IconSize"] = "Medium";
                    frameDict["IconSpacing"] = 5;
                    frameDict["GrayscaleIcons"] = "false";

                    // Update the object in the REAL list
                    int index = FrameDataManager.FrameData.IndexOf(frame);
                    if (index >= 0)
                    {
                        FrameDataManager.FrameData[index] = JObject.FromObject(frameDict);
                        modificationsMade = true;
                    }
                }

                if (modificationsMade)
                {
                    FrameDataManager.SaveFrameData();

                    // Reload to reflect changes immediately
                    ReloadFrames();

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        "All frame customizations have been reset to defaults.");

                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                        Strings.MsgCustomizationsReset,
                        Strings.DlgResetComplete);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate,
                    $"Error resetting customizations: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgResetCustomizationsFailed", ex.Message), Strings.DlgError);
            }
        }



        private static double GetFrameIconSize(string size) => size switch
        {
            "Tiny" => 24,
            "Small" => 32,
            "Large" => 48,
            "Huge" => 64,
            _ => 40
        };

        internal static void ApplyIconAppearance(StackPanel tile, object frame)
        {
            var networkGrid = tile.Children.OfType<Grid>().FirstOrDefault();
            var image = tile.Children.OfType<FrameIconImage>().FirstOrDefault()
                ?? networkGrid?.Children.OfType<FrameIconImage>().FirstOrDefault();
            if (image == null) return;

            string size = ReadFrameSetting(frame, "IconSize");
            string spacingValue = ReadFrameSetting(frame, "IconSpacing");
            int spacing = int.TryParse(spacingValue, out int parsed) && parsed >= 0 ? parsed : 5;
            double pixels = GetFrameIconSize(size);
            double cellWidth = pixels + image.Margin.Left + image.Margin.Right;
            if (tile is DataFrameIconTile dataTile)
                dataTile.SetSpacing(spacing);
            else
                tile.Margin = new Thickness(spacing);
            tile.Width = Math.Max(60 + 2.0 * spacing, cellWidth);
            image.Width = image.Height = pixels;
            if (networkGrid != null)
            {
                networkGrid.Width = cellWidth;
                networkGrid.Height = pixels + image.Margin.Top + image.Margin.Bottom;
            }
            if (image.LoadArtwork == null && image.RefreshBuiltInArtwork == null) return; // Blank spacers still resize.
            image.RefreshBuiltInArtwork?.Invoke();

            bool grayscale = string.Equals(ReadFrameSetting(frame, "GrayscaleIcons"), "true", StringComparison.OrdinalIgnoreCase);
            double tint = SettingsManager.ApplyTintToIcons ? Math.Max(0.2, SettingsManager.TintValue / 100.0) : 1.0;
            image.Opacity = grayscale ? 0.6 : tint;
            image.Effect = grayscale
                ? new DropShadowEffect { Color = Colors.Gray, BlurRadius = 0, ShadowDepth = 0 }
                : Utility.CreateIconEffect(SettingsManager.IconVisibilityEffect);
            image.SetGrayscale(grayscale);

            var label = tile.Children.OfType<TextBlock>().FirstOrDefault();
            if (label == null) return;
            string color = ReadFrameSetting(frame, "TextColor");
            Brush labelBrush = string.IsNullOrEmpty(color) ? Brushes.White : new SolidColorBrush(Utility.GetColorFromName(color));
            if (tile is DataFrameIconTile)
                FrameSurfaceAppearance.SetIconLabel(label, labelBrush, frame);
            else
                label.Foreground = labelBrush;
            label.Opacity = tint;
            bool disableShadow = string.Equals(ReadFrameSetting(frame, "DisableTextShadow"), "true", StringComparison.OrdinalIgnoreCase);
            label.Effect = disableShadow ? null : new DropShadowEffect
                { Color = Colors.Black, Direction = 315, ShadowDepth = 2, BlurRadius = 3, Opacity = 0.8 };
        }

    }
}
