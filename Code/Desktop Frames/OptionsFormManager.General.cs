using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static void CreateGeneralTab()
        {
            TabItem t = new TabItem();
            StackPanel c = new StackPanel();

            CreateSectionHeader(c, Strings.SecStartup, _userAccentColor);
            var startup = CreateCheckBoxReturn(c, Strings.OptStartWithWindows, "StartWithWindows", false);
            var startupStatus = new TextBlock
            {
                Name = "StartupRegistrationStatus", Margin = new Thickness(32, 0, 15, 8),
                FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            c.Children.Add(startupStatus);
            try { UpdateStartupControls(startup, startupStatus, StartupRegistration.Current.Read()); }
            catch (Exception ex)
            {
                startup.IsEnabled = false;
                startupStatus.Text = Strings.Get("StartupStatusUnavailable");
                LogManager.LogError(LogManager.LogCategory.Startup, "Could not read Windows startup registration", ex);
            }
            CreateCheckBox(c, Strings.Get("OptAllowMultipleInstances"), "AllowMultipleInstances", SettingsManager.DisableSingleInstance);

            CreateCheckBox(c, Strings.OptTrayIcon, "EnableTrayIcon", SettingsManager.ShowInTray);

            CreateSectionHeader(c, Strings.SecLanguage, ColorInterface);
            CreateLanguageRow(c);

            CreateSectionHeader(c, Strings.Get("OptionsSounds"), _userAccentColor);
            CheckBox cbSounds = CreateCheckBoxReturn(c, Strings.OptEnableSounds, "EnableSounds", SettingsManager.EnableSounds);
            Grid soundGrid = new Grid { Margin = new Thickness(35, 0, 0, 8) };
            soundGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(185) });
            soundGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });

            TextBlock lblSound = new TextBlock { Text = Strings.LblNotificationSound, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(lblSound, 0);

            ComboBox cbSoundType = new ComboBox { Name = "NotificationSoundComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            cbSoundType.Items.Add(Strings.SndDefault);
            cbSoundType.Items.Add(Strings.SndDoubleDing);
            cbSoundType.Items.Add(Strings.SndSmoothTickle);
            cbSoundType.Items.Add(Strings.SndMessageDing);
            cbSoundType.Items.Add(Strings.SndGentleDing);
            cbSoundType.Items.Add(Strings.SndSoftDing);

            cbSoundType.SelectedIndex = SettingsManager.NotificationSound switch
            {
                NotificationSound.DoubleDing => 1,
                NotificationSound.SmoothTickle => 2,
                NotificationSound.MessageDing => 3,
                NotificationSound.GentleDing => 4,
                NotificationSound.SoftDing => 5,
                _ => 0
            };
            Grid.SetColumn(cbSoundType, 1);
            soundGrid.Children.Add(lblSound);
            soundGrid.Children.Add(cbSoundType);
            c.Children.Add(soundGrid);

            soundGrid.IsEnabled = cbSounds.IsChecked == true;
            cbSounds.Click += (s, e) => soundGrid.IsEnabled = cbSounds.IsChecked == true;

            t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _tabControl.Items.Add(t);
        }

        private static void UpdateStartupControls(CheckBox checkbox, TextBlock? status, StartupRegistration.State state)
        {
            checkbox.Tag = state.RunsThisCopy;
            checkbox.IsChecked = state.RunsThisCopy;
            if (status == null) return;
            status.Visibility = state.OtherCopy == null ? Visibility.Collapsed : Visibility.Visible;
            status.Text = Strings.Get(state.RunsThisCopy ? "StartupAdditionalCopy" : "StartupOtherCopy");
            status.ToolTip = state.OtherCopy?.Target;
        }

        private static void ApplyStartupChange(StartupRegistration registration, CheckBox checkbox, TextBlock? status)
        {
            bool enable = checkbox.IsChecked == true;
            var expected = registration.Read();
            var other = enable && !expected.RunsThisCopy ? expected.OtherCopy : null;
            if (other != null && !MessageBoxesManager.ShowActionConfirmation(
                    Strings.Get("StartupReplacePrompt", other.Target ?? other.Name),
                    Strings.OptStartWithWindows, Strings.Get("StartupUseThisCopy")))
            {
                UpdateStartupControls(checkbox, status, expected);
                return;
            }
            UpdateStartupControls(checkbox, status, registration.Apply(enable, expected, replaceOther: other != null));
        }
        //private static void CreateGeneralTab()
        //{
        //    TabItem t = new TabItem();
        //    StackPanel c = new StackPanel();
        //    CreateSectionHeader(c, Strings.SecLanguage, _userAccentColor);
        //    CreateLanguageRow(c);
        //    c.Children.Add(new TextBlock
        //    {
        //        Text = Strings.NoteLanguageRestart,
        //        FontFamily = new FontFamily("Segoe UI"),
        //        FontSize = 11,
        //        FontStyle = FontStyles.Italic,
        //        Foreground = new SolidColorBrush(Color.FromRgb(120, 120, 120)),
        //        TextWrapping = TextWrapping.Wrap,
        //        Margin = new Thickness(15, 0, 15, 10)
        //    });

        //    CreateSectionHeader(c, Strings.SecStartup, _userAccentColor);
        //    CreateSectionHeader(c, Strings.SecSelections, _userAccentColor);
        //    CreateCheckBox(c, Strings.OptSingleClick, "SingleClickToLaunch", SettingsManager.SingleClickToLaunch);
        //    CreateCheckBox(c, Strings.OptSnapNearFrames, "EnableSnapNearFrames", SettingsManager.IsSnapEnabled);
        //    CreateCheckBox(c, Strings.OptDimensionSnap, "EnableDimensionSnap", SettingsManager.EnableDimensionSnap);
        //    CreateCheckBox(c, Strings.OptTrayIcon, "EnableTrayIcon", SettingsManager.ShowInTray);
        //    CreateCheckBox(c, Strings.OptRecycleBin, "UseRecycleBin", SettingsManager.UseRecycleBin);

        //    // NEW: Context Menu Option
        //    CreateCheckBox(c, Strings.OptNewFrameContextMenu, "EnableContextMenu", SettingsManager.EnableContextMenu);

        //    // --- NEW: Default Portal View Dropdown ---
        //    Grid portalViewGrid = new Grid { Margin = new Thickness(15, 8, 0, 8) };
        //    portalViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) }); // Standardized 205px gap
        //    portalViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

        //    TextBlock lblPortalView = new TextBlock { Text = Strings.LblDefaultPortalView, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        //    Grid.SetColumn(lblPortalView, 0);

        //    ComboBox cbPortalView = new ComboBox { Name = "DefaultPortalViewComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        //    // Content is what the user reads, Tag is what gets written to the
        //    // settings file. Never save the label: it changes with the language.
        //    cbPortalView.Items.Add(new ComboBoxItem { Content = Strings.ViewIcons, Tag = "Icons" });
        //    cbPortalView.Items.Add(new ComboBoxItem { Content = Strings.ViewDetails, Tag = "Details" });
        //    cbPortalView.SelectedIndex = string.Equals(SettingsManager.DefaultPortalView, "Details", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        //    Grid.SetColumn(cbPortalView, 1);

        //    portalViewGrid.Children.Add(lblPortalView);
        //    portalViewGrid.Children.Add(cbPortalView);
        //    c.Children.Add(portalViewGrid);
        //    // -----------------------------------------

        //    // Moved from Style Tab (Choices)
        //    CreateCheckBox(c, Strings.OptPortalWatermark, "EnablePortalWatermark", SettingsManager.ShowBackgroundImageOnPortalFrames);
        //    var n = CreateCheckBoxReturn(c, Strings.OptNoteWatermark, "EnableNoteWatermark", false);
        //    n.IsEnabled = false; n.Foreground = Brushes.Gray;
        //    CreateCheckBox(c, Strings.OptDisableScrollbars, "DisableFrameScrollbars", SettingsManager.DisableFrameScrollbars);


        //    // --- NEW: Notification Sound Dropdown ---
        //    CheckBox cbSounds = CreateCheckBoxReturn(c, Strings.OptEnableSounds, "EnableSounds", SettingsManager.EnableSounds);

        //    Grid soundGrid = new Grid { Margin = new Thickness(35, 0, 0, 8) }; // Indented to show parent/child relationship
        //    // We use 185px here (205px base - 20px extra indent) to keep the ComboBox vertically aligned with the others
        //    soundGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(185) });
        //    soundGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });

        //    TextBlock lblSound = new TextBlock { Text = Strings.LblNotificationSound, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        //    Grid.SetColumn(lblSound, 0);

        //    ComboBox cbSoundType = new ComboBox { Name = "NotificationSoundComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        //    cbSoundType.Items.Add(Strings.SndDefault);
        //    cbSoundType.Items.Add(Strings.SndDoubleDing);
        //    cbSoundType.Items.Add(Strings.SndSmoothTickle);
        //    cbSoundType.Items.Add(Strings.SndMessageDing);
        //    cbSoundType.Items.Add(Strings.SndGentleDing);
        //    cbSoundType.Items.Add(Strings.SndSoftDing);

        //    // Map the current Enum back to the UI index
        //    cbSoundType.SelectedIndex = SettingsManager.NotificationSound switch
        //    {
        //        NotificationSound.DoubleDing => 1,
        //        NotificationSound.SmoothTickle => 2,
        //        NotificationSound.MessageDing => 3,
        //        NotificationSound.GentleDing => 4,
        //        NotificationSound.SoftDing => 5,
        //        _ => 0
        //    };
        //    Grid.SetColumn(cbSoundType, 1);
        //    soundGrid.Children.Add(lblSound);
        //    soundGrid.Children.Add(cbSoundType);
        //    c.Children.Add(soundGrid);

        //    // Live-toggle the combobox based on the checkbox state
        //    soundGrid.IsEnabled = cbSounds.IsChecked == true;
        //    cbSounds.Click += (s, e) => soundGrid.IsEnabled = cbSounds.IsChecked == true;
        //    // ----------------------------------------

        //    //     CreateCheckBox(c, Strings.LblEnableProfileAutomation, "EnableProfileAutomation", SettingsManager.EnableProfileAutomation);
        //    t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        //    _tabControl.Items.Add(t);
        //}

    }
}
