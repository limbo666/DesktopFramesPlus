using Desktop_Frames;
using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class EditShortcutWindow
{
    private void CreateModernHeader(Grid rootGrid)
    {
        // Header with accent color background (same as CustomizeFrameForm)
        Border headerBorder = new Border
        {
            Height = 50,
            Background = GetAccentColorBrush(), // Use user's selected theme color
            CornerRadius = new CornerRadius(0) // No rounded corners like CustomizeFrameForm
        };

        Grid headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Title label with white text (same as CustomizeFrameForm)
        TextBlock titleText = new TextBlock
        {
            Text = Strings.EditShortcutTitle,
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

    private void CreateModernContent(Grid rootGrid)
    {
        Border contentBorder = new Border
        {
            Background = Brushes.White,
            Padding = new Thickness(20, 10, 20, 10)
        };

        StackPanel contentPanel = new StackPanel
        {
            Orientation = Orientation.Vertical
        };

        // Display Name Section
        CreateFieldSection(contentPanel, Strings.LblDisplayName, out nameBox, NewDisplayName);

        // Target Path Section
        CreateFieldWithButtonSection(contentPanel, Strings.LblTargetPath, out targetPathBox, GetCurrentTargetPath(), Strings.BtnBrowse, BrowseTarget_Click);

        // Arguments Section
        CreateFieldSection(contentPanel, Strings.LblArguments, out argumentsBox, GetCurrentArguments());
        if (nativeAppTarget != null)
        {
            targetPathBox.IsReadOnly = true;
            argumentsBox.IsReadOnly = true;
        }

        // Icon Section with Preview Space
        CreateIconSection(contentPanel);

        contentBorder.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = contentPanel
        };
        Grid.SetRow(contentBorder, 1);
        rootGrid.Children.Add(contentBorder);
    }

    private void CreateFieldSection(StackPanel parent, string labelText, out TextBox textBox, string initialValue)
    {
        Border fieldBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(251, 252, 253)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(12, 12, 12, 12)
        };

        StackPanel fieldPanel = new StackPanel();

        TextBlock label = new TextBlock
        {
            Text = labelText,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
            Margin = new Thickness(0, 0, 0, 8)
        };

        textBox = new TextBox
        {
            Text = initialValue ?? "",
            FontSize = 13,
            Padding = new Thickness(8, 6, 8, 6),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            Background = Brushes.White,
            Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36))
        };

        fieldPanel.Children.Add(label);
        fieldPanel.Children.Add(textBox);
        fieldBorder.Child = fieldPanel;
        parent.Children.Add(fieldBorder);
    }

    private void CreateFieldWithButtonSection(StackPanel parent, string labelText, out TextBox textBox, string initialValue, string buttonText, RoutedEventHandler buttonClick)
    {
        Border fieldBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(251, 252, 253)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(12, 12, 12, 12)
        };

        StackPanel fieldPanel = new StackPanel();

        TextBlock label = new TextBlock
        {
            Text = labelText,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
            Margin = new Thickness(0, 0, 0, 8)
        };

        Grid inputGrid = new Grid();
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        textBox = new TextBox
        {
            Text = initialValue ?? "",
            FontSize = 13,
            Padding = new Thickness(10, 8, 10, 8),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            Background = Brushes.White,
            Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
            Margin = new Thickness(0, 0, 10, 0)
        };

        Button browseButton = CreateModernButton(buttonText, false);
        browseButton.Click += buttonClick;
        browseButton.IsEnabled = nativeAppTarget == null;

        inputGrid.Children.Add(textBox);
        inputGrid.Children.Add(browseButton);
        Grid.SetColumn(browseButton, 1);

        fieldPanel.Children.Add(label);
        fieldPanel.Children.Add(inputGrid);
        fieldBorder.Child = fieldPanel;
        parent.Children.Add(fieldBorder);
    }

    private void CreateIconSection(StackPanel parent)
    {
        Border iconBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(251, 252, 253)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(12, 12, 12, 12)
        };

        StackPanel iconPanel = new StackPanel();

        TextBlock iconLabel = new TextBlock
        {
            Text = Strings.LblIcon,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
            Margin = new Thickness(0, 0, 0, 8)
        };

        Grid iconGrid = new Grid();
        iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        iconPathBox = new TextBox
        {
            Text = GetCurrentIconLocation(),
            FontSize = 13,
            Padding = new Thickness(8, 6, 8, 6),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            Background = Brushes.White,
            Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
            Margin = new Thickness(0, 0, 10, 0),
            IsReadOnly = true
        };

        // Icon Preview Container (prepared for future functionality)
        Border iconPreviewBorder = new Border
        {
            Width = 36,
            Height = 36,
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 0, 10, 0)
        };

        iconPreview = new Image
        {
            Width = 28,
            Height = 28,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        iconPreviewBorder.Child = iconPreview;

        Button browseIconButton = CreateModernButton(Strings.BtnBrowse, false);
        browseIconButton.Click += BrowseIcon_Click;
        var builtInButton = CreateModernButton(Strings.Get("ShortcutBuiltInIcons"), false);
        builtInButton.Margin = new Thickness(0, 8, 0, 0);
        builtInButton.HorizontalAlignment = HorizontalAlignment.Right;
        builtInButton.Click += BrowseBuiltInIcon_Click;

        iconGrid.Children.Add(iconPathBox);
        iconGrid.Children.Add(iconPreviewBorder);
        iconGrid.Children.Add(browseIconButton);
        Grid.SetColumn(iconPreviewBorder, 1);
        Grid.SetColumn(browseIconButton, 2);

        iconPanel.Children.Add(iconLabel);
        iconPanel.Children.Add(iconGrid);
        iconPanel.Children.Add(builtInButton);
        iconBorder.Child = iconPanel;
        parent.Children.Add(iconBorder);
    }

    private void CreateModernFooter(Grid rootGrid)
    {
        Border footerBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(0, 1, 0, 0), // Only top border
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(0) // No rounded corners
        };

        StackPanel buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        // Green default button (same as CustomizeFrameForm)
        Button defaultButton = new Button
        {
            Content = Strings.BtnDefault,
            Height = 36,
            MinWidth = 80,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 0, 16, 0),
            Background = new SolidColorBrush(Color.FromArgb(255,34, 139, 34)), // Green like CustomizeFrameForm
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 10, 0)
        };
        defaultButton.Click += Default_Click;

        Button cancelButton = CreateModernButton(Strings.BtnCancel, false);
        cancelButton.Margin = new Thickness(0, 0, 10, 0);
        cancelButton.Click += (s, e) => { DialogResult = false; Close(); };

        // Save button with accent color (same as CustomizeFrameForm)
        _saveButton = new Button
        {
            Content = Strings.BtnSave,
            Height = 36,
            MinWidth = 80,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 0, 16, 0),
            Background = GetAccentColorBrush(), // Use user's selected theme color
            Foreground = Brushes.White
        };
        _saveButton.Click += Save_Click;

        buttonPanel.Children.Add(defaultButton);
        buttonPanel.Children.Add(cancelButton);
        buttonPanel.Children.Add(_saveButton);

        footerBorder.Child = buttonPanel;

        Grid.SetRow(footerBorder, 2);
        rootGrid.Children.Add(footerBorder);
    }

    private Button CreateModernButton(string text, bool isPrimary)
    {
        Button button = new Button
        {
            Content = text,
            Height = 36,
            MinWidth = 80,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(1, 1, 1, 1),
            Padding = new Thickness(16, 0, 16, 0)
        };

        if (isPrimary)
        {
            button.Background = new SolidColorBrush(Color.FromRgb(66, 133, 244));
            button.Foreground = Brushes.White;
            button.BorderBrush = new SolidColorBrush(Color.FromRgb(66, 133, 244));
        }
        else
        {
            button.Background = Brushes.White;
            button.Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36));
            button.BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224));
        }

        return button;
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
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error getting accent color: {ex.Message}");
            // Fallback to blue
            return new SolidColorBrush(Color.FromRgb(66, 133, 244));
        }
    }
}
