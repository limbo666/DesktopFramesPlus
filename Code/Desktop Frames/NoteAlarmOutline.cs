using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames;

internal sealed class NoteAlarmOutline : Adorner
{
    private static readonly Pen Outer = Stroke(Color.FromRgb(72, 12, 8), 4);
    private static readonly Pen Inner = Stroke(Colors.OrangeRed, 2);
    private static readonly Pen Missed = Stroke(Color.FromRgb(210, 38, 35), 2);
    private AdornerLayer? layer;
    private readonly bool steady;

    private NoteAlarmOutline(Border frame, AdornerLayer layer, bool steady) : base(frame)
    {
        this.layer = layer;
        this.steady = steady;
        IsHitTestVisible = false;
        Focusable = false;
    }

    internal static NoteAlarmOutline? Show(Border frame, bool steady = false)
    {
        if (AdornerLayer.GetAdornerLayer(frame) is not { } layer) return null;
        var outline = new NoteAlarmOutline(frame, layer, steady);
        layer.Add(outline);
        if (steady) return outline;
        if (SystemParameters.ClientAreaAnimation)
        {
            outline.Opacity = 0;
            var pulse = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(1),
                RepeatBehavior = new RepeatBehavior(10),
                FillBehavior = FillBehavior.Stop
            };
            foreach (var (milliseconds, opacity) in new[] { (0, 0.0), (240, 1.0), (670, 0.0), (1000, 0.0) })
                pulse.KeyFrames.Add(new LinearDoubleKeyFrame(opacity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds))));
            pulse.Completed += (_, _) => outline.Remove();
            outline.BeginAnimation(OpacityProperty, pulse);
        }
        else
        {
            var hold = new DoubleAnimation(1, 1, TimeSpan.FromSeconds(1));
            hold.Completed += (_, _) => outline.Remove();
            outline.BeginAnimation(OpacityProperty, hold);
        }
        return outline;
    }

    internal void Remove()
    {
        if (layer == null) return;
        layer.Remove(this);
        layer = null;
        BeginAnimation(OpacityProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = AdornedElement.RenderSize;
        if (size.Width <= 4 || size.Height <= 4) return;
        var bounds = new Rect(2, 2, size.Width - 4, size.Height - 4);
        var radius = Math.Max(0, ((Border)AdornedElement).CornerRadius.TopLeft - 1);
        dc.DrawRoundedRectangle(null, Outer, bounds, radius, radius);
        dc.DrawRoundedRectangle(null, steady ? Missed : Inner, bounds, radius, radius);
    }

    private static Pen Stroke(Color color, double width)
    {
        var pen = new Pen(new SolidColorBrush(color), width);
        pen.Freeze();
        return pen;
    }
}
