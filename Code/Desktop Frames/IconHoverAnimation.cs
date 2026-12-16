using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames;

public enum IconHoverEffect { Off, Lift, Zoom, Tilt, Bounce, Sway, Pulse }

internal static class IconHoverAnimation
{
    private static readonly IEasingFunction ease = CreateEase();
    private static Motion? active;
    private static Motion? leaving;

    internal static void Enter(FrameIconImage image)
    {
        var effect = SettingsManager.IconHoverEffect;
        if (effect == IconHoverEffect.Off || !SystemParameters.ClientAreaAnimation || IconDragDropManager.IsDragging ||
            Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed) return;
        if (active?.Image == image) return;

        var returning = leaving?.Image == image ? leaving : null;
        if (returning != null) leaving = null;
        if (active != null) Leave(active.Image);
        active = returning ?? new Motion(image, effect);
        active.Animate(hover: true);
    }

    internal static void Leave(FrameIconImage image)
    {
        if (active is not { } released || released.Image != image) return;
        active = null;
        leaving?.Dispose();
        leaving = released;
        released.Animate(hover: false, () =>
        {
            if (leaving != released) return;
            leaving = null;
            released.Dispose();
        });
    }

    internal static void Reset()
    {
        var previous = active;
        var outgoing = leaving;
        active = leaving = null;
        previous?.Dispose();
        outgoing?.Dispose();
    }

    private static IEasingFunction CreateEase()
    {
        var curve = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        curve.Freeze();
        return curve;
    }

    private sealed class Motion : IDisposable
    {
        private readonly IconHoverEffect effect;
        private readonly Transform transform;
        private readonly DependencyProperty primary;
        private readonly DependencyProperty? secondary;
        private readonly double rest;
        private readonly double hovered;
        internal FrameIconImage Image { get; }

        internal Motion(FrameIconImage image, IconHoverEffect effect)
        {
            Image = image;
            this.effect = effect;
            double x = image.ActualWidth / 2, y = image.ActualHeight / 2;
            (Transform, DependencyProperty, DependencyProperty?, double, double) pose = effect switch
            {
                IconHoverEffect.Zoom or IconHoverEffect.Pulse =>
                    (new ScaleTransform(1, 1, x, y), ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty, 1d, 1.13),
                IconHoverEffect.Tilt or IconHoverEffect.Sway =>
                    (new RotateTransform(0, x, y), RotateTransform.AngleProperty, null, 0d, -9d),
                _ => (new TranslateTransform(), TranslateTransform.YProperty, null, 0d, -4.5)
            };
            (transform, primary, secondary, rest, hovered) = pose;
            Image.SetHoverArtworkTransform(transform);
            Image.IsVisibleChanged += VisibilityChanged;
            Image.Unloaded += Unloaded;
        }

        internal void Animate(bool hover, Action? completed = null)
        {
            double from = (double)transform.GetValue(primary);
            var accent = hover ? Accent(from) : null;
            double to = hover && accent == null ? hovered : rest;
            if (!hover && Math.Abs(from - rest) < 0.001)
            {
                completed?.Invoke();
                return;
            }
            DoubleAnimationBase timeline = accent ?? (DoubleAnimationBase)new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(180))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = ease
            };
            if (completed != null) timeline.Completed += (_, _) => completed();
            transform.SetValue(primary, to);
            if (secondary != null)
            {
                transform.SetValue(secondary, to);
                transform.BeginAnimation(secondary, timeline);
            }
            transform.BeginAnimation(primary, timeline);
        }

        private DoubleAnimationUsingKeyFrames? Accent(double from) => effect switch
        {
            IconHoverEffect.Bounce => Sequence(from, (65, -7), (115, 0), (150, -2.5), (210, 0)),
            IconHoverEffect.Sway => Sequence(from, (65, -12), (130, 8), (210, 0)),
            IconHoverEffect.Pulse => Sequence(from, (80, 1.17), (210, 1)),
            _ => null
        };

        private static DoubleAnimationUsingKeyFrames Sequence(double from, params (int Milliseconds, double Value)[] steps)
        {
            var timeline = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            timeline.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            foreach (var (milliseconds, value) in steps)
                timeline.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)), ease));
            return timeline;
        }

        private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!Image.IsVisible) Remove();
        }

        private void Unloaded(object sender, RoutedEventArgs e) => Remove();

        private void Remove()
        {
            if (active == this) active = null;
            if (leaving == this) leaving = null;
            Dispose();
        }

        public void Dispose()
        {
            Image.IsVisibleChanged -= VisibilityChanged;
            Image.Unloaded -= Unloaded;
            transform.BeginAnimation(primary, null);
            if (secondary != null) transform.BeginAnimation(secondary, null);
            Image.SetHoverArtworkTransform(null);
        }
    }
}
