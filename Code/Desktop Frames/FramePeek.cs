using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Desktop_Frames;

internal sealed class FramePeek
{
    private static readonly Dictionary<NonActivatingWindow, FramePeek> active = new();
    private static readonly TimeSpan peekTime = TimeSpan.FromSeconds(10);
    private readonly NonActivatingWindow frame;
    private readonly FrameVisibilityEffect effect;
    private readonly Stopwatch elapsed = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Window countdown;
    private readonly Label label;

    internal static bool IsActive(NonActivatingWindow frame) => active.ContainsKey(frame);

    internal static FrameVisibilityEffect SelectedEffect() =>
        SettingsManager.TrayFrameVisibilityEffect != FrameVisibilityEffect.Instant ||
        SettingsManager.IdleFrameVisibilityEffect != FrameVisibilityEffect.Instant
            ? FrameVisibilityEffect.Origami3D : FrameVisibilityEffect.Fade;

    internal static void Start(NonActivatingWindow frame)
    {
        if (!frame.IsVisible || frame.IsGlobalVisibilityTransitionActive || IsActive(frame)) return;
        var peek = new FramePeek(frame);
        active.Add(frame, peek);
        frame.Closed += peek.FrameClosed;
        peek.timer.Tick += peek.Tick;
        peek.elapsed.Start();
        peek.timer.Start();
        IconHoverAnimation.Reset();
        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI,
            $"Peek Behind started for '{frame.Title}' ({peek.effect}).");
        FrameVisibilityTransition.Run(frame, show: false, peek.effect, completed: () =>
        {
            if (IsActive(frame) && !Framemanager.AreFramesGloballyHidden) peek.countdown.Show();
        });
    }

    internal static bool Cancel(NonActivatingWindow frame)
    {
        if (!active.Remove(frame, out var peek)) return false;
        frame.Closed -= peek.FrameClosed;
        peek.timer.Stop();
        peek.timer.Tick -= peek.Tick;
        peek.countdown.Close();
        return true;
    }

    private FramePeek(NonActivatingWindow frame)
    {
        this.frame = frame;
        effect = SelectedEffect();
        label = new Label
        {
            Content = "10", Foreground = Brushes.White, Background = Brushes.Black, Opacity = 0.7,
            FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(4)
        };
        countdown = new Window
        {
            Width = 60, Height = 40, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
            ShowActivated = false, Focusable = false, IsHitTestVisible = false,
            Left = frame.Left + (frame.ActualWidth - 60) / 2, Top = frame.Top + (frame.ActualHeight - 40) / 2,
            Content = label
        };
        countdown.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(countdown).Handle;
            const int extendedStyle = -20, clickThroughNoActivate = 0x20 | 0x80 | 0x08000000;
            SetWindowLong(handle, extendedStyle, GetWindowLong(handle, extendedStyle) | clickThroughNoActivate);
        };
    }

    private void FrameClosed(object? sender, EventArgs e) => Cancel(frame);

    private void Tick(object? sender, EventArgs e)
    {
        double remaining = (peekTime - elapsed.Elapsed).TotalSeconds;
        if (remaining > 0)
        {
            label.Content = Math.Ceiling(remaining).ToString(CultureInfo.CurrentCulture);
            return;
        }

        Cancel(frame);
        if (Framemanager.AreFramesGloballyHidden ||
            FrameDataManager.FindFrameById(frame.Tag?.ToString()) is not object data ||
            string.Equals(Framemanager.ReadFrameSetting(data, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase)) return;
        FrameVisibilityTransition.Run(frame, show: true, effect, completed: () => Framemanager.RestoreWidgetTintAfterReveal(frame));
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}
