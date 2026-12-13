using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Frames.Localization;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal sealed class PerformanceAuditWindow : Window
{
    private static PerformanceAuditWindow? open;
    private static readonly Brush TextColor = Brush(34, 39, 45);
    private static readonly Brush Secondary = Brush(79, 87, 96);
    private static readonly Brush Divider = Brush(218, 223, 229);
    private static readonly Brush Footer = Brush(245, 246, 248);
    private static readonly Brush RecordingActive = Brush(25, 110, 63);
    private static readonly Brush Error = Brush(163, 38, 48);
    private readonly SolidColorBrush accent;
    private readonly Brush accentText;
    private readonly List<(TextBlock Value, Func<PerformanceAudit.Snapshot, string> Read)> metrics = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock feedback = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBox recordingPath = new()
    {
        IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
        Background = Brushes.Transparent, Foreground = Secondary, Padding = new Thickness(0),
        Margin = new Thickness(0, 4, 0, 0), FontSize = 12, Visibility = Visibility.Collapsed
    };
    private readonly ComboBox interval = new() { MinWidth = 72, Height = 28, Margin = new Thickness(8, 0, 20, 6) };
    private readonly CheckBox tracking = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) };
    private readonly Button snapshot;
    private readonly Button export;
    private bool syncing;
    private bool saving;

    internal static void Open()
    {
        if (open == null)
        {
            open = new PerformanceAuditWindow();
            open.Show();
        }
        open.Activate();
    }

    private PerformanceAuditWindow()
    {
        Title = Strings.Get("AuditPerformance");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Foreground = TextColor;
        Width = Math.Min(760, SystemParameters.WorkArea.Width);
        Height = Math.Min(650, SystemParameters.WorkArea.Height);
        UseLayoutRounding = true;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.White;

        Color color = Utility.GetColorFromName(SettingsManager.SelectedColor);
        if (color.A == 0) color = Utility.GetColorFromName("Gray");
        accent = new SolidColorBrush(color);
        accentText = (color.R * 0.299 + color.G * 0.587 + color.B * 0.114) >= 150
            ? TextColor : Brushes.White;

        var root = new DockPanel();
        Content = new Border
        {
            Background = Brushes.White, BorderBrush = Divider, BorderThickness = new Thickness(1), Child = root
        };
        AddDocked(root, BuildHeader(), Dock.Top);

        snapshot = MakeButton("AuditSaveSnapshot", SaveSnapshotAsync);
        export = MakeButton("AuditExportRecording", ExportRecordingAsync);
        var close = MakeButton("DlgClose");
        close.Click += (_, _) => Close();
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(snapshot);
        buttons.Children.Add(export);
        buttons.Children.Add(close);
        AddDocked(root, new Border
        {
            Background = Footer, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 8, 8, 8), Child = buttons
        }, Dock.Bottom);

        var body = new StackPanel { Margin = new Thickness(17, 12, 17, 8) };
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        body.Children.Add(BuildMetrics());
        body.Children.Add(BuildRecording());

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
        PerformanceAudit.Changed += Refresh;
        Closed += (_, _) =>
        {
            PerformanceAudit.Changed -= Refresh;
            PerformanceAudit.SetWatching(false);
            open = null;
        };
        PerformanceAudit.SetWatching(true);
    }

    private FrameworkElement BuildHeader()
    {
        var header = new DockPanel { Background = accent, Height = 44 };
        var close = new Button
        {
            Content = "✕", Foreground = accentText, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Width = 36, Height = 36, Margin = new Thickness(0, 0, 4, 0),
            Cursor = Cursors.Hand, ToolTip = Strings.Get("DlgClose")
        };
        AutomationProperties.SetName(close, Strings.Get("DlgClose"));
        close.Click += (_, _) => Close();
        AddDocked(header, close, Dock.Right);

        var title = new TextBlock
        {
            Text = Title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = accentText,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(17, 0, 0, 0)
        };
        header.Children.Add(title);
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        return header;
    }

    private Grid BuildMetrics()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        AddCard(grid, 0, 0, "AuditProcess",
            ("AuditCpu", s => s.CpuPercent is { } cpu ? $"{cpu:F1}%" : "—"),
            ("AuditUptime", s => TimeSpan.FromSeconds(s.UptimeSeconds).ToString(@"d\.hh\:mm\:ss")),
            ("AuditPrivateCommit", s => MiB(s.PrivateBytes)),
            ("AuditWorkingSet", s => MiB(s.WorkingSet)),
            ("AuditManagedHeap", s => MiB(s.ManagedBytes)),
            ("AuditProcessId", s => s.ProcessId.ToString()),
            ("AuditVersion", s => s.Version));

        AddCard(grid, 0, 2, "AuditResponsiveness",
            ("AuditUiDelay", s => Ms(s.DispatcherDelayMs)),
            ("AuditPeakDelay", s => Ms(s.PeakDispatcherDelayMs)),
            ("AuditHandles", s => Count(s.Handles)),
            ("AuditThreads", s => Count(s.Threads)),
            ("AuditGdi", s => Count(s.Gdi)),
            ("AuditUser", s => Count(s.User)));

        AddCard(grid, 1, 0, "AuditFrames",
            ("AuditVisibleTotal", s => $"{Count(s.VisibleFrames)} / {Count(s.Frames)}"),
            ("AuditRolled", s => Count(s.RolledFrames)),
            ("AuditWidgets", s => Count(s.Widgets)),
            ("AuditSurface", s => SurfaceName(s.Surface)),
            ("AuditEngine", s => s.Engine == "Wpf" ? "WPF" : s.Engine),
            ("AuditNativeFallback", s => $"{Count(s.NativeFrames)} / {Count(s.FallbackFrames)}"));

        AddCard(grid, 1, 2, "AuditPhotoHeading",
            ("AuditLastEvent", s => PhotoState(s.LastPhotoEvent?.State)),
            ("AuditEventTime", s => s.LastPhotoEvent?.Time.ToLocalTime().ToString("T", Strings.DisplayCulture) ?? "—"),
            ("AuditDuration", s => Ms(s.LastPhotoEvent?.Milliseconds)),
            ("AuditDecode", s => Ms(s.LastPhotoEvent?.DecodeMilliseconds)),
            ("AuditImageSize", s => s.LastPhotoEvent is { Width: { } width, Height: { } height } ? $"{width} × {height}" : "—"));

        return grid;
    }

    private void AddCard(Grid parent, int row, int column, string title,
        params (string Label, Func<PerformanceAudit.Snapshot, string> Read)[] fields)
    {
        var table = new Grid { Margin = new Thickness(9, 3, 9, 5) };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        foreach (var (label, read) in fields)
        {
            int index = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 24 });
            if (index > 0)
            {
                var rule = new Border { BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
                Grid.SetRow(rule, index);
                Grid.SetColumnSpan(rule, 2);
                table.Children.Add(rule);
            }
            var name = new TextBlock
            {
                Text = Strings.Get(label), Foreground = Secondary, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 2, 6, 2)
            };
            var value = new TextBlock
            {
                Text = "—", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 2, 2)
            };
            AutomationProperties.SetLabeledBy(value, name);
            Grid.SetRow(name, index);
            Grid.SetRow(value, index);
            Grid.SetColumn(value, 1);
            table.Children.Add(name);
            table.Children.Add(value);
            metrics.Add((value, read));
        }

        var card = Group(title, table);
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
        parent.Children.Add(card);
    }

    private GroupBox BuildRecording()
    {
        var content = new StackPanel { Margin = new Thickness(10, 5, 10, 7) };
        var controls = new WrapPanel();
        var every = new Label
        {
            Content = Strings.Get("AuditInterval"), Target = interval,
            Padding = new Thickness(0), Margin = new Thickness(0, 4, 0, 6)
        };
        AutomationProperties.SetLabeledBy(interval, every);
        AutomationProperties.SetName(recordingPath, Strings.Get("AuditRecordingPath"));
        interval.ItemsSource = new[] { 5, 15, 30, 60, 120 };
        interval.SelectedItem = PerformanceAudit.IntervalSeconds;
        tracking.Content = Strings.Get("AuditTrack");
        tracking.Checked += (_, _) => SetTracking(true);
        tracking.Unchecked += (_, _) => SetTracking(false);
        controls.Children.Add(every);
        controls.Children.Add(interval);
        controls.Children.Add(tracking);

        content.Children.Add(controls);
        content.Children.Add(status);
        content.Children.Add(recordingPath);
        feedback.Margin = new Thickness(0, 6, 0, 0);
        content.Children.Add(feedback);
        return Group("AuditRecording", content);
    }

    private static GroupBox Group(string key, UIElement content) => new()
    {
        Header = new TextBlock { Text = Strings.Get(key), FontWeight = FontWeights.Bold, Foreground = TextColor },
        Content = content, BorderBrush = Divider, Background = Brushes.White, Margin = new Thickness(0, 0, 0, 10)
    };

    private static void AddDocked(DockPanel panel, UIElement item, Dock side)
    {
        DockPanel.SetDock(item, side);
        panel.Children.Add(item);
    }

    private void SetTracking(bool enable)
    {
        if (syncing) return;
        ShowFeedback("");
        try
        {
            if (enable) PerformanceAudit.StartRecording((int)(interval.SelectedItem ?? 30));
            else PerformanceAudit.StopRecording();
        }
        catch (Exception ex) when (AppOptionsStore.IsStorageError(ex))
        {
            ShowFeedback(Strings.Get("AuditError", ex.Message), error: true);
        }
        Refresh();
    }

    private void Refresh()
    {
        if (PerformanceAudit.Latest is { } data)
        {
            foreach (var (value, read) in metrics)
            {
                string text = read(data);
                if (value.Text != text) value.Text = text;
            }
        }

        syncing = true;
        tracking.IsChecked = PerformanceAudit.IsRecording;
        interval.IsEnabled = !saving && !PerformanceAudit.IsRecording;
        tracking.IsEnabled = !saving;
        snapshot.IsEnabled = !saving;
        export.IsEnabled = !saving && PerformanceAudit.RecordingPath != null;
        syncing = false;

        bool failed = PerformanceAudit.RecordingError != null;
        status.Foreground = failed ? Error : PerformanceAudit.IsRecording ? RecordingActive : Secondary;
        status.Text = PerformanceAudit.RecordingError is { } error
            ? Strings.Get("AuditError", error)
            : PerformanceAudit.IsRecording ? Strings.Get("AuditRunning")
            : Strings.Get(PerformanceAudit.ReachedLimit ? "AuditLimit" : "AuditStopped");
        string path = PerformanceAudit.RecordingPath ?? "";
        if (recordingPath.Text != path) recordingPath.Text = path;
        recordingPath.Visibility = path.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task SaveSnapshotAsync()
    {
        string? path = ChooseFile("AuditSaveSnapshot", "json");
        if (path == null) return;
        var json = JObject.FromObject(PerformanceAudit.TakeSnapshot());
        await File.WriteAllTextAsync(path, json.ToString());
        ShowFeedback(Strings.Get("AuditSaved", path));
    }

    private async Task ExportRecordingAsync()
    {
        string? path = ChooseFile("AuditExportRecording", "jsonl");
        if (path == null) return;
        await PerformanceAudit.ExportRecordingAsync(path);
        ShowFeedback(Strings.Get("AuditSaved", path));
    }

    private void ShowFeedback(string message, bool error = false)
    {
        feedback.Text = message;
        feedback.Foreground = error ? Error : Secondary;
        feedback.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private string? ChooseFile(string title, string extension)
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.Get(title), DefaultExt = "." + extension, AddExtension = true,
            FileName = $"DesktopFrames-Audit-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
            Filter = $"{extension.ToUpperInvariant()} (*.{extension})|*.{extension}"
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private Button MakeButton(string resource, Func<Task>? action = null)
    {
        var button = new Button
        {
            Content = Strings.Get(resource), Padding = new Thickness(12, 4, 12, 4), MinHeight = 32, MinWidth = 88,
            Margin = new Thickness(0, 2, 6, 2), Background = action == null ? Brushes.White : accent,
            Foreground = action == null ? TextColor : accentText, FontWeight = FontWeights.SemiBold,
            BorderBrush = Divider, BorderThickness = new Thickness(action == null ? 1 : 0), Cursor = Cursors.Hand
        };
        if (action == null) return button;
        button.Click += async (_, _) =>
        {
            if (saving) return;
            saving = true;
            ShowFeedback("");
            Refresh();
            try { await action(); }
            catch (Exception ex) when (AppOptionsStore.IsStorageError(ex)) { ShowFeedback(Strings.Get("AuditError", ex.Message), error: true); }
            finally
            {
                saving = false;
                Refresh();
            }
        };
        return button;
    }

    private static string SurfaceName(string surface) => surface switch
    {
        "Classic" => Strings.Get("OptFrameSurfaceClassic"),
        "Crystal" => Strings.Get("OptFrameSurfaceCrystal"),
        _ => surface
    };

    private static string PhotoState(string? state) => state switch
    {
        null => "—",
        "WakeStarted" or "PhotoReady" or "Paused" or "Loaded" or "LoadFailed" => Strings.Get("AuditPhoto" + state),
        _ => state
    };

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static string Count(long value) => value.ToString("N0", Strings.DisplayCulture);
    private static string MiB(long bytes) => (bytes / (1024d * 1024d)).ToString("F1", Strings.DisplayCulture) + " MiB";
    private static string Ms(double? value) => value is { } ms ? ms.ToString("N0", Strings.DisplayCulture) + " ms" : "—";
}
