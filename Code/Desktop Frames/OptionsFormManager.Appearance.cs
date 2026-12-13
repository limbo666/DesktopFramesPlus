using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static ComboBox CreateAppearanceTab(bool showGlassTuning)
        {
            TabItem t = new TabItem();
            StackPanel c = new StackPanel();

            CreateSectionHeader(c, Strings.SecAppearance, ColorAppearance);
            var chamCb = CreateCheckBoxReturn(c, Strings.OptChameleon, "EnableChameleon", SettingsManager.EnableChameleonMode);
            chamCb.ToolTip = Strings.TooltipChameleon;

            CreateSliderControl(c, Strings.SldFrameTint, "TintSlider", SettingsManager.TintValue);
            CreateSliderControl(c, Strings.SldMenuTint, "MenuTintSlider", SettingsManager.MenuTintValue);
            CreateColorComboBox(c, chamCb);
            var surfacePicker = CreateFrameSurfaceRow(c, showGlassTuning);
            CreateCheckBox(c, Strings.OptFrameTint, "ApplyTintToIcons", SettingsManager.ApplyTintToIcons);

            CreateSectionHeader(c, Strings.SecIcons, ColorAppearance);
            Grid iconGrid = new Grid { Margin = new Thickness(15, 5, 0, 15) };
            iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel menuIconPanel = new StackPanel();
            menuIconPanel.Children.Add(new TextBlock { Text = Strings.LblMenuIcon, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 0) });
            CreateIconRadioButtonGroup(menuIconPanel, "MenuIconGroup", new Dictionary<string, int> { { "♥", 0 }, { "☰", 1 }, { "≣", 2 }, { "𓃑", 3 } }, SettingsManager.MenuIcon);

            StackPanel lockIconPanel = new StackPanel();
            lockIconPanel.Children.Add(new TextBlock { Text = Strings.LblLockIcon, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 0) });
            CreateIconRadioButtonGroup(lockIconPanel, "LockIconGroup", new Dictionary<string, int> { { "🛡️", 0 }, { "🔑", 1 }, { "🔐", 2 }, { "🔒", 3 } }, SettingsManager.LockIcon);

            Grid.SetColumn(menuIconPanel, 0);
            Grid.SetColumn(lockIconPanel, 1);
            iconGrid.Children.Add(menuIconPanel);
            iconGrid.Children.Add(lockIconPanel);
            c.Children.Add(iconGrid);

            CreateSectionHeader(c, Strings.Get("OptionsFrameContent"), ColorAppearance);
            var n = CreateCheckBoxReturn(c, Strings.OptNoteWatermark, "EnableNoteWatermark", false);
            n.IsEnabled = false; n.Foreground = Brushes.Gray;

            Grid iconAlignmentGrid = new Grid { Margin = new Thickness(15, 8, 0, 8) };
            iconAlignmentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            iconAlignmentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            iconAlignmentGrid.Children.Add(new TextBlock
            {
                Text = Strings.Get("LblDataFrameIconAlignment"), FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
            });
            var iconAlignment = new ComboBox
            {
                Name = "DataFrameIconAlignmentComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13, VerticalAlignment = VerticalAlignment.Center, SelectedValuePath = "Tag"
            };
            iconAlignment.Items.Add(new ComboBoxItem { Content = Strings.Get("OptIconAlignmentLeft"), Tag = HorizontalAlignment.Left });
            iconAlignment.Items.Add(new ComboBoxItem { Content = Strings.Get("OptIconAlignmentCenter"), Tag = HorizontalAlignment.Center });
            iconAlignment.Items.Add(new ComboBoxItem { Content = Strings.Get("OptIconAlignmentRight"), Tag = HorizontalAlignment.Right });
            iconAlignment.SelectedValue = SettingsManager.DataFrameIconAlignment;
            Grid.SetColumn(iconAlignment, 1);
            iconAlignmentGrid.Children.Add(iconAlignment);
            c.Children.Add(iconAlignmentGrid);



            t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _tabControl.Items.Add(t);
            return surfacePicker;
        }

        private static ComboBox CreateFrameSurfaceRow(StackPanel parent, bool showGlassTuning)
        {
            var row = new Grid { Margin = new Thickness(15, 5, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(235) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var picker = new ComboBox
            {
                Name = "FrameSurfaceComboBox", Width = 230, Height = 25, FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                SelectedValuePath = "Tag"
            };
            var engineLabel = new TextBlock
            {
                Name = "FrameSurfaceEngineLabel", Foreground = Brushes.DimGray, FontSize = 12,
                Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap
            };
            picker.SelectionChanged += (_, _) =>
            {
                var engine = (picker.SelectedValue as SavedGlassPreset)?.Engine ?? GlassEngine.Wpf;
                string shortName = engine == GlassEngine.Wpf ? "WPF" : Strings.Get("GlassEngineShort" + engine);
                engineLabel.Text = Strings.Get("GlassEngineCaption", shortName);
            };

            GlassPresetStore.LoadChoices(picker, SettingsManager.FrameSurfacePreset, SettingsManager.FrameSurface);
            var owner = _optionsWindow;
            if (owner != null)
            {
                void RefreshChoices()
                {
                    var preset = picker.SelectedValue as SavedGlassPreset;
                    var style = picker.SelectedValue is FrameSurfaceStyle selected ? selected : preset?.Style ?? FrameSurfaceStyle.Classic;
                    GlassPresetStore.LoadChoices(picker, preset?.Key, style);
                }
                GlassPresetStore.Changed += RefreshChoices;
                owner.Closed += (_, _) => GlassPresetStore.Changed -= RefreshChoices;
            }

            var label = new Label
            {
                Content = Strings.Get("LblFrameSurface"), Target = picker, FontSize = 13,
                Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(label);
            Grid.SetColumn(picker, 1);
            row.Children.Add(picker);
            Grid.SetColumn(engineLabel, 1);
            Grid.SetRow(engineLabel, 1);
            row.Children.Add(engineLabel);
            parent.Children.Add(row);

            var tune = showGlassTuning
                ? CreateStyledButton(Strings.Get("GlassTuneOpen"), ColorAppearance)
                : CreateOptionsActionButton(Strings.Get("GlassCreatorTitle"), ColorAppearance);
            tune.Name = showGlassTuning ? "TuneGlassButton" : "GlassCreatorButton";
            if (showGlassTuning)
            {
                tune.MinHeight = 30;
                tune.Padding = new Thickness(12, 4, 12, 4);
            }
            tune.Margin = new Thickness(220, 0, 0, 10);
            tune.HorizontalAlignment = HorizontalAlignment.Left;
            tune.Click += (_, _) =>
            {
                var preset = picker.SelectedValue as SavedGlassPreset;
                var style = picker.SelectedValue is FrameSurfaceStyle builtIn ? builtIn : preset?.Style ?? FrameSurfaceStyle.Classic;
                if (showGlassTuning) GlassTuningWindow.Open(style, preset);
                else GlassCreatorWindow.Open(owner, style, preset);
            };
            parent.Children.Add(tune);
            return picker;
        }

        private static void CreateIconRadioButtonGroup(StackPanel p, string gName, Dictionary<string, int> icons, int sel)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 5, 0, 15), Tag = gName };
            foreach (var i in icons) sp.Children.Add(new RadioButton { Content = i.Key, Tag = i.Value, GroupName = gName, IsChecked = i.Value == sel, Margin = new Thickness(0, 0, 15, 0), FontSize = 16, FontFamily = new FontFamily("Segoe UI Symbol") });
            p.Children.Add(sp);
        }

        //New Arrangement

        private static void CreateColorComboBox(StackPanel p, CheckBox chamCb)
        {
            // 1. Color Selection Row
            Grid gColor = new Grid { Margin = new Thickness(15, 10, 0, 5) };
            gColor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) }); // Standardized 205px gap
            gColor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

            TextBlock lblColor = new TextBlock { Text = Strings.LblColor, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 10, 0) };
            ComboBox cbColor = new ComboBox { Name = "ColorComboBox", Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Height = 25, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            foreach (string c in new[] { "Gray", "Black", "White", "Beige", "Green", "Purple", "Fuchsia", "Yellow", "Orange", "Red", "Blue", "Bismark" })
                cbColor.Items.Add(new ComboBoxItem { Content = Strings.Get("Color" + c), Tag = c });
            cbColor.SelectedItem = cbColor.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, SettingsManager.SelectedColor, StringComparison.OrdinalIgnoreCase))
                ?? cbColor.Items.OfType<ComboBoxItem>().FirstOrDefault();

            // Disable Color dropdown if Chameleon mode is ON
            cbColor.IsEnabled = chamCb.IsChecked != true;
            chamCb.Click += (s, e) => cbColor.IsEnabled = chamCb.IsChecked != true;

            Grid.SetColumn(lblColor, 0); gColor.Children.Add(lblColor);
            Grid.SetColumn(cbColor, 1); gColor.Children.Add(cbColor);
            p.Children.Add(gColor);

        }

    }
}
