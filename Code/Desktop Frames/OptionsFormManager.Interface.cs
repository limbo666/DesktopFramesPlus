using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static void CreateDesktopLayoutTab()
        {
            var c = new StackPanel();

            CreateSectionHeader(c, Strings.Get("OptionsFrameCreation"), ColorInterface);
            CreateCheckBox(c, Strings.OptNewFrameContextMenu, "EnableContextMenu", SettingsManager.EnableContextMenu);
            CreateCheckBox(c, Strings.Get("OptDesktopFrameDrawing"), "EnableDesktopFrameDrawing", SettingsManager.EnableDesktopFrameDrawing);

            CreateSectionHeader(c, Strings.SecDesktopIconVisibility, ColorInterface);
            CreateCheckBox(c, Strings.OptHideIconsRunning, "HideDesktopElementsOnStart", SettingsManager.HideDesktopElementsOnStart);
            CreateCheckBox(c, Strings.OptHideIconsWhenHidden, "HideDesktopElementsOnAllFramesHide", SettingsManager.HideDesktopElementsOnAllFramesHide);

            CreateSectionHeader(c, Strings.Get("OptionsSnapping"), ColorInterface);
            var snapNearFrames = CreateCheckBoxReturn(c, Strings.OptSnapNearFrames, "EnableSnapNearFrames", SettingsManager.IsSnapEnabled);
            var screenEdgeGap = CreateSliderControl(c, Strings.Get("LblScreenEdgeGap"), "ScreenEdgeGap",
                SettingsManager.ScreenEdgeGap, SettingsManager.MaximumSnapGap, min: 0);
            var frameSnapGap = CreateSliderControl(c, Strings.Get("LblFrameSnapGap"), "FrameSnapGap",
                SettingsManager.FrameSnapGap, SettingsManager.MaximumSnapGap, min: 0);
            void UpdateGapControls()
            {
                screenEdgeGap.IsEnabled = frameSnapGap.IsEnabled = snapNearFrames.IsChecked == true;
            }
            UpdateGapControls();
            snapNearFrames.Checked += (_, _) => UpdateGapControls();
            snapNearFrames.Unchecked += (_, _) => UpdateGapControls();
            CreateCheckBox(c, Strings.OptDimensionSnap, "EnableDimensionSnap", SettingsManager.EnableDimensionSnap);

            CreateSectionHeader(c, Strings.Get("OptionsLayoutRecovery"), Color.FromRgb(180, 52, 120));
            c.Children.Add(new TextBlock
            {
                Text = Strings.LayoutOptionsDescription,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 10)
            });
            Button snapshots = CreateOptionsActionButton(Strings.LayoutSnapshotsButton, Color.FromRgb(180, 52, 120));
            snapshots.Click += (s, e) => Layouts.SavedLayoutsWindow.ShowWindow(_optionsWindow);
            c.Children.Add(snapshots);

            Color darkPink = Color.FromRgb(199, 21, 133);
            Button btnBound = CreateStyledButton(Strings.BtnScreenBoundFrames, darkPink);
            btnBound.Width = 255;
            btnBound.Height = 45;
            btnBound.Margin = new Thickness(0, 0, 0, 15);
            btnBound.HorizontalAlignment = HorizontalAlignment.Left;

            // Enable ONLY if Auto-Reposition is OFF (Manual Mode)
            btnBound.IsEnabled = !SettingsManager.AllowAutoReposition;

            if (btnBound.IsEnabled)
            {
                btnBound.Click += (s, e) =>
                {
                    try
                    {
                        Framemanager.ForceRepositionallFrames();
                    }
                    catch (Exception ex)
                    {
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgGenericError", ex.Message), Strings.DlgError);
                        return;
                    }
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgFramesMovedIntoBounds, Strings.DlgSuccess);
                };
            }
            else
            {
                btnBound.Opacity = 0.90;
                btnBound.ToolTip = Strings.TooltipAutoReposition;
            }

            c.Children.Add(btnBound);
            AddOptionsPage(c);
        }
    }
}
