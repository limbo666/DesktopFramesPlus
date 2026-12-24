using IWshRuntimeLibrary;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        public static void UpdateOptionsAndClickEvents()
        {


            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Updating options, new singleClickToLaunch={SettingsManager.SingleClickToLaunch}");

            // Update _options
            _options = new
            {
                IsSnapEnabled = SettingsManager.IsSnapEnabled,
                ShowBackgroundImageOnPortalFences = SettingsManager.ShowBackgroundImageOnPortalFrames,
                Showintray = SettingsManager.ShowInTray,
                EnableSounds = SettingsManager.EnableSounds,
                TintValue = SettingsManager.TintValue,
                MenuTintValue = SettingsManager.MenuTintValue,
                MenuIcon = SettingsManager.MenuIcon,
                LockIcon = SettingsManager.LockIcon,
                SelectedColor = SettingsManager.SelectedColor,
                IsLogEnabled = SettingsManager.IsLogEnabled,
                singleClickToLaunch = SettingsManager.SingleClickToLaunch,
                LaunchEffect = SettingsManager.LaunchEffect,
                CheckNetworkPaths = false // Keep this as is
            };


            if (System.Windows.Application.Current != null)
            {

                // Force UI update on the main thread
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                int updatedItems = 0;
                foreach (var win in System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>())
                {
                    var wpcont = ((win.Content as Border)?.Child as DockPanel)?.Children
                        .OfType<ScrollViewer>().FirstOrDefault()?.Content as WrapPanel;
                    if (wpcont != null)
                    {
                        foreach (var sp in wpcont.Children.OfType<StackPanel>())
                        {
                            string path = sp.Tag as string;
                            if (!string.IsNullOrEmpty(path))
                            {
                                bool isFolder = Directory.Exists(path) ||
                                    (System.IO.Path.GetExtension(path).ToLower() == ".lnk" &&
                                     Directory.Exists(Utility.GetShortcutTarget(path)));
                                string arguments = null;
                                if (System.IO.Path.GetExtension(path).ToLower() == ".lnk")
                                {
                                    WshShell shell = new WshShell();
                                    IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(path);
                                    arguments = shortcut.Arguments;
                                }
                                ClickEventAdder(sp, path, isFolder, arguments);
                                updatedItems++;
                            }
                        }
                    }
                }
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Updated click events for {updatedItems} items");
            });
            }
            else
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, "Application.Current is null, cannot update icon.");
            }
        }


        public static void ClickEventAdder(StackPanel sp, string path, bool isFolder, string arguments = null)
        {
            // Store only path, isFolder, and arguments in Tag
            sp.Tag = new { FilePath = path, IsFolder = isFolder, Arguments = arguments };

            // --- HANG FIX 1 (Startup): Removed synchronous Utility.GetShortcutTarget(path) from here. ---
            // The folder double-check is deferred until the exact moment of clicking to prevent startup freezing.
            bool isShortcut = System.IO.Path.GetExtension(path).ToLower() == ".lnk";
            bool isInternal = FrameCommandItem.IsInternal(path);

            // Drag without a modifier: a press becomes a drag only after the pointer has moved far enough.
            System.Windows.Point? pressedAt = null;
            bool launchOnRelease = false;

            // --- NAMED LOCAL FUNCTIONS FOR EVENTS ---
            void MouseDownHandler(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left) return;

                // Runtime Correction for Extension Mismatch
                if (!isInternal && !System.IO.File.Exists(path) && !System.IO.Directory.Exists(path))
                {
                    if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        string potentialUrlPath = System.IO.Path.ChangeExtension(path, ".url");
                        if (System.IO.File.Exists(potentialUrlPath))
                        {
                            path = potentialUrlPath;
                        }
                    }
                }

                pressedAt = null;
                launchOnRelease = false;

                // DRAG MODIFIER AND PORTAL CTRL + CLICK LOGIC
                bool controlHeld = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
                bool dragKeyHeld = SettingsManager.IconDragModifier != IconDragModifier.None && IconDragOptions.IsHeld();
                if (controlHeld || dragKeyHeld)
                {
                    NonActivatingWindow win = FindVisualParent<NonActivatingWindow>(sp);
                    string frameId = win?.Tag?.ToString();
                    dynamic frame = null;
                    if (!string.IsNullOrEmpty(frameId))
                        frame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);

                    if (controlHeld && frame != null && frame.ItemsType?.ToString() == "Portal")
                    {
                        // Safe resolution for Portal frames
                        bool isPortalFolder = isFolder;
                        if (!isPortalFolder && isShortcut)
                        {
                            try { isPortalFolder = System.IO.Directory.Exists(Utility.GetShortcutTarget(path)); } catch { }
                        }

                        if (isPortalFolder)
                        {
                            NavigatePortalFrame(frame, path);
                            e.Handled = true;
                            return;
                        }
                        else
                        {
                            e.Handled = true;
                            return;
                        }
                    }

                    if (dragKeyHeld)
                    {
                        System.Windows.Point mousePosition = e.GetPosition(sp);
                        IconDragDropManager.StartIconDrag(sp, mousePosition);
                        e.Handled = true;
                        return;
                    }
                }

                bool singleClickToLaunch = SettingsManager.SingleClickToLaunch;

                if (SettingsManager.IconDragModifier == IconDragModifier.None && e.ClickCount == 1 &&
                    IconDragDropManager.CanDrag(sp))
                {
                    pressedAt = e.GetPosition(sp);
                    launchOnRelease = singleClickToLaunch;
                    if (launchOnRelease) e.Handled = true;
                    return;
                }

                if ((singleClickToLaunch && e.ClickCount == 1) || (!singleClickToLaunch && e.ClickCount == 2))
                {
                    e.Handled = true; // Mark handled immediately so the UI thread is freed
                    BeginLaunch();
                }
            }

            void BeginLaunch()
            {
                if (isInternal)
                {
                    RunFrameCommand(sp, path);
                    return;
                }

                // --- HANG FIX 2 (Click): Move network resolution to an STA Background Thread ---
                System.Threading.Thread launchThread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        bool isShortcutLocal = System.IO.Path.GetExtension(path).ToLower() == ".lnk";
                        bool targetExists;
                        string resolvedPath = path;
                        bool dynamicIsFolder = isFolder;

                        if (isShortcutLocal)
                        {
                            resolvedPath = FilePathUtilities.GetShortcutTargetUnicodeSafe(path);
                            if (string.IsNullOrEmpty(resolvedPath))
                            {
                                targetExists = false;
                            }
                            else
                            {
                                targetExists = dynamicIsFolder ? System.IO.Directory.Exists(resolvedPath) : System.IO.File.Exists(resolvedPath);
                                if (!dynamicIsFolder && System.IO.Directory.Exists(resolvedPath))
                                {
                                    dynamicIsFolder = true;
                                    targetExists = true;
                                }
                            }
                        }
                        else
                        {
                            targetExists = dynamicIsFolder ? System.IO.Directory.Exists(path) : System.IO.File.Exists(path);
                        }

                        bool isNativeLink = false;
                        string scrapedPath = null;

                        if (!targetExists && isShortcutLocal)
                        {
                            isNativeLink = ShellShortcutDrop.IsNativeShortcut(path);
                            if (!isNativeLink)
                            {
                                try { scrapedPath = GetScrapedNetworkPath(path); } catch { }
                                if (!string.IsNullOrEmpty(scrapedPath))
                                {
                                    targetExists = true;
                                }
                            }
                        }


                        if (!targetExists && !isNativeLink) return;
                        // NEEDS TO BE TESTED AND VERIFIED
                        // Safely send the launch command back to the main UI thread once resolved
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            // --- THE SMART WORKAROUND: SELF-HEALING UI ---
                            // If the user clicks a dead icon and it successfully resolves,
                            // we force the UI to instantly refresh the icon image to the "Alive" state!
                            var image = FindTileImage(sp);
                            if (image?.LastCheck is { Broken: true } previous)
                            {
                                image.LastCheck = (previous.Write, false);
                                _iconStates[path] = (previous.Write, false);
                                image.RefreshArtwork();
                            }

                            LaunchItem(sp, path, dynamicIsFolder, arguments);
                        }));
                    }
                    catch (Exception ex)
                    {
                        // FOR SAFETY REASONS WE KEEP IN COMMENT PREVIOUS APPROACH

                        //    if (!targetExists && !isStoreApp) return;

                        //    // Safely send the launch command back to the main UI thread once resolved
                        //    System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                        //    {
                        //        LaunchItem(sp, path, dynamicIsFolder, arguments);
                        //    }));
                        //}
                        //catch (Exception ex)
                        //{



                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Error checking target existence: {ex.Message}");
                    }
                });

                launchThread.SetApartmentState(System.Threading.ApartmentState.STA);
                launchThread.IsBackground = true;
                launchThread.Start();
            }

            void MouseMoveHandler(object sender, MouseEventArgs e)
            {
                if (pressedAt is { } start)
                {
                    if (e.LeftButton != MouseButtonState.Pressed)
                    {
                        pressedAt = null;
                        launchOnRelease = false;
                    }
                    else if (IconDragOptions.PassedThreshold(start, e.GetPosition(sp)))
                    {
                        pressedAt = null;
                        launchOnRelease = false;
                        if (!IconDragDropManager.IsDragging) IconDragDropManager.StartIconDrag(sp, start);
                    }
                }
                if (IconDragDropManager.IsLocalDragging)
                {
                    try
                    {
                        System.Windows.Point screenPosition = sp.PointToScreen(e.GetPosition(sp));
                        IconDragDropManager.HandleDragMove(screenPosition);
                    }
                    catch { }
                }
            }

            void MouseUpHandler(object sender, MouseButtonEventArgs e)
            {
                bool launch = pressedAt != null && launchOnRelease;
                pressedAt = null;
                launchOnRelease = false;
                if (launch && !IconDragDropManager.IsDragging)
                {
                    e.Handled = true;
                    BeginLaunch();
                    return;
                }
                if (IconDragDropManager.IsLocalDragging)
                {
                    try
                    {
                        WrapPanel wrapPanel = FindVisualParent<WrapPanel>(sp);
                        if (wrapPanel != null)
                        {
                            System.Windows.Point finalPosition = e.GetPosition(wrapPanel);
                            IconDragDropManager.CompleteDrag(finalPosition);
                        }
                        else IconDragDropManager.CancelDrag();
                        e.Handled = true;
                    }
                    catch
                    {
                        IconDragDropManager.CancelDrag();
                    }
                }
            }

            void KeyUpHandler(object sender, KeyEventArgs e)
            {
                if (IconDragDropManager.IsLocalDragging && !IconDragOptions.IsHeld())
                {
                    IconDragDropManager.CancelDrag();
                    e.Handled = true;
                }
            }

            // --- SAFELY REMOVE PREVIOUS HANDLERS (WPF APPROACH) ---
            sp.RemoveHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(MouseDownHandler));
            sp.RemoveHandler(UIElement.MouseMoveEvent, new MouseEventHandler(MouseMoveHandler));
            sp.RemoveHandler(UIElement.MouseLeaveEvent, new MouseEventHandler(MouseMoveHandler));
            sp.RemoveHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler(MouseUpHandler));
            sp.RemoveHandler(UIElement.KeyUpEvent, new KeyEventHandler(KeyUpHandler));

            // --- ATTACH FRESH HANDLERS ---
            sp.MouseLeftButtonDown += MouseDownHandler;
            sp.MouseMove += MouseMoveHandler;
            sp.MouseLeave += MouseMoveHandler; // a fast pull can leave the tile between two move events
            sp.MouseLeftButtonUp += MouseUpHandler;
            sp.KeyUp += KeyUpHandler;
        }
    }
}
