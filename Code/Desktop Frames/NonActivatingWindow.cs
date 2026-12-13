using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Desktop_Frames.Layouts;
using Desktop_Frames;

[Flags]
internal enum FrameResizeEdges
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8
}

public class NonActivatingWindow : Window
{
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_NCHITTEST = 0x0084;
    private const int HTBOTTOM = 15;
    private const int WM_SIZING = 0x0214;
    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int SC_SIZE = 0xF000;
    private const int SC_MAXIMIZE = 0xF030;
    private const int SC_RESTORE = 0xF120;

    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private bool _focusPreventionEnabled = true;

    private FrameResizeEdges resizeEdges;
    private ResizeAlignmentGuides resizeGuides;
    private LayoutDisplays.NativeRect? resizeStart;
    internal bool IsNativeResizing => resizeEdges != FrameResizeEdges.None;
    internal bool IsKeyboardEntryActive { get; set; }
    internal FrameHeaderAppearance? HeaderAppearance { get; set; }
    internal DataFrameScrollViewer? DataFrameViewer { get; set; }

    internal static ResizeMode GetFrameResizeMode(bool isLocked) => isLocked
        ? ResizeMode.NoResize
        : GlassTuning.Style == FrameSurfaceStyle.Classic ? ResizeMode.CanResizeWithGrip : ResizeMode.CanResize;

    private bool CanResizeFromBorder =>
        (ResizeMode == ResizeMode.CanResizeWithGrip || ResizeMode == ResizeMode.CanResize) &&
        ActualHeight > 30 && HeaderAppearance?.IsRolled != true && !Framemanager.IsFrameAutoRolled(Tag?.ToString());

    // --- Idle Fade-Out Fields ---
    private System.Windows.Threading.DispatcherTimer _idleTimer;
    private bool _isIdleFaded = false;
    // ----------------------------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwndSource = (HwndSource)PresentationSource.FromVisual(this);
        hwndSource.AddHook(WndProc);
        SetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE, GetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
        SetupIdleTimer();
    }

    protected override void OnClosed(EventArgs e)
    {
        DisposeResizeGuides();
        base.OnClosed(e);
    }

    private void DisposeResizeGuides()
    {
        resizeGuides?.Dispose();
        resizeGuides = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {

        if (msg == WM_NCHITTEST && CanResizeFromBorder &&
            LayoutDisplays.GetWindowRect(hwnd, out var windowRect))
        {
            int x = unchecked((short)lParam.ToInt64());
            int y = unchecked((short)(lParam.ToInt64() >> 16));
            var dpi = VisualTreeHelper.GetDpi(this);
            int hit = ResizeHitTest(x, y, windowRect, dpi.DpiScaleX, dpi.DpiScaleY);
            // The centered scroll button can share part of the bottom resize band.
            // Its bounds leave the outer edge and both corners available for resizing.
            if (hit != 0 && (hit != HTBOTTOM || DataFrameViewer?.IsBottomScrollButtonAt(new Point(x, y)) != true))
            {
                handled = true;
                return new IntPtr(hit);
            }
        }
        else if (msg == WM_ENTERSIZEMOVE)
        {
            HeaderAppearance?.SetMoving(true);
            DisposeResizeGuides();
            resizeEdges = FrameResizeEdges.None;
            resizeStart = LayoutDisplays.GetWindowRect(hwnd, out var initial) ? initial : null;
            LayoutManager.BeginEdit(this);
        }
        else if (msg == WM_SIZING)
        {
            var edges = wParam.ToInt32() switch
            {
                1 => FrameResizeEdges.Left,
                2 => FrameResizeEdges.Right,
                3 => FrameResizeEdges.Top,
                4 => FrameResizeEdges.Top | FrameResizeEdges.Left,
                5 => FrameResizeEdges.Top | FrameResizeEdges.Right,
                6 => FrameResizeEdges.Bottom,
                7 => FrameResizeEdges.Bottom | FrameResizeEdges.Left,
                8 => FrameResizeEdges.Bottom | FrameResizeEdges.Right,
                _ => FrameResizeEdges.None
            };
            if (edges != FrameResizeEdges.None)
            {
                bool starting = !IsNativeResizing;
                resizeEdges = edges;
                try
                {
                    if (starting)
                    {
                        Framemanager.OnResizingStarted(this);
                        resizeGuides = new ResizeAlignmentGuides(this);
                    }

                    if (resizeGuides?.Update(lParam, edges) == true)
                    {
                        handled = true;
                        return new IntPtr(1);
                    }
                }
                catch (Exception ex)
                {
                    DisposeResizeGuides();
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameUpdate,
                        $"Could not show resize guides: {ex.Message}");
                }
            }
        }
        else if (msg == WM_EXITSIZEMOVE)
        {
            try
            {
                if (IsNativeResizing)
                {
                    bool changed = LayoutDisplays.GetWindowRect(hwnd, out var current) &&
                        (!resizeStart.HasValue || !resizeStart.Value.Equals(current));
                    var alignedEdges = resizeGuides?.GetSnappedEdges(current) ?? FrameResizeEdges.None;
                    Framemanager.OnResizingEnded(this, resizeEdges, alignedEdges, changed);
                }
            }
            finally
            {
                DisposeResizeGuides();
                resizeEdges = FrameResizeEdges.None;
                resizeStart = null;
                HeaderAppearance?.SetMoving(false);
                LayoutManager.EndEdit(this);
            }
        }

        // Handle existing focus prevention

        if (_focusPreventionEnabled && msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(MA_NOACTIVATE);
        }

        // Block Aero Snap maximize/restore commands
        if (msg == WM_SYSCOMMAND)
        {
            int command = wParam.ToInt32() & 0xFFF0;
            if (command == SC_MAXIMIZE || command == SC_RESTORE || (command == SC_SIZE && !CanResizeFromBorder))
            {
                handled = true;
                return IntPtr.Zero;
            }
        }

        return IntPtr.Zero;
    }

    private static int ResizeHitTest(int x, int y, LayoutDisplays.NativeRect bounds, double scaleX, double scaleY)
    {
        if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom) return 0;

        int horizontalBand = Math.Max(1, Math.Min((int)Math.Ceiling(5 * scaleX), (bounds.Right - bounds.Left) / 2));
        int verticalBand = Math.Max(1, Math.Min((int)Math.Ceiling(5 * scaleY), (bounds.Bottom - bounds.Top) / 2));
        bool left = x < bounds.Left + horizontalBand;
        bool right = x >= bounds.Right - horizontalBand;
        if (y < bounds.Top + verticalBand) return left ? 13 : right ? 14 : 12; // HTTOPLEFT, HTTOPRIGHT, HTTOP
        if (y >= bounds.Bottom - verticalBand) return left ? 16 : right ? 17 : HTBOTTOM; // HTBOTTOMLEFT, HTBOTTOMRIGHT, HTBOTTOM
        return left ? 10 : right ? 11 : 0; // HTLEFT, HTRIGHT, or let WPF handle it
    }

    public void EnableFocusPrevention(bool enable)
    {
        _focusPreventionEnabled = enable;
        if (enable)
        {
            SetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE, GetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
        }
        else
        {
            SetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE, GetWindowLong(new WindowInteropHelper(this).Handle, GWL_EXSTYLE) & ~WS_EX_NOACTIVATE);
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_SHOWNOACTIVATE = 4;

    public void ShowWithoutActivation()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public void BeginKeyboardInteractiveEdit(UIElement targetElement) =>
        BeginKeyboardInteractiveEdit(targetElement, selectText: true);

    internal void BeginKeyboardInteractiveEdit(UIElement targetElement, bool selectText)
    {
        EnableFocusPrevention(false);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        IntPtr foregroundHwnd = GetForegroundWindow();

        if (foregroundHwnd != hwnd && foregroundHwnd != IntPtr.Zero)
        {
            uint foregroundThread = GetWindowThreadProcessId(foregroundHwnd, out _);
            uint currentThread = GetCurrentThreadId();

            if (foregroundThread != currentThread)
            {
                AttachThreadInput(currentThread, foregroundThread, true);
                SetForegroundWindow(hwnd);
                AttachThreadInput(currentThread, foregroundThread, false);
            }
            else
            {
                SetForegroundWindow(hwnd);
            }
        }
        else
        {
            SetForegroundWindow(hwnd);
        }

        // Deferred focus to ensure the OS has actually switched foreground windows
        this.Dispatcher.BeginInvoke(new Action(() =>
        {
            targetElement.Focus();
            if (selectText && targetElement is System.Windows.Controls.TextBox tb) tb.SelectAll();
            else if (targetElement is System.Windows.Controls.ComboBox cb)
            {
                var innerTextBox = (System.Windows.Controls.TextBox)cb.Template.FindName("PART_EditableTextBox", cb);
                innerTextBox?.Focus();
                innerTextBox?.SelectAll();
            }
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    public void EndKeyboardInteractiveEdit()
    {
        EnableFocusPrevention(true);
        System.Windows.Input.Keyboard.ClearFocus();
    }

    // =========================================================
    // IDLE FADE-OUT ENGINE
    // =========================================================

    public void SetupIdleTimer()
    {
        if (_idleTimer == null)
        {
            _idleTimer = new System.Windows.Threading.DispatcherTimer();
            _idleTimer.Tick += (s, ev) => ExecuteIdleFadeOut();

            this.MouseEnter += (s, ev) => ResetIdleTimer(true);
            this.MouseLeave += (s, ev) => ResetIdleTimer(false);
            this.MouseMove += (s, ev) => ResetIdleTimer(true);
        }

        RefreshIdleSettings();
    }

    private bool globalVisibilityTransition;
    internal bool IsGlobalVisibilityTransitionActive => globalVisibilityTransition;

    internal void BeginGlobalVisibilityTransition()
    {
        globalVisibilityTransition = true;
        _isIdleFaded = false;
        _idleTimer?.Stop();
    }

    internal void EndGlobalVisibilityTransition(bool visible)
    {
        globalVisibilityTransition = false;
        if (visible) RefreshIdleSettings();
    }

    public void RefreshIdleSettings()
    {
        if (_idleTimer == null || globalVisibilityTransition) return;

        if (SettingsManager.FramesFadeOutFx)
        {
            _idleTimer.Interval = TimeSpan.FromSeconds(SettingsManager.FadeOutTime);
            _idleTimer.Start();
        }
        else
        {
            _idleTimer.Stop();
            RestoreOpacity();
        }
    }

    private void ResetIdleTimer(bool isMouseInside)
    {
        if (!SettingsManager.FramesFadeOutFx || globalVisibilityTransition) return;

        _idleTimer.Stop();

        if (isMouseInside)
        {
            RestoreOpacity();
        }
        else
        {
            _idleTimer.Start();
        }
    }

    private void ExecuteIdleFadeOut()
    {
        _idleTimer.Stop();
        if (globalVisibilityTransition) return;

        // --- BUG FIX: Prevent fading if the mouse is currently resting on the frame ---
        if (this.IsMouseOver || IsKeyboardEntryActive)
        {
            _idleTimer.Start(); // Restart the countdown and check again later
            return;
        }

        if (!SettingsManager.FramesFadeOutFx || _isIdleFaded || this.Visibility != Visibility.Visible || this.Opacity == 0.0) return;

        _isIdleFaded = true;

        var fadeOut = new System.Windows.Media.Animation.DoubleAnimation
        {
            To = SettingsManager.FadeOutFxTargetAlpha,
            Duration = TimeSpan.FromMilliseconds(400)
        };

        this.BeginAnimation(UIElement.OpacityProperty, fadeOut);
    }

    public void TriggerWakeUpIdleReset()
    {
        _isIdleFaded = false; // Reset the state since the global manager is forcing opacity to 1.0

        if (SettingsManager.FramesFadeOutFx && _idleTimer != null)
        {
            _idleTimer.Stop();
            _idleTimer.Start(); // Restart the countdown automatically
        }
    }

    internal void WakeFromIdleFade()
    {
        if (_isIdleFaded && IsVisible)
            RestoreOpacity();
    }

    private void RestoreOpacity()
    {
        if (!_isIdleFaded)
        {
            if (SettingsManager.FramesFadeOutFx) _idleTimer.Start();
            return;
        }

        _isIdleFaded = false;

        var fadeIn = new System.Windows.Media.Animation.DoubleAnimation
        {
            From = Opacity,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(200)
        };

        this.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        if (SettingsManager.FramesFadeOutFx) _idleTimer.Start();
    }

}
