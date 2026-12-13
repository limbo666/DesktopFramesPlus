using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Localization;
using DesktopFrames.CommandLine;

namespace Desktop_Frames;

public static partial class OptionsFormManager
{
    private static void AddIntegrationSection(StackPanel panel)
    {
        CreateSectionHeader(panel, Strings.SecIntegration, _userAccentColor);
        var enabled = CreateCheckBoxReturn(panel, Strings.OptEnableCli, "EnableLocalCli", CliIntegration.Enabled);
        var status = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Margin = new Thickness(15, 2, 0, 8),
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        panel.Children.Add(status);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 0, 0, 6) };
        var test = CreateOptionsActionButton(Strings.BtnTestCli, _userAccentColor);
        buttons.Children.Add(test);
        var open = IntegrationIcon("\uE8B7", Strings.BtnOpenCliHistory, _userAccentColor);
        var delete = IntegrationIcon("\uE74D", Strings.BtnDeleteCliHistory, Color.FromRgb(188, 59, 70));
        buttons.Children.Add(open);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);
        var version = new TextBlock
        {
            Name = "CliClientVersion",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Margin = new Thickness(15, 0, 0, 12),
            TextWrapping = TextWrapping.Wrap
        };
        panel.Children.Add(version);

        var recoveryActions = new WrapPanel { Margin = new Thickness(15, 0, 0, 4) };
        var recover = CreateOptionsActionButton(Strings.Get("CliRecoverHistory"), _userAccentColor);
        recover.Name = "RecoverCliHistoryButton";
        string recoveryHelp = Strings.Get("CliRecoverHistoryHelp");
        recover.ToolTip = recoveryHelp;
        AutomationProperties.SetHelpText(recover, recoveryHelp);
        var recovered = CreateOptionsActionButton(Strings.Get("CliOpenRecoveredHistory"), _userAccentColor);
        recovered.Name = "OpenRecoveredCliHistory";
        foreach (var button in new[] { recover, recovered })
        {
            button.Margin = new Thickness(0, 0, 6, 4);
            recoveryActions.Children.Add(button);
        }
        panel.Children.Add(recoveryActions);

        var recovery = new StackPanel { Margin = new Thickness(15, 0, 15, 10), Visibility = Visibility.Collapsed };
        var previousFolder = new TextBox { Name = "CliPreviousInstallation", Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
        var folderLabel = new Label
        {
            Content = new TextBlock { Text = Strings.Get("CliRecoveryFolder"), TextWrapping = TextWrapping.Wrap },
            Target = previousFolder,
            Padding = new Thickness(0, 0, 0, 3)
        };
        var import = CreateStyledButton(Strings.Get("FrameImportAction"), _userAccentColor);
        import.Name = "ImportCliHistoryButton";
        import.Height = 26;
        import.Padding = new Thickness(10, 0, 10, 0);
        import.Margin = new Thickness(0, 6, 0, 4);
        import.HorizontalAlignment = HorizontalAlignment.Left;
        var recoveryResult = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Name = "CliRecoveryResult" };
        AutomationProperties.SetLiveSetting(recoveryResult, AutomationLiveSetting.Polite);
        recovery.Children.Add(folderLabel);
        recovery.Children.Add(previousFolder);
        recovery.Children.Add(import);
        recovery.Children.Add(recoveryResult);
        panel.Children.Add(recovery);

        bool testing = false;
        bool recovering = false;
        bool? verified = null;
        int generation = 0;
        bool clientPresent = CliIntegration.HasClient;
        Version? clientVersion = CliIntegration.ReadInstalledClientVersion();

        void Refresh()
        {
            bool hasClient = CliIntegration.HasClient;
            if (clientPresent != hasClient)
            {
                clientPresent = hasClient;
                verified = null;
                clientVersion = CliIntegration.ReadInstalledClientVersion();
            }
            if (!CliIntegration.Enabled || !hasClient || !CliIntegration.Listening)
                verified = null;
            status.Text = !hasClient ? Strings.CliStatusMissing :
                !CliIntegration.Enabled ? Strings.CliStatusOff :
                testing ? Strings.CliStatusTesting :
                !CliIntegration.Listening ? Strings.CliStatusUnavailable :
                verified == true ? Strings.CliStatusConnected :
                verified == false ? Strings.CliStatusTestFailed : Strings.CliStatusListening;
            version.Text = Strings.Get("LblCliClientVersion", hasClient ? clientVersion?.ToString() ?? "—" : "—");
            test.IsEnabled = CliIntegration.Enabled && hasClient && !testing;
            open.IsEnabled = CliIntegration.HasLog;
            delete.IsEnabled = !recovering && (CliIntegration.HasLog || CliIntegration.HasRecoveredLog);
            recovered.Visibility = CliIntegration.HasRecoveredLog ? Visibility.Visible : Visibility.Collapsed;
            recover.IsEnabled = previousFolder.IsEnabled = !recovering;
            import.IsEnabled = !recovering && !string.IsNullOrWhiteSpace(previousFolder.Text);
        }

        async void RunTest()
        {
            if (testing || !CliIntegration.Enabled || !CliIntegration.HasClient) return;
            int testGeneration = generation;
            testing = true;
            clientVersion = CliIntegration.ReadInstalledClientVersion();
            Refresh();
            var result = await CliIntegration.TestClientAsync().ConfigureAwait(false);
            await status.Dispatcher.InvokeAsync(() =>
            {
                if (generation != testGeneration) return;
                testing = false;
                verified = result.Connected;
                clientVersion = result.ClientVersion ?? CliIntegration.ReadInstalledClientVersion();
                Refresh();
            });
        }

        void Report(Exception ex)
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgCliIntegrationFailed", ex.Message), Strings.DlgError);
        }

        enabled.Click += (_, _) =>
        {
            generation++;
            testing = false;
            verified = null;
            clientVersion = CliIntegration.ReadInstalledClientVersion();
            try { CliIntegration.SetEnabled(enabled.IsChecked == true); }
            catch (Exception ex)
            {
                enabled.IsChecked = CliIntegration.Enabled;
                Report(ex);
            }
            Refresh();
            RunTest();
        };
        test.Click += (_, _) => RunTest();
        void OpenHistory(string? path)
        {
            try
            {
                if (path == null) return;
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false };
                start.ArgumentList.Add(path);
                Process.Start(start)?.Dispose();
            }
            catch (Exception ex) { Report(ex); }
        }
        open.Click += (_, _) => OpenHistory(CliIntegration.ExistingLogPath());
        recovered.Click += (_, _) => OpenHistory(CliIntegration.RecoveredLogPath);
        recover.Click += (_, _) =>
        {
            recovery.Visibility = recovery.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (recovery.Visibility == Visibility.Visible) previousFolder.Focus();
        };
        previousFolder.TextChanged += (_, _) => Refresh();
        import.Click += async (_, _) =>
        {
            if (recovering || string.IsNullOrWhiteSpace(previousFolder.Text)) return;
            string folder = previousFolder.Text;
            recoveryResult.Text = "";
            recovering = true;
            Refresh();
            try
            {
                var result = await Task.Run(() => CliIntegration.RecoverHistory(folder));
                recoveryResult.Text = Strings.Get("CliRecoveryResult", result.Added);
                if (result.Skipped > 0) recoveryResult.Text += " " + Strings.Get("CliRecoverySkipped", result.Skipped);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                       InvalidDataException or NotSupportedException or System.Security.SecurityException)
            {
                recoveryResult.Text = ex.Message;
            }
            finally
            {
                recovering = false;
                Refresh();
            }
        };
        delete.Click += (_, _) =>
        {
            if (!MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.MsgDeleteCliHistory, Strings.BtnDeleteCliHistory)) return;
            try { CliIntegration.DeleteLog(); }
            catch (Exception ex) { Report(ex); }
            Refresh();
        };

        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Refresh();
        status.Loaded += (_, _) =>
        {
            clientVersion = CliIntegration.ReadInstalledClientVersion();
            Refresh();
            timer.Start();
            RunTest();
        };
        status.Unloaded += (_, _) =>
        {
            timer.Stop();
            generation++;
            testing = false;
        };
        Refresh();
    }

    private static Button IntegrationIcon(string glyph, string label, Color color)
    {
        var button = CreateStyledButton(glyph, color);
        button.FontFamily = new FontFamily("Segoe MDL2 Assets");
        button.Width = 28;
        button.Height = 26;
        button.Margin = new Thickness(6, 0, 0, 0);
        button.ToolTip = label;
        AutomationProperties.SetName(button, label);
        return button;
    }
}
