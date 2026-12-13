using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal sealed class WorkspaceCleanupWindow : Window
{
    private readonly CleanupKind kind;
    private readonly string profile = ProfileManager.CurrentProfileDir;
    private readonly TextBox days = new() { Text = "90", Width = 75, MaxLength = 4 };
    private readonly TextBox count = new() { Text = "20", Width = 75, MaxLength = 4 };
    private readonly ListBox candidates = new() { MinHeight = 120, FontFamily = new FontFamily("Segoe UI") };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6) };
    private readonly Button scan;
    private readonly Button apply;
    private readonly Button close;
    private CleanupPlan? plan;
    private bool busy;

    private string ActionLabel => Strings.Get(kind switch
    {
        CleanupKind.Backups => "CleanupDeleteBackups",
        CleanupKind.PurgeQuarantine => "CleanupPurge",
        _ => "CleanupQuarantine"
    });

    internal static string TitleFor(CleanupKind kind) => Strings.Get(kind switch
    {
        CleanupKind.Backups => "CleanupBackups",
        CleanupKind.PurgeQuarantine => "CleanupPurge",
        _ => "CleanupShortcuts"
    });

    internal WorkspaceCleanupWindow(Window owner, CleanupKind kind)
    {
        this.kind = kind;
        Title = TitleFor(kind);
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        Width = 595;
        Height = kind == CleanupKind.Backups ? 500 : 445;
        MinWidth = 490;
        MinHeight = 410;
        FontFamily = new FontFamily("Segoe UI");
        Background = new SolidColorBrush(Color.FromRgb(245, 246, 248));

        Color accent = Utility.GetColorFromName(SettingsManager.SelectedColor);
        if (accent.A == 0) accent = Colors.DimGray;
        Brush ink = Utility.IsDarkThemeColor(accent) ? Brushes.White : Brushes.Black;
        var root = new DockPanel();
        Content = new Border { Padding = new Thickness(8), Child = root };
        var header = new TextBlock
        {
            Text = Title, Background = new SolidColorBrush(accent), Foreground = ink,
            Padding = new Thickness(16, 11, 16, 11), FontSize = 15, FontWeight = FontWeights.Bold
        };
        header.MouseLeftButtonDown += (_, _) => DragMove();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(8, 10, 12, 4)
        };
        scan = AddButton(Strings.Get("CleanupScan"), Brushes.White, Brushes.Black);
        apply = AddButton(ActionLabel,
            new SolidColorBrush(accent), ink);
        close = AddButton(Strings.Get("CleanupClose"), Brushes.White, Brushes.Black);
        close.IsCancel = true;
        scan.Click += async (_, _) => await ScanAsync();
        apply.Click += async (_, _) => await ApplyAsync();
        close.Click += (_, _) => Close();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var content = new DockPanel { Margin = new Thickness(14) };
        root.Children.Add(new Border { Background = Brushes.White, Child = content });
        var details = new StackPanel();
        DockPanel.SetDock(details, Dock.Top);
        content.Children.Add(details);
        details.Children.Add(new TextBlock
        {
            Text = ProfileManager.CurrentProfileName, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6)
        });
        details.Children.Add(new TextBlock
        {
            Text = Strings.Get(kind switch
            {
                CleanupKind.Backups => "CleanupBackupHelp",
                CleanupKind.PurgeQuarantine => "CleanupPurgeHelp",
                _ => "CleanupShortcutHelp"
            }),
            Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap
        });
        if (kind == CleanupKind.Backups)
        {
            var limits = new WrapPanel { Margin = new Thickness(0, 9, 0, 2) };
            foreach (var (label, input) in new[] { ("CleanupMaxAge", days), ("CleanupMaxCount", count) })
            {
                limits.Children.Add(new Label { Content = Strings.Get(label), Target = input });
                input.Margin = new Thickness(0, 0, 12, 0);
                input.VerticalContentAlignment = VerticalAlignment.Center;
                limits.Children.Add(input);
                input.TextChanged += (_, _) => ClearPlan();
            }
            details.Children.Add(limits);
        }
        details.Children.Add(status);
        content.Children.Add(candidates);
        ScrollViewer.SetHorizontalScrollBarVisibility(candidates, ScrollBarVisibility.Auto);
        ClearPlan();
        Loaded += async (_, _) => await ScanAsync();
        Closing += (_, e) => { if (busy) e.Cancel = true; };

        Button AddButton(string label, Brush background, Brush foreground)
        {
            var button = new Button
            {
                Content = label, Background = background, Foreground = foreground, MinWidth = 90, MinHeight = 32,
                Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0)
            };
            footer.Children.Add(button);
            return button;
        }
    }

    private void ClearPlan()
    {
        plan = null;
        candidates.ItemsSource = null;
        status.Text = Strings.Get("CleanupScan");
        apply.IsEnabled = false;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        days.IsEnabled = count.IsEnabled = scan.IsEnabled = close.IsEnabled = !value;
        apply.IsEnabled = !value && plan?.Candidates.Count > 0;
        if (value) status.Text = Strings.Get("CleanupChecking");
    }

    private (int Days, int Count) Limits()
    {
        if (kind != CleanupKind.Backups) return (0, 0);
        if (!int.TryParse(days.Text, out int maxAge) || maxAge is < 1 or > 3650 ||
            !int.TryParse(count.Text, out int maxCount) || maxCount is < 1 or > 9999)
            throw new InvalidOperationException(Strings.Get("CleanupLimitsInvalid"));
        return (maxAge, maxCount);
    }

    private void CheckProfile()
    {
        if (!ProfileBackupStorage.SameDirectory(profile, ProfileManager.CurrentProfileDir))
            throw new InvalidOperationException(Strings.Get("CleanupChanged"));
    }

    private JArray SnapshotFrames()
    {
        CheckProfile();
        var frames = JArray.FromObject(FrameDataManager.FrameData);
        if (BackupManager.SnapshotPendingDeletedFrame(profile) is { } deleted) frames.Add(deleted);
        return frames;
    }

    private async Task ScanAsync()
    {
        if (busy) return;
        ClearPlan();
        SetBusy(true);
        try
        {
            CheckProfile();
            var limits = Limits();
            JArray? frames = kind == CleanupKind.Backups ? null : SnapshotFrames();
            var result = await Task.Run(() =>
            {
                var inspected = kind == CleanupKind.Backups
                    ? WorkspaceCleanup.ScanBackups(profile, limits.Days, limits.Count, DateTime.Now)
                    : ScanShortcutFiles(frames!);
                WorkspaceCleanup.Record(kind, profile, "preview", $"{inspected.Candidates.Count}/{inspected.Scanned}");
                return inspected;
            });
            CheckProfile();
            plan = result;
            candidates.ItemsSource = result.Candidates.Select(entry =>
                $"{entry.RelativePath}   ·   {SizeText(entry.Bytes)}").ToArray();
            status.Text = Strings.Get("CleanupPreview", result.Scanned, result.Protected, result.Candidates.Count,
                SizeText(result.Candidates.Sum(entry => entry.Bytes)));
        }
        catch (Exception ex) { SetError(ex); }
        finally { SetBusy(false); }
    }

    private async Task ApplyAsync()
    {
        if (busy || plan is not { Candidates.Count: > 0 } approved) return;
        string prompt = Strings.Get(kind switch
        {
            CleanupKind.Backups => "CleanupConfirmBackups",
            CleanupKind.PurgeQuarantine => "CleanupConfirmPurge",
            _ => "CleanupConfirmShortcuts"
        }, approved.Candidates.Count);
        SetBusy(true);
        try
        {
            if (!MessageBoxesManager.ShowActionConfirmation(prompt, Title, ActionLabel))
            {
                WorkspaceCleanup.Record(kind, profile, "cancelled", approved.Candidates.Count.ToString(CultureInfo.InvariantCulture));
                status.Text = Strings.Get("CleanupCancelled");
                return;
            }
            CheckProfile();
            if (SingleInstanceChecker.IsAnotherInstanceRunning() || IconDragDropManager.IsDragging || BackupManager.IsImportingFrame)
                throw new InvalidOperationException(Strings.Get("CleanupBusy"));

            string? quarantine;
            if (kind == CleanupKind.Backups)
            {
                var limits = Limits();
                quarantine = await Task.Run(() =>
                {
                    var current = WorkspaceCleanup.ScanBackups(profile, limits.Days, limits.Count, DateTime.Now);
                    return ApplyMatching(approved, current);
                });
            }
            else
            {
                // Recheck the live workspace on its dispatcher before moving or deleting approved files.
                var current = ScanShortcutFiles(SnapshotFrames());
                quarantine = ApplyMatching(approved, current);
            }
            ClearPlan();
            status.Text = kind switch
            {
                CleanupKind.Backups => Strings.Get("CleanupFinished", approved.Candidates.Count),
                CleanupKind.PurgeQuarantine => Strings.Get("CleanupPurged", approved.Candidates.Count,
                    SizeText(approved.Candidates.Sum(entry => entry.Bytes))),
                _ => Strings.Get("CleanupMoved", approved.Candidates.Count, quarantine)
            };
        }
        catch (Exception ex)
        {
            ClearPlan();
            SetError(ex);
        }
        finally { SetBusy(false); }
    }

    private CleanupPlan ScanShortcutFiles(JArray frames) => kind == CleanupKind.PurgeQuarantine
        ? WorkspaceCleanup.ScanQuarantine(profile, frames)
        : WorkspaceCleanup.ScanShortcuts(profile, frames, DateTime.UtcNow);

    private string? ApplyMatching(CleanupPlan approved, CleanupPlan current)
    {
        if (!approved.Matches(current)) throw new IOException(Strings.Get("CleanupChanged"));
        return WorkspaceCleanup.Apply(profile, kind, approved);
    }

    private void SetError(Exception ex)
    {
        status.Text = ex.Message;
        try { WorkspaceCleanup.Record(kind, profile, "error", ex.Message); }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.UI, logError.Message);
        }
    }

    internal static void OpenLog()
    {
        try
        {
            if (File.Exists(WorkspaceCleanup.LogPath))
            {
                using var process = Process.Start(new ProcessStartInfo { FileName = WorkspaceCleanup.LogPath, UseShellExecute = true });
            }
            else MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgLogFileNotFound, Strings.DlgInformation);
        }
        catch (Exception ex)
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgLaunchFailed", ex.Message), Strings.DlgLaunchError);
        }
    }

    private static string SizeText(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024 * 1024):0.##} GiB",
        >= 1024L * 1024 => $"{bytes / (1024d * 1024):0.##} MiB",
        >= 1024 => $"{bytes / 1024d:0.##} KiB",
        _ => $"{bytes} B"
    };
}
