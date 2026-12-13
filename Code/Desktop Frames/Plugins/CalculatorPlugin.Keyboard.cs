using Desktop_Frames.Localization;
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Desktop_Frames.Plugins;

public partial class CalculatorPlugin
{
    private NonActivatingWindow? _inputFrame;
    private NonActivatingWindow? _keyboardHost;
    private TextBlock? _keyboardIndicator;
    private Point? _framePress;

    private void ConnectKeyboardInput(Grid displayLayout)
    {
        _keyboardIndicator = new TextBlock
        {
            Text = "⌨",
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 13,
            Margin = new Thickness(0, -4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Hand
        };
        displayLayout.Children.Add(_keyboardIndicator);
        UpdateKeyboardIndicator();

        _rootGrid.Loaded += (_, _) => ConnectFrameInput();
        _rootGrid.Unloaded += (_, _) => DisconnectFrameInput();
        _rootGrid.MouseEnter += (_, _) => BeginHoverKeyboard();
        _rootGrid.MouseLeave += (_, _) => EndHoverKeyboard();
        _rootGrid.PreviewKeyDown += OnCalculatorKeyDown;
        _rootGrid.PreviewTextInput += OnCalculatorTextInput;
        _rootGrid.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (e.NewValue is true && _keyboardHost != null)
                UpdateKeyboardIndicator();
            else if (e.NewValue is false)
                EndKeyboardEntry();
        };
        _rootGrid.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
            {
                EndHoverKeyboard();
                EndKeyboardEntry();
            }
        };
    }

    private void ConnectFrameInput()
    {
        if (Window.GetWindow(_rootGrid) is not NonActivatingWindow frame || ReferenceEquals(_inputFrame, frame))
            return;

        DisconnectFrameInput();
        _inputFrame = frame;
        frame.PreviewMouseDown += OnFrameMouseDown;
        frame.PreviewMouseUp += OnFrameMouseUp;
        frame.ContextMenuOpening += OnCalculatorContextMenuOpening;
    }

    private void DisconnectFrameInput()
    {
        EndHoverKeyboard();
        EndKeyboardEntry();
        _framePress = null;
        if (_inputFrame is not { } frame) return;
        frame.PreviewMouseDown -= OnFrameMouseDown;
        frame.PreviewMouseUp -= OnFrameMouseUp;
        frame.ContextMenuOpening -= OnCalculatorContextMenuOpening;
        _inputFrame = null;
    }

    private void OnFrameMouseDown(object sender, MouseButtonEventArgs e)
    {
        _framePress = null;
        if (e.ChangedButton == MouseButton.Right) EndHoverKeyboard();
        if (e.ChangedButton != MouseButton.Left || _inputFrame is not { } frame || _keyboardHost != null ||
            !_rootGrid.IsVisible || Keyboard.Modifiers != ModifierKeys.None)
            return;

        for (var element = e.OriginalSource as DependencyObject; element != null; element = ParentOf(element))
        {
            if (ReferenceEquals(element, _rootGrid) || ReferenceEquals(element, _mainDisplay))
            {
                BeginKeyboardEntry(frame);
                return;
            }
            if (element is TextBoxBase or ResizeGrip || element is FrameworkElement
                { Name: "FrameMenuIcon" or "FrameLockIcon" })
                return;
            if (ReferenceEquals(element, frame) && e.ClickCount == 1)
                _framePress = frame.PointToScreen(e.GetPosition(frame));
        }
    }

    private static DependencyObject? ParentOf(DependencyObject element) => element switch
    {
        Visual => VisualTreeHelper.GetParent(element),
        FrameworkContentElement content => content.Parent,
        _ => null
    };

    private void OnFrameMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _framePress is not { } press || _inputFrame is not { } frame)
            return;
        _framePress = null;
        var release = frame.PointToScreen(e.GetPosition(frame));
        var dpi = VisualTreeHelper.GetDpi(frame);
        if (Math.Abs(release.X - press.X) >= SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX ||
            Math.Abs(release.Y - press.Y) >= SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY)
            return;

        // Let the frame finish releasing any title-bar mouse capture before activating it.
        frame.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => BeginKeyboardEntry(frame)));
    }

    private void BeginKeyboardEntry(NonActivatingWindow host)
    {
        if (_keyboardHost != null || !ReferenceEquals(_inputFrame, host) || !_rootGrid.IsVisible)
            return;

        EndHoverKeyboard();
        _keyboardHost = host;
        host.IsKeyboardEntryActive = true;
        host.Deactivated += OnKeyboardHostDeactivated;
        InputManager.Current.PreProcessInput += WatchOutsideClick;
        host.EnableFocusPrevention(false);
        if (!host.IsActive) host.Activate();

        // Release the attempted session if Windows denied activation or focus.
        host.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!ReferenceEquals(_keyboardHost, host)) return;
            if (host.IsActive && !_rootGrid.IsKeyboardFocusWithin)
                _mainDisplay.Focus();

            if (!host.IsActive || !_rootGrid.IsKeyboardFocusWithin)
                EndKeyboardEntry();
            else
                UpdateKeyboardIndicator();
        }));
    }

    private void OnKeyboardHostDeactivated(object? sender, EventArgs e) => EndKeyboardEntry();

    private void OnCalculatorContextMenuOpening(object sender, ContextMenuEventArgs e) => EndHoverKeyboard();

    private void WatchOutsideClick(object? sender, PreProcessInputEventArgs e)
    {
        // Other nonactivating frames can receive a click without deactivating this window.
        if (e.StagingItem.Input is MouseButtonEventArgs mouse &&
            mouse.RoutedEvent == Mouse.PreviewMouseDownEvent && mouse.ButtonState == MouseButtonState.Pressed &&
            _keyboardHost?.IsMouseOver == false)
            EndKeyboardEntry();
    }

    private void EndKeyboardEntry()
    {
        if (_keyboardHost is not { } host) return;
        _keyboardHost = null;
        host.IsKeyboardEntryActive = false;
        host.Deactivated -= OnKeyboardHostDeactivated;
        InputManager.Current.PreProcessInput -= WatchOutsideClick;
        if (PresentationSource.FromVisual(host) != null)
            host.EnableFocusPrevention(true);
        UpdateKeyboardIndicator();
    }

    private void UpdateKeyboardIndicator()
    {
        if (_keyboardIndicator is not { } indicator) return;
        bool active = _hoverKeyboardHook != IntPtr.Zero || CanAcceptKeyboardInput;
        Color color = ParseColorSafe(_displayColor, Colors.White);
        color.A = active ? (byte)210 : (byte)0;
        _displayBorderBrush.Color = color;
        indicator.Foreground = active ? Brushes.White : Brushes.LightGray;
        indicator.Opacity = active ? 1 : 0.65;
        string hint = Strings.Get(active ? "CalcKeyboardActive" : "CalcKeyboardClick");
        indicator.ToolTip = hint;
        AutomationProperties.SetHelpText(_mainDisplay, hint);
    }

    private bool CanAcceptKeyboardInput =>
        _keyboardHost?.IsActive == true && _rootGrid.IsKeyboardFocusWithin && _rootGrid.IsVisible;

    private void OnCalculatorKeyDown(object sender, KeyEventArgs e)
    {
        if (!CanAcceptKeyboardInput) return;
        string? command = GetCalculatorKeyCommand(e.Key, Keyboard.Modifiers);
        if (command == null) return;
        e.Handled = true;
        ExecuteKeyboardCommand(command);
    }

    private void OnCalculatorTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!CanAcceptKeyboardInput || e.Text.Length != 1) return;
        string? command = TranslateCalculatorCharacter(e.Text[0]);
        if (command == null) return;
        e.Handled = true;
        ExecuteKeyboardCommand(command);
    }

    private static string? GetCalculatorKeyCommand(Key key, ModifierKeys modifiers) => (key, modifiers) switch
    {
        (Key.C, ModifierKeys.Control) => "Copy",
        (Key.V, ModifierKeys.Control) => "Paste",
        (Key.Escape, ModifierKeys.None) => "Release",
        (Key.Enter, ModifierKeys.None) => "=",
        (Key.Back, ModifierKeys.None) => "⌫",
        (Key.Delete, ModifierKeys.None) => "C",
        _ => null
    };

    private void ExecuteKeyboardCommand(string command)
    {
        switch (command)
        {
            case "Copy": CopyDisplayValue(); break;
            case "Paste": PasteDisplayValue(); break;
            case "Release":
                EndHoverKeyboard();
                EndKeyboardEntry();
                break;
            default: ProcessInput(command); break;
        }
        if (SettingsManager.AutoResetHideTimer) Framemanager.ResetAutoHideTimer();
    }

    private static string? TranslateCalculatorCharacter(char input)
    {
        if (char.IsDigit(input))
            return ((char)('0' + (int)char.GetNumericValue(input))).ToString();
        return input switch
        {
            '.' or ',' or '٫' => ".",
            '*' or '×' => "×",
            '/' or '÷' or '⁄' => "÷",
            '-' or '−' => "-",
            '+' or '%' or '=' => input.ToString(),
            _ => null
        };
    }

    private void CopyDisplayValue()
    {
        try
        {
            Clipboard.SetText(_mainDisplay.Text);
            TriggerTextFlash(Color.FromRgb(0, 255, 200));
        }
        catch (ExternalException) { }
    }

    private void PasteDisplayValue()
    {
        try
        {
            string pasteText = Clipboard.GetText().Replace(",", ".");
            string number = new(pasteText.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            if (!double.TryParse(number, NumberStyles.Any, CultureInfo.InvariantCulture, out double result)) return;
            _currentValue = result;
            _isNewInput = true;
            UpdateDisplay();
            TriggerTextFlash(Color.FromRgb(0, 255, 200));
        }
        catch (ExternalException) { }
    }
}
