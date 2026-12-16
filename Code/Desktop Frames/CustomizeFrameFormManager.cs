using Desktop_Frames.Localization;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Diagnostics;

namespace Desktop_Frames
{
    /// <summary>
    /// Modern WPF form for customizing frame-specific properties
    /// Converted from Windows Forms CustomizeFrameForm with identical functionality
    /// DPI-aware with monitor positioning support
    /// </summary>
    public partial class CustomizeFrameFormManager : Window
    {
        #region Private Fields
        private dynamic _frame;
        private bool _result = false;

        // Controls for the 12 customization settings
        private ComboBox _cmbCustomColor;
        private ComboBox _cmbCustomLaunchEffect;
        private ComboBox _cmbframeBorderColor;
        private NumericTextBox _nudframeBorderThickness;
        private ComboBox _cmbTitleTextColor;
        private ComboBox _cmbTitleTextSize;
        private CheckBox _chkBoldTitleText;
        private ComboBox _cmbPortalView; // --- NEW: Portal View Mode Selector ---
        private ComboBox _cmbIconSize;
        private NumericTextBox _nudIconSpacing;
        private ComboBox _cmbTextColor;
        private CheckBox _chkDisableTextShadow;
        private CheckBox _chkGrayscaleIcons;

        // --- NEW: Global Action Tracking ---
        private Button _btnApply;
        private Button _btnSave;
        private bool _isCtrlPressed = false;

        // Valid options from existing code
        private readonly string[] _validColors = { "Red", "Green", "Teal", "Blue", "Bismark", "White", "Beige", "Gray", "Black", "Purple", "Fuchsia", "Yellow", "Orange" };
        private readonly string[] _validEffects = { "Zoom", "Bounce", "FadeOut", "SlideUp", "Rotate", "Agitate", "GrowAndFly", "Pulse", "Elastic", "Flip3D", "Spiral", "Shockwave", "Matrix", "Supernova", "Teleport" };
        private readonly string[] _validTextSizes = { "Small", "Medium", "Large" };
        private readonly string[] _validIconSizes = { "Tiny", "Small", "Medium", "Large", "Huge" };

        private Color _userAccentColor;
		#endregion

		#region Constructor
		/// <summary>
		/// Initialize the Customize Frame WPF form with frame-specific data
		/// </summary>
		/// <param name="frame">The frame object to customize</param>
		public CustomizeFrameFormManager(dynamic frame)
        {
			// Get the most current frame data from Framemanager to avoid stale references
			_frame = GetCurrentFrameData(frame);
            InitializeComponent();
            LoadCurrentValues();
        }
        #endregion

        #region Public Properties
        /// <summary>
        /// Gets whether the user clicked Save (true) or Cancel (false)
        /// </summary>
        public new bool DialogResult => _result;
        #endregion

        #region Form Initialization
        private void InitializeComponent()
        {
            try
            {
                // Get user's accent color for modern design elements
                string selectedColorName = SettingsManager.SelectedColor;
                var mediaColor = Utility.GetColorFromName(selectedColorName);
                _userAccentColor = mediaColor;

                // Modern WPF window setup with DPI awareness
                this.Title = Strings.CustomizeTitle;
                this.Width = 500;
                this.Height = 675;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.WindowStyle = WindowStyle.None;
                this.AllowsTransparency = true;
                this.Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
                this.ResizeMode = ResizeMode.NoResize;

                // Set icon from executable
                try
                {
                    this.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName).Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                }
                catch { } // Ignore icon loading errors

                // Main container with modern card design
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

                // Main grid layout
                Grid mainGrid = new Grid();
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) }); // Header
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) }); // Footer

                CreateHeader(mainGrid);
                CreateContent(mainGrid);
                CreateFooter(mainGrid);

                mainCard.Child = mainGrid;
                this.Content = mainCard;

                // Position form on the screen where mouse is currently located
                PositionFormOnMouseScreen();

                // Add keyboard support for Enter/Escape keys
                this.KeyDown += CustomizeFrameForm_KeyDown;

                // --- NEW: Global Action CTRL Hooks ---
                this.PreviewKeyDown += Window_PreviewKeyDown;
                this.PreviewKeyUp += Window_PreviewKeyUp;
                this.Deactivated += Window_Deactivated; // Safety reset if window loses focus

                this.Focusable = true;
                this.Focus();

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Initialized CustomizeFrameFormWPF for frame '{_frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error initializing CustomizeFrameFormWPF: {ex.Message}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgFormInitFailed", ex.Message), Strings.DlgFormError);
            }
        }

        #region Global Action Input Handlers (CTRL Key)
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                UpdateButtonsState(true);
            }
        }

        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                UpdateButtonsState(false);
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            UpdateButtonsState(false);
        }

        private void UpdateButtonsState(bool ctrlPressed)
        {
            if (_btnApply == null || _btnSave == null) return;
            if (_isCtrlPressed == ctrlPressed) return;

            _isCtrlPressed = ctrlPressed;

            if (_isCtrlPressed)
            {
                _btnApply.Content = Strings.BtnApplyToAll;
                _btnApply.Background = new SolidColorBrush(Color.FromRgb(204, 85, 0)); // Warning Orange

                _btnSave.Content = Strings.BtnSaveToAll;
                _btnSave.Background = new SolidColorBrush(Color.FromRgb(204, 0, 0)); // Warning Red
            }
            else
            {
                _btnApply.Content = Strings.BtnApply;
                _btnApply.Background = new SolidColorBrush(Color.FromRgb(34, 139, 34)); // Standard Green

                _btnSave.Content = Strings.BtnSave;
                _btnSave.Background = new SolidColorBrush(_userAccentColor); // Standard Accent
            }
        }
        #endregion

        /// <summary>
        /// Handles keyboard input for CustomizeFrameForm
        /// Enter = Save, Escape = Cancel
        /// </summary>
        private void CustomizeFrameForm_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    // Trigger Save button logic
                    SaveButton_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Escape:
                    // Trigger Cancel button logic
                    CancelButton_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
            }
        }

        #region Event Handlers
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            _result = false;
            this.Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _result = false;
            this.Close();
        }

        private void DefaultButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Default button clicked for frame '{_frame.Title}' - resetting all controls to defaults");

                // Reset all dropdown controls to "Default" (index 0)
                _cmbCustomColor.SelectedIndex = 0;
                _cmbCustomLaunchEffect.SelectedIndex = 0;
                _cmbframeBorderColor.SelectedIndex = 0;
                _cmbTitleTextColor.SelectedIndex = 0;
                _cmbTitleTextSize.SelectedIndex = 0;
                _cmbIconSize.SelectedIndex = 0;
                _cmbPortalView.SelectedIndex = 0;
                _cmbTextColor.SelectedIndex = 0;

                // Reset numeric controls to specified defaults
                _nudframeBorderThickness.Value = 0;
                _nudIconSpacing.Value = 5;

                // Reset checkbox controls to unchecked
                _chkBoldTitleText.IsChecked = false;
                _chkDisableTextShadow.IsChecked = false;
                _chkGrayscaleIcons.IsChecked = false;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"All controls reset to default values for frame '{_frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error resetting controls to defaults: {ex.Message}");
              MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgResetDefaultsFailed", ex.Message), Strings.DlgDefaultError);
            }
        }

        /// <summary>
        /// Gets the DPI scale factor for proper WPF window positioning
        /// </summary>
        private double GetFormDpiScaleFactor()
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
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Could not get DPI scale factor: {ex.Message}. Using default scale of 1.0");
                return 1.0; // Default to no scaling if DPI detection fails
            }
        }


                #endregion




        #region Multi-Monitor Positioning
  


        private void PositionFormOnMouseScreen()
        {
            try
            {
                var mousePosition = System.Windows.Forms.Cursor.Position;

                var mouseScreen = System.Windows.Forms.Screen.FromPoint(mousePosition);
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Mouse is on screen: {mouseScreen.DeviceName}, Bounds: {mouseScreen.Bounds}");

                // Get DPI scale factor for proper WPF positioning
                double dpiScale = GetFormDpiScaleFactor();

                // Convert physical pixels to device-independent units (DIUs)
                double screenLeftDiu = mouseScreen.Bounds.Left / dpiScale;
                double screenTopDiu = mouseScreen.Bounds.Top / dpiScale;
                double screenWidthDiu = mouseScreen.Bounds.Width / dpiScale;
                double screenHeightDiu = mouseScreen.Bounds.Height / dpiScale;

                // Calculate center position in DIUs
                double centerX = screenLeftDiu + (screenWidthDiu - this.Width) / 2;
                double centerY = screenTopDiu + (screenHeightDiu - this.Height) / 2;

                this.Left = centerX;
                this.Top = centerY;

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, $"Positioned CustomizeFrameFormWPF at X={centerX}, Y={centerY} on screen '{mouseScreen.DeviceName}' (DPI scale: {dpiScale})");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error positioning form on mouse screen: {ex.Message}");
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Settings, "Falling back to CenterScreen positioning");
            }
        }
        #endregion

        #region Current Frame Data Retrieval
        private dynamic GetCurrentFrameData(dynamic originalFrame)
        {
            try
            {
                string frameId = originalFrame.Id?.ToString();
                if (string.IsNullOrEmpty(frameId))
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Original frame '{originalFrame.Title}' has no Id, using original reference");
                    return originalFrame;
                }

                var FrameData = Framemanager.GetFrameData();
                dynamic currentFrame = FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);

                if (currentFrame != null)
                {
                    return currentFrame;
                }
                else
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings, $"Could not find current frame data for Id '{frameId}', using original reference");
                    return originalFrame;
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error retrieving current frame data: {ex.Message}, using original reference");
                return originalFrame;
            }
        }
        #endregion
    }
}

#endregion
