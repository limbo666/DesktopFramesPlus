using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

public static partial class OptionsFormManager
{
    private static void AddUsageSection(StackPanel panel)
    {
        CreateSectionHeader(panel, Strings.Get("UsageSection"), _userAccentColor);
        var collect = CreateCheckBoxReturn(panel, Strings.Get("UsageCollect"), "CollectUsageStats", UsageStatistics.Collect);
        var allowCli = CreateCheckBoxReturn(panel, Strings.Get("UsageAllowCli"), "AllowCliUsageStats", UsageStatistics.AllowCli);
        var status = new TextBlock { Margin = new Thickness(15, 2, 15, 8), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        panel.Children.Add(status);

        var buttons = new WrapPanel { Margin = new Thickness(15, 0, 15, 6) };
        Button preview = AddButton(buttons, "UsagePreview", "PreviewUsageExport");
        Button clear = AddButton(buttons, "UsageClear", "ClearUsageHistory");
        panel.Children.Add(buttons);

        var reportPanel = new StackPanel { Margin = new Thickness(15, 0, 15, 10), Visibility = Visibility.Collapsed };
        var reportText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) };
        reportPanel.Children.Add(reportText);
        var reportActions = new WrapPanel();
        Button save = AddButton(reportActions, "BtnSave", "SaveUsageSummary");
        Button close = AddButton(reportActions, "BtnCancel", "CloseUsageSummary");
        reportPanel.Children.Add(reportActions);
        panel.Children.Add(reportPanel);

        UsageStatistics.ShareableReport? report = null;
        panel.Loaded += (_, _) => Refresh();
        Refresh();

        Button AddButton(Panel container, string label, string name)
        {
            var button = CreateStyledButton(Strings.Get(label), _userAccentColor);
            button.Name = name;
            button.Height = 26;
            button.Padding = new Thickness(10, 0, 10, 0);
            button.Margin = new Thickness(0, 0, 6, 4);
            container.Children.Add(button);
            return button;
        }

        void Refresh()
        {
            bool history = UsageStatistics.HasHistory;
            collect.IsChecked = UsageStatistics.Collect;
            allowCli.IsChecked = UsageStatistics.AllowCli;
            preview.IsEnabled = history && UsageStatistics.Available;
            clear.IsEnabled = history || !UsageStatistics.Available;
            status.Text = Strings.Get(!UsageStatistics.Available ? "UsageUnavailable" :
                UsageStatistics.Collect ? "UsageLocalHint" : "UsageOffHint");
        }

        void ClosePreview()
        {
            report = null;
            reportPanel.Visibility = Visibility.Collapsed;
        }

        void ChangeOptions()
        {
            try { UsageStatistics.SetOptions(collect.IsChecked == true, allowCli.IsChecked == true); }
            catch (Exception ex) when (UsageStatistics.IsStorageError(ex))
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("UsageUnavailable"), Strings.DlgError);
            }
            Refresh();
        }

        collect.Click += (_, _) => ChangeOptions();
        allowCli.Click += (_, _) => ChangeOptions();
        clear.Click += (_, _) =>
        {
            if (!MessageBoxesManager.ShowActionConfirmation(Strings.Get("UsageClearPrompt"),
                    Strings.Get("UsageSection"), Strings.Get("UsageClear"))) return;
            try
            {
                UsageStatistics.ClearHistory();
                ClosePreview();
            }
            catch (Exception ex) when (UsageStatistics.IsStorageError(ex))
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("UsageUnavailable"), Strings.DlgError);
            }
            Refresh();
        };
        preview.Click += (_, _) =>
        {
            report = UsageStatistics.ShareableSummary();
            reportText.Text = Strings.Get("UsagePreviewIntro");
            if (report.Groups.Length == 0) reportText.Text += "\n" + Strings.Get("UsagePreviewEmpty");
            foreach (var group in report.Groups)
                reportText.Text += "\n" + Strings.Get("UsagePreviewRow", Strings.Get("UsageKind-" + group.Category),
                    group.ObservedSubjects, group.TotalUses);
            reportPanel.Visibility = Visibility.Visible;
        };
        close.Click += (_, _) => ClosePreview();
        save.Click += async (_, _) =>
        {
            if (report is not { } snapshot) return;
            var picker = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "DesktopFrames-Usage",
                DefaultExt = ".json",
                Filter = "JSON (*.json)|*.json",
                AddExtension = true
            };
            if (picker.ShowDialog(Window.GetWindow(panel)) != true) return;
            if (!ReferenceEquals(snapshot, report)) return;
            try
            {
                save.IsEnabled = false;
                await File.WriteAllTextAsync(picker.FileName, UsageStatistics.ExportJson(snapshot));
                ClosePreview();
            }
            catch (Exception ex) when (UsageStatistics.IsStorageError(ex))
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgSaveChangesFailed", ex.Message), Strings.DlgSaveError);
            }
            finally { save.IsEnabled = true; }
        };
    }
}
