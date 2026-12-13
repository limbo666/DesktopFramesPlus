using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Localization;
using Newtonsoft.Json;

namespace Desktop_Frames;

/// <summary>Session-only controls for comparing and reporting glass material parameters.</summary>
internal sealed class GlassTuningWindow : Window
{
    private static GlassTuningWindow? open;
    private readonly Dictionary<FrameSurfaceStyle, GlassParameters> looks = new()
    {
        [FrameSurfaceStyle.Frosted] = GlassParameters.Frosted,
        [FrameSurfaceStyle.Crystal] = GlassParameters.Crystal
    };
    private readonly ComboBox styles = new() { Height = 27, SelectedValuePath = "Tag" };
    private readonly ComboBox presets = new() { Height = 27, SelectedValuePath = "Tag" };
    private readonly ComboBox tints = new() { Height = 27, SelectedValuePath = "Tag" };
    private readonly ComboBox engines = new() { Height = 27, SelectedValuePath = "Tag" };
    private readonly ComboBox savedPresets = new() { Height = 27, SelectedValuePath = "Tag" };
    private readonly TextBox presetName = new() { MinHeight = 26, MaxLength = 64 };
    private readonly Dictionary<FrameSurfaceStyle, GlassPreset> referencePresets = new();
    private readonly Dictionary<FrameSurfaceStyle, string?> tintChoices = new();
    private readonly Dictionary<FrameSurfaceStyle, int> tintLevels = new();
    private SavedGlassPreset? activeSavedPreset;
    private readonly StackPanel options = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    private readonly TextBlock feedback = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(55) };
    private bool syncingChoices;
    private FrameSurfaceStyle SelectedMaterial => (FrameSurfaceStyle)(styles.SelectedValue ?? FrameSurfaceStyle.Classic);
    private GlassEngine SelectedEngine => (GlassEngine)(engines.SelectedValue ?? GlassEngine.Wpf);

    internal static void Open(FrameSurfaceStyle current, SavedGlassPreset? preset)
    {
        GlassCreatorWindow.CloseOpen();
        if (open == null)
        {
            // The modeless tuner stays open when the Options dialog closes.
            open = new GlassTuningWindow(current, preset);
            open.Show();
        }
        open.Activate();
    }

    internal static void CloseOpen() => open?.Close();
    internal static void StopPendingPreview() => open?.refresh.Stop();

    private GlassTuningWindow(FrameSurfaceStyle current, SavedGlassPreset? startingPreset)
    {
        Title = Strings.Get("GlassTuneTitle");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Width = 465;
        MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 24);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Max(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Right - Width - 16);
        Top = SystemParameters.WorkArea.Top + 16;
        Topmost = true;
        Background = Brushes.White;
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
        footer.Children.Add(buttons);
        buttons.Children.Add(MakeButton("GlassTuneCopy", Color.FromRgb(76, 48, 123), Copy));
        buttons.Children.Add(MakeButton("GlassTuneSaveFeedback", Color.FromRgb(76, 48, 123), SaveFeedback));
        buttons.Children.Add(MakeButton("BtnReset", Color.FromRgb(95, 101, 109), Reset));
        buttons.Children.Add(MakeButton("DlgClose", Color.FromRgb(95, 101, 109), Close));
        footer.Children.Add(feedback);

        var body = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        AddChoice(body, "LblFrameSurface", styles);
        foreach (var style in Enum.GetValues<FrameSurfaceStyle>())
            styles.Items.Add(new ComboBoxItem { Content = Strings.Get("OptFrameSurface" + style), Tag = style });
        AddChoice(body, "GlassEngineLabel", engines);
        foreach (GlassEngine engine in Enum.GetValues<GlassEngine>())
            engines.Items.Add(new ComboBoxItem { Content = Strings.Get("GlassEngine" + engine), Tag = engine });
        engines.SelectedValue = GlassEngine.Wpf;
        AddChoice(body, "GlassTunePreset", presets);
        presets.Items.Add(new ComboBoxItem { Content = Strings.Get("GlassTuneCustom") });
        foreach (var preset in GlassPresets.ForComparison())
            presets.Items.Add(new ComboBoxItem { Content = Strings.Get("GlassPreset" + preset.Id), Tag = preset });
        AddChoice(body, "GlassTunePreviewTint", tints);
        tints.Items.Add(new ComboBoxItem { Content = Strings.Get("GlassTuneUseFrame"), Tag = "Frame" });
        foreach (string color in new[] { "White", "Gray", "Black", "Blue", "Teal", "Beige", "Bismark",
            "Purple", "Orange", "Red", "Green", "Fuchsia", "Yellow" })
            tints.Items.Add(new ComboBoxItem { Content = Strings.Get("Color" + color), Tag = color });
        AddPresetLibrary(body);
        body.Children.Add(new TextBlock
        {
            Text = Strings.Get("GlassTuneHelp"), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray,
            Margin = new Thickness(0, 8, 0, 8)
        });
        body.Children.Add(options);
        body.Children.Add(status);

        refresh.Tick += (_, _) =>
        {
            refresh.Stop();
            ApplyPreview();
        };
        GlassWallpaperBackdrop.Changed += UpdateStatus;
        FrameSurfaceAppearance.EngineChanged += UpdateStatus;
        engines.SelectionChanged += (_, _) =>
        {
            if (syncingChoices) return;
            SyncChoices();
            ApplyPreview();
        };
        styles.SelectionChanged += (_, _) =>
        {
            if (syncingChoices) return;
            SyncChoices();
            RebuildControls();
            ApplyPreview();
        };
        presets.SelectionChanged += (_, _) =>
        {
            if (syncingChoices) return;
            if (presets.SelectedValue is not GlassPreset preset)
            {
                referencePresets.Remove(SelectedMaterial);
                return;
            }
            looks[preset.Style] = preset.Values;
            tintChoices[preset.Style] = preset.Tint;
            tintLevels.Remove(preset.Style);
            referencePresets[preset.Style] = preset;
            syncingChoices = true;
            styles.SelectedValue = preset.Style;
            syncingChoices = false;
            SyncChoices();
            RebuildControls();
            ApplyPreview();
        };
        tints.SelectionChanged += (_, _) =>
        {
            if (syncingChoices || SelectedMaterial == FrameSurfaceStyle.Classic) return;
            tintChoices[SelectedMaterial] = tints.SelectedValue is string name && name != "Frame" ? name : null;
            SyncChoices();
            ApplyPreview();
        };
        tintChoices[FrameSurfaceStyle.Crystal] = GlassTuning.CrystalTint;
        tintLevels[FrameSurfaceStyle.Crystal] = GlassTuning.CrystalTintLevel;
        if (startingPreset != null)
            ApplySaved(startingPreset);
        else
            styles.SelectedValue = current == FrameSurfaceStyle.Classic ? FrameSurfaceStyle.Crystal : current;
        Closed += (_, _) =>
        {
            refresh.Stop();
            GlassWallpaperBackdrop.Changed -= UpdateStatus;
            FrameSurfaceAppearance.EngineChanged -= UpdateStatus;
            open = null;
            if (!Dispatcher.HasShutdownStarted) GlassTuning.End();
        };
    }

    private static void AddChoice(Panel parent, string key, Control picker)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(157) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new Label
        {
            Content = Strings.Get(key), Target = picker, Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(picker, 1);
        row.Children.Add(picker);
        parent.Children.Add(row);
    }

    private void AddPresetLibrary(Panel parent)
    {
        AddChoice(parent, "GlassTuneMyPresets", savedPresets);
        var management = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
        AddChoice(management, "GlassTunePresetName", presetName);
        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("GlassTuneSavePreset", Color.FromRgb(76, 48, 123), SavePreset));
        actions.Children.Add(MakeButton("GlassTuneImportPreset", Color.FromRgb(95, 101, 109), ImportPreset));
        actions.Children.Add(MakeButton("GlassTuneExportPreset", Color.FromRgb(95, 101, 109), ExportPreset));
        management.Children.Add(actions);
        parent.Children.Add(new Expander
        {
            Header = Strings.Get("GlassTuneManagePresets"), Content = management, Margin = new Thickness(0, 2, 0, 0)
        });
        ReloadSaved();
        savedPresets.SelectionChanged += (_, _) =>
        {
            if (syncingChoices) return;
            if (savedPresets.SelectedValue is SavedGlassPreset preset) ApplySaved(preset);
            else activeSavedPreset = null;
        };
    }

    private void ReloadSaved()
    {
        syncingChoices = true;
        savedPresets.Items.Clear();
        savedPresets.Items.Add(new ComboBoxItem { Content = Strings.Get("GlassTuneCustom") });
        savedPresets.SelectedIndex = 0;
        try
        {
            foreach (var preset in GlassPresetStore.Load().OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
                savedPresets.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset });
        }
        catch (Exception ex) when (IsPresetError(ex))
        {
            feedback.Text = Strings.Get("GlassTunePresetError", ex.Message);
        }
        finally { syncingChoices = false; }
    }

    private void ApplySaved(SavedGlassPreset preset)
    {
        activeSavedPreset = preset;
        referencePresets.Remove(preset.Style);
        looks[preset.Style] = preset.Values;
        tintChoices[preset.Style] = preset.Tint;
        tintLevels[preset.Style] = preset.TintLevel;
        presetName.Text = preset.Name;
        syncingChoices = true;
        styles.SelectedValue = preset.Style;
        engines.SelectedValue = preset.Engine;
        syncingChoices = false;
        SyncChoices();
        RebuildControls();
        ApplyPreview();
    }

    private SavedGlassPreset CapturePreset(string name, bool useDefaultName = false)
    {
        var style = SelectedMaterial;
        if (!looks.TryGetValue(style, out var values))
            throw new InvalidDataException(Strings.Get("GlassTunePresetChooseGlass"));

        string? tint = tintChoices.GetValueOrDefault(style);
        if (tint == null)
        {
            if (SettingsManager.EnableChameleonMode)
            {
                var color = WallpaperColorManager.CurrentWallpaperColor;
                tint = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            }
            else
            {
                string theme = SettingsManager.SelectedColor;
                tint = string.IsNullOrEmpty(theme) || GlassTuning.ParseTint(theme).A == 0 ? "Gray" : theme;
            }
        }
        name = name.Trim();
        if (useDefaultName && name.Length == 0)
            name = Strings.Get("OptFrameSurface" + style);
        return new SavedGlassPreset(name, style, SelectedEngine, tint,
            tintLevels.GetValueOrDefault(style, SettingsManager.TintValue), values);
    }

    private void SavePreset()
    {
        try
        {
            var saved = GlassPresetStore.Add(CapturePreset(presetName.Text), renameDuplicates: false);
            ReloadSaved();
            ApplySaved(saved);
            feedback.Text = Strings.Get("GlassTunePresetSaved", saved.Name);
        }
        catch (Exception ex) when (IsPresetError(ex))
        {
            feedback.Text = Strings.Get("GlassTunePresetError", ex.Message);
        }
    }

    private void ImportPreset()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Get("GlassTuneImportPreset"), Filter = "JSON (*.json)|*.json", CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var imported = GlassPresetStore.Import(dialog.FileName);
            ReloadSaved();
            ApplySaved(imported);
            feedback.Text = Strings.Get("GlassTunePresetSaved", imported.Name);
        }
        catch (Exception ex) when (IsPresetError(ex))
        {
            feedback.Text = Strings.Get("GlassTunePresetError", ex.Message);
        }
    }

    private void ExportPreset()
    {
        try
        {
            var preset = CapturePreset(presetName.Text, useDefaultName: true);
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = Strings.Get("GlassTuneExportPreset"), Filter = "JSON (*.json)|*.json",
                FileName = "DesktopFrames-Glass-Preset.json", DefaultExt = ".json", AddExtension = true
            };
            if (dialog.ShowDialog(this) != true) return;

            GlassPresetStore.Export(dialog.FileName, preset);
            feedback.Text = Strings.Get("GlassTunePresetExported") + Environment.NewLine + dialog.FileName;
        }
        catch (Exception ex) when (IsPresetError(ex))
        {
            feedback.Text = Strings.Get("GlassTunePresetError", ex.Message);
        }
    }

    private static bool IsPresetError(Exception ex) =>
        AppOptionsStore.IsStorageError(ex) || ex is ArgumentException or OverflowException;

    private bool Matches(GlassPreset preset) =>
        looks[preset.Style] == preset.Values && tintChoices.GetValueOrDefault(preset.Style) == preset.Tint &&
        tintLevels.GetValueOrDefault(preset.Style, SettingsManager.TintValue) == SettingsManager.TintValue;

    private void SyncChoices()
    {
        syncingChoices = true;
        var style = SelectedMaterial;
        if (referencePresets.TryGetValue(style, out var preset) && Matches(preset))
            presets.SelectedValue = preset;
        else
            presets.SelectedIndex = 0;
        tints.IsEnabled = style != FrameSurfaceStyle.Classic;
        engines.IsEnabled = style != FrameSurfaceStyle.Classic;
        string tint = tintChoices.GetValueOrDefault(style) ?? "Frame";
        if (!tints.Items.OfType<ComboBoxItem>().Any(item => Equals(item.Tag, tint)))
            tints.Items.Add(new ComboBoxItem { Content = tint, Tag = tint });
        tints.SelectedValue = tint;
        if (SavedMatches(style, tint)) savedPresets.SelectedValue = activeSavedPreset;
        else savedPresets.SelectedIndex = 0;
        syncingChoices = false;
    }

    private bool SavedMatches(FrameSurfaceStyle style, string tint) =>
        activeSavedPreset is { } saved && saved.Style == style && saved.Engine == SelectedEngine &&
        saved.Values == looks[style] && saved.Tint == tint &&
        saved.TintLevel == tintLevels.GetValueOrDefault(style, SettingsManager.TintValue);

    private void RebuildControls()
    {
        options.Children.Clear();
        if (!looks.TryGetValue(SelectedMaterial, out var look)) return;
        AddSlider("GlassTuneBlur", look.Blur, (p, v) => p with { Blur = v });
        AddSlider("GlassTuneWallpaper", look.Wallpaper, (p, v) => p with { Wallpaper = v });
        AddSlider("GlassTuneDim", look.Dim, (p, v) => p with { Dim = v });
        AddSlider("GlassTuneBody", look.BodyTint, (p, v) => p with { BodyTint = v });
        AddSlider("GlassTuneColor", look.ColorInfluence, (p, v) => p with { ColorInfluence = v });
        AddSlider("GlassTuneRim", look.Rim, (p, v) => p with { Rim = v }, !look.HideBorder);
        AddSlider("GlassTuneReflection", look.Reflection, (p, v) => p with { Reflection = v });
        AddSlider("GlassTuneHeader", look.HeaderShade, (p, v) => p with { HeaderShade = v });
        AddSlider("GlassTuneNotes", look.NoteShade, (p, v) => p with { NoteShade = v });
        AddSlider("GlassTuneGrain", look.Grain, (p, v) => p with { Grain = v });
        AddControlSlider("GlassTuneFrameTintLevel", tintLevels.GetValueOrDefault(SelectedMaterial, SettingsManager.TintValue),
            100, "%", value => tintLevels[SelectedMaterial] = value);
        AddControlSlider("GlassTuneCornerRadius", look.CornerRadius, 32, "",
            value => looks[SelectedMaterial] = looks[SelectedMaterial] with { CornerRadius = value });
        AddSlider("GlassTuneShadow", look.Shadow, (p, v) => p with { Shadow = v });
        AddSlider("GlassTuneEdgeGlow", look.EdgeGlow, (p, v) => p with { EdgeGlow = v });
        var hideBorder = new CheckBox
        {
            Content = Strings.Get("GlassTuneHideBorder"), IsChecked = look.HideBorder, Margin = new Thickness(0, 4, 0, 8)
        };
        hideBorder.Click += (_, _) =>
        {
            looks[SelectedMaterial] = looks[SelectedMaterial] with { HideBorder = hideBorder.IsChecked == true };
            SyncChoices();
            RebuildControls();
            ApplyPreview();
        };
        options.Children.Add(hideBorder);
    }

    private void AddSlider(string key, int initial, Func<GlassParameters, int, GlassParameters> update,
        bool enabled = true) => AddControlSlider(key, initial, 100, "%",
        value => looks[SelectedMaterial] = update(looks[SelectedMaterial], value), enabled);

    private void AddControlSlider(string key, int initial, int maximum, string unit, Action<int> update, bool enabled = true)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3), MinHeight = 24 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(157) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(39) });
        var slider = new Slider
        {
            Minimum = 0, Maximum = maximum, Value = initial, TickFrequency = 1, IsSnapToTickEnabled = true, IsEnabled = enabled,
            SmallChange = 1, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock { Text = Strings.Get(key), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLabeledBy(slider, label);
        var value = new TextBlock { Text = $"{initial}{unit}", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, change) =>
        {
            int amount = (int)change.NewValue;
            value.Text = $"{amount}{unit}";
            update(amount);
            SyncChoices();
            feedback.Text = "";
            if (!refresh.IsEnabled) refresh.Start();
        };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(label);
        row.Children.Add(slider);
        row.Children.Add(value);
        options.Children.Add(row);
    }

    private void ApplyPreview()
    {
        var style = SelectedMaterial;
        GlassTuning.Preview(style, looks[FrameSurfaceStyle.Frosted], looks[FrameSurfaceStyle.Crystal],
            tintChoices.GetValueOrDefault(style), SelectedEngine,
            tintLevels.TryGetValue(style, out int level) ? level : null);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (SelectedMaterial == FrameSurfaceStyle.Classic)
        {
            status.Text = "";
            return;
        }
        if (SelectedEngine == GlassEngine.Wpf)
        {
            status.Text = WallpaperStatus();
            return;
        }

        var (native, fallback, _) = FrameSurfaceAppearance.EngineStatus();
        status.Text = native == 0 && fallback == 0 ? Strings.Get("GlassEnginePending")
            : Strings.Get("GlassEngineStatus", native, fallback);
        status.Text += Environment.NewLine + Strings.Get(SelectedEngine == GlassEngine.CompositionHybrid
            ? "GlassEngineHybridHelp" : "GlassEngineBlurHelp");
        if (fallback > 0) status.Text += Environment.NewLine + WallpaperStatus();
    }

    private static string WallpaperStatus() => Strings.Get(GlassWallpaperBackdrop.Get() != null ? "GlassTuneWallpaperReady"
        : GlassWallpaperBackdrop.IsLoading ? "GlassTuneWallpaperLoading" : "GlassTuneWallpaperFallback");

    private void Reset()
    {
        if (SelectedMaterial == FrameSurfaceStyle.Classic) return;
        looks[SelectedMaterial] = GlassParameters.Defaults(SelectedMaterial);
        if (SelectedMaterial == FrameSurfaceStyle.Crystal)
        {
            tintChoices[SelectedMaterial] = GlassTuning.CrystalTint;
            tintLevels[SelectedMaterial] = GlassTuning.CrystalTintLevel;
        }
        else
        {
            tintChoices.Remove(SelectedMaterial);
            tintLevels.Remove(SelectedMaterial);
        }
        activeSavedPreset = null;
        referencePresets.Remove(SelectedMaterial);
        SyncChoices();
        RebuildControls();
        ApplyPreview();
    }

    private object PresetReport(FrameSurfaceStyle style)
    {
        var preset = referencePresets.GetValueOrDefault(style);
        return new
        {
            Preset = preset?.Id,
            Modified = preset != null && !Matches(preset),
            PreviewTint = tintChoices.GetValueOrDefault(style) ?? "Frame",
            PreviewTintLevel = tintLevels.GetValueOrDefault(style, SettingsManager.TintValue)
        };
    }

    private string BuildReport()
    {
        var (native, fallback, details) = FrameSurfaceAppearance.EngineStatus();
        return JsonConvert.SerializeObject(new
        {
            ApplicationVersion = typeof(GlassTuningWindow).Assembly.GetName().Version?.ToString(),
            Renderer = SelectedEngine switch
            {
                GlassEngine.Wpf => "WPF wallpaper glass",
                GlassEngine.CompositionHybrid => "Windows.UI.Composition and WPF wallpaper",
                _ => "Windows.UI.Composition"
            },
            Engine = SelectedEngine.ToString(),
            NativeFrames = native,
            FallbackFrames = fallback,
            FallbackDetails = details,
            Preview = SelectedMaterial.ToString(),
            WallpaperAvailable = GlassWallpaperBackdrop.HasImage,
            Color = SettingsManager.SelectedColor,
            Chameleon = SettingsManager.EnableChameleonMode,
            ChameleonColor = SettingsManager.EnableChameleonMode ? WallpaperColorManager.CurrentWallpaperColor.ToString() : null,
            Tint = SettingsManager.TintValue,
            PreviewTintLevel = GlassTuning.TintLevel,
            SavedPreset = savedPresets.SelectedValue as SavedGlassPreset,
            Frosted = looks[FrameSurfaceStyle.Frosted],
            Crystal = looks[FrameSurfaceStyle.Crystal],
            FrostedSource = PresetReport(FrameSurfaceStyle.Frosted),
            CrystalSource = PresetReport(FrameSurfaceStyle.Crystal)
        }, Formatting.Indented);
    }

    private void Copy()
    {
        try
        {
            Clipboard.SetText(BuildReport());
            feedback.Text = Strings.Get("GlassTuneCopied");
        }
        catch (ExternalException)
        {
            feedback.Text = Strings.Get("GlassTuneCopyFailed");
        }
    }

    private void SaveFeedback()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Strings.Get("GlassTuneSaveFeedback"), Filter = "JSON (*.json)|*.json",
            FileName = "DesktopFrames-Glass-" +
                (referencePresets.GetValueOrDefault(SelectedMaterial)?.Id ?? SelectedMaterial.ToString()) + ".json",
            DefaultExt = ".json",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            WriteFeedback(dialog.FileName);
            feedback.Text = Strings.Get("GlassTuneSaved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            feedback.Text = Strings.Get("GlassTuneSaveFailed");
        }
    }

    private void WriteFeedback(string path) => File.WriteAllText(path, BuildReport());

    private static Button MakeButton(string key, Color color, Action action)
    {
        var button = new Button
        {
            Content = Strings.Get(key), Background = new SolidColorBrush(color), Foreground = Brushes.White,
            BorderThickness = new Thickness(0), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4),
            MinHeight = 29
        };
        button.Click += (_, _) => action();
        return button;
    }
}
