using Desktop_Frames.Localization;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Desktop_Frames;
using System.Linq;
using System.Windows.Automation;

namespace Desktop_Frames
{
    public class IconPickerDialog : Window
    {
        private Button _okButton;

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        static extern uint ExtractIconEx(string szFileName, int nIconIndex,
                                       IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        public int SelectedIndex { get; private set; } = -1;
        private readonly string _filePath;
        private readonly bool _builtInPicker;
        internal ShortcutBuiltInIcon? SelectedBuiltInIcon { get; private set; }
        private WrapPanel _iconPanel;

        public IconPickerDialog(string filePath)
        {
            _filePath = filePath;
            InitializeWindow();
            LoadIcons();
        }

        internal IconPickerDialog(Window owner, ShortcutBuiltInIcon? selected)
        {
            _builtInPicker = true;
            SelectedBuiltInIcon = selected;
            Owner = owner;
            InitializeWindow();
        }

        private void InitializeWindow()
        {
            Title = _builtInPicker ? Strings.Get("ShortcutBuiltInIcons") : Strings.IconPickerTitle;
            Width = _builtInPicker ? 480 : 400;
            Height = _builtInPicker ? 405 : 300;
            WindowStartupLocation = _builtInPicker ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;



            Border mainBorder = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(0), // No rounded corners like other forms
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                BorderThickness = new Thickness(1, 1, 1, 1),
                Margin = new Thickness(0, 0, 0, 0)
            };

            Grid rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            CreateHeader(rootGrid);
            CreateContent(rootGrid);
            CreateFooter(rootGrid);

            mainBorder.Child = rootGrid;
            Content = mainBorder;
        }

        private void CreateHeader(Grid rootGrid)
        {
            // Header with accent color background (same as CustomizeFrameForm)
            Border headerBorder = new Border
            {
                Height = 50,
                Background = GetAccentColorBrush(), // Use user's selected theme color
                CornerRadius = new CornerRadius(0) // No rounded corners
            };

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Title with white text (same as CustomizeFrameForm)
            TextBlock titleText = new TextBlock
            {
                Text = Title,
                FontSize = 14,
                FontWeight = FontWeights.Bold, // Bold like CustomizeFrameForm
                Foreground = Brushes.White, // White text on colored background
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };

            // Close button with hover effects (same as CustomizeFrameForm)
            Button closeButton = new Button
            {
                Content = "✕",
                Width = 32,
                Height = 32,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            // Add hover effect like CustomizeFrameForm
            closeButton.MouseEnter += (s, e) => closeButton.Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
            closeButton.MouseLeave += (s, e) => closeButton.Background = Brushes.Transparent;
            closeButton.Click += (s, e) => { DialogResult = false; Close(); };

            headerGrid.Children.Add(titleText);
            headerGrid.Children.Add(closeButton);
            Grid.SetColumn(closeButton, 1);

            headerBorder.Child = headerGrid;
            Grid.SetRow(headerBorder, 0);
            rootGrid.Children.Add(headerBorder);
        }
        private void CreateContent(Grid rootGrid)
        {
            if (_builtInPicker)
            {
                var gallery = BuildBuiltInGallery();
                Grid.SetRow(gallery, 1);
                rootGrid.Children.Add(gallery);
                return;
            }
            Border contentBorder = new Border
            {
                Margin = new Thickness(20, 10, 20, 10)
            };

            ScrollViewer scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            _iconPanel = new WrapPanel();
            scrollViewer.Content = _iconPanel;
            contentBorder.Child = scrollViewer;

            Grid.SetRow(contentBorder, 1);
            rootGrid.Children.Add(contentBorder);
        }

        private DockPanel BuildBuiltInGallery()
        {
            var panel = new DockPanel { Margin = new Thickness(18, 12, 18, 10) };
            var filter = new ComboBox
            {
                DisplayMemberPath = "Label", SelectedValuePath = "Id", Margin = new Thickness(0, 0, 0, 8),
                ItemsSource = new[]
                {
                    new FrameCommandTarget("general", Strings.Get("CommandIconsGeneral")),
                    new FrameCommandTarget("utilities", Strings.Get("CommandIconsUtilities")),
                    new FrameCommandTarget("devices", Strings.Get("CommandIconsDevices")),
                    new FrameCommandTarget("states", Strings.Get("CommandIconsStates"))
                }
            };
            AutomationProperties.SetName(filter, Strings.LblIcon);
            DockPanel.SetDock(filter, Dock.Top);
            panel.Children.Add(filter);
            var list = new ListBox { BorderThickness = new Thickness(0) };
            var columns = new FrameworkElementFactory(typeof(UniformGrid));
            columns.SetValue(UniformGrid.ColumnsProperty, 8);
            list.ItemsPanel = new ItemsPanelTemplate(columns);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            panel.Children.Add(list);

            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is not ListBoxItem { Tag: ShortcutBuiltInIcon choice }) return;
                SelectedBuiltInIcon = choice;
                if (_okButton != null) _okButton.IsEnabled = true;
            };
            filter.SelectionChanged += (_, _) =>
            {
                list.Items.Clear();
                if (_okButton != null) _okButton.IsEnabled = false;
                foreach (var icon in BuiltInActionIcons.Choices.Values.Where(icon => icon.Category == filter.SelectedValue as string))
                {
                    Add(icon.Id, true, icon.HasStates);
                    if (icon.HasStates) Add(icon.Id, false, true);
                }
            };
            filter.SelectedValue = SelectedBuiltInIcon == null ? "general" : BuiltInActionIcons.Choices[SelectedBuiltInIcon.Id].Category;
            list.Loaded += (_, _) => { if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem); };
            return panel;

            void Add(string id, bool on, bool paired)
            {
                var choice = new ShortcutBuiltInIcon(id, on);
                string label = paired ? Strings.Get(on ? "ShortcutIconOn" : "ShortcutIconOff", choice.Label) : choice.Label;
                var item = new ListBoxItem
                {
                    Tag = choice, ToolTip = label, Padding = new Thickness(5), Margin = new Thickness(1),
                    Content = new Image { Width = 32, Height = 32, Source = choice.Image(64) }
                };
                AutomationProperties.SetName(item, label);
                list.Items.Add(item);
                if (choice == SelectedBuiltInIcon) list.SelectedItem = item;
            }
        }

        private void CreateFooter(Grid rootGrid)
        {
            Border footerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                BorderThickness = new Thickness(0, 1, 0, 0), // Only top border
                Padding = new Thickness(20, 16, 20, 16),
                CornerRadius = new CornerRadius(0) // No rounded corners
            };

            // Use Grid to have text on left and buttons on right
            Grid footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Text area
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Buttons area

            // Instruction text on the left
            TextBlock instructionText = new TextBlock
            {
                Text = Strings.IconPickerHint,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Height = 36, // Same height as buttons
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)), // Same as footer background
                Margin = new Thickness(0, 0, 20, 0) // Space between text and buttons
            };

            // Buttons panel on the right
            StackPanel buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button cancelButton = new Button
            {
                Content = Strings.BtnCancel,
                IsCancel = _builtInPicker,
                Height = 36,
                MinWidth = 80,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1, 1, 1, 1),
                Padding = new Thickness(16, 0, 16, 0),
                Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                Margin = new Thickness(0, 0, 10, 0)
            };
            cancelButton.Click += (s, e) => { DialogResult = false; Close(); };

            // OK button with accent color (same as Save button in other forms)
            _okButton = new Button
            {
                Content = Strings.ButtonOk,
                Height = 36,
                MinWidth = 80,
                FontSize = 13,
                FontWeight = FontWeights.Bold, // Bold like other forms
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0), // No border like other forms
                Padding = new Thickness(16, 0, 16, 0),
                Background = GetAccentColorBrush(), // Use user's selected theme color
                Foreground = Brushes.White,
                IsEnabled = _builtInPicker && SelectedBuiltInIcon != null,
                IsDefault = _builtInPicker
            };
            _okButton.Click += (s, e) =>
            {
                if (_builtInPicker ? SelectedBuiltInIcon != null : SelectedIndex >= 0)
                {
                    DialogResult = true;
                    Close();
                }
            };
            buttonPanel.Children.Add(cancelButton);
            buttonPanel.Children.Add(_okButton);

            // Add text and buttons to grid
            footerGrid.Children.Add(instructionText);
            footerGrid.Children.Add(buttonPanel);
            Grid.SetColumn(instructionText, 0);
            Grid.SetColumn(buttonPanel, 1);

            footerBorder.Child = footerGrid;
            Grid.SetRow(footerBorder, 2);
            rootGrid.Children.Add(footerBorder);
        }

        private void LoadIcons()
        {
            if (string.IsNullOrEmpty(_filePath)) return;

            var iconCount = (int)ExtractIconEx(_filePath, -1, null, null, 0);
            if (iconCount == 0) return;

            for (int i = 0; i < iconCount; i++)
            {
                IntPtr[] hIcon = new IntPtr[1];
                if (ExtractIconEx(_filePath, i, hIcon, null, 1) <= 0) continue;

                if (hIcon[0] != IntPtr.Zero)
                {
                    try
                    {
                        var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                            hIcon[0],
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions()
                        );

                        Button iconButton = new Button
                        {
                            Content = new Image
                            {
                                Source = bitmap,
                                Width = 32,
                                Height = 32
                            },
                            Tag = i,
                            Margin = new Thickness(5, 5, 5, 5),
                            Width = 48,
                            Height = 48,
                            Background = Brushes.Transparent,
                            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                            BorderThickness = new Thickness(1, 1, 1, 1)
                        };

                        iconButton.Click += (s, e) =>
                        {
                            // Clear selection from all buttons
                            foreach (Button btn in _iconPanel.Children.OfType<Button>())
                            {
                                btn.Background = Brushes.Transparent;
                                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224));
                                btn.BorderThickness = new Thickness(1, 1, 1, 1);
                            }

                            // Highlight selected button
                            iconButton.Background = new SolidColorBrush(Color.FromRgb(232, 240, 254));
                            iconButton.BorderBrush = new SolidColorBrush(Color.FromRgb(66, 133, 244));
                            iconButton.BorderThickness = new Thickness(2, 2, 2, 2);

                            SelectedIndex = (int)iconButton.Tag;
                            _okButton.IsEnabled = true;
                        };

                        _iconPanel.Children.Add(iconButton);
                    }
                    finally
                    {
                        DestroyIcon(hIcon[0]);
                    }
                }
            }
        }

        /// <summary>
        /// Gets the user's selected accent color (same method as CustomizeFrameForm)
        /// </summary>
        private SolidColorBrush GetAccentColorBrush()
        {
            try
            {
                string selectedColorName = SettingsManager.SelectedColor;
                var mediaColor = Utility.GetColorFromName(selectedColorName);
                return new SolidColorBrush(mediaColor);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error getting accent color: {ex.Message}");
                // Fallback to blue
                return new SolidColorBrush(Color.FromRgb(66, 133, 244));
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }
    }
}
