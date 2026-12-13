using Desktop_Frames.Localization;
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static void CreateLookDeeperTab(bool showPerformanceAudit)
        {
            TabItem t = new TabItem();
            StackPanel c = new StackPanel();
            CreateSectionHeader(c, Strings.SecLog, ColorLookDeeper);
            CreateCheckBox(c, Strings.OptEnableLogging, "EnableLogging", SettingsManager.IsLogEnabled);
            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            Button openLog = CreateOptionsActionButton(Strings.BtnOpenLog, ColorLookDeeper);
            openLog.Margin = new Thickness(0, 0, 15, 0);
            openLog.Click += (_, _) => OpenLogFile();
            logActions.Children.Add(openLog);
            Button cleanupLog = CreateOptionsActionButton(Strings.Get("CleanupOpenLog"), Color.FromRgb(92, 53, 32));
            cleanupLog.Click += (_, _) => WorkspaceCleanupWindow.OpenLog();
            logActions.Children.Add(cleanupLog);
            c.Children.Add(logActions);

            CreateSectionHeader(c, Strings.SecLogConfiguration, ColorLookDeeper);
            CreateLogLevelComboBox(c);
            CreateLogCategoryCheckBoxes(c);
            c.Children.Add(new TextBlock
            {
                Text = Strings.Get("LogFilterHelp"), Margin = new Thickness(15, 6, 15, 8),
                TextWrapping = TextWrapping.Wrap, FontSize = 12
            });

            if (showPerformanceAudit)
            {
                var audit = CreateStyledButton(Strings.Get("AuditPerformance"), ColorLookDeeper);
                audit.Name = "AuditPerformanceButton";
                audit.MinWidth = 160;
                audit.Height = 30;
                audit.Margin = new Thickness(15, 16, 0, 10);
                audit.HorizontalAlignment = HorizontalAlignment.Left;
                audit.Click += (_, _) => PerformanceAuditWindow.Open();
                c.Children.Add(audit);
            }

            t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _tabControl.Items.Add(t);
        }

        private static void CreateLogLevelComboBox(StackPanel p)
        {
            Grid g = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.Children.Add(new TextBlock { Text = Strings.LblMinimumLogLevel, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            ComboBox cb = new ComboBox { Name = "LogLevelComboBox", Height = 25, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            foreach (var l in new[] { "Debug", "Info", "Warn", "Error" }) cb.Items.Add(l);
            cb.SelectedItem = SettingsManager.MinLogLevel.ToString();
            Grid.SetColumn(cb, 1); g.Children.Add(cb); p.Children.Add(g);
        }

        // --- Log Categories (Optimized & Fixed) ---
        private static void CreateLogCategoryCheckBoxes(StackPanel p)
        {
            Grid g = new Grid { Name = "LogCategoryGrid" };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel l = new StackPanel(); StackPanel r = new StackPanel();

            var cats = LogManager.Categories;

            int half = (cats.Length + 1) / 2;

            for (int i = 0; i < cats.Length; i++)
            {
                var cb = new CheckBox
                {
                    Content = Strings.Get(LogManager.DisplayKey(cats[i])), Tag = cats[i],
                    IsChecked = SettingsManager.EnabledLogCategories.Contains(cats[i]), FontSize = 13, Margin = new Thickness(15, 8, 0, 8)
                };
                if (i < half) l.Children.Add(cb); else r.Children.Add(cb);
            }

            Grid.SetColumn(l, 0); Grid.SetColumn(r, 1);
            g.Children.Add(l); g.Children.Add(r);
            p.Children.Add(g);
        }

        internal static async void OpenLogFile()
        {
            try
            {
                await LogManager.FlushAsync();
                string p = LogManager.GetLogFilePath();
                if (System.IO.File.Exists(p))
                {
                    using var viewer = Process.Start(new ProcessStartInfo { FileName = p, UseShellExecute = true });
                }
                else MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgLogFileNotFound, Strings.DlgInformation);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Open log: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgLaunchFailed", ex.Message), Strings.DlgLaunchError);
            }
        }

    }
}
