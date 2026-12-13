using Desktop_Frames.Localization;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        /// <summary>
        /// Offers to restart once the settings are on disk, when the language changed.
        ///
        /// Every window, menu and label reads its text while being built, so a language chosen
        /// now only shows up on the next start. Saying so in a note was not enough: the choice
        /// is saved and nothing visibly happens, which reads like a failure. The program
        /// already restarts itself after a factory reset and after restoring settings, so it
        /// does the same here — asked, not imposed.
        /// </summary>
        private static void OfferRestartAfterLanguageChange()
        {
            if (!_languageChanged) return;
            _languageChanged = false;

            if (!MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.MsgRestartForLanguage, Strings.DlgRestartRequired))
                return;

            if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;

            try
            {
                string appPath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 3 > nul & start \"\" \"{appPath}\"",
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings,
                    $"Could not restart to apply the language: {ex.Message}");
            }
        }
        private static void CreateLanguageRow(StackPanel parent)
        {
            // 1. The Label and Dropdown Row
            Grid g = new Grid { Margin = new Thickness(15, 8, 15, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) }); // Standardized 205px gap
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            g.Children.Add(new TextBlock
            {
                Text = Strings.LblLanguage,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });

            ComboBox cb = new ComboBox
            {
                Name = "LanguageComboBox",
                Width = 220,
                Height = 25,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            cb.Items.Add(new ComboBoxItem { Content = Strings.LangAutomatic, Tag = "" });
            foreach (var ci in Desktop_Frames.Localization.Strings.AvailableLanguages())
            {
                cb.Items.Add(new ComboBoxItem
                {
                    Content = ci.NativeName + "  (" + ci.Name + ")",
                    Tag = ci.Name
                });
            }
            cb.SelectedItem = cb.Items.OfType<ComboBoxItem>()
                        .FirstOrDefault(i => string.Equals(i.Tag as string, SettingsManager.Language,
                                                           StringComparison.OrdinalIgnoreCase))
                        ?? cb.Items.OfType<ComboBoxItem>().FirstOrDefault();
            _languageCombo = cb;

            Grid.SetColumn(cb, 1);
            g.Children.Add(cb);
            parent.Children.Add(g);

            // --- MOVED NOTE HERE (Above the buttons) ---
            parent.Children.Add(new TextBlock
            {
                Text = Strings.NoteLanguageRestart,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                FontStyle = FontStyles.Italic,
                Foreground = new SolidColorBrush(Color.FromRgb(120, 120, 120)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(15, 0, 15, 15) // Indented gracefully before the buttons
            });

            // 2. The Styled Buttons Panel (Aligned perfectly left with the note)
            StackPanel btnPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(15, 0, 15, 12)
            };

            // Row 1: Export and Import Side-by-Side
            StackPanel btnRow1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };

            Button exportTemplate = CreateStyledButton(Strings.BtnExportTemplate, Color.FromRgb(255, 152, 0)); // Orange
            exportTemplate.Width = 190;
            exportTemplate.Height = 45;
            exportTemplate.Margin = new Thickness(0, 0, 10, 0); // 10px Gap between the buttons
            exportTemplate.Click += (s, e) => ExportLanguageTemplate();

            Button importa = CreateStyledButton(Strings.BtnImportLanguagePack, Color.FromRgb(34, 139, 34)); // Green
            importa.Width = 190;
            importa.Height = 45;
            importa.Click += (s, e) => ImportLanguagePack();

            btnRow1.Children.Add(exportTemplate);
            btnRow1.Children.Add(importa);

            // Row 2: Open Folder
            Button apri = CreateStyledButton(Strings.BtnOpenLanguagesFolder, Color.FromRgb(0, 123, 191)); // Blue
            apri.Width = 190;
            apri.Height = 45;
            apri.HorizontalAlignment = HorizontalAlignment.Left;
            apri.Click += (s, e) =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Desktop_Frames.Localization.Strings.PacksFolder);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = Desktop_Frames.Localization.Strings.PacksFolder,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings,
                        $"Cannot open languages folder: {ex.Message}");
                }
            };

            // Assemble the panel and add directly to the parent
            btnPanel.Children.Add(btnRow1);
            btnPanel.Children.Add(apri);

            parent.Children.Add(btnPanel);
        }
        //private static void CreateLanguageRow(StackPanel parent)
        //{
        //    Grid g = new Grid { Margin = new Thickness(15, 8, 15, 8) };
        //    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        //    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        //    g.Children.Add(new TextBlock
        //    {
        //        Text = Strings.LblLanguage,
        //        FontFamily = new FontFamily("Segoe UI"),
        //        FontSize = 13,
        //        VerticalAlignment = VerticalAlignment.Center
        //    });

        //    StackPanel right = new StackPanel { Orientation = Orientation.Horizontal };
        //    Grid.SetColumn(right, 1);

        //    ComboBox cb = new ComboBox
        //    {
        //        Name = "LanguageComboBox",
        //        Width = 220,
        //        Height = 25,
        //        FontFamily = new FontFamily("Segoe UI"),
        //        FontSize = 13,
        //        VerticalAlignment = VerticalAlignment.Center
        //    };
        //    cb.Items.Add(new ComboBoxItem { Content = Strings.LangAutomatic, Tag = "" });
        //    foreach (var ci in Desktop_Frames.Localization.Strings.AvailableLanguages())
        //    {
        //        cb.Items.Add(new ComboBoxItem
        //        {
        //            Content = ci.NativeName + "  (" + ci.Name + ")",
        //            Tag = ci.Name
        //        });
        //    }
        //    cb.SelectedItem = cb.Items.OfType<ComboBoxItem>()
        //        .FirstOrDefault(i => string.Equals(i.Tag as string, SettingsManager.Language,
        //                                           StringComparison.OrdinalIgnoreCase))
        //        ?? cb.Items.OfType<ComboBoxItem>().FirstOrDefault();
        //    _languageCombo = cb;
        //    right.Children.Add(cb);

        //    Button importa = new Button
        //    {
        //        Content = Strings.BtnImportLanguagePack,
        //        MinWidth = 150,
        //        Height = 25,
        //        Padding = new Thickness(10, 0, 10, 0),
        //        Margin = new Thickness(10, 0, 0, 0),
        //        Cursor = Cursors.Hand,
        //        FontFamily = new FontFamily("Segoe UI"),
        //        FontSize = 12
        //    };
        //    importa.Click += (s, e) => ImportLanguagePack();
        //    right.Children.Add(importa);

        //    Button apri = new Button
        //    {
        //        Content = Strings.BtnOpenLanguagesFolder,
        //        MinWidth = 150,
        //        Height = 25,
        //        Padding = new Thickness(10, 0, 10, 0),
        //        Margin = new Thickness(8, 0, 0, 0),
        //        Cursor = Cursors.Hand,
        //        FontFamily = new FontFamily("Segoe UI"),
        //        FontSize = 12
        //    };
        //    apri.Click += (s, e) =>
        //    {
        //        try
        //        {
        //            System.IO.Directory.CreateDirectory(Desktop_Frames.Localization.Strings.PacksFolder);
        //            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        //            {
        //                FileName = Desktop_Frames.Localization.Strings.PacksFolder,
        //                UseShellExecute = true
        //            });
        //        }
        //        catch (Exception ex)
        //        {
        //            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI,
        //                $"Cannot open languages folder: {ex.Message}");
        //        }
        //    };
        //    right.Children.Add(apri);

        //    g.Children.Add(right);
        //    parent.Children.Add(g);
        //}

        /// <summary>
        /// Copies a .resx into the Languages folder. The file name is the
        /// culture code, so it is checked before copying: a pack called
        /// "italiano.resx" would sit there forever without ever being read.
        /// </summary>
        private static void ImportLanguagePack()
        {
            try
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = Strings.LanguagePackFilter,
                    CheckFileExists = true
                };
                if (dlg.ShowDialog() != true) return;

                string name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                try { _ = new System.Globalization.CultureInfo(name); }
                catch (System.Globalization.CultureNotFoundException)
                {
                    MessageBoxesManager.ShowOKOnlyMessageBoxFormStatic(Strings.LanguagePackBadName, Strings.SecLanguage);
                    return;
                }

                System.IO.Directory.CreateDirectory(Desktop_Frames.Localization.Strings.PacksFolder);
                System.IO.File.Copy(dlg.FileName,
                    System.IO.Path.Combine(Desktop_Frames.Localization.Strings.PacksFolder, name + ".resx"), true);
                Desktop_Frames.Localization.Strings.ReloadPacks();
                MessageBoxesManager.ShowOKOnlyMessageBoxFormStatic(Strings.Get("LanguagePackImported", name), Strings.SecLanguage);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings,
                    $"Cannot import language pack: {ex.Message}");
            }
        }

        /// <summary>
        /// Reconstructs the compiled Strings.resx file on the fly by dynamically locating the application's 
        /// embedded resource manifest and outputs it to a clean, user-editable XML (.resx) template.
        /// </summary>
        private static void ExportLanguageTemplate()
        {
            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = Strings.LanguagePackFilter,
                    FileName = "template-en.resx",
                    Title = Strings.BtnExportTemplate
                };

                if (dlg.ShowDialog() == true)
                {
                    var assembly = System.Reflection.Assembly.GetExecutingAssembly();

                    // 1. STRICT TARGETING: Filter out third-party embedded resources (like Costura/ILMerge libraries)
                    string resourceName = assembly.GetManifestResourceNames()
                        .FirstOrDefault(n => n.EndsWith("Localization.Strings.resources", StringComparison.OrdinalIgnoreCase) ||
                                             n.EndsWith("Desktop_Frames.Strings.resources", StringComparison.OrdinalIgnoreCase));

                    if (string.IsNullOrEmpty(resourceName))
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, "Export failed: Could not securely locate the base Strings resource manifest.");
                        return;
                    }

                    string baseName = resourceName.Substring(0, resourceName.Length - 10);
                    var rm = new System.Resources.ResourceManager(baseName, assembly);
                    var rs = rm.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true);

                    // 2. ENCODING SAFEGUARD: Enforce Strict UTF-8 with BOM for reliable multi-language parsing
                    using (var fs = new System.IO.FileStream(dlg.FileName, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                    using (var sw = new System.IO.StreamWriter(fs, new System.Text.UTF8Encoding(true)))
                    using (var writer = new System.Resources.ResXResourceWriter(sw))
                    {
                        if (rs != null)
                        {
                            foreach (System.Collections.DictionaryEntry entry in rs)
                            {
                                if (entry.Value is string strValue)
                                {
                                    writer.AddResource(entry.Key.ToString(), strValue);
                                }
                            }
                        }
                        writer.Generate();
                    }
                    MessageBoxesManager.ShowOKOnlyMessageBoxFormStatic(Strings.MsgTemplateExported, Strings.SecLanguage);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Cannot export language template: {ex.Message}");
            }
        }

    }
}
