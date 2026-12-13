using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    public static partial class TabManager
    {
        // TABS FEATURE: Dynamically refresh the tab strip UI (Ghost Arrows)
        // v2.5. 4.181: Adds smart left/right chevrons that appear only when tabs are hidden.
        public static void RefreshTabStripUI(NonActivatingWindow frameWindow, dynamic frame)
        {
            try
            {
                var border = frameWindow.Content as Border;
                var dockPanel = border?.Child as DockPanel;
                if (dockPanel == null) return;

                // 1. CAPTURE SCROLL STATE
                double previousScrollOffset = 0;
                var oldContainer = dockPanel.Children.OfType<Grid>()
                    .FirstOrDefault(g => g.Tag?.ToString() == "TAB_STRIP_CONTAINER");
                if (oldContainer != null)
                {
                    var oldScroll = oldContainer.Children.OfType<ScrollViewer>().FirstOrDefault();
                    if (oldScroll != null) previousScrollOffset = oldScroll.HorizontalOffset;
                }

                // 2. CLEANUP
                var existingStrips = dockPanel.Children.OfType<FrameworkElement>()
                    .Where(c => c is Grid g && g.Tag?.ToString() == "TAB_STRIP_CONTAINER" ||
                                c is StackPanel sp && sp.Height == 20)
                    .ToList();
                foreach (var oldStrip in existingStrips) dockPanel.Children.Remove(oldStrip);

                // 3. CHECK ENABLED
                bool tabsEnabled = frame.TabsEnabled?.ToString().ToLower() == "true";
                if (!tabsEnabled) return;

                // 5. CREATE NEW GRID STRUCTURE
                // Cols: [LeftArrow] [ScrollViewer*] [RightArrow] [PlusButton]
                var containerGrid = new TabHeaderStrip()
                {
                    Tag = "TAB_STRIP_CONTAINER",
                    Height = 20,
                    Margin = new Thickness(0, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Top
                };

                containerGrid.ApplyTheme(Utility.GetFrameThemeColor(
                    Framemanager.ReadFrameSetting((object)frame, "CustomColor")));

                containerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 0: Left Arrow
                containerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 1: Tabs
                containerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 2: Right Arrow
                containerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 3: Plus Button

                // 6. CREATE SCROLLVIEWER
                ScrollViewer scrollViewer = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    PanningMode = PanningMode.HorizontalOnly,
                    CanContentScroll = true
                };

                scrollViewer.PreviewMouseWheel += (s, e) =>
                {
                    if (e.Delta > 0) scrollViewer.LineLeft();
                    else scrollViewer.LineRight();
                    e.Handled = true;
                };

                StackPanel tabStack = new StackPanel { Orientation = Orientation.Horizontal };
                scrollViewer.Content = tabStack;

                // 7. CREATE GHOST ARROWS
                TextBlock leftArrow = new TextBlock
                {
                    Text = "‹", // Elegant chevron
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, -2, 2, 0), // Slight nudge up
                    Visibility = Visibility.Collapsed // Hidden by default
                };
                leftArrow.SetResourceReference(TextBlock.ForegroundProperty, TabHeaderStrip.ArrowBrush);
                leftArrow.MouseLeftButtonDown += (s, e) => { scrollViewer.LineLeft(); e.Handled = true; };

                TextBlock rightArrow = new TextBlock
                {
                    Text = "›",
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, -2, 2, 0),
                    Visibility = Visibility.Collapsed
                };
                rightArrow.SetResourceReference(TextBlock.ForegroundProperty, TabHeaderStrip.ArrowBrush);
                rightArrow.MouseLeftButtonDown += (s, e) => { scrollViewer.LineRight(); e.Handled = true; };

                // 8. WIRE UP SCROLL LOGIC
                // This updates visibility whenever the scroll position or size changes
                scrollViewer.ScrollChanged += (s, e) =>
                {
                    // Only show left if we have scrolled right
                    leftArrow.Visibility = scrollViewer.HorizontalOffset > 0
                        ? Visibility.Visible : Visibility.Collapsed;

                    // Only show right if there is scrollable content remaining
                    rightArrow.Visibility = scrollViewer.HorizontalOffset < scrollViewer.ScrollableWidth
                        ? Visibility.Visible : Visibility.Collapsed;
                };

                // Add Elements to Grid
                containerGrid.Children.Add(leftArrow); Grid.SetColumn(leftArrow, 0);
                containerGrid.Children.Add(scrollViewer); Grid.SetColumn(scrollViewer, 1);
                containerGrid.Children.Add(rightArrow); Grid.SetColumn(rightArrow, 2);

                // 9. POPULATE TABS
                var tabs = frame.Tabs as JArray ?? new JArray();
                int currentTab = Convert.ToInt32(frame.CurrentTab?.ToString() ?? "0");

                for (int i = 0; i < tabs.Count; i++)
                {
                    var tab = tabs[i] as JObject;
                    if (tab == null) continue;

                    string tabName = tab["TabName"]?.ToString() ?? $"Tab {i + 1}";
                    bool isActiveTab = (i == currentTab);
                    int capturedIndex = i;

                    Button tabButton = new Button
                    {
                        Content = tabName,
                        Tag = i,
                        Height = 18,
                        MinWidth = 50,
                        Margin = new Thickness(1, 0, 1, 0),
                        Padding = new Thickness(10, 0, 10, 0),
                        FontSize = 11,
                        FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                        Cursor = Cursors.Hand,
                        Focusable = false
                    };

                    TabHeaderStrip.InitializeTab(tabButton, isActiveTab);

                    tabButton.PreviewMouseLeftButtonDown += (s, e) =>
                    {
                        frameWindow.Focus();
                        System.Windows.Input.Keyboard.ClearFocus();

                        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                        {
                            e.Handled = true;
                            RenameTab(frame, capturedIndex, frameWindow);
                        }
                        else
                        {
                            SwitchTabByFrame(frame, capturedIndex, frameWindow);
                            e.Handled = true;
                        }
                    };

                    tabButton.PreviewMouseRightButtonDown += (s, e) => SwitchTabByFrame(frame, capturedIndex, frameWindow);

                    // Context Menu
                    ContextMenu tabContextMenu = new FrameContextMenu((object)frame);

                    MenuItem miAddTab = new MenuItem { Header = Strings.TabAddNew };
                    MenuItem miRenameTab = new MenuItem { Header = Strings.TabRename };
                    MenuItem miDeleteTab = new MenuItem { Header = Strings.DeleteTabTitle };
                    MenuItem miMoveLeft = new MenuItem { Header = Strings.TabMoveLeft };
                    MenuItem miMoveRight = new MenuItem { Header = Strings.TabMoveRight };

                    tabContextMenu.Items.Add(miAddTab);
                    tabContextMenu.Items.Add(new Separator());
                    tabContextMenu.Items.Add(miRenameTab);
                    tabContextMenu.Items.Add(miDeleteTab);
                    tabContextMenu.Items.Add(new Separator());
                    tabContextMenu.Items.Add(miMoveLeft);
                    tabContextMenu.Items.Add(miMoveRight);

                    miAddTab.Click += (s, e) => AddNewTab(frame, frameWindow);
                    miRenameTab.Click += (s, e) => RenameTab(frame, capturedIndex, frameWindow);
                    miDeleteTab.Click += (s, e) => DeleteTab(frame, capturedIndex, frameWindow);
                    miMoveLeft.Click += (s, e) => MoveTab(frame, capturedIndex, -1, frameWindow);
                    miMoveRight.Click += (s, e) => MoveTab(frame, capturedIndex, 1, frameWindow);

                    tabContextMenu.Opened += (s, e) =>
                    {
                        miMoveLeft.IsEnabled = capturedIndex > 0;
                        miMoveRight.IsEnabled = capturedIndex < tabs.Count - 1;
                    };

                    tabButton.ContextMenu = tabContextMenu;
                    tabStack.Children.Add(tabButton);
                }

                // 10. POPULATE PINNED [+] BUTTON
                Button addTabButton = new Button
                {
                    Content = "+",
                    Tag = "ADD_TAB",
                    Height = 18,
                    Width = 25,
                    Margin = new Thickness(3, 0, 1, 0),
                    FontSize = 12,
                    Padding = new Thickness(0),
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = Strings.TabAddNewHint, // Updated Tooltip
                    Focusable = false
                };

                addTabButton.Style = TabHeaderStrip.AddStyle;

                bool isAddingTab = false;
                addTabButton.PreviewMouseLeftButtonDown += async (s, e) =>
                {
                    frameWindow.Focus();
                    e.Handled = true;

                    // --- NEW IMPORT LOGIC ---
                    if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                    {
                        // Advanced: Import Tab
                        ImportTabManager.HandleImportRequest(frame, frameWindow);
                        return;
                    }
                    // ------------------------

                    if (isAddingTab) return;
                    isAddingTab = true;
                    try { AddNewTab(frame, frameWindow); }
                    finally { await System.Threading.Tasks.Task.Delay(500); isAddingTab = false; }
                };

                containerGrid.Children.Add(addTabButton);
                Grid.SetColumn(addTabButton, 3); // Col 3 is for the Button

                // 11. SURGICAL INSERTION
                DockPanel.SetDock(containerGrid, Dock.Top);

                int insertIndex = 0;
                bool titleFound = false;
                for (int i = 0; i < dockPanel.Children.Count; i++)
                {
                    if (dockPanel.Children[i] is Grid g)
                    {
                        if (g.Children.OfType<TextBlock>().Any(tb => tb.Name == "FrameLockIcon"))
                        {
                            insertIndex = i + 1;
                            titleFound = true;
                            break;
                        }
                    }
                }
                if (!titleFound) insertIndex = 0;

                if (insertIndex < dockPanel.Children.Count &&
                    dockPanel.Children[insertIndex] is Grid potentialFilter &&
                    potentialFilter.Children.OfType<ComboBox>().Any())
                {
                    insertIndex++;
                }

                if (insertIndex > dockPanel.Children.Count) insertIndex = dockPanel.Children.Count;
                dockPanel.Children.Insert(insertIndex, containerGrid);

                // 12. RESTORE SCROLL (Async to allow layout pass)
                if (previousScrollOffset > 0)
                {
                    frameWindow.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
                    {
                        scrollViewer.ScrollToHorizontalOffset(previousScrollOffset);
                    }));
                }

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameUpdate, "Refreshed Tab Strip with Ghost Arrows");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameUpdate, $"Error refreshing tab strip UI: {ex.Message}");
            }
        }

        public static void RefreshTabStyling(NonActivatingWindow frameWindow, int activeTabIndex)
        {
            var strip = FindHeaderStrip(frameWindow);
            if (strip?.Children.OfType<ScrollViewer>().FirstOrDefault()?.Content is not StackPanel tabs) return;

            foreach (var button in tabs.Children.OfType<Button>())
                if (button.Tag is int index)
                    TabHeaderStrip.SetActive(button, index == activeTabIndex);
        }

        internal static void RefreshTabColors(NonActivatingWindow frameWindow, Color color) =>
            FindHeaderStrip(frameWindow)?.ApplyTheme(color);

        private static TabHeaderStrip? FindHeaderStrip(NonActivatingWindow window) =>
            (window.Content as Border)?.Child is DockPanel dock
                ? dock.Children.OfType<TabHeaderStrip>().FirstOrDefault()
                : null;
    }
}
