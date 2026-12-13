using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames;

public enum FrameVisibilityEffect
{
    Instant, Fade, ScaleFade, SlideFade, FoldFade, GatherFade, TiltFade, Flip3D, Swing3D, Tip3D, Accordion3D, Genie3D, Origami3D
}

internal static class FrameVisibilityTransition
{
    private const int MotionDuration = 280;
    private const int HideFadeStart = 75;
    private const int ShowFadeEnd = 145;
    private static readonly ConditionalWeakTable<NonActivatingWindow, Transition> running = new();
    private static readonly CubicEase ease = new() { EasingMode = EasingMode.EaseOut };
    private static readonly QuadraticEase motionEase = new() { EasingMode = EasingMode.EaseOut };
    private static readonly QuadraticEase hideOpacityEase = new() { EasingMode = EasingMode.EaseInOut };
    internal static readonly FrameVisibilityEffect[] SelectableEffects =
        Enum.GetValues<FrameVisibilityEffect>().Where(effect => effect != FrameVisibilityEffect.Origami3D).ToArray();

    static FrameVisibilityTransition()
    {
        ease.Freeze();
        motionEase.Freeze();
        hideOpacityEase.Freeze();
    }

    internal static bool IsMotionActive(NonActivatingWindow window) =>
        running.TryGetValue(window, out var transition) && transition.HasMotion;

    internal static bool IsRunning(NonActivatingWindow window) => running.TryGetValue(window, out _);

    internal static bool HasSnapshot(NonActivatingWindow window) =>
        running.TryGetValue(window, out var transition) && transition.Flip != null;

    internal static bool Is3DEffect(FrameVisibilityEffect effect) =>
        effect is FrameVisibilityEffect.Flip3D or FrameVisibilityEffect.Swing3D or FrameVisibilityEffect.Tip3D
            or FrameVisibilityEffect.Accordion3D or FrameVisibilityEffect.Genie3D or FrameVisibilityEffect.Origami3D;

    internal static void Run(NonActivatingWindow window, bool show, FrameVisibilityEffect effect,
        bool idle = false, bool flash = false, Action? completed = null)
    {
        flash &= effect == FrameVisibilityEffect.Fade;
        bool nativeBackdrop = FrameSurfaceAppearance.ExpectsNativeBackdrop(window);
        effect = EffectiveEffect(effect, SystemParameters.ClientAreaAnimation, nativeBackdrop);
        bool wasVisible = window.Visibility == Visibility.Visible;
        double fromOpacity = wasVisible ? window.Opacity : 0;
        running.TryGetValue(window, out var previous);
        previous?.Detach();
        running.Remove(window);

        if (effect == FrameVisibilityEffect.Instant)
        {
            previous?.Motion?.Restore();
            window.BeginGlobalVisibilityTransition();
            SetVisibility(window, show);
            previous?.Flip?.Dispose();
            if (previous?.HasMotion == true) FrameSurfaceAppearance.RefreshMotionOutline(window);
            completed?.Invoke();
            return;
        }

        window.BeginGlobalVisibilityTransition();
        if (show && !wasVisible)
        {
            window.Opacity = 0;
            window.BeginAnimation(UIElement.OpacityProperty, null);
            window.Visibility = Visibility.Visible;
        }

        FrameFlipVisual? flip = null;
        if (Is3DEffect(effect))
        {
            flip = previous?.Flip;
            if (flip == null && previous?.Motion == null && (show || fromOpacity > 0))
                flip = FrameFlipVisual.TryCreate(window, effect);
            if (flip == null) effect = nativeBackdrop ? FrameVisibilityEffect.Fade : FrameVisibilityEffect.TiltFade;
        }
        else previous?.Flip?.Dispose();

        Motion? motion = previous?.Motion;
        if (flip == null && motion == null && HasMotion(effect) &&
            window.Content is FrameworkElement root)
            motion = new Motion(root, window);

        var transition = new Transition(window, motion, flip, show, completed);
        running.Add(window, transition);
        if (transition.HasMotion || previous?.HasMotion == true) FrameSurfaceAppearance.RefreshMotionOutline(window);
        window.Closed += transition.WindowClosed;

        bool animateMotion = HasMotion(effect) && transition.HasMotion;
        int duration = flip?.Duration ?? (animateMotion ? MotionDuration : idle && !show ? 200 : 250);
        flip?.Animate(show, resume: previous?.Flip != null);
        if (motion != null)
        {
            var hidden = GetHiddenPose(effect, motion.Width, motion.Height);
            bool startingReveal = show && previous?.Motion == null && fromOpacity == 0;
            motion.Animate(startingReveal ? hidden : motion.Current, show ? MotionPose.Rest : hidden, duration);
        }

        AnimationTimeline opacity = animateMotion
            ? FadeWithMotion(fromOpacity, show, duration, flip?.DelaysFade == true)
            : !show && idle && flash && effect == FrameVisibilityEffect.Fade
                ? FadeAfterFlash(fromOpacity, duration)
                : Tween(fromOpacity, show ? 1 : 0, duration, ease);
        opacity.Completed += (_, _) => transition.Complete(closed: false);
        window.BeginAnimation(UIElement.OpacityProperty, opacity, HandoffBehavior.SnapshotAndReplace);
    }

    internal static FrameVisibilityEffect EffectiveEffect(FrameVisibilityEffect effect, bool animations, bool nativeBackdrop)
    {
        if (!animations) return FrameVisibilityEffect.Instant;
        if (Is3DEffect(effect) && RenderCapability.Tier == 0) effect = FrameVisibilityEffect.TiltFade;
        // A native backdrop cannot follow live transforms. 3D effects animate a captured surface instead.
        if (HasMotion(effect) && !Is3DEffect(effect) && nativeBackdrop)
            return FrameVisibilityEffect.Fade;
        return effect;
    }

    private static bool HasMotion(FrameVisibilityEffect effect) =>
        effect is not (FrameVisibilityEffect.Instant or FrameVisibilityEffect.Fade);

    private static MotionPose GetHiddenPose(FrameVisibilityEffect effect, double width, double height)
    {
        if (effect == FrameVisibilityEffect.TiltFade)
        {
            double tilt = Math.Min(6, 10 * Math.Min(width, height) / Math.Max(width, height));
            double radians = tilt * Math.PI / 180;
            double sine = Math.Sin(radians), cosine = Math.Cos(radians);
            double scale = 0.94 * Math.Min(width / (width * cosine + height * sine),
                height / (height * cosine + width * sine));
            return new(scale, scale, 0, tilt);
        }
        return effect switch
        {
            FrameVisibilityEffect.ScaleFade => new(0.94, 0.94, 0, 0),
            FrameVisibilityEffect.SlideFade => new(1, 1, 12, 0),
            FrameVisibilityEffect.FoldFade => new(1, 0.22, -height * 0.39, 0),
            FrameVisibilityEffect.GatherFade => new(0.32, 0.36, height * 0.32, 0),
            _ => MotionPose.Rest
        };
    }

    private readonly record struct MotionPose(double ScaleX, double ScaleY, double OffsetY, double Angle)
    {
        internal static MotionPose Rest => new(1, 1, 0, 0);
    }

    private static void SetVisibility(NonActivatingWindow window, bool show)
    {
        // Set the base opacity before removing the animation to avoid a rendered flash.
        window.Opacity = show ? 1 : 0;
        if (!show) window.Visibility = Visibility.Hidden;
        window.BeginAnimation(UIElement.OpacityProperty, null);
        if (show) window.Visibility = Visibility.Visible;
        window.EndGlobalVisibilityTransition(show);
    }

    private static DoubleAnimation Tween(double from, double to, int milliseconds, IEasingFunction easing) =>
        new(from, to, new Duration(TimeSpan.FromMilliseconds(milliseconds))) { EasingFunction = easing };

    private static void AnimateTransform(Animatable transform, DependencyProperty property, double from, double to, int duration)
    {
        if (from != to)
        {
            transform.BeginAnimation(property, Tween(from, to, duration, motionEase));
            return;
        }
        transform.SetCurrentValue(property, to);
        transform.BeginAnimation(property, null);
    }

    private static DoubleAnimationUsingKeyFrames FadeWithMotion(double from, bool show, int duration, bool delaysFade)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = new Duration(TimeSpan.FromMilliseconds(duration))
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (show)
        {
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(1,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delaysFade ? duration * 0.26 : ShowFadeEnd)), ease));
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration))));
        }
        else
        {
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delaysFade ? duration * 0.74 : HideFadeStart))));
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(0,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration)), hideOpacityEase));
        }
        return animation;
    }

    private static DoubleAnimationUsingKeyFrames FadeAfterFlash(double from, int duration)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        for (int i = 0; i < 10; i++)
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(i % 2 == 0 ? from * 0.3 : from,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 30))));
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300 + duration)), ease));
        return animation;
    }

    private sealed class Transition(NonActivatingWindow window, Motion? motion, FrameFlipVisual? flip, bool show, Action? completed)
    {
        internal Motion? Motion => motion;
        internal FrameFlipVisual? Flip => flip;
        internal bool HasMotion => motion != null || flip != null;
        internal void Detach() => window.Closed -= WindowClosed;
        internal void WindowClosed(object? sender, EventArgs e) => Complete(closed: true);

        internal void Complete(bool closed)
        {
            if (!running.TryGetValue(window, out var current) || !ReferenceEquals(current, this)) return;
            running.Remove(window);
            Detach();
            if (!closed)
            {
                SetVisibility(window, show);
                motion?.Restore();
            }
            flip?.Dispose();
            if (!closed && HasMotion) FrameSurfaceAppearance.RefreshMotionOutline(window);
            completed?.Invoke();
        }
    }

    private sealed class Motion
    {
        private readonly FrameworkElement root;
        private readonly Transform original;
        private readonly TransformGroup combined = new();
        private readonly ScaleTransform scale;
        private readonly TranslateTransform offset = new();
        private RotateTransform? rotation;
        internal double Width { get; }
        internal double Height { get; }
        internal MotionPose Current => new(scale.ScaleX, scale.ScaleY, offset.Y, rotation?.Angle ?? 0);

        internal Motion(FrameworkElement root, NonActivatingWindow window)
        {
            this.root = root;
            original = root.RenderTransform;
            Width = GetDimension(root.ActualWidth, window.Width);
            Height = GetDimension(root.ActualHeight, window.Height);
            scale = new ScaleTransform(1, 1, Width / 2, Height / 2);
            if (original != null) combined.Children.Add(original);
            combined.Children.Add(scale);
            combined.Children.Add(offset);
            root.SetCurrentValue(UIElement.RenderTransformProperty, combined);
        }

        private static double GetDimension(double actual, double configured) =>
            actual > 0 ? actual : double.IsFinite(configured) && configured > 0 ? configured : 1;

        internal void Animate(MotionPose from, MotionPose to, int duration)
        {
            AnimateTransform(scale, ScaleTransform.ScaleXProperty, from.ScaleX, to.ScaleX, duration);
            AnimateTransform(scale, ScaleTransform.ScaleYProperty, from.ScaleY, to.ScaleY, duration);
            AnimateTransform(offset, TranslateTransform.YProperty, from.OffsetY, to.OffsetY, duration);
            if (rotation == null && (from.Angle != 0 || to.Angle != 0))
            {
                rotation = new RotateTransform(0, Width / 2, Height / 2);
                combined.Children.Insert(combined.Children.Count - 1, rotation);
            }
            if (rotation != null)
                AnimateTransform(rotation, RotateTransform.AngleProperty, from.Angle, to.Angle, duration);
        }

        internal void Restore()
        {
            if (ReferenceEquals(root.RenderTransform, combined))
                root.SetCurrentValue(UIElement.RenderTransformProperty, original);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            offset.BeginAnimation(TranslateTransform.YProperty, null);
            rotation?.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }
}
