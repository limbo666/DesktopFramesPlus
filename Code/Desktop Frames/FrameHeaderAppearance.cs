using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames;

internal sealed class FrameHeaderAppearance
{
    private static readonly TimeSpan HeaderFade = TimeSpan.FromMilliseconds(170);
    private static readonly TimeSpan IconFade = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan IconHoverHold = TimeSpan.FromMilliseconds(800);
    private const double DimmedTitleOpacity = 0.30;

    private readonly NonActivatingWindow window;
    private readonly Grid header;
    private readonly Border strip;
    private readonly Brush classicBackground;
    private readonly CornerRadius classicCorners;
    private readonly Label title;
    private readonly TextBox rename;
    private readonly TextBlock heart;
    private readonly TextBlock shield;
    private readonly Grid? filterAction;
    private ContextMenu? heartMenu;
    private bool rolled;
    private bool locked;
    private bool moving;
    internal bool IsRolled => rolled;

    internal FrameHeaderAppearance(NonActivatingWindow window, Grid header, Border strip, Label title,
        TextBox rename, TextBlock heart, TextBlock shield, Grid? filterAction, bool rolled, bool locked)
    {
        this.window = window;
        this.header = header;
        this.strip = strip;
        classicBackground = strip.Background;
        classicCorners = strip.CornerRadius;
        this.title = title;
        this.rename = rename;
        this.heart = heart;
        this.shield = shield;
        this.filterAction = filterAction;
        this.rolled = rolled;
        this.locked = locked;

        window.MouseEnter += (_, _) => Refresh();
        window.MouseLeave += (_, _) => Refresh();
        window.IsMouseCaptureWithinChanged += (_, _) => Refresh();
        window.IsVisibleChanged += (_, _) => Refresh();
        header.IsKeyboardFocusWithinChanged += (_, _) => Refresh();
        rename.IsVisibleChanged += (_, _) => Refresh();
        window.ContextMenu.Opened += MenuChanged;
        window.ContextMenu.Closed += MenuChanged;
        WatchHeartMenu(heart.ContextMenu);
        RegisterIconHover(heart);
        RegisterIconHover(shield);
        window.Closed += (_, _) => WatchHeartMenu(null);
        ApplySettings();
    }

    internal void WatchHeartMenu(ContextMenu? menu)
    {
        if (heartMenu == menu) return;
        if (heartMenu != null)
        {
            heartMenu.Opened -= MenuChanged;
            heartMenu.Closed -= MenuChanged;
        }
        heartMenu = menu;
        if (heartMenu != null)
        {
            heartMenu.Opened += MenuChanged;
            heartMenu.Closed += MenuChanged;
        }
        Refresh();
    }

    internal void SetRolled(bool value)
    {
        rolled = value;
        Refresh();
    }

    internal double MeasureHeight()
    {
        // Measure without the current window height, which may already clip the header.
        header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return header.DesiredSize.Height;
    }

    internal void SetLocked(bool value)
    {
        locked = value;
        Refresh();
    }

    internal void SetMoving(bool value)
    {
        moving = value;
        Refresh();
    }

    internal void SetGlassBackground(Brush? brush, double? radius = null)
    {
        strip.Background = brush ?? classicBackground;
        strip.CornerRadius = radius is double value ? new CornerRadius(value, value, 0, 0) : classicCorners;
    }

    internal void ApplySettings()
    {
        if (SettingsManager.IdleFrameHeaders == IdleFrameHeaderMode.AlwaysVisible)
        {
            SetOpacity(strip, 1, TimeSpan.Zero);
            SetOpacity(title, 1, TimeSpan.Zero);
            SetLegacyIcon(heart, animate: false);
            SetLegacyIcon(shield, animate: false);
            if (filterAction != null) SetControlOpacity(filterAction, 1, TimeSpan.Zero);
        }
        else
        {
            Refresh(animate: false);
        }
    }

    private void MenuChanged(object sender, RoutedEventArgs e) => Refresh();

    private bool IsEngaged => window.IsVisible && (window.IsMouseOver || window.IsMouseCaptureWithin ||
        header.IsKeyboardFocusWithin || rename.IsVisible || moving ||
        window.ContextMenu.IsOpen || heartMenu?.IsOpen == true);

    private void Refresh(bool animate = true)
    {
        var mode = SettingsManager.IdleFrameHeaders;
        if (mode == IdleFrameHeaderMode.AlwaysVisible) return;

        bool engaged = IsEngaged;
        double titleOpacity = engaged || rolled ? 1 : mode == IdleFrameHeaderMode.DimTitles ? DimmedTitleOpacity : 0;
        TimeSpan duration = animate && window.IsVisible ? HeaderFade : TimeSpan.Zero;
        SetOpacity(strip, engaged ? 1 : 0, duration);
        SetOpacity(title, titleOpacity, duration);
        SetControlOpacity(heart, engaged ? 1 : 0, duration);
        SetControlOpacity(shield, engaged || locked ? 1 : 0, duration);
        if (filterAction != null)
            SetControlOpacity(filterAction, engaged || !rolled ? 1 : 0, duration);
    }

    private void RegisterIconHover(TextBlock icon)
    {
        icon.MouseEnter += (_, _) =>
        {
            if (SettingsManager.IdleFrameHeaders == IdleFrameHeaderMode.AlwaysVisible)
                SetLegacyIcon(icon, animate: false);
        };
        icon.MouseLeave += (_, _) =>
        {
            if (SettingsManager.IdleFrameHeaders == IdleFrameHeaderMode.AlwaysVisible)
                SetLegacyIcon(icon, animate: true);
        };
    }

    private static void SetLegacyIcon(TextBlock icon, bool animate)
    {
        icon.IsHitTestVisible = true;
        double opacity = icon.IsMouseOver ? 1 : Math.Clamp(SettingsManager.MenuTintValue / 100.0, 0, 1);
        SetOpacity(icon, opacity, animate ? IconFade : TimeSpan.Zero, animate ? IconHoverHold : TimeSpan.Zero);
    }

    private static void SetControlOpacity(UIElement control, double opacity, TimeSpan duration)
    {
        if (control.IsHitTestVisible != (opacity > 0))
            control.IsHitTestVisible = opacity > 0;
        SetOpacity(control, opacity, duration);
    }

    private static void SetOpacity(UIElement element, double target, TimeSpan duration, TimeSpan delay = default)
    {
        if (duration > TimeSpan.Zero && (double)element.GetAnimationBaseValue(UIElement.OpacityProperty) == target)
            return;

        double current = element.Opacity;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = target;
        if (duration <= TimeSpan.Zero || !SystemParameters.ClientAreaAnimation || current == target) return;

        if (delay > TimeSpan.Zero)
        {
            var fade = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(current, KeyTime.FromTimeSpan(delay)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(target, KeyTime.FromTimeSpan(delay + duration)));
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        else
        {
            var fade = new DoubleAnimation(current, target, duration) { FillBehavior = FillBehavior.Stop };
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }
}
