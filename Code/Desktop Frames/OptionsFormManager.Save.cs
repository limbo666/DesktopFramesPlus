using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static string _editProfile = "";
        private static string _editOptionsPath = "";
        private static string? _languageAtOpen;
        private static object? _restartOptionsAtOpen;
        private static bool _savingOptions;
        private static TextBlock _optionsStatus = null!;
        private static readonly HashSet<string> _failedOptionEffects = new();

        private static void BeginOptionsEdit()
        {
            _editProfile = ProfileManager.CurrentProfileName;
            _editOptionsPath = SettingsManager.ActiveOptionsPath;
            _languageAtOpen = SettingsManager.Language;
            _languageChanged = false;
            _restartOptionsAtOpen = RestartOptions();
            _failedOptionEffects.Clear();
        }

        private static object RestartOptions() => (SettingsManager.DisableSingleInstance,
            SettingsManager.EnableProfileHotkeys, SettingsManager.EnableFocusFrameHotkey, SettingsManager.EnableSpotSearchHotkey,
            SettingsManager.ProfileSwitchModifier, SettingsManager.ProfilePrevModifier, SettingsManager.ProfilePrevKey,
            SettingsManager.ProfileNextModifier, SettingsManager.ProfileNextKey, SettingsManager.FocusFrameModifier,
            SettingsManager.FocusFrameKey, SettingsManager.SpotSearchModifier, SettingsManager.SpotSearchKey);

        private static void SaveOptions(bool closeAfterSave)
        {
            if (_savingOptions) return;
            if (!string.Equals(_editProfile, ProfileManager.CurrentProfileName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(_editOptionsPath, SettingsManager.ActiveOptionsPath, StringComparison.OrdinalIgnoreCase))
            {
                _optionsStatus.Text = Strings.Get("OptionsProfileChanged");
                return;
            }

            _savingOptions = true;
            try
            {
                if (!TryApplyOptions()) return;
                if (closeAfterSave)
                {
                    _languageChanged = !string.Equals(_languageAtOpen, SettingsManager.Language, StringComparison.OrdinalIgnoreCase);
                    if (!_languageChanged && !Equals(_restartOptionsAtOpen, RestartOptions()))
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("OptionsAppliedRestart"), Strings.DlgRestartRequired);
                    _optionsWindow.Close();
                }
            }
            finally { _savingOptions = false; }
        }

        private static IEnumerable<FrameworkElement> WalkOptionControls(Panel panel)
        {
            foreach (var child in panel.Children.OfType<FrameworkElement>())
            {
                yield return child;
                if (child is Panel nested)
                {
                    foreach (var control in WalkOptionControls(nested))
                        yield return control;
                }
            }
        }

        /// <summary>
        /// Saves the Options selections before applying Windows integrations and frame updates.
        /// A failed save restores the previous settings and leaves the form open for retry.
        /// </summary>
        private static bool TryApplyOptions()
        {
            var previousSettings = typeof(SettingsManager).GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(property => property.GetMethod?.IsPublic == true && property.SetMethod?.IsPublic == true)
                .ToDictionary(property => property.Name, property => (Property: property, Value: property.GetValue(null)));
            bool Changed(params string[] names) => names.Any(name =>
                previousSettings.TryGetValue(name, out var previous) && !Equals(previous.Value, previous.Property.GetValue(null)));
            CheckBox? startupCheckbox = null;
            TextBlock? startupStatus = null;

            // Read the controls into the settings model while the dispatcher is in this handler.
            try
            {
                // Resolve settings by control name so moving a row to another page does not change how it saves.
                var all = _tabControl.Items.OfType<TabItem>()
                    .SelectMany(page => WalkOptionControls((Panel)((ScrollViewer)page.Content).Content)).ToArray();
                var named = all.Where(control => control.Name.Length != 0).ToDictionary(control => control.Name);
                T? Get<T>(string name) where T : FrameworkElement => named.GetValueOrDefault(name) as T;
                bool Checked(string name) => Required<CheckBox>(name).IsChecked == true;
                int SliderValue(string name) => (int)Required<Slider>(name).Value;
                T Required<T>(string name) where T : FrameworkElement =>
                    Get<T>(name) ?? throw new InvalidOperationException($"Options control '{name}' is missing.");
                ComboBox? Combo(string name) => Get<ComboBox>(name);
                T? SelectedTag<T>(string name) where T : struct =>
                    (Combo(name)?.SelectedItem as ComboBoxItem)?.Tag is T value ? value : null;

                startupCheckbox = Get<CheckBox>("StartWithWindows");
                startupStatus = Get<TextBlock>("StartupRegistrationStatus");
                SettingsManager.DisableSingleInstance = Checked("AllowMultipleInstances");
                SettingsManager.ShowInTray = Checked("EnableTrayIcon");
                SettingsManager.EnableSounds = Checked("EnableSounds");
                SettingsManager.NotificationSound = Combo("NotificationSoundComboBox")?.SelectedIndex switch
                {
                    1 => NotificationSound.DoubleDing,
                    2 => NotificationSound.SmoothTickle,
                    3 => NotificationSound.MessageDing,
                    4 => NotificationSound.GentleDing,
                    5 => NotificationSound.SoftDing,
                    _ => NotificationSound.DefaultSound
                };
                if ((_languageCombo?.SelectedItem as ComboBoxItem)?.Tag is string languageTag)
                    SettingsManager.Language = languageTag;

                SettingsManager.EnableContextMenu = Checked("EnableContextMenu");
                SettingsManager.EnableDesktopFrameDrawing = Checked("EnableDesktopFrameDrawing");
                SettingsManager.HideDesktopElementsOnStart = Checked("HideDesktopElementsOnStart");
                SettingsManager.HideDesktopElementsOnAllFramesHide = Checked("HideDesktopElementsOnAllFramesHide");
                SettingsManager.IsSnapEnabled = Checked("EnableSnapNearFrames");
                SettingsManager.EnableDimensionSnap = Checked("EnableDimensionSnap");
                SettingsManager.ScreenEdgeGap = SliderValue("ScreenEdgeGap");
                SettingsManager.FrameSnapGap = SliderValue("FrameSnapGap");

                SettingsManager.EnableChameleonMode = Checked("EnableChameleon");
                SettingsManager.TintValue = SliderValue("TintSlider");
                SettingsManager.MenuTintValue = SliderValue("MenuTintSlider");
                if ((Combo("ColorComboBox")?.SelectedItem as ComboBoxItem)?.Tag is string color)
                    SettingsManager.SelectedColor = color;
                switch (Combo("FrameSurfaceComboBox")?.SelectedValue)
                {
                    case SavedGlassPreset preset:
                        SettingsManager.FrameSurfacePreset = preset.Key;
                        SettingsManager.FrameSurface = preset.Style;
                        break;
                    case FrameSurfaceStyle style:
                        SettingsManager.FrameSurfacePreset = null;
                        SettingsManager.FrameSurface = style;
                        break;
                }
                SettingsManager.ApplyTintToIcons = Checked("ApplyTintToIcons");
                foreach (var icon in all.OfType<RadioButton>().Where(button => button.IsChecked == true))
                {
                    if (icon.GroupName == "MenuIconGroup" && icon.Tag is int menu) SettingsManager.MenuIcon = menu;
                    if (icon.GroupName == "LockIconGroup" && icon.Tag is int locked) SettingsManager.LockIcon = locked;
                }
                if ((Combo("DefaultPortalViewComboBox")?.SelectedItem as ComboBoxItem)?.Tag is string portalView)
                    SettingsManager.DefaultPortalView = portalView;
                SettingsManager.ShowBackgroundImageOnPortalFrames = Checked("EnablePortalWatermark");
                SettingsManager.DisableFrameScrollbars = Checked("DisableFrameScrollbars");
                if (SelectedTag<HorizontalAlignment>("DataFrameIconAlignmentComboBox") is { } alignment)
                    SettingsManager.DataFrameIconAlignment = alignment;

                if (Combo("LaunchEffectComboBox") is { SelectedIndex: >= 0 } launch)
                    SettingsManager.LaunchEffect = (LaunchEffectsManager.LaunchEffect)launch.SelectedIndex;
                if (SelectedTag<IconHoverEffect>("IconHoverEffectComboBox") is { } hover)
                    SettingsManager.IconHoverEffect = hover;
                if (SelectedTag<FrameVisibilityEffect>("TrayFrameVisibilityEffect") is { } trayEffect)
                    SettingsManager.TrayFrameVisibilityEffect = trayEffect;
                if (SelectedTag<FrameVisibilityEffect>("IdleFrameVisibilityEffect") is { } idleEffect)
                    SettingsManager.IdleFrameVisibilityEffect = idleEffect;
                SettingsManager.AnimateFramesOnStartup = Checked("AnimateFramesOnStartup");

                SettingsManager.SingleClickToLaunch = Checked("SingleClickToLaunch");
                if (SelectedTag<IconDragModifier>("IconDragModifierComboBox") is { } dragModifier)
                    SettingsManager.IconDragModifier = dragModifier;
                if (SelectedTag<ShortcutDropAction>("ShortcutDropActionComboBox") is { } dropAction)
                    SettingsManager.ShortcutDropAction = dropAction;
                if (SelectedTag<IdleFrameHeaderMode>("IdleFrameHeadersComboBox") is { } headerMode)
                    SettingsManager.IdleFrameHeaders = headerMode;
                SettingsManager.AutoHideFrames = Checked("AutoHideFrames");
                SettingsManager.AutoHideTime = SliderValue("AutoHideTimeSlider");
                SettingsManager.FramesFadeOutFx = Checked("FramesFadeOutFx");
                SettingsManager.FadeOutTime = SliderValue("FadeOutTimeSlider");
                SettingsManager.FadeOutFxTargetAlpha = Required<Slider>("FadeOutAlphaSlider").Value / 100.0;
                SettingsManager.AutoRollTime = SliderValue("AutoRollTimeSlider");

                SettingsManager.EnableAutoOrganize = Checked("EnableAutoOrganize");
                SettingsManager.EnableAutoOrganizeNotifications = Checked("EnableAutoOrganizeNotifications");
                SettingsManager.EnableProfileHotkeys = Checked("EnableProfileHotkeys");
                SettingsManager.EnableFocusFrameHotkey = Checked("EnableFocusFrameHotkey");
                SettingsManager.EnableSpotSearchHotkey = Checked("EnableSpotSearchHotkey");
                if (SelectedTag<DesktopDrawModifier>("DesktopFrameDrawModifierComboBox") is { } drawModifier)
                    SettingsManager.DesktopFrameDrawModifier = drawModifier;

                string ReadModifiers(string prefix) => string.Join(", ",
                    new[] { ("Ctrl", "Control"), ("Alt", "Alt"), ("Shift", "Shift"), ("Win", "Win") }
                        .Where(modifier => Checked(prefix + modifier.Item1)).Select(modifier => modifier.Item2));
                SettingsManager.ProfileSwitchModifier = ReadModifiers("ProfSwitch");
                SettingsManager.ProfilePrevModifier = ReadModifiers("ProfPrev");
                SettingsManager.ProfileNextModifier = ReadModifiers("ProfNext");
                SettingsManager.FocusFrameModifier = ReadModifiers("FocusFrame");
                SettingsManager.SpotSearchModifier = ReadModifiers("SpotSearch");
                SettingsManager.ProfilePrevKey = SelectedTag<int>("ProfPrevKey") ?? 0;
                SettingsManager.ProfileNextKey = SelectedTag<int>("ProfNextKey") ?? 0;
                SettingsManager.FocusFrameKey = SelectedTag<int>("FocusFrameKey") ?? 0;
                SettingsManager.SpotSearchKey = SelectedTag<int>("SpotSearchKey") ?? 0;

                SettingsManager.UseRecycleBin = Checked("UseRecycleBin");
                SettingsManager.EnableAutoBackup = Checked("EnableAutoBackup");
                SettingsManager.IsLogEnabled = Checked("EnableLogging");
                if (Enum.TryParse<LogManager.LogLevel>(Combo("LogLevelComboBox")?.SelectedItem?.ToString(), out var logLevel))
                    SettingsManager.MinLogLevel = logLevel;
                if (Get<Grid>("LogCategoryGrid") is { } logCategories)
                    SettingsManager.EnabledLogCategories = WalkOptionControls(logCategories).OfType<CheckBox>()
                        .Where(box => box.IsChecked == true).Select(box => box.Tag).OfType<LogManager.LogCategory>().ToList();

                SettingsManager.SaveSettingsStrict();
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Settings,
                    $"Saved Options for profile '{ProfileManager.CurrentProfileName}' ({SettingsManager.ActiveOptionsPath}).");
            }
            catch (Exception ex)
            {
                foreach (var (property, value) in previousSettings.Values) property.SetValue(null, value);
                LogManager.LogError(LogManager.LogCategory.Settings,
                    $"Could not save Options for profile '{ProfileManager.CurrentProfileName}' ({SettingsManager.ActiveOptionsPath})", ex);
                _optionsStatus.Text = Strings.DlgSaveError;
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgGenericError", ex.Message), Strings.DlgSaveError);
                return false;
            }

            // Retry failed effects without rewriting settings or repeating successful effects.
            var errors = new List<string>();
            void ApplyEffect(string key, bool changed, Action effect)
            {
                if (!changed && !_failedOptionEffects.Contains(key)) return;
                try
                {
                    effect();
                    _failedOptionEffects.Remove(key);
                }
                catch (Exception ex)
                {
                    _failedOptionEffects.Add(key);
                    errors.Add(ex.Message);
                    LogManager.LogError(LogManager.LogCategory.Settings, $"Options saved, but applying '{key}' failed", ex);
                }
            }

            bool startupEdited = startupCheckbox is { IsEnabled: true, Tag: bool previousStartup } &&
                                 (startupCheckbox.IsChecked == true) != previousStartup;
            ApplyEffect("Startup", startupEdited, () =>
            {
                if (!startupEdited || startupCheckbox == null) return;
                ApplyStartupChange(StartupRegistration.Current, startupCheckbox, startupStatus);
            });
            ApplyEffect("Tray", Changed(nameof(SettingsManager.ShowInTray)), () => TrayManager.Instance?.ApplyTrayVisibility());
            ApplyEffect("ContextMenu", Changed(nameof(SettingsManager.EnableContextMenu)), () =>
                RegistryHelper.ToggleContextMenuStrict(SettingsManager.EnableContextMenu));
            ApplyEffect("DesktopIcons", Changed(nameof(SettingsManager.HideDesktopElementsOnStart)) ||
                Framemanager.AreFramesGloballyHidden && Changed(nameof(SettingsManager.HideDesktopElementsOnAllFramesHide)), () =>
                DesktopIconManager.SetDesktopIconsVisible(!SettingsManager.HideDesktopElementsOnStart &&
                    !(SettingsManager.HideDesktopElementsOnAllFramesHide && Framemanager.AreFramesGloballyHidden)));
            ApplyEffect("AutoHide", Changed(nameof(SettingsManager.AutoHideFrames), nameof(SettingsManager.AutoHideTime)),
                Framemanager.ResetAutoHideTimer);
            ApplyEffect("Organizer", Changed(nameof(SettingsManager.EnableAutoOrganize)), () =>
            {
                TrayManager.Instance?.UpdateAutoOrganizeMenuCheck(SettingsManager.EnableAutoOrganize);
                if (!SettingsManager.EnableAutoOrganize) AutoOrganizeManager.Stop();
                // ShowOptionsFormFromMenu resumes the organizer after the dialog closes.
            });
            ApplyEffect("PortalWatermark", Changed(nameof(SettingsManager.ShowBackgroundImageOnPortalFrames)),
                Framemanager.RefreshPortalWatermarks);
            ApplyEffect("FrameSnapGap", Changed(nameof(SettingsManager.FrameSnapGap)), () => Layouts.LayoutManager.RepositionDockedChildren());

            bool surfaceChanged = Changed(nameof(SettingsManager.FrameSurface), nameof(SettingsManager.FrameSurfacePreset));
            ApplyEffect("GlassSurface", surfaceChanged, GlassTuning.ShowConfiguredAppearance);
            ApplyEffect("FrameVisuals", !surfaceChanged && Changed(nameof(SettingsManager.EnableChameleonMode),
                nameof(SettingsManager.SelectedColor), nameof(SettingsManager.TintValue), nameof(SettingsManager.MenuTintValue),
                nameof(SettingsManager.IdleFrameHeaders), nameof(SettingsManager.MenuIcon), nameof(SettingsManager.LockIcon)),
                Utility.UpdateFrameVisuals);
            ApplyEffect("IdleFade", Changed(nameof(SettingsManager.FramesFadeOutFx), nameof(SettingsManager.FadeOutTime),
                nameof(SettingsManager.FadeOutFxTargetAlpha)), () =>
            {
                foreach (var frame in Application.Current.Windows.OfType<NonActivatingWindow>())
                    frame.RefreshIdleSettings();
            });
            ApplyEffect("AutoRoll", Changed(nameof(SettingsManager.AutoRollTime)), Framemanager.RefreshAutoRollSettings);
            ApplyEffect("IconTint", Changed(nameof(SettingsManager.ApplyTintToIcons), nameof(SettingsManager.TintValue),
                nameof(SettingsManager.SelectedColor), nameof(SettingsManager.EnableChameleonMode)), Framemanager.RefreshAllIconsTint);
            ApplyEffect("IconLayout", Changed(nameof(SettingsManager.DisableFrameScrollbars), nameof(SettingsManager.DataFrameIconAlignment)),
                Framemanager.RefreshScrollbarSettings);
            ApplyEffect("IconHover", Changed(nameof(SettingsManager.IconHoverEffect)), IconHoverAnimation.Reset);

            if (errors.Count != 0)
            {
                _optionsStatus.Text = Strings.Get("OptionsApplyIncomplete");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                    Strings.Get("OptionsApplyIncomplete") + Environment.NewLine + string.Join(Environment.NewLine, errors), Strings.DlgError);
                return false;
            }

            bool restartNeeded = !Equals(_restartOptionsAtOpen, RestartOptions()) ||
                !string.Equals(_languageAtOpen, SettingsManager.Language, StringComparison.OrdinalIgnoreCase);
            _optionsStatus.Text = Strings.Get(restartNeeded ? "OptionsAppliedRestart" : "OptionsApplied");
            return true;
        }

    }
}
