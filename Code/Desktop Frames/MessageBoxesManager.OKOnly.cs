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
        public static void ShowOKOnlyMessageBoxFormStatic(string msgboxMessage, string msgboxTitle)
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(msgboxMessage, msgboxTitle);
        }


        #region ShowOKOnlyMessageBoxForm - Information/Error Dialog
        /// <summary>
        /// Shows a modern WPF OK-only dialog with dynamic sizing for variable message lengths
        /// Converted from TrayManager.ShowOKOnlyMessageBoxForm with identical functionality
        /// </summary>
        /// <param name="message">The message to display</param>
        /// <param name="title">The dialog title</param>
        public static void ShowOKOnlyMessageBoxForm(string message, string title)
        {
            try
            {
                var messageBox = new OKOnlyMessageBoxWindow(message, title);
                messageBox.ShowDialog();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error showing OK-only MessageBox: {ex.Message}");
                // Fallback to system message box
                System.Windows.MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        #endregion

        #region OKOnlyMessageBoxWindow - Internal WPF Window Class
        /// <summary>
        /// Internal WPF window for OK-only information/error dialogs with dynamic sizing
        /// </summary>
        private class OKOnlyMessageBoxWindow : Window
        {
            private Color _userAccentColor;
            private string _message;
            private string _title;

            public OKOnlyMessageBoxWindow(string message, string title)
            {
                _message = message;
                _title = title;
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

                // Modern WPF window setup with dynamic sizing
                this.Title = _title;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.AllowsTransparency = true;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.ResizeMode = ResizeMode.NoResize;
                this.Topmost = true;
                this.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) this.DragMove(); };

                // Dynamic sizing based on message length
                var textSize = MeasureText(_message);
                int dynamicHeight = Math.Max(220, (int)(textSize.Height + 200));
                this.Width = 450;
                this.Height = dynamicHeight;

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

                CreateOKOnlyContent();
            }

            private Size MeasureText(string text)
            {
                var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var formattedText = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 14, Brushes.Black, 96);
                formattedText.MaxTextWidth = 380;
                return new Size(formattedText.Width, formattedText.Height);
            }

            private void CreateOKOnlyContent()
            {
                // Main white card
                Border mainCard = new Border
                {
                    Background = Brushes.White,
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
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) }); // Accent header
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content

                // Accent header
                Border accentHeader = new Border
                {
                    Background = new SolidColorBrush(_userAccentColor),
                    Height = 6
                };
                Grid.SetRow(accentHeader, 0);

                // Content area
                Grid contentGrid = new Grid
                {
                    Margin = new Thickness(24)
                };
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });

                Grid.SetRow(contentGrid, 1);

                // Info icon
                Border iconContainer = new Border
                {
                    Width = 48,
                    Height = 48,
                    Background = new SolidColorBrush(Color.FromArgb(15, _userAccentColor.R, _userAccentColor.G, _userAccentColor.B)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0)
                };

                TextBlock infoIcon = new TextBlock
                {
                    Text = "ℹ",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 42,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(_userAccentColor),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                iconContainer.Child = infoIcon;
                Grid.SetColumn(iconContainer, 0);
                Grid.SetRow(iconContainer, 0);

                // Message area
                StackPanel messageArea = new StackPanel
                {
                    Margin = new Thickness(8, 4, 0, 0)
                };

                TextBlock titleLabel = new TextBlock
                {
                    Text = _title,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                TextBlock messageLabel = new TextBlock
                {
                    Text = _message,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 320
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

                // OK button with user's accent color
                Button btnOK = new Button
                {
                    Content = Strings.ButtonOk,
                    Width = 90,
                    Height = 36,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(_userAccentColor),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };

                Color okButtonHover = Color.FromRgb(
                    (byte)Math.Max(0, _userAccentColor.R - 25),
                    (byte)Math.Max(0, _userAccentColor.G - 25),
                    (byte)Math.Max(0, _userAccentColor.B - 25)
                );

                btnOK.MouseEnter += (s, e) => btnOK.Background = new SolidColorBrush(okButtonHover);
                btnOK.MouseLeave += (s, e) => btnOK.Background = new SolidColorBrush(_userAccentColor);
                btnOK.Click += (s, e) => this.Close();

                buttonArea.Children.Add(btnOK);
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
                this.KeyDown += OKOnlyMessageBox_KeyDown;
                this.Focusable = true;
                this.Focus();
            }

            /// <summary>
            /// Handles keyboard input for OK-only message box
            /// Enter = OK/Close, Escape = Close
            /// </summary>
            private void OKOnlyMessageBox_KeyDown(object sender, KeyEventArgs e)
            {
                switch (e.Key)
                {
                    case Key.Enter:
                    case Key.Escape:
                        this.Close();
                        e.Handled = true;
                        break;
                }
            }
        }
        #endregion
    }
}
