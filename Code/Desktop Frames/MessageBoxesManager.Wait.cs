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
        /// <summary>
        /// Internal WPF window for wait/loading operations
        /// </summary>
        private class WaitWindow : Window
        {
            public WaitWindow(string title, string message)
            {
                InitializeComponent(title, message);
            }

            private void InitializeComponent(string title, string message)
            {
                this.Title = title;
                this.Width = 350;
                this.Height = 180;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.AllowsTransparency = true;
                this.Topmost = true;
                this.ResizeMode = ResizeMode.NoResize;
                this.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) this.DragMove(); };

                CreateWaitContent(title, message);
            }

            private void CreateWaitContent(string title, string message)
            {
                // Main container with modern styling
                Border mainBorder = new Border
                {
                    Background = Brushes.White,
                    Margin = new Thickness(8),
                    Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        Direction = 270,
                        ShadowDepth = 4,
                        Opacity = 0.15,
                        BlurRadius = 8
                    }
                };

                StackPanel waitStack = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Orientation = Orientation.Vertical
                };

                // App title
                TextBlock titleText = new TextBlock
                {
                    Text = title,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 16,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(Color.FromRgb(66, 133, 244)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                waitStack.Children.Add(titleText);

                // Logo with fallback
                System.Windows.Controls.Image logoImage = new System.Windows.Controls.Image
                {
                    Width = 32,
                    Height = 32,
                    Margin = new Thickness(0, 0, 0, 10),
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                try
                {
                    var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                    var resourceStream = assembly.GetManifestResourceStream("Desktop_Frames.Resources.logo1.png");
                    if (resourceStream != null)
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.StreamSource = resourceStream;
                        bitmap.EndInit();
                        logoImage.Source = bitmap;
                    }
                    else
                    {
                        string exePath = System.Reflection.Assembly.GetEntryAssembly().Location;
                        logoImage.Source = Utility.ToImageSource(System.Drawing.Icon.ExtractAssociatedIcon(exePath));
                    }
                }
                catch
                {
                    try
                    {
                        string exePath = System.Reflection.Assembly.GetEntryAssembly().Location;
                        logoImage.Source = Utility.ToImageSource(System.Drawing.Icon.ExtractAssociatedIcon(exePath));
                    }
                    catch
                    {
                        // Hide logo if all attempts fail
                        logoImage.Visibility = Visibility.Collapsed;
                    }
                }
                waitStack.Children.Add(logoImage);

                // Wait message
                TextBlock waitText = new TextBlock
                {
                    Text = message,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(95, 99, 104)),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                waitStack.Children.Add(waitText);

                mainBorder.Child = waitStack;
                this.Content = mainBorder;
            }
        }

        /// <summary>
        /// Creates and shows a standardized wait window for long operations
        /// Converted from WPF with improved styling and DPI awareness
        /// </summary>
        /// <param name="title">The title of the wait window</param>
        /// <param name="message">The message to display</param>
        /// <returns>The wait window instance (caller should close it when done)</returns>
        public static Window CreateWaitWindow(string title = "Desktop Frames +", string message = "Please wait...")
        {
            try
            {
                var waitWindow = new WaitWindow(title, message);
                PositionWindowOnMouseScreen(waitWindow);
                return waitWindow;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error creating wait window: {ex.Message}");
                // Return a basic fallback window
                return new Window
                {
                    Title = title,
                    Width = 350,
                    Height = 180,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new TextBlock { Text = message, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
            }
        }
    }
}
