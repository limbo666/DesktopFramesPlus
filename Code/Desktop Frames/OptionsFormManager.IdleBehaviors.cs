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

            CreateSectionHeader(c, Strings.Get("OptionsIconDrag"), ColorIdleBehaviors);
            CreateChoiceRow(c, "IconDragModifierComboBox", Strings.Get("IconDragModifier"), SettingsManager.IconDragModifier,
                (IconDragModifier.Control, "Ctrl"), (IconDragModifier.Shift, "Shift"),
                (IconDragModifier.None, Strings.Get("DrawFrameNoModifier")));
            CreateChoiceRow(c, "ShortcutDropActionComboBox", Strings.Get("ShortcutDropAction"), SettingsManager.ShortcutDropAction,
                (ShortcutDropAction.Copy, Strings.Get("ShortcutDropCopy")), (ShortcutDropAction.Move, Strings.Get("ShortcutDropMove")));
            c.Children.Add(new TextBlock
            {
                Text = Strings.Get("IconDragHelp"), TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray, Margin = new Thickness(15, 0, 15, 8)
            });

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

        private static void CreateChoiceRow<T>(StackPanel parent, string name, string label, T selected, params (T Value, string Label)[] choices)
            where T : struct
        {
            var row = new Grid { Margin = new Thickness(15, 8, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.Children.Add(new TextBlock
            {
                Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
            });
            var combo = new ComboBox
            {
                Name = name, Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center, SelectedValuePath = "Tag"
            };
            foreach (var (value, text) in choices) combo.Items.Add(new ComboBoxItem { Content = text, Tag = value });
            combo.SelectedValue = selected;
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            parent.Children.Add(row);
        }

    }
}
