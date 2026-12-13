using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Desktop_Frames
{
    #region NumericTextBox Custom Control
    /// <summary>
    /// Custom WPF NumericTextBox control that emulates Windows Forms NumericUpDown
    /// with TextBox + Up/Down buttons (▲▼) and min/max validation
    /// </summary>
    public class NumericTextBox : UserControl
    {
        #region Private Fields
        private TextBox _textBox;
        private Button _upButton;
        private Button _downButton;
        private int _value = 0;
        private int _minimum = 0;
        private int _maximum = 100;
        #endregion

        #region Public Properties
        public int Value
        {
            get => _value;
            set
            {
                int newValue = Math.Max(_minimum, Math.Min(_maximum, value));
                bool changed = _value != newValue;
                _value = newValue;
                if (_textBox != null && (changed || MinimumDigits > 0 || !int.TryParse(_textBox.Text, out _)))
                {
                    string formatted = FormatValue();
                    if (_textBox.Text != formatted)
                        _textBox.Text = formatted;
                }
                if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public int Minimum
        {
            get => _minimum;
            set
            {
                _minimum = value;
                if (_value < _minimum)
                    Value = _minimum;
            }
        }

        public int Maximum
        {
            get => _maximum;
            set
            {
                _maximum = value;
                if (_value > _maximum)
                    Value = _maximum;
            }
        }

        public event EventHandler ValueChanged;
        internal event EventHandler? InputChanged;
        internal int MinimumDigits { get; set; }
        internal Action<int>? StepOverride { get; set; }

        private string FormatValue() => MinimumDigits > 0 ? _value.ToString($"D{MinimumDigits}") : _value.ToString();

        internal bool TryGetInput(out int value) =>
            int.TryParse(_textBox.Text, out value) && value >= Minimum && value <= Maximum;

        internal void SetInputLabel(string label)
        {
            System.Windows.Automation.AutomationProperties.SetName(_textBox, label);
            _upButton.Focusable = false;
            _downButton.Focusable = false;
        }

        internal void SetInputPalette(Brush background, Brush foreground, Brush border)
        {
            _textBox.Background = background;
            _textBox.Foreground = foreground;
            _textBox.BorderBrush = border;
        }
        #endregion

        #region Constructor
        public NumericTextBox()
        {
            InitializeComponent();
        }
        #endregion

        #region Initialization
        private void InitializeComponent()
        {
            // Main grid layout: TextBox on left, buttons on right
            Grid mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

            // TextBox for numeric input
            _textBox = new TextBox
            {
                Text = _value.ToString(),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center,
                BorderBrush = new SolidColorBrush(Color.FromRgb(171, 173, 179)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 2, 4, 2)
            };
            _textBox.TextChanged += TextBox_TextChanged;
            _textBox.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                Step(e.Key == Key.Up ? 1 : -1);
                e.Handled = true;
            };
            _textBox.KeyDown += TextBox_KeyDown;
            Grid.SetColumn(_textBox, 0);

            // --- THE WPF WAY: Dynamic Grid Layout ---
            // Replaces the StackPanel with a Grid that evenly splits available height 50/50.
            // This means no hardcoded heights! It will perfectly fit 20px on the Options menu,
            // and seamlessly scale up to 24px+ on the Customize menu.
            Grid buttonPanel = new Grid();
            buttonPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            buttonPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Up button (▲)
            _upButton = new Button
            {
                Content = "▲",
                Width = 18,
                VerticalAlignment = VerticalAlignment.Stretch, // Fills its 50% half automatically
                FontSize = 6,
                FontFamily = new FontFamily("Segoe UI"),
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(171, 173, 179)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            _upButton.Click += UpButton_Click;
            Grid.SetRow(_upButton, 0);

            // Down button (▼)
            _downButton = new Button
            {
                Content = "▼",
                Width = 18,
                VerticalAlignment = VerticalAlignment.Stretch, // Fills its 50% half automatically
                FontSize = 6,
                FontFamily = new FontFamily("Segoe UI"),
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(171, 173, 179)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            _downButton.Click += DownButton_Click;
            Grid.SetRow(_downButton, 1);

            buttonPanel.Children.Add(_upButton);
            buttonPanel.Children.Add(_downButton);
            Grid.SetColumn(buttonPanel, 1);

            mainGrid.Children.Add(_textBox);
            mainGrid.Children.Add(buttonPanel);

            this.Content = mainGrid;
            // --- UI FIX: Removed "this.Height = 24" so the control dynamically respects the 20px limit passed from the parent ---
        }
        #endregion

        #region Event Handlers
        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (int.TryParse(_textBox.Text, out int newValue))
            {
                int validValue = Math.Max(_minimum, Math.Min(_maximum, newValue));
                bool changed = _value != validValue;
                _value = validValue;
                if (newValue != validValue)
                {
                    _textBox.Text = FormatValue();
                    _textBox.SelectionStart = _textBox.Text.Length;
                }
                if (changed)
                    ValueChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (!string.IsNullOrEmpty(_textBox.Text))
            {
                // Invalid input, restore previous value
                _textBox.Text = FormatValue();
                _textBox.SelectionStart = _textBox.Text.Length;
            }
            InputChanged?.Invoke(this, EventArgs.Empty);
        }

        private void TextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y)
                return;
            // Allow navigation keys
            if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End ||
                e.Key == Key.Tab || e.Key == Key.Delete || e.Key == Key.Back)
                return;

            // Allow numbers
            if ((e.Key >= Key.D0 && e.Key <= Key.D9) || (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9))
                return;

            // Block all other keys
            e.Handled = true;
        }

        private void Step(int direction)
        {
            if (StepOverride is { } step)
                step(direction);
            else
                Value = _value + direction;
        }

        private void UpButton_Click(object sender, RoutedEventArgs e)
        {
            Step(1);
            _textBox.Focus(); // Keep focus on textbox for keyboard input
        }

        private void DownButton_Click(object sender, RoutedEventArgs e)
        {
            Step(-1);
            _textBox.Focus(); // Keep focus on textbox for keyboard input
        }

        protected override void OnGotFocus(RoutedEventArgs e)
        {
            base.OnGotFocus(e);
            _textBox?.Focus();
            _textBox?.SelectAll();
        }
        #endregion
    }
    #endregion
}
