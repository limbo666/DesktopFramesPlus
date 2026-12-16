using Desktop_Frames.Localization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    public partial class CustomizeFrameFormManager
    {
        private void CreateHeader(Grid parent)
        {
            // Header border with accent color background
            Border headerBorder = new Border
            {
                Background = new SolidColorBrush(_userAccentColor),
                Height = 50
            };
            Grid.SetRow(headerBorder, 0);

            // Header grid for layout
            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            // Title label
            TextBlock titleBlock = new TextBlock
            {
                Text = Strings.CustomizeTitle,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            Grid.SetColumn(titleBlock, 0);

            // Close button (✕)
            Button closeButton = new Button
            {
                Content = "✕",
                Width = 32,
                Height = 32,
                FontSize = 16,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            closeButton.Click += CloseButton_Click;
            closeButton.MouseEnter += (s, e) => closeButton.Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
            closeButton.MouseLeave += (s, e) => closeButton.Background = Brushes.Transparent;
            Grid.SetColumn(closeButton, 1);

            headerGrid.Children.Add(titleBlock);
            headerGrid.Children.Add(closeButton);
            headerBorder.Child = headerGrid;
            // Add drag functionality to header area (like EditShortcutWindow and OptionsForm)
            headerBorder.MouseLeftButtonDown += (sender, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    this.DragMove();
                }
            };



            parent.Children.Add(headerBorder);
        }

        private void CreateContent(Grid parent)
        {
            // Content scroll viewer
            ScrollViewer scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = Brushes.White,
                Padding = new Thickness(16)
            };
            Grid.SetRow(scrollViewer, 1);

            // Main content stack panel
            StackPanel contentStack = new StackPanel
            {
                Orientation = Orientation.Vertical
            };

            CreateFrameSection(contentStack);
            CreateTitleSection(contentStack);
            CreateIconsSection(contentStack);

            scrollViewer.Content = contentStack;
            parent.Children.Add(scrollViewer);
        }



        private void CreateFooter(Grid parent)
        {
            // Footer border
            Border footerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 8, 16, 8)
            };
            Grid.SetRow(footerBorder, 2);

            // Button panel
            StackPanel buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            string appearanceLabel = $"{Strings.OptionsHeading} → {Strings.TabAppearance}";
            Button appearanceButton = new Button
            {
                Name = "OpenAppearanceOptionsButton",
                Content = "\uE771",
                ToolTip = appearanceLabel,
                Width = 34,
                Height = 34,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 15,
                Background = footerBorder.Background,
                Foreground = new SolidColorBrush(Color.FromRgb(60, 60, 60)),
                BorderBrush = footerBorder.BorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 6, 0)
            };
            AutomationProperties.SetName(appearanceButton, appearanceLabel);
            appearanceButton.Click += (_, _) =>
            {
                Close();
                Dispatcher.BeginInvoke(new System.Action(OptionsFormManager.ShowAppearanceOptions));
            };

            // 1. Default Button (Moved Left & Restyled to Dark Gray)
            Button defaultButton = new Button
            {
                Content = Strings.BtnDefault,
                // Minimum instead of fixed: these four labels change with the
                // language, and "Apply to all" is far shorter than most.
                MinWidth = 80,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 34,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Background = new SolidColorBrush(Color.FromRgb(80, 80, 80)), // Dark Gray
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 10, 0)
            };
            defaultButton.Click += DefaultButton_Click;

            // 2. Apply Button (Now tracking class-level for Global Override)
            _btnApply = new Button
            {
                Content = Strings.BtnApply,
                MinWidth = 100,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 34,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Background = new SolidColorBrush(Color.FromRgb(34, 139, 34)), // Green
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 10, 0)
            };
            _btnApply.Click += ApplyButton_Click;

            // 3. Cancel Button
            Button cancelButton = new Button
            {
                Content = Strings.BtnCancel,
                MinWidth = 100,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 33,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
                Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 10, 0)
            };
            cancelButton.Click += CancelButton_Click;

            // 4. Save Button (Now tracking class-level for Global Override)
            _btnSave = new Button
            {
                Content = Strings.BtnSave,
                MinWidth = 100,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 34,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Background = new SolidColorBrush(_userAccentColor),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _btnSave.Click += SaveButton_Click;

            buttonPanel.Children.Add(appearanceButton);
            buttonPanel.Children.Add(defaultButton);
            buttonPanel.Children.Add(_btnApply);
            buttonPanel.Children.Add(cancelButton);
            buttonPanel.Children.Add(_btnSave);

            footerBorder.Child = new Viewbox
            {
                Child = buttonPanel,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            parent.Children.Add(footerBorder);
        }

        private void CreateFrameSection(StackPanel parent)
        {
            GroupBox frameGroupBox = new GroupBox
            {
                Header = Strings.TabFrame,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(_userAccentColor),
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(8)
            };

            StackPanel frameStack = new StackPanel { Orientation = Orientation.Vertical };

            CreateDropdownField(frameStack, Strings.LblCustomColor, _validColors, out _cmbCustomColor);
            CreateDropdownField(frameStack, Strings.LblCustomLaunchEffect, _validEffects, out _cmbCustomLaunchEffect);
            CreateDropdownField(frameStack, Strings.LblFrameBorderColor, _validColors, out _cmbframeBorderColor);
            CreateNumericField(frameStack, Strings.LblFrameBorderThickness, 0, 5, out _nudframeBorderThickness);

			frameGroupBox.Content = frameStack;
            parent.Children.Add(frameGroupBox);
        }

        private void CreateTitleSection(StackPanel parent)
        {
            GroupBox titleGroupBox = new GroupBox
            {
                Header = Strings.TabTitle,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(_userAccentColor),
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(8)
            };

            StackPanel titleStack = new StackPanel { Orientation = Orientation.Vertical };

            CreateDropdownField(titleStack, Strings.LblTitleTextColor, _validColors, out _cmbTitleTextColor);
            CreateDropdownField(titleStack, Strings.LblTitleTextSize, _validTextSizes, out _cmbTitleTextSize);
            CreateCheckboxField(titleStack, Strings.LblBoldTitleText, out _chkBoldTitleText);

            titleGroupBox.Content = titleStack;
            parent.Children.Add(titleGroupBox);
        }

        private void CreateIconsSection(StackPanel parent)
        {
            GroupBox iconsGroupBox = new GroupBox
            {
                Header = Strings.TabIcons,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(_userAccentColor),
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(8)
            };

            StackPanel iconsStack = new StackPanel { Orientation = Orientation.Vertical };

            // --- NEW: Portal View Dropdown (Visible strictly for Portal Frames) ---
            CreateDropdownField(iconsStack, Strings.LblPortalView, new[] { "Icons", "Details" }, out _cmbPortalView);
            bool isPortal = _frame.ItemsType?.ToString() == "Portal";
            if (_cmbPortalView.Parent is FrameworkElement pvRow)
            {
                pvRow.Visibility = isPortal ? Visibility.Visible : Visibility.Collapsed;
            }
            // ----------------------------------------------------------------------

            CreateDropdownField(iconsStack, Strings.LblIconSize, _validIconSizes, out _cmbIconSize);
            CreateNumericField(iconsStack, Strings.LblIconSpacing, 0, 20, out _nudIconSpacing);
            CreateDropdownField(iconsStack, Strings.LblTextColor, _validColors, out _cmbTextColor);
            CreateCheckboxField(iconsStack, Strings.LblDisableTextShadow, out _chkDisableTextShadow);
            CreateCheckboxField(iconsStack, Strings.LblGrayscaleIcons, out _chkGrayscaleIcons);

            iconsGroupBox.Content = iconsStack;
            parent.Children.Add(iconsGroupBox);
        }

        #region Helper Methods for Control Creation
        private void CreateDropdownField(StackPanel parent, string labelText, string[] items, out ComboBox comboBox)
        {
            Grid fieldGrid = new Grid
            {
                Margin = new Thickness(0, 5, 0, 5)
            };
            fieldGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            fieldGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock label = new TextBlock
            {
                Text = labelText,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            Grid.SetColumn(label, 0);

            comboBox = new ComboBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Width = 180,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Content is read by the user, Tag is written to frames.json.
            comboBox.Items.Add(new ComboBoxItem { Content = Strings.Item("Default"), Tag = "Default" });
            foreach (var item in items)
            {
                comboBox.Items.Add(new ComboBoxItem { Content = Strings.Item(item), Tag = item });
            }
            comboBox.SelectedIndex = 0;

            Grid.SetColumn(comboBox, 1);

            fieldGrid.Children.Add(label);
            fieldGrid.Children.Add(comboBox);
            parent.Children.Add(fieldGrid);
        }

        private void CreateNumericField(StackPanel parent, string labelText, int min, int max, out NumericTextBox numericTextBox)
        {
            Grid fieldGrid = new Grid
            {
                Margin = new Thickness(0, 5, 0, 5)
            };
            fieldGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            fieldGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock label = new TextBlock
            {
                Text = labelText,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            Grid.SetColumn(label, 0);

            numericTextBox = new NumericTextBox
            {
                Minimum = min,
                Maximum = max,
                Value = min,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Width = 80,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid.SetColumn(numericTextBox, 1);

            fieldGrid.Children.Add(label);
            fieldGrid.Children.Add(numericTextBox);
            parent.Children.Add(fieldGrid);
        }

        private void CreateCheckboxField(StackPanel parent, string labelText, out CheckBox checkBox)
        {
            checkBox = new CheckBox
            {
                Content = labelText,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                Margin = new Thickness(16, 5, 0, 5),
                VerticalAlignment = VerticalAlignment.Center
            };

            parent.Children.Add(checkBox);
        }
        #endregion
    }
}
