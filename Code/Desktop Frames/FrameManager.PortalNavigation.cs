using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        // PORTAL FEATURE: Logic to switch folders
        public static void NavigatePortalFrame(dynamic frame, string newPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(newPath)) return;

                string frameId = frame.Id?.ToString();

                // --- BUG FIX: Pull Live frame for Accurate Base Path ---
                var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId) ?? frame;
                string? normBase = PortalPaths.Home((object)liveFrame);
                string normNew = PortalPaths.NormalizeAbsolute(newPath);

                // Update State
                if (string.Equals(normNew, normBase, StringComparison.OrdinalIgnoreCase))
                {
                    _portalNavigationStates.Remove(frameId); // We returned Home
                }
                else
                {
                    _portalNavigationStates[frameId] = normNew; // We are Deep
                }

                // Tell the Manager to switch
                var portalEntry = _portalFrames.FirstOrDefault(kvp => kvp.Key?.Id?.ToString() == frameId);
                if (portalEntry.Value != null)
                {
                    portalEntry.Value.NavigateTo(normNew);
                }

                // Update UI (Show/Hide Bar)
                var windows = System.Windows.Application.Current.Windows.OfType<NonActivatingWindow>();
                var win = windows.FirstOrDefault(w => w.Tag?.ToString() == frameId);
                if (win != null)
                {
                    RefreshPortalNavBar(win, liveFrame);
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Portal Navigation Error: {ex.Message}");
            }
        }

        internal static void SetPortalHome(object frame, string folder)
        {
            string path = PortalPaths.NormalizeAbsolute(folder);
            PortalPaths.Assign(frame, path, save: true);
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals,
                $"Portal home changed to '{path}' in profile '{ProfileManager.CurrentProfileName}'.");
            NavigatePortalFrame(frame, path);
        }





        // PORTAL FEATURE: The UI Strip [ <  Path...  ⚓ ]
        // v2.5.4 .186: Precision Alignment (Anchor under Filter)
        public static void RefreshPortalNavBar(NonActivatingWindow frameWindow, dynamic frame)
        {
            try
            {
                var border = frameWindow.Content as Border;
                var dockPanel = border?.Child as DockPanel;
                if (dockPanel == null) return;

                if (frame.ItemsType?.ToString() != "Portal") return;

                string frameId = frame.Id?.ToString();
                var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId) ?? frame;
                string? normBase = PortalPaths.Home((object)liveFrame);
                string? normCurrent = _portalNavigationStates.GetValueOrDefault(frameId) ?? normBase;

                bool isNavigating = normCurrent != null && !string.Equals(normCurrent, normBase, StringComparison.OrdinalIgnoreCase);

                // 1. Locate existing bar
                var existingBar = dockPanel.Children.OfType<Grid>().FirstOrDefault(g => g.Tag?.ToString() == "PORTAL_NAV_BAR");

                if (!isNavigating)
                {
                    if (existingBar != null) dockPanel.Children.Remove(existingBar);
                    return;
                }

                // Generate Display Path
                string displayPath = new DirectoryInfo(normCurrent!).Name;
                if (normBase != null && PortalPaths.RelativeFor(normCurrent!, normBase) is { } relative)
                {
                    string rootName = new DirectoryInfo(normBase).Name;
                    displayPath = Path.Combine(rootName, relative);
                }

                // 2. BULLETPROOF UPDATE: Inject Data Directly Instead of Destroying
                // By targeting the grid columns directly, we completely avoid WPF rendering caches and stale closures.
                if (existingBar != null && existingBar.Children.Count >= 3)
                {
                    if (existingBar.Children[0] is Button btnBack) btnBack.Tag = normCurrent;
                    if (existingBar.Children[1] is TextBlock lblPath)
                    {
                        lblPath.Text = displayPath;
                        lblPath.ToolTip = normCurrent;
                    }
                    if (existingBar.Children[2] is Button btnSetBase) btnSetBase.Tag = normCurrent;

                    return; // Done! UI is instantly updated.
                }

                // 3. CREATE NEW BAR (First time only)
                Grid navGrid = new Grid
                {
                    Tag = "PORTAL_NAV_BAR",
                    Height = 24,
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(60, 0, 0, 0)),
                    Margin = new Thickness(5, 0, 35, 2)
                };

                navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
                navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });

                Button newBtnBack = new Button
                {
                    Content = "‹",
                    Tag = normCurrent, // Stores state dynamically
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = System.Windows.Media.Brushes.Transparent,
                    Foreground = System.Windows.Media.Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    ToolTip = Strings.TooltipGoUp
                };
                newBtnBack.Click += (s, e) =>
                {
                    if (s is Button btn && btn.Tag != null)
                    {
                        string parentPath = System.IO.Directory.GetParent(btn.Tag.ToString())?.FullName;
                        if (!string.IsNullOrEmpty(parentPath))
                            NavigatePortalFrame(liveFrame, parentPath);
                    }
                };

                TextBlock newLblPath = new TextBlock
                {
                    Text = displayPath,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = normCurrent,
                    Margin = new Thickness(5, 0, 5, 0)
                };

                Button newBtnSetBase = new Button
                {
                    Content = "⚓",
                    Tag = normCurrent, // Stores state dynamically
                    FontSize = 10,
                    Background = System.Windows.Media.Brushes.Transparent,
                    Foreground = System.Windows.Media.Brushes.Orange,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    ToolTip = Strings.TooltipSetHome
                };
                newBtnSetBase.Click += (s, e) =>
                {
                    if (s is Button btn && btn.Tag != null)
                    {
                        string target = btn.Tag.ToString();
                        if (MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.Get("MsgConfirmSetPortalHome", target), Strings.DlgUpdatePortalFrame))
                        {
                            try
                            {
                                if (FrameDataManager.FindFrameById(frameId) is object live)
                                    SetPortalHome(live, target);
                            }
                            catch (Exception ex)
                            {
                                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgSaveChangesFailed", ex.Message), Strings.DlgError);
                            }
                        }
                    }
                };

                navGrid.Children.Add(newBtnBack); Grid.SetColumn(newBtnBack, 0);
                navGrid.Children.Add(newLblPath); Grid.SetColumn(newLblPath, 1);
                navGrid.Children.Add(newBtnSetBase); Grid.SetColumn(newBtnSetBase, 2);

                DockPanel.SetDock(navGrid, Dock.Top);

                int insertIndex = 0;
                bool titleFound = false;
                for (int i = 0; i < dockPanel.Children.Count; i++)
                {
                    if (dockPanel.Children[i] is Grid g && g.Children.OfType<TextBlock>().Any(tb => tb.Name == "FrameLockIcon"))
                    {
                        insertIndex = i + 1;
                        titleFound = true;
                        break;
                    }
                }
                if (!titleFound) insertIndex = 1;
                if (insertIndex > dockPanel.Children.Count) insertIndex = dockPanel.Children.Count;

                dockPanel.Children.Insert(insertIndex, navGrid);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error refreshing Nav Bar: {ex.Message}");
            }
        }



















        public static void ShowPortalToast(NonActivatingWindow win, string message)
        {
            if (win.Content is not Border frame || AdornerLayer.GetAdornerLayer(frame) is not { } layer)
                return;

            var previous = layer.GetAdorners(frame)?.OfType<PortalToast>().FirstOrDefault();
            if (previous != null) layer.Remove(previous);

            var toast = new PortalToast(frame, message);
            layer.Add(toast);
            var animation = new DoubleAnimationUsingKeyFrames();
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1500))));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
            animation.Completed += (_, _) =>
            {
                if (VisualTreeHelper.GetParent(toast) == layer) layer.Remove(toast);
            };
            toast.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        private sealed class PortalToast : Adorner
        {
            private readonly Border toast;

            internal PortalToast(Border frame, string message) : base(frame)
            {
                IsHitTestVisible = false;
                toast = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(224, 30, 30, 30)),
                    CornerRadius = new CornerRadius(15), Padding = new Thickness(15, 6, 15, 6),
                    Child = new TextBlock
                    {
                        Text = message, Foreground = Brushes.White, FontSize = 12,
                        FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
                    }
                };
                AddVisualChild(toast);
            }

            protected override int VisualChildrenCount => 1;
            protected override Visual GetVisualChild(int index) => toast;

            protected override Size MeasureOverride(Size constraint)
            {
                Size frameSize = AdornedElement.RenderSize;
                toast.Measure(new Size(Math.Max(0, frameSize.Width - 16), frameSize.Height));
                return frameSize;
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                Size size = toast.DesiredSize;
                toast.Arrange(new Rect(Math.Max(0, (finalSize.Width - size.Width) / 2),
                    Math.Max(0, finalSize.Height - size.Height - 12), size.Width, size.Height));
                return finalSize;
            }
        }
    }
}
