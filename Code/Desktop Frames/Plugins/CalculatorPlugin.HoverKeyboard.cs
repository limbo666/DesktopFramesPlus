using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace Desktop_Frames.Plugins;

public partial class CalculatorPlugin
{
    private const int LowLevelKeyboardHook = 13;
    private const int KeyDownMessage = 0x0100;
    private const int VirtualShift = 0x10;
    private const int VirtualControl = 0x11;
    private const int VirtualAlt = 0x12;
    private const int VirtualLeftWindows = 0x5B;
    private const int VirtualRightWindows = 0x5C;
    private const int VirtualNumLock = 0x90;
    private const uint PreserveKeyboardState = 4;

    private KeyboardHook? _hoverKeyboardProc;
    private IntPtr _hoverKeyboardHook;
    private int _hoverKeyboardGeneration;
    private readonly byte[] _hoverKeyState = new byte[256];
    private readonly char[] _hoverCharacters = new char[8];

    private bool CanUseHoverKeyboard =>
        _inputFrame is { } frame && _keyboardHost == null && _rootGrid.IsVisible && _rootGrid.IsEnabled &&
        (!frame.IsKeyboardFocusWithin || _rootGrid.IsKeyboardFocusWithin);

    private void BeginHoverKeyboard()
    {
        if (_hoverKeyboardHook != IntPtr.Zero || !CanUseHoverKeyboard) return;
        _hoverKeyboardProc ??= OnHoverKeyboardInput;
        _hoverKeyboardHook = SetWindowsHookEx(LowLevelKeyboardHook, _hoverKeyboardProc, GetModuleHandle(null), 0);
        if (_hoverKeyboardHook != IntPtr.Zero) UpdateKeyboardIndicator();
    }

    private void EndHoverKeyboard()
    {
        if (_hoverKeyboardHook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hoverKeyboardHook);
        _hoverKeyboardHook = IntPtr.Zero;
        _hoverKeyboardGeneration++;
        UpdateKeyboardIndicator();
    }

    private IntPtr OnHoverKeyboardInput(int code, IntPtr message, IntPtr data)
    {
        if (code < 0 || message != new IntPtr(KeyDownMessage) || _hoverKeyboardHook == IntPtr.Zero ||
            !CanUseHoverKeyboard || !_rootGrid.IsMouseOver || _rootGrid.Dispatcher.HasShutdownStarted)
            return CallNextHookEx(IntPtr.Zero, code, message, data);

        string? command = GetHoverKeyboardCommand(Marshal.ReadInt32(data), Marshal.ReadInt32(data, sizeof(int)));
        if (command == null) return CallNextHookEx(IntPtr.Zero, code, message, data);

        // Keep clipboard operations, calculations, and rendering out of the system hook.
        int generation = _hoverKeyboardGeneration;
        _rootGrid.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (_hoverKeyboardHook != IntPtr.Zero && generation == _hoverKeyboardGeneration &&
                CanUseHoverKeyboard && _rootGrid.IsMouseOver)
                ExecuteKeyboardCommand(command);
        }));
        return new IntPtr(1);
    }

    private string? GetHoverKeyboardCommand(int virtualKey, int scanCode)
    {
        if (IsDown(VirtualAlt) || IsDown(VirtualLeftWindows) || IsDown(VirtualRightWindows)) return null;

        bool shift = IsDown(VirtualShift);
        bool control = IsDown(VirtualControl);
        var modifiers = (shift ? ModifierKeys.Shift : ModifierKeys.None)
            | (control ? ModifierKeys.Control : ModifierKeys.None);
        string? command = GetCalculatorKeyCommand(KeyInterop.KeyFromVirtualKey(virtualKey), modifiers);
        if (command != null || control) return command;

        _hoverKeyState[VirtualShift] = shift ? (byte)0x80 : (byte)0;
        _hoverKeyState[VirtualNumLock] = 1;
        IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));
        int length = ToUnicodeEx((uint)virtualKey, (uint)scanCode, _hoverKeyState, _hoverCharacters,
            _hoverCharacters.Length, PreserveKeyboardState, layout);
        return length == 1 ? TranslateCalculatorCharacter(_hoverCharacters[0]) : null;
    }

    private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;
    private delegate IntPtr KeyboardHook(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr SetWindowsHookEx(int type, KeyboardHook callback, IntPtr module, uint threadId);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState,
        [Out] char[] buffer, int length, uint flags, IntPtr layout);
}
