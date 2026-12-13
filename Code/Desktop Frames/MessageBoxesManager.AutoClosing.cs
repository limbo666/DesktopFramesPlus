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
        #region ShowAutoClosingMessageBoxForm - Auto-Closing Notification Dialog
        /// <summary>
        /// Shows a modern WPF auto-closing notification dialog
        /// Converted from Windows Forms with identical functionality and auto-close timer
        /// </summary>
        /// <param name="message">The message to display</param>
        /// <param name="title">The dialog title</param>
        /// <param name="autoCloseTimeMs">Time in milliseconds before auto-close (default: 2000)</param>
        public static void ShowAutoClosingMessageBoxForm(string message, string title, int autoCloseTimeMs = 2000)
        {
            try
            {
                var messageBox = new AutoClosingMessageBoxWindow(message, title, autoCloseTimeMs);
                messageBox.Show(); // Use Show() instead of ShowDialog() for non-blocking notifications
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error showing auto-closing MessageBox: {ex.Message}");
                // Fallback to regular message box
                System.Windows.MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        #endregion

        #region AutoClosingMessageBoxWindow - Internal WPF Window Class
        /// <summary>
        /// Internal WPF window for auto-closing notification dialogs
        /// </summary>
        private class AutoClosingMessageBoxWindow : Window
        {
            private Color _userAccentColor;
            private string _message;
            private string _title;
            private int _autoCloseTimeMs;
            private System.Windows.Threading.DispatcherTimer _autoCloseTimer;
            private TextBlock _autoCloseLabel;
            private int _remainingSeconds;

            public AutoClosingMessageBoxWindow(string message, string title, int autoCloseTimeMs)
            {
                _message = message;
                _title = title;
                _autoCloseTimeMs = autoCloseTimeMs;
                _remainingSeconds = autoCloseTimeMs / 1000;
                InitializeComponent();
                PositionWindowOnMouseScreen(this);
                PlayNotificationSound();
                StartAutoCloseTimer();
            }

            private void InitializeComponent()
            {
                // Get user's accent color
                string selectedColorName = SettingsManager.SelectedColor;
                var mediaColor = Utility.GetColorFromName(selectedColorName);
                _userAccentColor = mediaColor;

                // Modern WPF window setup
                this.Title = _title;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.AllowsTransparency = true;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.ResizeMode = ResizeMode.NoResize;
                this.Topmost = true;
                this.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) this.DragMove(); };

                // --- FUTURE-PROOF FIX: Native WPF Auto-Sizing ---
                this.Width = 500; // A generous, standard width for all dialogs
                this.MinHeight = 220; // Ensures it doesn't look too small for short messages
                this.SizeToContent = SizeToContent.Height; // Magic: Pushes the window downwards to fit any amount of text!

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

                CreateAutoClosingContent();
            }

            private Size MeasureText(string text)
            {
                var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var formattedText = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 14, Brushes.Black, 96);
                formattedText.MaxTextWidth = 380;
                return new Size(formattedText.Width, formattedText.Height);
            }

            private void CreateAutoClosingContent()
            {
                // Main white card
                Border mainCard = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(8),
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
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(45) }); // Header (slightly smaller)
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content

                // Header with accent color and auto-close indicator
                Border headerBorder = new Border
                {
                    Background = new SolidColorBrush(_userAccentColor),
                    Height = 45
                };
                Grid.SetRow(headerBorder, 0);

                Grid headerGrid = new Grid();
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

                // Title
                TextBlock titleLabel = new TextBlock
                {
                    Text = _title,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(15, 0, 0, 0)
                };
                Grid.SetColumn(titleLabel, 0);

                // Auto-close indicator
                _autoCloseLabel = new TextBlock
                {
                    Text = $"Auto-closing in {_remainingSeconds}s",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                Grid.SetColumn(_autoCloseLabel, 1);

                // Manual close button
                Button manualCloseButton = new Button
                {
                    Content = "✕",
                    Width = 24,
                    Height = 20,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                manualCloseButton.MouseEnter += (s, e) => manualCloseButton.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                manualCloseButton.MouseLeave += (s, e) => manualCloseButton.Background = Brushes.Transparent;
                manualCloseButton.Click += (s, e) => this.Close();
                Grid.SetColumn(manualCloseButton, 2);

                headerGrid.Children.Add(titleLabel);
                headerGrid.Children.Add(_autoCloseLabel);
                headerGrid.Children.Add(manualCloseButton);
                headerBorder.Child = headerGrid;

                // Content area with centered message
                Border contentBorder = new Border
                {
                    Background = Brushes.White,
                    Padding = new Thickness(20)
                };
                Grid.SetRow(contentBorder, 1);

                TextBlock messageLabel = new TextBlock
                {
                    Text = _message,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(60, 64, 67)),
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center, // Center for notifications
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                contentBorder.Child = messageLabel;

                mainGrid.Children.Add(headerBorder);
                mainGrid.Children.Add(contentBorder);

                mainCard.Child = mainGrid;
                this.Content = mainCard;

                // Add keyboard support for Enter/Escape keys
                this.KeyDown += AutoClosingMessageBox_KeyDown;
                this.Focusable = true;
                this.Focus();
            }

            /// <summary>
            /// Handles keyboard input for auto-closing notification message box
            /// Enter/Escape = Close immediately (stop auto-close timer)
            /// </summary>
            private void AutoClosingMessageBox_KeyDown(object sender, KeyEventArgs e)
            {
                switch (e.Key)
                {
                    case Key.Enter:
                    case Key.Escape:
                        _autoCloseTimer?.Stop();
                        this.Close();
                        e.Handled = true;
                        break;
                }
            }

            private void StartAutoCloseTimer()
            {
                _autoCloseTimer = new System.Windows.Threading.DispatcherTimer();
                _autoCloseTimer.Interval = TimeSpan.FromSeconds(1);
                _autoCloseTimer.Tick += AutoCloseTimer_Tick;
                _autoCloseTimer.Start();
            }

            private void AutoCloseTimer_Tick(object sender, EventArgs e)
            {
                _remainingSeconds--;
                if (_remainingSeconds <= 0)
                {
                    _autoCloseTimer.Stop();
                    this.Close();
                }
                else
                {
                    _autoCloseLabel.Text = $"Auto-closing in {_remainingSeconds}s";
                }
            }

            private void PlayNotificationSound()
            {
                try
                {
                    if (SettingsManager.IsLogEnabled)
                    {
                        System.Media.SystemSounds.Asterisk.Play();
                    }
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error playing sound: {ex.Message}");
                }
            }

            protected override void OnClosed(EventArgs e)
            {
                _autoCloseTimer?.Stop();
                _autoCloseTimer = null;
                base.OnClosed(e);
            }
        }
        #endregion
    }
}
