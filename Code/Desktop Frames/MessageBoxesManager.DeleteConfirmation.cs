using Desktop_Frames.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    public static partial class MessageBoxesManager
    {
        #region ShowCustomMessageBoxForm - Delete Confirmation Dialog
        /// <summary>
        /// Shows a modern WPF confirmation dialog for frame deletion
        /// Converted from Windows Forms with identical functionality and layout
        /// </summary>
        /// <returns>True if user clicked Yes, False if user clicked No</returns>
        public static bool ShowCustomMessageBoxForm()
        {
            bool result = false;

            try
            {
                var messageBox = new CustomMessageBoxWindow();
                messageBox.ShowDialog();
                result = messageBox.DialogResult;

                return result;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error showing CustomMessageBox form: {ex.Message}");
                return false;
            }
        }
        #endregion

        #region CustomMessageBoxWindow - Internal WPF Window Class
        /// <summary>
        /// Internal WPF window for the delete confirmation dialog
        /// </summary>
        private class CustomMessageBoxWindow : Window
        {
            private bool _result = false;
            private Color _userAccentColor;

            public new bool DialogResult => _result;

            public CustomMessageBoxWindow()
            {
                InitializeComponent();
                PositionWindowOnMouseScreen(this);
                PlayDingSound();
            }

            private void InitializeComponent()
            {
                // Get user's accent color
                string selectedColorName = SettingsManager.SelectedColor;
                var mediaColor = Utility.GetColorFromName(selectedColorName);
                _userAccentColor = mediaColor;

                // Modern WPF window setup
                this.Title = Strings.ConfirmDeleteTitle;
                this.Width = 420;
                this.Height = 200;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.AllowsTransparency = true;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.ResizeMode = ResizeMode.NoResize;
                this.Topmost = true;
                this.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) this.DragMove(); };

                // Set icon from executable
                try
                {
                    this.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        System.Drawing.Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName).Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                }
                catch { }

                CreateContent();
            }

            private void CreateContent()
            {
                // Main white card with shadow effect
                Border mainCard = new Border
                {
                    Background = Brushes.White,
                    Margin = new Thickness(8, 8, 8, 1),
                    Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        Direction = 270,
                        ShadowDepth = 2,
                        BlurRadius = 10,
                        Opacity = 0.1
                    }
                };

                // Main grid layout
                Grid mainGrid = new Grid();
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) }); // Accent header
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content

                // Creative header - thin accent bar using user's color
                Border accentHeader = new Border
                {
                    Background = new SolidColorBrush(_userAccentColor),
                    Height = 8
                };
                Grid.SetRow(accentHeader, 0);

                // Content area
                Grid contentGrid = new Grid
                {
                    Margin = new Thickness(24)
                };
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) }); // Icon column
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Content column
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Message area
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) }); // Button area

                Grid.SetRow(contentGrid, 1);

                // Warning icon with user's accent color
                Border iconContainer = new Border
                {
                    Width = 48,
                    Height = 48,
                    Background = new SolidColorBrush(Color.FromArgb(15, _userAccentColor.R, _userAccentColor.G, _userAccentColor.B)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0)
                };

                TextBlock warningIcon = new TextBlock
                {
                    Text = "⚠",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 32,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(_userAccentColor),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                iconContainer.Child = warningIcon;
                Grid.SetColumn(iconContainer, 0);
                Grid.SetRow(iconContainer, 0);

                // Message area
                StackPanel messageArea = new StackPanel
                {
                    Margin = new Thickness(8, 4, 0, 0)
                };

                TextBlock titleLabel = new TextBlock
                {
                    Text = Strings.DeleteFrameHeading,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                    Margin = new Thickness(0, 0, 0, 4)
                };

                TextBlock messageLabel = new TextBlock
                {
                    Text = Strings.DeleteFrameQuestion,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 280
                };

                messageArea.Children.Add(titleLabel);
                messageArea.Children.Add(messageLabel);
                Grid.SetColumn(messageArea, 1);
                Grid.SetRow(messageArea, 0);

                // Button area
                StackPanel buttonArea = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 8, 0, 0)
                };

                // No button with user's accent color (safe action)
                Button btnNo = new Button
                {
                    Content = Strings.ButtonNo,
                    Width = 80,
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(_userAccentColor),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 4, 0)
                };

                // Dynamic hover color based on user's accent
                Color noButtonHover = Color.FromRgb(
                    (byte)Math.Max(0, _userAccentColor.R - 25),
                    (byte)Math.Max(0, _userAccentColor.G - 25),
                    (byte)Math.Max(0, _userAccentColor.B - 25)
                );

                btnNo.MouseEnter += (s, e) => btnNo.Background = new SolidColorBrush(noButtonHover);
                btnNo.MouseLeave += (s, e) => btnNo.Background = new SolidColorBrush(_userAccentColor);
                btnNo.Click += (s, e) => { _result = false; this.Close(); };

                // Yes button with danger styling
                Button btnYes = new Button
                {
                    Content = Strings.ButtonYes,
                    Width = 80,
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(Color.FromRgb(234, 67, 53)), // Material Red
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };

                btnYes.MouseEnter += (s, e) => btnYes.Background = new SolidColorBrush(Color.FromRgb(219, 50, 36));
                btnYes.MouseLeave += (s, e) => btnYes.Background = new SolidColorBrush(Color.FromRgb(234, 67, 53));
                btnYes.Click += (s, e) => { _result = true; this.Close(); };

                buttonArea.Children.Add(btnNo);
                buttonArea.Children.Add(btnYes);
                Grid.SetColumn(buttonArea, 1);
                Grid.SetRow(buttonArea, 1);

                contentGrid.Children.Add(iconContainer);
                contentGrid.Children.Add(messageArea);
                contentGrid.Children.Add(buttonArea);

                mainGrid.Children.Add(accentHeader);
                mainGrid.Children.Add(contentGrid);

                mainCard.Child = mainGrid;
                this.Content = mainCard;

                // Add keyboard support for Enter/Escape keys
                this.KeyDown += CustomMessageBox_KeyDown;
                this.Focusable = true;
                this.Focus();
            }

            /// <summary>
            /// Handles keyboard input for delete confirmation message box
            /// Enter = Yes (delete), Escape = No (cancel)
            /// </summary>
            private void CustomMessageBox_KeyDown(object sender, KeyEventArgs e)
            {
                switch (e.Key)
                {
                    case Key.Enter:
                        _result = true;
                        this.Close();
                        e.Handled = true;
                        break;
                    case Key.Escape:
                        _result = false;
                        this.Close();
                        e.Handled = true;
                        break;
                }
            }
        }
        #endregion

        #region ShowTabDeleteConfirmationForm - Tab Deletion Dialog
        /// <summary>
        /// Shows a modern WPF tab deletion confirmation dialog
        /// Converted from TrayManager.ShowTabDeleteConfirmationForm with identical functionality
        /// </summary>
        /// <param name="tabName">The name of the tab to delete</param>
        /// <param name="itemCount">The number of items in the tab</param>
        /// <returns>True if Yes was clicked, False if No was clicked</returns>
        public static bool ShowTabDeleteConfirmationForm(string tabName, int itemCount)
        {
            try
            {
                var messageBox = new TabDeleteConfirmationWindow(tabName, itemCount);
                messageBox.ShowDialog();
                return messageBox.DialogResult;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error showing tab delete confirmation: {ex.Message}");
                return false;
            }
        }
        #endregion

        #region TabDeleteConfirmationWindow - Internal WPF Window Class
        /// <summary>
        /// Internal WPF window for tab deletion confirmation dialog
        /// </summary>
        private class TabDeleteConfirmationWindow : Window
        {
            private bool _result = false;
            private Color _userAccentColor;
            private string _tabName;
            private int _itemCount;

            public new bool DialogResult => _result;

            public TabDeleteConfirmationWindow(string tabName, int itemCount)
            {
                _tabName = tabName;
                _itemCount = itemCount;
                InitializeComponent();
                PositionWindowOnMouseScreen(this);
                PlayDingSound();
            }

            private void InitializeComponent()
            {
                // Get user's accent color
                string selectedColorName = SettingsManager.SelectedColor;
                var mediaColor = Utility.GetColorFromName(selectedColorName);
                _userAccentColor = mediaColor;

                // Modern WPF window setup
                this.Title = Strings.DeleteTabTitle;
                this.Width = 420;
                this.Height = 220;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.AllowsTransparency = true;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.ResizeMode = ResizeMode.NoResize;
                this.Topmost = true;
                this.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) this.DragMove(); };

                // Set icon
                try
                {
                    this.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        System.Drawing.Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName).Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                }
                catch { }

                CreateTabDeleteContent();
            }

            private void CreateTabDeleteContent()
            {
                // Main white card
                Border mainCard = new Border
                {
                    Background = Brushes.White,
                    Margin = new Thickness(8, 8, 8, 1),
                    Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        Direction = 270,
                        ShadowDepth = 2,
                        BlurRadius = 10,
                        Opacity = 0.1
                    }
                };

          Grid mainGrid = new Grid();
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // --- FIX: Allows the window height to be pushed ---

                // Accent header
                Border accentHeader = new Border
                {
                    Background = new SolidColorBrush(_userAccentColor),
                    Height = 8
                };
                Grid.SetRow(accentHeader, 0);

                // Content area
                Grid contentGrid = new Grid { Margin = new Thickness(24, 24, 24, 12) }; // Extra bottom margin for breathing room
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Let text use all horizontal space
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // --- FIX: Let message dictate height ---
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) }); // Fixed button area
                Grid.SetRow(contentGrid, 1);

                // Warning icon
                Border iconContainer = new Border
                {
                    Width = 48,
                    Height = 48,
                    Background = new SolidColorBrush(Color.FromArgb(15, _userAccentColor.R, _userAccentColor.G, _userAccentColor.B)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0)
                };

                TextBlock warningIcon = new TextBlock
                {
                    Text = "🗂",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 42,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(_userAccentColor),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                iconContainer.Child = warningIcon;
                Grid.SetColumn(iconContainer, 0);
                Grid.SetRow(iconContainer, 0);

                // Message area
                StackPanel messageArea = new StackPanel
                {
                    Margin = new Thickness(8, 4, 0, 0)
                };

                TextBlock titleLabel = new TextBlock
                {
                    Text = Strings.DeleteTabTitle,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                    Margin = new Thickness(0, 0, 0, 4)
                };

                string itemText = _itemCount == 1 ? "item" : "items";
                TextBlock messageLabel = new TextBlock
                {
                    Text = $"Are you sure you want to delete tab\n '{_tabName}'?\nThis tab contains {_itemCount} {itemText} that will be permanently removed.",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 280
                };

                messageArea.Children.Add(titleLabel);
                messageArea.Children.Add(messageLabel);
                Grid.SetColumn(messageArea, 1);
                Grid.SetRow(messageArea, 0);

                // Button area
                StackPanel buttonArea = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 8, 0, 0)
                };

                // No button (safe action)
                Button btnNo = new Button
                {
                    Content = Strings.ButtonNo,
                    Width = 80,
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(_userAccentColor),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 4, 0)
                };

                Color noButtonHover = Color.FromRgb(
                    (byte)Math.Max(0, _userAccentColor.R - 25),
                    (byte)Math.Max(0, _userAccentColor.G - 25),
                    (byte)Math.Max(0, _userAccentColor.B - 25)
                );

                btnNo.MouseEnter += (s, e) => btnNo.Background = new SolidColorBrush(noButtonHover);
                btnNo.MouseLeave += (s, e) => btnNo.Background = new SolidColorBrush(_userAccentColor);
                btnNo.Click += (s, e) => { _result = false; this.Close(); };

                // Yes button (danger action)
                Button btnYes = new Button
                {
                    Content = Strings.ButtonYes,
                    Width = 80,
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(Color.FromRgb(234, 67, 53)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };

                btnYes.MouseEnter += (s, e) => btnYes.Background = new SolidColorBrush(Color.FromRgb(219, 50, 36));
                btnYes.MouseLeave += (s, e) => btnYes.Background = new SolidColorBrush(Color.FromRgb(234, 67, 53));
                btnYes.Click += (s, e) => { _result = true; this.Close(); };

                buttonArea.Children.Add(btnNo);
                buttonArea.Children.Add(btnYes);
                Grid.SetColumn(buttonArea, 1);
                Grid.SetRow(buttonArea, 1);

                contentGrid.Children.Add(iconContainer);
                contentGrid.Children.Add(messageArea);
                contentGrid.Children.Add(buttonArea);

                mainGrid.Children.Add(accentHeader);
                mainGrid.Children.Add(contentGrid);

                mainCard.Child = mainGrid;
                this.Content = mainCard;

                // Add keyboard support for Enter/Escape keys
                this.KeyDown += TabDeleteConfirmation_KeyDown;
                this.Focusable = true;
                this.Focus();
            }

            /// <summary>
            /// Handles keyboard input for tab deletion confirmation message box
            /// Enter = Yes (delete tab), Escape = No (cancel)
            /// </summary>
            private void TabDeleteConfirmation_KeyDown(object sender, KeyEventArgs e)
            {
                switch (e.Key)
                {
                    case Key.Enter:
                        _result = true;
                        this.Close();
                        e.Handled = true;
                        break;
                    case Key.Escape:
                        _result = false;
                        this.Close();
                        e.Handled = true;
                        break;
                }
            }
        }
        #endregion
    }
}
