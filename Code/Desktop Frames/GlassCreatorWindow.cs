using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed class GlassCreatorWindow : Window
{
    private static GlassCreatorWindow? open;
    private static readonly string[] Colors = ["White", "Gray", "Black", "Beige", "Blue", "Bismark",
        "Green", "Purple", "Fuchsia", "Yellow", "Orange", "Red"];

    private readonly GlassEngine engine;
    private readonly ComboBox sources = new() { MinHeight = 26, SelectedValuePath = "Tag" };
    private readonly ComboBox tints = new() { MinHeight = 26, SelectedValuePath = "Tag" };
    private readonly Slider blur = CreateSlider(100);
    private readonly Slider strength = CreateSlider(100);
    private readonly Slider bodyTint = CreateSlider(100);
    private readonly Slider shadow = CreateSlider(100);
    private readonly Slider glow = CreateSlider(100);
    private readonly TextBox name = new() { MaxLength = 64, MinHeight = 26, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel adjustments = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    private readonly Button save;
    private readonly Button rename;
    private readonly Button delete;
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private bool loading;
    private SavedGlassPreset? Custom => sources.SelectedValue as SavedGlassPreset;
    private FrameSurfaceStyle StyleChoice => Custom?.Style ?? (FrameSurfaceStyle)(sources.SelectedValue ?? FrameSurfaceStyle.Classic);
    private string PresetName => name.Text.Trim();

    internal static void Open(Window? options, FrameSurfaceStyle style, SavedGlassPreset? preset)
    {
        if (open == null)
        {
            GlassTuningWindow.CloseOpen();
            open = new GlassCreatorWindow(GlassTuning.Engine, style, preset);
            if (options != null)
            {
                open.WindowStartupLocation = WindowStartupLocation.Manual;
                open.Left = options.Left + Math.Max(0, (options.ActualWidth - open.Width) / 2);
                open.Top = options.Top + 22;
            }
            open.Show();
        }
        open.Activate();
    }

    internal static void CloseOpen() => open?.Close();
    internal static void StopPendingPreview() => open?.refresh.Stop();

    private GlassCreatorWindow(GlassEngine engine, FrameSurfaceStyle initialStyle, SavedGlassPreset? preset)
    {
        this.engine = engine;
        Title = Strings.Get("GlassCreatorTitle");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Width = 470;
        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 36);
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = new SolidColorBrush(Color.FromRgb(245, 246, 248));

        Color accent = Utility.GetColorFromName(SettingsManager.SelectedColor);
        if (accent.A == 0) accent = System.Windows.Media.Colors.DimGray;
        var accentBrush = new SolidColorBrush(accent);
        var ink = Utility.IsDarkThemeColor(accent) ? Brushes.White : Brushes.Black;
        var root = new DockPanel();
        Content = new Border { Padding = new Thickness(8), Child = root };

        var heading = new DockPanel { Background = accentBrush, LastChildFill = true };
        var close = MakeButton("DlgClose", Close, accentBrush, ink);
        close.Content = "×";
        close.MinWidth = 34;
        close.Margin = new Thickness(0);
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var title = new TextBlock
        {
            Text = Title, Foreground = ink, FontSize = 15, FontWeight = FontWeights.Bold,
            Padding = new Thickness(15, 11, 0, 11)
        };
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        heading.Children.Add(title);
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);

        var footer = new DockPanel { Margin = new Thickness(10, 8, 8, 0) };
        var done = MakeButton("DlgClose", Close, Brushes.White, Brushes.Black);
        DockPanel.SetDock(done, Dock.Right);
        footer.Children.Add(done);
        status.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var body = new StackPanel { Margin = new Thickness(14) };
        root.Children.Add(new ScrollViewer { Background = Brushes.White, Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        AddRow(body, "LblFrameSurface", sources);
        body.Children.Add(new TextBlock
        {
            Text = Strings.Get("GlassCreatorHelp"), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray,
            Margin = new Thickness(0, 2, 0, 10)
        });
        body.Children.Add(adjustments);
        foreach (string tint in Colors) AddTint(tint);
        AddRow(adjustments, "LblColor", tints);
        AddSlider("GlassCreatorTintStrength", strength);
        AddSlider("GlassCreatorTintCoverage", bodyTint);
        if (engine is GlassEngine.Wpf or GlassEngine.CompositionHybrid) AddSlider("GlassTuneBlur", blur);
        AddSlider("GlassTuneShadow", shadow);
        AddSlider("GlassTuneEdgeGlow", glow);

        body.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 8) });
        AddRow(body, "GlassTunePresetName", name);
        var actions = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        body.Children.Add(actions);
        save = MakeButton("GlassCreatorSaveNew", Save, accentBrush, ink);
        rename = MakeButton("GlassCreatorRename", Rename, Brushes.White, Brushes.Black);
        delete = MakeButton("LayoutDelete", Delete, Brushes.White, Brushes.Black);
        actions.Children.Add(save);
        actions.Children.Add(rename);
        actions.Children.Add(delete);

        sources.SelectionChanged += (_, _) => { if (!loading) LoadSource(); };
        tints.SelectionChanged += (_, _) => QueuePreview();
        name.TextChanged += (_, _) => UpdateButtons();
        refresh.Tick += (_, _) =>
        {
            refresh.Stop();
            ApplyPreview();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || sources.IsDropDownOpen || tints.IsDropDownOpen) return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) =>
        {
            refresh.Stop();
            open = null;
            if (!Dispatcher.HasShutdownStarted) GlassTuning.End();
        };
        ReloadChoices(preset?.Key, preset == null && initialStyle == FrameSurfaceStyle.Classic
            ? FrameSurfaceStyle.Crystal : initialStyle);
    }

    private static Slider CreateSlider(int max) => new()
    {
        Maximum = max, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 5,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Grid AddRow(Panel section, string label, Control target, FrameworkElement? content = null)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(166) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new Label
        {
            Content = new TextBlock { Text = Strings.Get(label), TextWrapping = TextWrapping.Wrap },
            Target = target, Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
        });
        var field = content ?? target;
        Grid.SetColumn(field, 1);
        row.Children.Add(field);
        section.Children.Add(row);
        return row;
    }

    private void AddSlider(string label, Slider slider)
    {
        var value = new TextBlock { Width = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel { MinHeight = 23 };
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(slider);
        AddRow(adjustments, label, slider, row);
        slider.ValueChanged += (_, _) =>
        {
            value.Text = slider.Value.ToString("0", CultureInfo.CurrentCulture);
            QueuePreview();
        };
        value.Text = "0";
    }

    private static Button MakeButton(string resource, Action action, Brush background, Brush foreground)
    {
        string label = Strings.Get(resource);
        var button = new Button
        {
            Content = label, ToolTip = label, Background = background,
            MinWidth = 84, MinHeight = 32, Padding = new Thickness(10, 2, 10, 2),
            Margin = new Thickness(0, 0, 7, 0), Cursor = Cursors.Hand
        };
        var style = new Style(typeof(Button), button.Style);
        style.Setters.Add(new Setter(ForegroundProperty, foreground));
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(ForegroundProperty, SystemColors.GrayTextBrush));
        style.Triggers.Add(disabled);
        button.Style = style;
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }

    private void AddTint(string tint) => tints.Items.Add(new ComboBoxItem
    {
        Content = Colors.Contains(tint) ? Strings.Get("Color" + tint) : tint,
        Tag = tint
    });

    private void ReloadChoices(string? key, FrameSurfaceStyle style)
    {
        loading = true;
        GlassPresetStore.LoadChoices(sources, key, style);
        loading = false;
        LoadSource();
    }

    private void LoadSource()
    {
        loading = true;
        var source = Custom;
        var values = source?.Values ?? GlassParameters.Crystal;
        string tint = source?.Tint ?? GlassTuning.CrystalTint;
        tints.SelectedValue = tint;
        if (tints.SelectedItem == null)
        {
            AddTint(tint);
            tints.SelectedValue = tint;
        }
        strength.Value = source?.TintLevel ?? GlassTuning.CrystalTintLevel;
        blur.Value = values.Blur;
        bodyTint.Value = values.BodyTint;
        shadow.Value = values.Shadow;
        glow.Value = values.EdgeGlow;
        name.Text = source?.Name ?? "";
        adjustments.IsEnabled = StyleChoice != FrameSurfaceStyle.Classic;
        name.IsEnabled = adjustments.IsEnabled;
        status.Text = "";
        loading = false;
        UpdateButtons();
        ApplyPreview();
    }

    private void UpdateButtons()
    {
        bool hasName = PresetName.Length > 0;
        bool renamed = !string.Equals(PresetName, Custom?.Name, StringComparison.Ordinal);
        bool editable = Custom is { } source && !GlassPresetStore.IsBuiltIn(source);
        rename.IsEnabled = editable && hasName && renamed;
        delete.IsEnabled = editable;
        save.IsEnabled = hasName && adjustments.IsEnabled &&
            !string.Equals(PresetName, Custom?.Name, StringComparison.OrdinalIgnoreCase);
    }

    private GlassParameters Material => (Custom?.Values ?? GlassParameters.Crystal) with
    {
        Blur = (int)blur.Value, BodyTint = (int)bodyTint.Value, Shadow = (int)shadow.Value,
        EdgeGlow = (int)glow.Value
    };

    private string Tint => (string?)tints.SelectedValue ?? GlassTuning.CrystalTint;

    private void QueuePreview()
    {
        if (!loading && !refresh.IsEnabled) refresh.Start();
    }

    private void ApplyPreview()
    {
        var style = StyleChoice;
        GlassTuning.Preview(style, style == FrameSurfaceStyle.Frosted ? Material : GlassParameters.Frosted,
            style == FrameSurfaceStyle.Crystal ? Material : GlassParameters.Crystal, Tint, engine, (int)strength.Value);
    }

    private void Save() => RunLibraryAction(() =>
    {
        var saved = GlassPresetStore.Add(new SavedGlassPreset(PresetName, StyleChoice, engine, Tint,
            (int)strength.Value, Material), renameDuplicates: false);
        ReloadChoices(saved.Key, saved.Style);
        status.Text = Strings.Get("GlassTunePresetSaved", saved.Name);
    });

    private void Rename()
    {
        if (Custom is not { } selected || GlassPresetStore.IsBuiltIn(selected)) return;
        RunLibraryAction(() =>
        {
            var renamed = GlassPresetStore.Change(selected, PresetName)!;
            GlassTuning.ReloadConfiguredPreset();
            loading = true;
            GlassPresetStore.LoadChoices(sources, renamed.Key, renamed.Style);
            loading = false;
            name.Text = renamed.Name;
            UpdateButtons();
            status.Text = Strings.Get("GlassCreatorRenamed", renamed.Name);
        });
    }

    private void Delete()
    {
        if (Custom is not { } selected || GlassPresetStore.IsBuiltIn(selected) || !MessageBoxesManager.ShowActionConfirmation(
            Strings.Get("GlassCreatorConfirmDelete", selected.Name), Title, Strings.Get("LayoutDelete"))) return;
        RunLibraryAction(() =>
        {
            GlassPresetStore.Change(selected, null);
            GlassTuning.ReloadConfiguredPreset();
            ReloadChoices(SettingsManager.FrameSurfacePreset, SettingsManager.FrameSurface);
            status.Text = Strings.Get("GlassCreatorDeleted", selected.Name);
        });
    }

    private void RunLibraryAction(Action action)
    {
        try { action(); }
        catch (Exception ex) when (AppOptionsStore.IsStorageError(ex) || ex is ArgumentException or OverflowException)
        {
            status.Text = Strings.Get("GlassTunePresetError", ex.Message);
        }
    }
}
