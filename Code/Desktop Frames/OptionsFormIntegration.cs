using System;
using System.Diagnostics;
using System.IO;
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

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 0, 0, 12) };
        var test = CreateStyledButton(Strings.BtnTestCli, _userAccentColor);
        test.Height = 26;
        test.Padding = new Thickness(10, 0, 10, 0);
        buttons.Children.Add(test);
        var open = IntegrationIcon("\uE8B7", Strings.BtnOpenCliHistory, _userAccentColor);
        var delete = IntegrationIcon("\uE74D", Strings.BtnDeleteCliHistory, Color.FromRgb(188, 59, 70));
        buttons.Children.Add(open);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);

        bool testing = false;
        bool? verified = null;
        int generation = 0;

        void Refresh()
        {
            if (!CliIntegration.Enabled || !CliIntegration.HasClient || !CliIntegration.Listening)
                verified = null;
            status.Text = !CliIntegration.HasClient ? Strings.CliStatusMissing :
                !CliIntegration.Enabled ? Strings.CliStatusOff :
                testing ? Strings.CliStatusTesting :
                !CliIntegration.Listening ? Strings.CliStatusUnavailable :
                verified == true ? Strings.CliStatusConnected :
                verified == false ? Strings.CliStatusTestFailed : Strings.CliStatusListening;
            test.IsEnabled = CliIntegration.Enabled && CliIntegration.HasClient && !testing;
            open.IsEnabled = delete.IsEnabled = CliIntegration.HasLog;
        }

        async void RunTest()
        {
            if (testing || !CliIntegration.Enabled || !CliIntegration.HasClient) return;
            int testGeneration = generation;
            testing = true;
            Refresh();
            bool result = await CliIntegration.TestClientAsync().ConfigureAwait(false);
            await status.Dispatcher.InvokeAsync(() =>
            {
                if (generation != testGeneration) return;
                testing = false;
                verified = result;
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
        open.Click += (_, _) =>
        {
            try
            {
                string? path = CliIntegration.ExistingLogPath();
                if (path == null) return;
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false };
                start.ArgumentList.Add(path);
                Process.Start(start)?.Dispose();
            }
            catch (Exception ex) { Report(ex); }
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
        status.Loaded += (_, _) => { Refresh(); timer.Start(); RunTest(); };
        status.Unloaded += (_, _) => timer.Stop();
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
