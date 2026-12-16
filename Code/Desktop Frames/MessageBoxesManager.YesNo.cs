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
        #region ShowCustomYesNoMessageBox - Generic Confirmation Dialog
        /// <summary>
        /// Shows a modern WPF Yes/No confirmation dialog with custom message and title
        /// </summary>
        /// <param name="message">The question to ask the user</param>
        /// <param name="title">The dialog title</param>
        /// <returns>True if Yes was clicked, False if No was clicked</returns>
        public static bool ShowCustomYesNoMessageBox(string message, string title, NotificationSound? overrideSound = null) =>
            ShowConfirmation(message, title, overrideSound, null);

        internal static bool ShowActionConfirmation(string message, string title, string confirmAction) =>
            ShowConfirmation(message, title, null, confirmAction);

        private static bool ShowConfirmation(string message, string title, NotificationSound? overrideSound, string? confirmAction)
        {
            try
            {
                // --- FIX: Prevent WPF from killing the app if this is the first window opened at startup ---
                var app = System.Windows.Application.Current;
                ShutdownMode originalMode = ShutdownMode.OnLastWindowClose;

                if (app != null)
                {
                    originalMode = app.ShutdownMode;
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                }

                var messageBox = new CustomYesNoMessageBoxWindow(message, title, overrideSound, confirmAction);
                messageBox.ShowDialog();

                // Restore the original shutdown mode so the app behaves normally afterwards
                if (app != null)
                {
                    app.ShutdownMode = originalMode;
                }

                return messageBox.DialogResult;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error showing Yes/No MessageBox: {ex.Message}");
                return false;
            }
        }
        #endregion



        #region CustomYesNoMessageBoxWindow - Internal WPF Window Class
        /// <summary>
        /// Internal WPF window for generic Yes/No confirmation dialogs
        /// </summary>
        private class CustomYesNoMessageBoxWindow : Window
        {
            private bool _result = false;
            private Color _userAccentColor;
            private string _message;
            private string _title;

            public new bool DialogResult => _result;

            public CustomYesNoMessageBoxWindow(string message, string title, NotificationSound? overrideSound, string? confirmAction)
            {
                _message = message;
                _title = title;
                InitializeComponent(confirmAction);
                PositionWindowOnMouseScreen(this);
                PlayDingSound(overrideSound);
            }
            // --- FIX: Add Text Measurement for Dynamic Sizing ---
            private Size MeasureText(string text, int maxTextWidth, int fontSize, FontWeight weight)
            {
                var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal);
                var formattedText = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black, 96);
                if (maxTextWidth > 0) formattedText.MaxTextWidth = maxTextWidth;
                return new Size(formattedText.Width, formattedText.Height);
            }
            private void InitializeComponent(string? confirmAction)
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

                // --- FIX: Dynamic Width (for long titles) & Height ---
                // 1. Measure the title (Size 18, Bold) to see if we need to expand horizontally
                var titleSize = MeasureText(_title, 0, 18, FontWeights.Bold);
                int dynamicWidth = Math.Max(450, (int)titleSize.Width + 160); // 160px for the icon, margins, and padding

                // Cap the maximum width so it doesn't span across the whole monitor if someone passes a crazy title
                dynamicWidth = Math.Min(dynamicWidth, 800);
                this.Width = dynamicWidth;

                // 2. Measure the message using the new dynamic width constraint
                int messageMaxWidth = dynamicWidth - 150;
                var textSize = MeasureText(_message, messageMaxWidth, 14, FontWeights.Normal);

                int dynamicHeight = Math.Max(220, (int)(textSize.Height + 170)); // 170px for headers, buttons, and margins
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

                CreateContent(confirmAction);
            }

            private void CreateContent(string? confirmAction)
            {
                Color cancelColor = confirmAction == null ? _userAccentColor : Color.FromRgb(108, 117, 125);
                Color confirmColor = confirmAction == null ? Color.FromRgb(234, 67, 53) : Color.FromRgb(0, 123, 181);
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
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                // Accent header
                Border accentHeader = new Border
                {
                    Background = new SolidColorBrush(_userAccentColor),
                    Height = 8
                };
                Grid.SetRow(accentHeader, 0);

                // Content area
                Grid contentGrid = new Grid { Margin = new Thickness(24) };
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });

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
                    Text = confirmAction == null ? "⚠" : "ⓘ",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 32,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(_userAccentColor),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                iconContainer.Child = warningIcon;
                Grid.SetColumn(iconContainer, 0); Grid.SetRow(iconContainer, 0);

                // Message area
                StackPanel messageArea = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
                TextBlock titleLabel = new TextBlock
                {
                    Text = _title,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(32, 33, 36)),
                    Margin = new Thickness(0, 0, 0, 4)
                };
                TextBlock messageLabel = new TextBlock
                {
                    Text = _message,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 10, 15) // Clean margins, let the Grid handle the boundaries natively
                };
                messageArea.Children.Add(titleLabel); messageArea.Children.Add(messageLabel);
                Grid.SetColumn(messageArea, 1); Grid.SetRow(messageArea, 0);

                // Button area
                StackPanel buttonArea = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 8, 0, 0)
                };

                // No Button
                Button btnNo = new Button
                {
                    Content = confirmAction == null ? Strings.ButtonNo : Strings.BtnCancel,
                    MinWidth = 80,
                    Padding = new Thickness(10, 0, 10, 0),
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(cancelColor),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 4, 0)
                };
                btnNo.MouseEnter += (s, e) => btnNo.Background = new SolidColorBrush(Color.FromRgb((byte)Math.Max(0, cancelColor.R - 25), (byte)Math.Max(0, cancelColor.G - 25), (byte)Math.Max(0, cancelColor.B - 25)));
                btnNo.MouseLeave += (s, e) => btnNo.Background = new SolidColorBrush(cancelColor);
                btnNo.Click += (s, e) => { _result = false; this.Close(); };

                // Yes Button (Red for Reset/Danger actions)
                Button btnYes = new Button
                {
                    Content = confirmAction ?? Strings.ButtonYes,
                    MinWidth = 80,
                    Padding = new Thickness(10, 0, 10, 0),
                    Height = 32,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(confirmColor),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                btnYes.MouseEnter += (s, e) => btnYes.Background = new SolidColorBrush(confirmAction == null ? Color.FromRgb(219, 50, 36) : Color.FromRgb(0, 101, 151));
                btnYes.MouseLeave += (s, e) => btnYes.Background = new SolidColorBrush(confirmColor);
                btnYes.Click += (s, e) => { _result = true; this.Close(); };

                buttonArea.Children.Add(btnNo); buttonArea.Children.Add(btnYes);
                Grid.SetColumn(buttonArea, 1); Grid.SetRow(buttonArea, 1);

                contentGrid.Children.Add(iconContainer); contentGrid.Children.Add(messageArea); contentGrid.Children.Add(buttonArea);
                mainGrid.Children.Add(accentHeader); mainGrid.Children.Add(contentGrid);
                mainCard.Child = mainGrid;
                this.Content = mainCard;

                this.KeyDown += (s, e) => { if (e.Key == Key.Enter) { _result = true; this.Close(); } else if (e.Key == Key.Escape) { _result = false; this.Close(); } };
                this.Focusable = true; this.Focus();
            }
        }
        #endregion
    }
}
