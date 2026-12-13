using System;
using Desktop_Frames.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static void CreateFrameBehaviorTab()
        {
            TabItem t = new TabItem();
            StackPanel c = new StackPanel();

            CreateSectionHeader(c, Strings.Get("OptionsFrameInteraction"), ColorIdleBehaviors);
            CreateCheckBox(c, Strings.OptSingleClick, "SingleClickToLaunch", SettingsManager.SingleClickToLaunch);
            CreateCheckBox(c, Strings.OptDisableScrollbars, "DisableFrameScrollbars", SettingsManager.DisableFrameScrollbars);

            CreateSectionHeader(c, Strings.Get("OptionsIdleVisibility"), ColorIdleBehaviors);
            Grid idleHeaderGrid = new Grid { Margin = new Thickness(15, 8, 0, 8) };
            idleHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            idleHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            idleHeaderGrid.Children.Add(new TextBlock
            {
                Text = Strings.Get("LblIdleFrameHeaders"), FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });
            var idleHeaders = new ComboBox
            {
                Name = "IdleFrameHeadersComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center, SelectedValuePath = "Tag"
            };
            idleHeaders.Items.Add(new ComboBoxItem { Content = Strings.Get("OptHeadersAlwaysVisible"), Tag = IdleFrameHeaderMode.AlwaysVisible });
            idleHeaders.Items.Add(new ComboBoxItem { Content = Strings.Get("OptHeadersDimTitles"), Tag = IdleFrameHeaderMode.DimTitles });
            idleHeaders.Items.Add(new ComboBoxItem { Content = Strings.Get("OptHeadersHideTitles"), Tag = IdleFrameHeaderMode.HideTitles });
            idleHeaders.SelectedValue = SettingsManager.IdleFrameHeaders;
            Grid.SetColumn(idleHeaders, 1);
            idleHeaderGrid.Children.Add(idleHeaders);
            c.Children.Add(idleHeaderGrid);

            CreateCheckBox(c, Strings.OptAutoHideFrames, "AutoHideFrames", SettingsManager.AutoHideFrames);
            CreateSliderControl(c, Strings.SldAutoHideTime, "AutoHideTimeSlider", SettingsManager.AutoHideTime, 300);
            CreateCheckBox(c, Strings.OptIdleFadeOut, "FramesFadeOutFx", SettingsManager.FramesFadeOutFx);
            CreateSliderControl(c, Strings.SldIdleTime, "FadeOutTimeSlider", SettingsManager.FadeOutTime, 300);
            CreateSliderControl(c, Strings.SldFadeTargetOpacity, "FadeOutAlphaSlider", (int)(SettingsManager.FadeOutFxTargetAlpha * 100), 100);

            CreateSectionHeader(c, Strings.SecIdleAutoRoll, ColorIdleBehaviors);
            c.Children.Add(new TextBlock
            {
                Text = Strings.NoteAutoRoll,
                FontStyle = FontStyles.Italic,
                Foreground = Brushes.Gray,
                FontSize = 12,
                Margin = new Thickness(15, -10, 0, 10),
                TextWrapping = TextWrapping.Wrap
            });
            CreateSliderControl(c, Strings.SldIdleTime, "AutoRollTimeSlider", SettingsManager.AutoRollTime, 300);

            CreateSectionHeader(c, Strings.Get("OptionsPortals"), ColorIdleBehaviors);
            Grid portalViewGrid = new Grid { Margin = new Thickness(15, 8, 0, 8) };
            portalViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            portalViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

            TextBlock lblPortalView = new TextBlock { Text = Strings.LblDefaultPortalView, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(lblPortalView, 0);

            ComboBox cbPortalView = new ComboBox { Name = "DefaultPortalViewComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            cbPortalView.Items.Add(new ComboBoxItem { Content = Strings.ViewIcons, Tag = "Icons" });
            cbPortalView.Items.Add(new ComboBoxItem { Content = Strings.ViewDetails, Tag = "Details" });
            cbPortalView.SelectedIndex = string.Equals(SettingsManager.DefaultPortalView, "Details", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            Grid.SetColumn(cbPortalView, 1);

            portalViewGrid.Children.Add(lblPortalView);
            portalViewGrid.Children.Add(cbPortalView);
            c.Children.Add(portalViewGrid);

            CreateCheckBox(c, Strings.OptPortalWatermark, "EnablePortalWatermark", SettingsManager.ShowBackgroundImageOnPortalFrames);

            t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _tabControl.Items.Add(t);
        }

    }
}
