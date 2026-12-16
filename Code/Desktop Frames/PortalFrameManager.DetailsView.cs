using Strings = Desktop_Frames.Localization.Strings;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        // --- DETAILS VIEW ENGINE START (Step 2 & Step 3) ---

        public class PortalItemModel : System.ComponentModel.INotifyPropertyChanged
        {
            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
            protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

            public int Index { get; set; }
            public string Name { get; set; }
            public string FullPath { get; set; }
            public bool IsFolder { get; set; }
            public ContextMenu RowMenu { get; set; } // --- NEW: Binds item context menu ---

            private string _dateModified;
            public string DateModified { get => _dateModified; set { _dateModified = value; OnPropertyChanged(nameof(DateModified)); } }

            private string _type;
            public string Type { get => _type; set { _type = value; OnPropertyChanged(nameof(Type)); } }

            private string _size;
            public string Size { get => _size; set { _size = value; OnPropertyChanged(nameof(Size)); } }

            public long RawSizeBytes { get; set; }
            public DateTime RawDateModified { get; set; }
        }

        private void BuildOrSwitchToDetailsView()
        {
            if (_parentScrollViewer == null) return;

            if (_detailsListView == null)
            {
                _detailsListView = new ListView
                {
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = System.Windows.Media.Brushes.White,
                    FontFamily = new System.Windows.Media.FontFamily(SettingsManager.GlobalFontFamily),
                    FontSize = SettingsManager.DefaultItemFontSize,
                    SelectionMode = SelectionMode.Single
                };

                // --- THEME FIX: Strip Windows OS chrome and apply semi-transparent adaptive styling ---
string themeXaml = @"
                <ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
             <Style x:Key='HeaderGripper' TargetType='Thumb'>
                        <Setter Property='Width' Value='8' />
                        <Setter Property='Background' Value='Transparent' />
                        <Setter Property='Template'>
                            <Setter.Value>
                                <ControlTemplate TargetType='Thumb'>
                                    <Border Background='Transparent' />
                                </ControlTemplate>
                            </Setter.Value>
                        </Setter>
                    </Style>
                    <Style TargetType='GridViewColumnHeader'>
                        <Setter Property='OverridesDefaultStyle' Value='True' />
                        <Setter Property='Foreground' Value='White' />
                        <Setter Property='HorizontalContentAlignment' Value='Left' />
                        <Setter Property='Template'>
                            <Setter.Value>
                                <ControlTemplate TargetType='GridViewColumnHeader'>
                                    <Grid>
                                        <Border x:Name='bd' Background='#33000000' BorderBrush='#33FFFFFF' BorderThickness='0,0,1,1' Padding='6,4'>
                                            <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' />
                                        </Border>
                                        <Thumb x:Name='PART_HeaderGripper' HorizontalAlignment='Right' Style='{StaticResource HeaderGripper}' />
                                    </Grid>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property='IsMouseOver' Value='True'>
                                            <Setter TargetName='bd' Property='Background' Value='#25FFFFFF' />
                                        </Trigger>
                                        <Trigger Property='IsPressed' Value='True'>
                                            <Setter TargetName='bd' Property='Background' Value='#55000000' />
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </Setter.Value>
                        </Setter>
                    </Style>
                    
  <Style x:Key='GlassItemStyle' TargetType='ListViewItem'>
                        <!-- Nuclear option: Stops WPF from falling back to Windows Aero/Metro system styles -->
                        <Setter Property='OverridesDefaultStyle' Value='True' />
                        <Setter Property='Foreground' Value='White' />
                        <Setter Property='HorizontalContentAlignment' Value='Stretch' />
                        <Setter Property='Margin' Value='0,1' />
                        <Setter Property='ContextMenu' Value='{Binding RowMenu}' />
                        <Setter Property='Template'>
                            <Setter.Value>
                                <ControlTemplate TargetType='ListViewItem'>
                                    <Border x:Name='bd' Background='Transparent' BorderThickness='1' BorderBrush='Transparent' CornerRadius='3' Padding='4,2'>
                                        <!-- Clean tag prevents silent XAML parse exceptions -->
                                        <GridViewRowPresenter />
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property='IsMouseOver' Value='True'>
                                            <Setter TargetName='bd' Property='Background' Value='#15FFFFFF' />
                                            <Setter TargetName='bd' Property='BorderBrush' Value='#22FFFFFF' />
                                        </Trigger>
                                        <Trigger Property='IsSelected' Value='True'>
                                            <!-- Deep semi-transparent black glass makes the row pop while keeping text white -->
                                            <Setter TargetName='bd' Property='Background' Value='#55000000' />
                                            <Setter TargetName='bd' Property='BorderBrush' Value='#88FFFFFF' />
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </Setter.Value>
                        </Setter>
                    </Style>
                </ResourceDictionary>";
                try
                {
                    _detailsListView.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(themeXaml);
                    _detailsListView.ItemContainerStyle = (Style)_detailsListView.Resources["GlassItemStyle"];

                    // --- STYLE ENFORCER HOOK: Intercepts row generation to defeat downstream style overrides ---
                    _detailsListView.ItemContainerGenerator.StatusChanged += (s, e) =>
                    {
                        if (_detailsListView.ItemContainerGenerator.Status == System.Windows.Controls.Primitives.GeneratorStatus.ContainersGenerated)
                        {
                            var targetStyle = _detailsListView.Resources["GlassItemStyle"] as Style;
                            if (targetStyle != null)
                            {
                                foreach (var item in _detailsListView.Items)
                                {
                                    var container = _detailsListView.ItemContainerGenerator.ContainerFromItem(item) as System.Windows.Controls.ListViewItem;
                                    if (container != null && container.Style != targetStyle)
                                    {
                                        container.Style = targetStyle;
                                    }
                                }
                            }
                        }
                    };
                }
                catch { }

                GridView gridView = new GridView();
                gridView.Columns.Add(new GridViewColumn { Header = "#", DisplayMemberBinding = new System.Windows.Data.Binding("Index"), Width = 30 });

                var nameFactory = new FrameworkElementFactory(typeof(StackPanel));
                nameFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
                var imgFactory = new FrameworkElementFactory(typeof(FrameIconImage));
                imgFactory.SetBinding(FrameIconImage.ShellPathProperty, new System.Windows.Data.Binding("FullPath"));
                imgFactory.SetValue(Image.WidthProperty, 16.0);
                imgFactory.SetValue(Image.HeightProperty, 16.0);
                imgFactory.SetValue(Image.MarginProperty, new Thickness(0, 0, 5, 0));
                var txtFactory = new FrameworkElementFactory(typeof(TextBlock));
                txtFactory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
                txtFactory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
                nameFactory.AppendChild(imgFactory);
                nameFactory.AppendChild(txtFactory);

                gridView.Columns.Add(new GridViewColumn { Header = Strings.ColName, CellTemplate = new DataTemplate { VisualTree = nameFactory }, Width = 160 });
                gridView.Columns.Add(new GridViewColumn { Header = Strings.ColDateModified, DisplayMemberBinding = new System.Windows.Data.Binding("DateModified"), Width = 110 });
                gridView.Columns.Add(new GridViewColumn { Header = Strings.ColType, DisplayMemberBinding = new System.Windows.Data.Binding("Type"), Width = 90 });
                gridView.Columns.Add(new GridViewColumn { Header = Strings.ColSize, DisplayMemberBinding = new System.Windows.Data.Binding("Size"), Width = 70 });

                _detailsListView.View = gridView;

                // --- STEP 8: Load Saved Columns & Watch for Width/Order Changes ---
                LoadColumnState(gridView);

                gridView.Columns.CollectionChanged += (s, e) => TriggerColumnSave();
                foreach (var col in gridView.Columns)
                {
                    if (col is System.ComponentModel.INotifyPropertyChanged npc)
                    {
                        npc.PropertyChanged += (s, e) =>
                        {
                            if (e.PropertyName == nameof(GridViewColumn.Width)) TriggerColumnSave();
                        };
                    }
                }
                // ------------------------------------------------------------------

                // --- LIVE BINDING & NATIVE NAVIGATION ENGINE ---
                Action<PortalItemModel, bool> HandleItemInteraction = (selected, isCtrlPressed) =>
                {
                    if (selected == null) return;

                    if (isCtrlPressed)
                    {
                        if (selected.IsFolder)
                        {
                            // 1. Resolve Live Window & Frame to guarantee Nav Bar updates
                            var win = Window.GetWindow(_parentScrollViewer) as NonActivatingWindow ?? Window.GetWindow(_wpcont) as NonActivatingWindow;
                            string fId = win?.Tag?.ToString() ?? _frame.Id?.ToString();
                            var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == fId) ?? _frame;

                            // 2. Trigger native navigation and explicit UI refresh
                            Framemanager.NavigatePortalFrame(liveFrame, selected.FullPath);
                            if (win != null)
                            {
                                Framemanager.RefreshPortalNavBar(win, liveFrame);
                                var dockPanel = (win.Content as Border)?.Child as DockPanel;
                                dockPanel?.UpdateLayout(); // Force DockPanel to recalculate top bar boundaries
                            }
                        }
                        return;
                    }

                    Framemanager.LaunchItem(new StackPanel(), selected.FullPath, selected.IsFolder);
                };

                _detailsListView.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    var row = GetClickedListViewItem(e.OriginalSource as DependencyObject);
                    if (row?.Content is PortalItemModel selected)
                    {
                        bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                        if (isCtrl)
                        {
                            HandleItemInteraction(selected, true);
                            e.Handled = true;
                            return;
                        }

                        if (SettingsManager.SingleClickToLaunch)
                        {
                            HandleItemInteraction(selected, false);
                        }
                    }
                };

                _detailsListView.MouseDoubleClick += (s, e) =>
                {
                    if (SettingsManager.SingleClickToLaunch) return;
                    var row = GetClickedListViewItem(e.OriginalSource as DependencyObject);
                    if (row?.Content is PortalItemModel selected)
                    {
                        bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                        if (!isCtrl) HandleItemInteraction(selected, false);
                    }
                };

                _detailsListView.Loaded += AttachGridViewHeaderMenu;

                // --- STEP 7: Attach Header Click Sorting & Initial Arrow Indicator ---
                _detailsListView.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler((s, e) =>
                {
                    if (e.OriginalSource is GridViewColumnHeader headerClicked && headerClicked.Role != GridViewColumnHeaderRole.Padding)
                    {
                        SortDetailsViewColumn(headerClicked);
                    }
                }));

                _detailsListView.Loaded += (s, e) =>
                {
                    if (_detailsListView.View is GridView gv && gv.Columns.Count > 1)
                    {
                        int colIndex = _sortMode == 1 ? 2 : (_sortMode == 2 ? 3 : (_sortMode == 3 ? 4 : 1));
                        if (colIndex < gv.Columns.Count && gv.Columns[colIndex].Header != null)
                        {
                            string baseName = gv.Columns[colIndex].Header.ToString().Replace(" ▲", "").Replace(" ▼", "");
                            gv.Columns[colIndex].Header = baseName + (_sortAscending ? " ▲" : " ▼");
                            _currentSortColumn = gv.Columns[colIndex];
                        }
                    }
                };
                // ----------------------------------------------------------------------
            } // <-- Close the (if _detailsListView == null) check here!

            // --- ALWAYS EXECUTE ON SWITCH: Ensure ScrollViewer swaps to Details View ---
            if (_parentScrollViewer != null)
            {
                if (_parentScrollViewer.Content != _detailsListView)
                {
                    _parentScrollViewer.Content = _detailsListView;
                }
                // The parent scroll viewer must be completely DISABLED on BOTH axes so it doesn't
                // grant infinite layout space or intercept the wheel, allowing the ListView's internal scroll viewer to work.
                _parentScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _parentScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }

            // --- SCROLLBAR FIX: Apply setting to the ListView's internal ScrollViewer ---
            if (_detailsListView != null)
            {
                var visibility = SettingsManager.DisableFrameScrollbars ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
                ScrollViewer.SetVerticalScrollBarVisibility(_detailsListView, visibility);
                ScrollViewer.SetHorizontalScrollBarVisibility(_detailsListView, visibility);
            }

            _wpcont.Visibility = Visibility.Collapsed;
            _detailsListView.Visibility = Visibility.Visible;
            _isDetailsView = true;
        }

        /// <summary>
        /// Public hook to dynamically refresh scrollbar visibility on-the-fly when settings change.
        /// </summary>
        public void UpdateScrollbarVisibility()
        {
            _dispatcher.Invoke(() =>
            {
                var visibility = SettingsManager.DisableFrameScrollbars ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;

                if (_isDetailsView && _detailsListView != null)
                {
                    // Ensure outer container remains completely disabled to bind ListView horizontal limits
                    if (_parentScrollViewer != null)
                    {
                        _parentScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                        _parentScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                    }

                    // 1. Update WPF attached properties ONLY (Preserves internal MouseWheel TemplateBindings!)
                    ScrollViewer.SetVerticalScrollBarVisibility(_detailsListView, visibility);
                    ScrollViewer.SetHorizontalScrollBarVisibility(_detailsListView, visibility);

                    // 2. Safely force the live visual update without destroying bindings
                    _detailsListView.InvalidateMeasure();
                    var internalSv = FindVisualChild<ScrollViewer>(_detailsListView);
                    if (internalSv != null)
                    {
                        internalSv.InvalidateMeasure();
                        internalSv.UpdateLayout();
                    }
                    _detailsListView.UpdateLayout();
                }
                else if (!_isDetailsView && _parentScrollViewer != null)
                {
                    _parentScrollViewer.VerticalScrollBarVisibility = visibility;

                    // IMPORTANT: Icons View (WrapPanel) MUST have horizontal scrolling Disabled,
                    // otherwise the icons will stretch infinitely instead of wrapping to the next line!
                    _parentScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                }
            });
        }
        private ListViewItem GetClickedListViewItem(DependencyObject source)
        {
            while (source != null && !(source is ListViewItem))
            {
                // Abort if they clicked a column header or scrollbar
                if (source is GridViewColumnHeader || source is System.Windows.Controls.Primitives.ScrollBar) return null;
                source = VisualTreeHelper.GetParent(source);
            }
            return source as ListViewItem;
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild) return typedChild;
                var found = FindVisualChild<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        // --- DETAILS VIEW ENGINE END ---

        /// <summary>
        /// Live switches between Icons and Details view without destroying the window or fence.
        /// </summary>
        public void SetViewMode(string viewMode)
        {
            _navigationGeneration++;
            _isDetailsView = string.Equals(viewMode, "Details", StringComparison.OrdinalIgnoreCase);

            _dispatcher.Invoke(() =>
            {
                if (_parentScrollViewer != null)
                {
                    if (_isDetailsView)
                    {
                        BuildOrSwitchToDetailsView();
                    }
                    else
                    {
                        // Restore Icon Grid View
                        _parentScrollViewer.Content = _wpcont;
                        _parentScrollViewer.VerticalScrollBarVisibility = SettingsManager.DisableFrameScrollbars ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
                        if (_detailsListView != null) _detailsListView.Visibility = Visibility.Collapsed;
                        _wpcont.Visibility = Visibility.Visible;
                    }
                }

                // Clear containers to force a clean re-render into the newly selected view
                _wpcont.Children.Clear();
                if (_detailsListView != null) _detailsListView.Items.Clear();
            });

            // Immediately resync from disk to populate the newly selected view
            TriggerSync(immediate: true);

            // Refresh top navigation bar to ensure Z-order and layout bounds are correct
            _dispatcher.InvokeAsync(() =>
            {
                var win = Window.GetWindow(_parentScrollViewer) as NonActivatingWindow ?? Window.GetWindow(_wpcont) as NonActivatingWindow;
                if (win != null)
                {
                    string fId = win.Tag?.ToString() ?? _frame.Id?.ToString();
                    var liveFrame = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == fId) ?? _frame;
                    Framemanager.RefreshPortalNavBar(win, liveFrame);
                    var dockPanel = (win.Content as Border)?.Child as DockPanel;
                    dockPanel?.UpdateLayout();
                }
            }, System.Windows.Threading.DispatcherPriority.Loaded);

            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Portal view mode live switched to: {viewMode}");
        }
    }
}
