using Desktop_Frames.Localization;
using Desktop_Frames.Plugins;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static TextBlock CreateFrameHeartIcon(dynamic frame, TextBox titletb, Action commitRename)
        {
            //  Add heart symbol in top-left corner
            string MenuSymbol = "♥";

            if (SettingsManager.MenuIcon == 0)
            {
                MenuSymbol = "♥";

            }
            else if (SettingsManager.MenuIcon == 1)
            {
                MenuSymbol = "☰";
            }
            else if (SettingsManager.MenuIcon == 2)
            {
                MenuSymbol = "≣";
            }
            else if (SettingsManager.MenuIcon == 3)
            {
                MenuSymbol = "𓃑";
            }

            TextBlock heart = new TextBlock
            {
                // Text = "♥",

                Name = "FrameMenuIcon", // New! Name
                Text = MenuSymbol,
                FontSize = 22,
                Foreground = System.Windows.Media.Brushes.White, // Match title and icon text color
                Margin = new Thickness(5, -3, 0, 0), // Position top-left, aligned with title
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand,
                Opacity = (double)SettingsManager.MenuTintValue / 100 // 0.3 // Lower tint by default

            };

            _heartTextBlocks[frame] = heart;



            // Create and assign heart ContextMenu using centralized builder

            heart.ContextMenu = BuildHeartContextMenu(frame, false); // Normal menu by default
                                                                     //// Handle left-click to open heart context menu
                                                                     //heart.MouseLeftButtonDown += (s, e) =>
                                                                     //{
                                                                     // if (e.ChangedButton == MouseButton.Left && heart.ContextMenu != null)
                                                                     // {
                                                                     // heart.ContextMenu.IsOpen = true;
                                                                     // e.Handled = true;
                                                                     // }
                                                                     //};
                                                                     // Handle left-click to open heart context menu
            heart.MouseLeftButtonDown += (s, e) =>
            {


                // FIX: Directly call CommitRename logic
                if (titletb.IsVisible)
                {
                    commitRename();
                    return;
                }


                if (e.ChangedButton == MouseButton.Left && heart.ContextMenu != null)
                {
                    // Check if Ctrl is pressed for extended menu
                    bool isCtrlPressed = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                    // DEBUG: Log the Ctrl state
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                        $"Heart clicked - Ctrl pressed: {isCtrlPressed}");
                    // Rebuild context menu based on Ctrl state
                    heart.ContextMenu = BuildHeartContextMenu(frame, isCtrlPressed);
                    (Window.GetWindow(heart) as NonActivatingWindow)?.HeaderAppearance?.WatchHeartMenu(heart.ContextMenu);
                    heart.ContextMenu.IsOpen = true;
                    e.Handled = true;
                }
            };

            return heart;
        }

        // Builds the heart ContextMenu for a frame with consistent items and dynamic state
        // v2.5.4 .183: Swapped Tabs/Delete position for better UX safety
        private static ContextMenu BuildHeartContextMenu(dynamic frame, bool showTabsOption = false)
        {
            // DEBUG: Log menu building
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                $"Building heart context menu for frame '{frame.Title}'");

            var menu = new FrameContextMenu((object)frame);

            HeartMenuDismissal.Attach(menu, CoreUtilities.GetCursorPosition);

            // About item
            var aboutItem = new MenuItem { Header = Strings.MenuAbout };
            aboutItem.Click += (s, e) => AboutFormManager.ShowAboutForm();
            menu.Items.Add(aboutItem);

            // Options item
            var optionsItem = new MenuItem { Header = Strings.MenuOptions };
            optionsItem.Click += (s, e) => OptionsFormManager.ShowOptionsFormFromMenu(
                (Keyboard.Modifiers & ModifierKeys.Control) != 0);
            menu.Items.Add(optionsItem);

            // Separator
            menu.Items.Add(new Separator());

            // New frame items
            var newFrameItem = new MenuItem { Header = Strings.MenuNewFrame };
            newFrameItem.Click += (s, e) =>
            {
                var mousePosition = System.Windows.Forms.Cursor.Position;
                CreateNewFrame("", "Data", mousePosition.X, mousePosition.Y);
            };
            menu.Items.Add(newFrameItem);

            var newPortalFrameItem = new MenuItem { Header = Strings.MenuNewPortalFrame };
            newPortalFrameItem.Click += (s, e) =>
            {
                var mousePosition = System.Windows.Forms.Cursor.Position;
                CreateNewFrame("New Portal Frame", "Portal", mousePosition.X, mousePosition.Y);
            };
            menu.Items.Add(newPortalFrameItem);

            MenuItem newNoteFrameItem = new MenuItem { Header = Strings.MenuNewNoteFrame };
            newNoteFrameItem.Click += (s, e) =>
            {
                var mousePosition = System.Windows.Forms.Cursor.Position;
                CreateNewFrame("", "Note", mousePosition.X, mousePosition.Y);
            };
            menu.Items.Add(newNoteFrameItem);

            // --- NEW: Tiered Dynamic Plugin Menu ---
            if (SettingsManager.PluginAvailabilityLevel > 0)
            {
                var addPluginMenu = new MenuItem { Header = Strings.MenuAddPlugin };
                var availablePlugins = PluginManager.GetAvailablePlugins();

                if (availablePlugins != null && availablePlugins.Count > 0)
                {
                    foreach (var plugin in availablePlugins)
                    {
                        string pId = plugin.Key;
                        var pluginItem = new MenuItem { Header = plugin.Value };
                        pluginItem.Click += (s, e) =>
                        {
                            var mousePosition = System.Windows.Forms.Cursor.Position;
                            CreateNewFrame(plugin.Value, "Plugin", mousePosition.X, mousePosition.Y, pluginId: pId);
                        };
                        addPluginMenu.Items.Add(pluginItem);
                    }
                }
                else
                {
                    addPluginMenu.Items.Add(new MenuItem { Header = Strings.MenuNoPluginsAvailable, IsEnabled = false });
                }
                menu.Items.Add(addPluginMenu);
            }
            // If PluginAvailabilityLevel == 0, the menu option is completely hidden.
            // --------------------------------

            menu.Items.Add(new Separator());

            // --- REORDERED: Tabs Option First ---
            // TABS FEATURE (Native Checkbox Logic)
            bool isDataFrame = frame.ItemsType?.ToString() == "Data";
            if (isDataFrame)
            {
                bool tabsEnabled = frame.TabsEnabled?.ToString().ToLower() == "true";

                var enableTabsItem = new MenuItem
                {
                    Header = Strings.MenuEnableTabs,
                    IsCheckable = true,   // Shows checkbox gutter
                    IsChecked = tabsEnabled // Visual checkmark
                };

                enableTabsItem.Click += (s, e) => ToggleFrameTabs(frame);
                menu.Items.Add(enableTabsItem);

                // Separator AFTER tabs to separate it from the Delete option
                menu.Items.Add(new Separator());
            }

            // --- REORDERED: Delete Option Second ---
            // Delete this frames
            var deleteThisFrame = new MenuItem { Header = Strings.MenuDeleteThisFrame };
            deleteThisFrame.Click += (s, e) =>
            {
                bool result = MessageBoxesManager.ShowCustomMessageBoxForm();
                if (result == true)
                {
                    if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;
                    if (SettingsManager.ExportShortcutsOnFrameDeletion && frame.ItemsType?.ToString() == "Data")
                    {
                        ExportAllIconsToDesktop(frame, false);
                    }

                    string? deletedId = frame.Id?.ToString();
                    object deletedFrame = GetFrameData().FirstOrDefault(f => f.Id?.ToString() == deletedId) ?? frame;
                    try { DeletedFrameRecovery.Delete(deletedFrame, ProfileManager.CurrentProfileDir); }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Frame deletion failed: {ex.Message}");
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgSaveChangesFailed", ex.Message), Strings.DlgError);
                        return;
                    }
                    CloseDeletedFrame(frame, deletedId);
                }
            };
            menu.Items.Add(deleteThisFrame);

            menu.Items.Add(new Separator());

            // Export/Import Group
            var exportItem = new MenuItem { Header = Strings.MenuExportThisFrame };
            exportItem.Click += (s, e) => BackupManager.ExportFrame(frame);
            menu.Items.Add(exportItem);

            var importItem = new MenuItem { Header = Strings.MenuImportFrame };
            importItem.Click += (s, e) => BackupManager.ImportFrame();
            menu.Items.Add(importItem);

            // Restore frame item
            var restoreItem = new MenuItem
            {
                Header = Strings.MenuRestoreLastDeleted,
                Visibility = BackupManager.IsRestoreAvailable ? Visibility.Visible : Visibility.Collapsed
            };
            restoreItem.Click += (s, e) => BackupManager.RestoreLastDeletedFrame();
            menu.Items.Add(restoreItem);

            // Separator
            menu.Items.Add(new Separator());

            // Exit item
            var exitItem = new MenuItem { Header = Strings.MenuExit };
            exitItem.Click += (s, e) => App.RequestShutdown();
            menu.Items.Add(exitItem);

            return menu;
        }



      
        internal static void CloseDeletedFrame(object frame, string? id)
        {
            _heartTextBlocks.Remove(frame);
            if (!string.IsNullOrEmpty(id))
            {
                if (_autoRollTimers.Remove(id, out var timer)) timer.Stop();
                _autoRolledFrames.Remove(id);
                _portalNavigationStates.Remove(id);

                var portal = _portalFrames.FirstOrDefault(entry => entry.Key?.Id?.ToString() == id);
                if (portal.Value != null)
                {
                    portal.Value.Dispose();
                    _portalFrames.Remove(portal.Key);
                }

                var window = Application.Current.Windows.OfType<NonActivatingWindow>()
                    .FirstOrDefault(candidate => candidate.Tag?.ToString() == id);
                if (window != null)
                {
                    TrayManager.ForgetDeletedFrame(window);
                    window.Close();
                }
            }
            UpdateAllHeartContextMenus();
        }

        // Updates all heart ContextMenus across all frames using stored TextBlock references
        public static void UpdateAllHeartContextMenus()
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                foreach (var entry in _heartTextBlocks)
                {
                    var frame = entry.Key;
                    var heart = entry.Value;
                    if (heart != null)
                    {
                        // heart.ContextMenu = BuildHeartContextMenu(frame);
                        heart.ContextMenu = BuildHeartContextMenu(frame, false); // Normal menu by default
                        (Window.GetWindow(heart) as NonActivatingWindow)?.HeaderAppearance?.WatchHeartMenu(heart.ContextMenu);
                    }
                }
            });
        }

    }
}
