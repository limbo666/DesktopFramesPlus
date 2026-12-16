using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static void CreateEffectsTab(ComboBox surfacePicker)
        {
            var c = new StackPanel();
            CreateSectionHeader(c, Strings.SecIcons, ColorEffects);
            AddLaunchEffectPicker(c);
            Grid hoverGrid = new Grid { Margin = new Thickness(15, 8, 0, 8) };
            hoverGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            hoverGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            var hoverEffect = new ComboBox
            {
                Name = "IconHoverEffectComboBox", Height = 25, FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13, VerticalAlignment = VerticalAlignment.Center, SelectedValuePath = "Tag"
            };
            foreach (var effect in Enum.GetValues<IconHoverEffect>())
                hoverEffect.Items.Add(new ComboBoxItem { Content = Strings.Get("IconHoverEffect" + effect), Tag = effect });
            hoverEffect.SelectedValue = SettingsManager.IconHoverEffect;
            hoverGrid.Children.Add(new Label
            {
                Target = hoverEffect, Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                Content = new TextBlock { Text = Strings.Get("LblIconHoverEffect"), TextWrapping = TextWrapping.Wrap, FontSize = 13 }
            });
            Grid.SetColumn(hoverEffect, 1);
            hoverGrid.Children.Add(hoverEffect);
            c.Children.Add(hoverGrid);

            CreateSectionHeader(c, Strings.Get("OptionsFrameTransitions"), ColorEffects);
            var trayEffect = CreateVisibilityEffectPicker(c, "TrayFrameVisibilityEffect", SettingsManager.TrayFrameVisibilityEffect);
            var idleEffect = CreateVisibilityEffectPicker(c, "IdleFrameVisibilityEffect", SettingsManager.IdleFrameVisibilityEffect);
            var animateStartup = CreateCheckBox(c, Strings.Get("AnimateFramesOnStartup"), "AnimateFramesOnStartup", SettingsManager.AnimateFramesOnStartup);
            var startupStatus = new TextBlock
            {
                Name = "StartupVisibilityEffectStatus", Foreground = Brushes.DimGray, FontSize = 12,
                Margin = new Thickness(15, 0, 15, 8), TextWrapping = TextWrapping.Wrap
            };
            var performanceWarning = new TextBlock
            {
                Name = "VisibilityEffectPerformanceWarning", Foreground = Brushes.SaddleBrown, FontSize = 12,
                Text = Strings.Get("FrameVisibility3DWarning"), Margin = new Thickness(15, 0, 15, 8), TextWrapping = TextWrapping.Wrap
            };
            var rendererNotice = new TextBlock
            {
                Name = "VisibilityEffectRendererNotice", Foreground = Brushes.DimGray, FontSize = 12,
                Margin = new Thickness(15, 0, 15, 8), TextWrapping = TextWrapping.Wrap
            };
            c.Children.Add(startupStatus);
            c.Children.Add(rendererNotice);
            c.Children.Add(performanceWarning);

            void RefreshEffectDetails()
            {
                var tray = trayEffect.SelectedValue is FrameVisibilityEffect selectedTray ? selectedTray : FrameVisibilityEffect.Instant;
                var idle = idleEffect.SelectedValue is FrameVisibilityEffect selectedIdle ? selectedIdle : FrameVisibilityEffect.Instant;
                bool animations = SystemParameters.ClientAreaAnimation;
                bool native = false, wpfFallback = false;
                if (surfacePicker.SelectedValue is SavedGlassPreset preset && preset.Engine != GlassEngine.Wpf)
                {
                    if (!GlassTuning.IsPreviewing && GlassTuning.Engine == preset.Engine &&
                        string.Equals(SettingsManager.FrameSurfacePreset, preset.Key, StringComparison.OrdinalIgnoreCase))
                        (native, wpfFallback) = FrameSurfaceAppearance.MotionBackdrops(preset.Engine);
                    // A newly selected preset or one without initialized frames can still create a native backdrop.
                    native |= !wpfFallback;
                }

                var startupEffect = FrameVisibilityTransition.EffectiveEffect(tray, animations, native);
                var wpfStartupEffect = FrameVisibilityTransition.EffectiveEffect(tray, animations, nativeBackdrop: false);
                bool mixedStartup = wpfFallback && startupEffect != wpfStartupEffect;
                startupStatus.Text = animateStartup.IsChecked != true || startupEffect == FrameVisibilityEffect.Instant
                    ? Strings.Get("FrameVisibilityStartupOff")
                    : mixedStartup
                        ? Strings.Get("FrameVisibilityStartupMixed", Strings.Get("FrameVisibility" + wpfStartupEffect))
                        : Strings.Get("FrameVisibilityStartupUsing", Strings.Get("FrameVisibility" + startupEffect));

                var nativeTray = FrameVisibilityTransition.EffectiveEffect(tray, animations, nativeBackdrop: true);
                var nativeIdle = FrameVisibilityTransition.EffectiveEffect(idle, animations, nativeBackdrop: true);
                bool fadesMotion = animations && (nativeTray != tray && nativeTray == FrameVisibilityEffect.Fade ||
                    nativeIdle != idle && nativeIdle == FrameVisibilityEffect.Fade);
                bool usesSnapshot = native && (FrameVisibilityTransition.Is3DEffect(nativeTray) ||
                    FrameVisibilityTransition.Is3DEffect(nativeIdle));
                string notice = fadesMotion && (native || wpfFallback)
                    ? Strings.Get(native
                        ? wpfFallback ? "FrameVisibilityCompositionMixed" : "FrameVisibilityCompositionFade"
                        : "FrameVisibilityCompositionFallback")
                    : "";
                if (usesSnapshot)
                    notice += (notice.Length == 0 ? "" : Environment.NewLine) + Strings.Get("FrameVisibilityCompositionSnapshot");
                rendererNotice.Text = notice;
                rendererNotice.Visibility = notice.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                performanceWarning.Visibility = FrameVisibilityTransition.Is3DEffect(tray) || FrameVisibilityTransition.Is3DEffect(idle)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
            trayEffect.SelectionChanged += (_, _) => RefreshEffectDetails();
            idleEffect.SelectionChanged += (_, _) => RefreshEffectDetails();
            animateStartup.Checked += (_, _) => RefreshEffectDetails();
            animateStartup.Unchecked += (_, _) => RefreshEffectDetails();
            surfacePicker.SelectionChanged += (_, _) => RefreshEffectDetails();
            if (_optionsWindow is { } owner)
            {
                FrameSurfaceAppearance.EngineChanged += RefreshEffectDetails;
                owner.Activated += (_, _) => RefreshEffectDetails();
                owner.Closed += (_, _) => FrameSurfaceAppearance.EngineChanged -= RefreshEffectDetails;
            }
            RefreshEffectDetails();

            AddOptionsPage(c);
        }

        private static void AddLaunchEffectPicker(StackPanel p)
        {
            Grid gEffect = new Grid { Margin = new Thickness(15, 5, 0, 10) };
            gEffect.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) }); // Standardized 205px gap
            gEffect.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

            TextBlock lblEffect = new TextBlock { Text = Strings.LblEffect, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 10, 0) };
            ComboBox cbEffect = new ComboBox { Name = "LaunchEffectComboBox", Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Height = 25, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            // Same order as the LaunchEffect enum
            foreach (string e in new[] { Strings.FxZoom, Strings.FxBounce, Strings.FxFadeOut, Strings.FxSlideUp, Strings.FxRotate, Strings.FxAgitate, Strings.FxGrowAndFly, Strings.FxPulse, Strings.FxElastic, Strings.FxFlip3D, Strings.FxSpiral, Strings.FxShockwave, Strings.FxMatrix, Strings.FxSupernova, Strings.FxTeleport }) cbEffect.Items.Add(e);
            cbEffect.SelectedIndex = (int)SettingsManager.LaunchEffect;

            Grid.SetColumn(lblEffect, 0); gEffect.Children.Add(lblEffect);
            Grid.SetColumn(cbEffect, 1); gEffect.Children.Add(cbEffect);
            p.Children.Add(gEffect);
        }

        private static ComboBox CreateVisibilityEffectPicker(Panel parent, string name, FrameVisibilityEffect selected)
        {
            var row = new Grid { Margin = new Thickness(15, 5, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var picker = new ComboBox
            {
                Name = name, Width = 240, Height = 25, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center, SelectedValuePath = "Tag"
            };
            foreach (var effect in FrameVisibilityTransition.SelectableEffects)
                picker.Items.Add(new ComboBoxItem { Content = Strings.Get("FrameVisibility" + effect), Tag = effect });
            picker.SelectedValue = selected;
            row.Children.Add(new Label
            {
                Target = picker, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 0, 8, 0),
                Content = new TextBlock { Text = Strings.Get(name), TextWrapping = TextWrapping.Wrap }
            });
            Grid.SetColumn(picker, 1);
            row.Children.Add(picker);
            parent.Children.Add(row);
            return picker;
        }
    }
}
