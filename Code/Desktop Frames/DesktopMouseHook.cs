using Desktop_Frames;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace DesktopFrames
{
    /// <summary>
    /// Installs a WH_MOUSE_LL hook and fires Framemanager.WakeUpFrames()
    /// when the user double-clicks the bare Windows desktop (Progman / WorkerW).
    /// </summary>
    public static class DesktopMouseHook
    {
        // ── Win32 ────────────────────────────────────────────────────────────
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;

        // ListView Messages
        private const uint LVM_FIRST = 0x1000;
        private const uint LVM_GETSELECTEDCOUNT = LVM_FIRST + 50;

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT p);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        // ── State ────────────────────────────────────────────────────────────
        private static IntPtr _hookHandle = IntPtr.Zero;
        private static LowLevelMouseProc? _hookProc;

        private static uint _lastClickTime = 0;
        private static POINT _lastClickPoint = default;
        private const int CLICK_RADIUS = 4;
        private static bool _drawPointerDown;

        // ── Public API ───────────────────────────────────────────────────────
        public static void Start()
        {
            if (_hookHandle != IntPtr.Zero) return;

            _hookProc = HookCallback;

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule ?? throw new InvalidOperationException("Cannot obtain main module.");

            IntPtr hMod = GetModuleHandle(curModule.ModuleName);
            _hookHandle = SetWindowsHookEx(WH_MOUSE_LL, _hookProc, hMod, 0);

            if (_hookHandle == IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Failed to install low-level mouse hook.");
        }

        public static void Stop()
        {
            if (_hookHandle == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
            _hookProc = null;
            _drawPointerDown = false;
        }

        // ── Hook callback ────────────────────────────────────────────────────
        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (int)wParam == WM_LBUTTONUP && _drawPointerDown)
            {
                _drawPointerDown = false;
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                var point = new Point(data.pt.x, data.pt.y);
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => DesktopFrameDraw.Finish(point)));
            }
            else if (nCode >= 0 && (int)wParam == WM_LBUTTONDOWN)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

                // --- NEW: Taskbar Show Desktop Click Detection ---
                // If this is a direct hit on the taskbar corner, fire the Win+D recovery event
                if (TaskbarAnalyzer.IsShowDesktopButtonClick(data.pt.x, data.pt.y))
                {
                    GlobalHotkeyManager.FireWindowsPlusDEvent();
                }

                bool drawStarted = TryStartDraw(data.pt);
                if (!drawStarted || SettingsManager.DesktopFrameDrawModifier == DesktopDrawModifier.None)
                    HandleClick(data.pt, data.time);
            }
            return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private static bool TryStartDraw(POINT point)
        {
            if (!SettingsManager.EnableDesktopFrameDrawing ||
                !MatchesDrawModifier(SettingsManager.DesktopFrameDrawModifier, IsKeyDown(VK_CONTROL), IsKeyDown(VK_SHIFT)) ||
                IsKeyDown(VK_MENU) || IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN)) return false;
            var window = WindowFromPoint(point);
            if (!IsDesktopWindow(window) || !IsDesktopWindow(GetAncestor(window, 2))) return false;
            GetWindowThreadProcessId(GetShellWindow(), out uint shellProcess);
            GetWindowThreadProcessId(window, out uint windowProcess);
            var dispatcher = Application.Current?.Dispatcher;
            if (shellProcess == 0 || shellProcess != windowProcess || dispatcher == null || dispatcher.HasShutdownStarted) return false;

            bool onIconList = GetWindowClass(window) == "SysListView32";
            var start = new Point(point.x, point.y);
            _drawPointerDown = true;
            if (SettingsManager.DesktopFrameDrawModifier != DesktopDrawModifier.None) _lastClickTime = 0;
            dispatcher.BeginInvoke(new Action(() => DesktopFrameDraw.Start(start, onIconList)));
            return true;
        }

        internal static bool MatchesDrawModifier(DesktopDrawModifier modifier, bool control, bool shift) => modifier switch
        {
            DesktopDrawModifier.ControlShift => control && shift,
            DesktopDrawModifier.Control => control && !shift,
            DesktopDrawModifier.Shift => shift && !control,
            DesktopDrawModifier.None => !control && !shift,
            _ => false
        };

        internal static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

        private static void HandleClick(POINT pt, uint time)
        {
            uint dblClickMs = GetDoubleClickTime();
            uint elapsed = time - _lastClickTime;
            bool withinTime = elapsed <= dblClickMs;
            bool withinArea = WithinRadius(pt, _lastClickPoint, CLICK_RADIUS);

            if (withinTime && withinArea)
            {
                _lastClickTime = 0;
                _lastClickPoint = default;

                IntPtr hWnd = WindowFromPoint(pt);

                if (IsDesktopWindow(hWnd) && !HasSelectedDesktopIcon(hWnd))
                {
                    // FIX: Use BeginInvoke so the mouse hook returns instantly.
                    // This stops the UI from feeling like it is "following/lagging" your click.
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() => Framemanager.WakeUpFrames()));
                }
            }
            else
            {
                _lastClickTime = time;
                _lastClickPoint = pt;
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────
        private static bool IsDesktopWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;

            string cls = GetWindowClass(hWnd);
            return cls == "Progman" || cls == "WorkerW" || cls == "SysListView32" || cls == "SHELLDLL_DefView";
        }

        private static string GetWindowClass(IntPtr handle)
        {
            var name = new System.Text.StringBuilder(64);
            GetClassName(handle, name, name.Capacity);
            return name.ToString();
        }

        /// <summary>
        /// Sends a direct message to the desktop asking if any icons are selected.
        /// When double-clicking an icon, the first click selects it. 
        /// Therefore, at the exact moment of the double-click, this will be > 0.
        /// </summary>
        private static bool HasSelectedDesktopIcon(IntPtr hWnd)
        {
            var sb = new System.Text.StringBuilder(256);
            GetClassName(hWnd, sb, sb.Capacity);

            // We only query the list view itself
            if (sb.ToString() == "SysListView32")
            {
                int selectedCount = (int)SendMessage(hWnd, LVM_GETSELECTEDCOUNT, IntPtr.Zero, IntPtr.Zero);
                return selectedCount > 0;
            }

            return false;
        }

        private static bool WithinRadius(POINT a, POINT b, int radius)
        {
            int dx = a.x - b.x;
            int dy = a.y - b.y;
            return (dx * dx + dy * dy) <= (radius * radius);
        }
    }
}
