using Desktop_Frames.Localization;
using System;
using System.IO;
using System.Media;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    /// <summary>
    /// Manager class for modern WPF message boxes and dialogs
    /// DPI-aware with monitor positioning support and consistent styling
    /// </summary>
    public static partial class MessageBoxesManager
    {
        public static Border CreateUnifiedMessage(string message)
        {
            var border = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F21F1F1F")), // Dark, High Opacity
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(20, 12, 20, 12),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 3, Opacity = 0.4 },
                IsHitTestVisible = false // Clicks pass through
            };

            var stack = new StackPanel { Orientation = Orientation.Vertical };

            // 1. Main Message
            var msgBlock = new TextBlock
            {
                Text = message,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };

            // 2. Branding Subtitle
            var brandBlock = new TextBlock
            {
                Text = "Desktop Frames +",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#99FFFFFF")), // Dimmed White
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9,
                FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };

            stack.Children.Add(msgBlock);
            stack.Children.Add(brandBlock);
            border.Child = stack;

            return border;
        }

        #region Helper Methods for Future Message Boxes
        /// <summary>
        /// Converts WPF Color to System.Drawing.Color for compatibility
        /// </summary>
        private static System.Drawing.Color ConvertToDrawingColor(Color mediaColor)
        {
            return System.Drawing.Color.FromArgb(mediaColor.A, mediaColor.R, mediaColor.G, mediaColor.B);
        }

        /// <summary>
        /// Positions window on the screen where the mouse is currently located
        /// </summary>
        /// <summary>
        /// Positions window on the screen where the mouse is currently located with DPI scaling support
        /// </summary>
        private static void PositionWindowOnMouseScreen(Window window)
        {
            try
            {
                var mousePosition = System.Windows.Forms.Cursor.Position;
                var mouseScreen = System.Windows.Forms.Screen.FromPoint(mousePosition);

                // Get DPI scale factor for proper WPF positioning
                double dpiScale = GetMessageBoxDpiScaleFactor();
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Mouse position: X={mousePosition.X}, Y={mousePosition.Y}, DPI scale: {dpiScale}");

                // Convert physical pixels to device-independent units (DIUs)
                double screenLeftDiu = mouseScreen.WorkingArea.Left / dpiScale;
                double screenTopDiu = mouseScreen.WorkingArea.Top / dpiScale;
                double screenWidthDiu = mouseScreen.WorkingArea.Width / dpiScale;
                double screenHeightDiu = mouseScreen.WorkingArea.Height / dpiScale;

                // Calculate center position in DIUs
                double centerX = screenLeftDiu + (screenWidthDiu - window.Width) / 2;
                double centerY = screenTopDiu + (screenHeightDiu - window.Height) / 2;

                window.Left = centerX;
                window.Top = centerY;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Positioned message box at X={centerX}, Y={centerY} on screen '{mouseScreen.DeviceName}' (DPI scale: {dpiScale})");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error positioning message box: {ex.Message}");
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, "Falling back to CenterScreen positioning");
            }
        }

        /// <summary>
        /// Gets the DPI scale factor for proper WPF message box positioning
        /// </summary>
        private static double GetMessageBoxDpiScaleFactor()
        {
            try
            {
                // Use Graphics to get the screen's DPI
                using (var graphics = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    float dpiX = graphics.DpiX; // Horizontal DPI
                    return dpiX / 96.0; // Standard DPI is 96, so scale factor = dpiX / 96
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.UI, $"Could not get DPI scale factor for message box: {ex.Message}. Using default scale of 1.0");
                return 1.0; // Default to no scaling if DPI detection fails
            }
        }

        /// <summary>
        /// Plays the ding.wav sound from embedded resources
        /// </summary>
        private static void PlayDingSound(NotificationSound? overrideSound = null)
        {
            if (SettingsManager.EnableSounds == false)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI,
                    "MessageBoxes: Sound is muted, skipping ding sound playback");
                return;
            }

            try
            {
                string resourceName;

                // Use the override if provided, otherwise fallback to the user's saved setting
                NotificationSound soundToPlay = overrideSound ?? SettingsManager.NotificationSound;

                switch (soundToPlay)
                {
                    case NotificationSound.NadaAlert:
                        resourceName = "Desktop_Frames.Resources.notification_message-nada-1-326000.wav";
                        break;
                    case NotificationSound.DoubleDing:
                        resourceName = "Desktop_Frames.Resources.soundshelfstudio-ui-notification-pop-513564.wav";
                        break;
                    case NotificationSound.SmoothTickle:
                        resourceName = "Desktop_Frames.Resources.36505577-smooth-simple-notification-274738.wav";
                        break;
                    case NotificationSound.MessageDing:
                        resourceName = "Desktop_Frames.Resources.dragon-studio-new-notification-444814.wav";
                        break;
                    case NotificationSound.GentleDing:
                        resourceName = "Desktop_Frames.Resources.notification_message-best-notification-1-286672.wav";
                        break;
                    case NotificationSound.SoftDing:
                        resourceName = "Desktop_Frames.Resources.universfield-soft-notice-146623.wav";
                        break;
                    case NotificationSound.DefaultSound:
                    default:
                        resourceName = "Desktop_Frames.Resources.ui-8-warning-sound-effect-336254.wav";
                        break;
                }

                using (Stream soundStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (soundStream != null)
                    {
                        using (SoundPlayer player = new SoundPlayer(soundStream))
                        {
                            player.Play();
                        }
                    }
                    else
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.UI, $"Sound resource '{resourceName}' not found.");
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error playing sound: {ex.Message}");
            }
        }
        #endregion

    }
}
