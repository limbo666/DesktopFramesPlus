using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Desktop_Frames;

/// <summary>A static directional highlight and inner bevel over the glass outline.</summary>
internal sealed class GlassEdgeGlow : Adorner
{
    private static readonly Pen FrostedLight = Edge(1.35, false, 174);
    private static readonly Pen FrostedBloom = Edge(3.2, false, 54);
    private static readonly Pen CrystalLight = Edge(1.1, true, 240);
    private static readonly Pen CrystalBloom = Edge(3.5, true, 86);
    private static readonly Pen Bevel = Edge(1.1, true, 185, dark: true);
    private readonly Border border;
    private readonly AdornerLayer layer;
    private bool crystal;
    private CornerRadius corner;

    private GlassEdgeGlow(Border border, AdornerLayer layer) : base(border)
    {
        this.border = border;
        this.layer = layer;
        IsHitTestVisible = false;
        Focusable = false;
    }

    internal static GlassEdgeGlow? Attach(Border border)
    {
        if (AdornerLayer.GetAdornerLayer(border) is not { } layer) return null;
        var glow = new GlassEdgeGlow(border, layer);
        layer.Add(glow);
        return glow;
    }

    internal void Update(double strength, bool crystal)
    {
        if (this.crystal == crystal && Opacity == strength && corner == border.CornerRadius) return;
        this.crystal = crystal;
        corner = border.CornerRadius;
        Opacity = strength;
        InvalidateVisual();
    }

    internal void Detach() => layer.Remove(this);

    protected override void OnRender(DrawingContext dc)
    {
        var size = border.RenderSize;
        if (size.Width < 12 || size.Height < 12) return;
        DrawEdge(dc, crystal ? CrystalBloom : FrostedBloom, size, 2.0);
        DrawEdge(dc, Bevel, size, 3.15);
        DrawEdge(dc, crystal ? CrystalLight : FrostedLight, size, 1.65);
    }

    private void DrawEdge(DrawingContext dc, Pen pen, Size size, double inset)
    {
        var bounds = new Rect(inset, inset, size.Width - 2 * inset, size.Height - 2 * inset);
        double corner = Math.Clamp(border.CornerRadius.TopLeft - inset, 0, Math.Min(bounds.Width, bounds.Height) / 2);
        dc.DrawRoundedRectangle(null, pen, bounds, corner, corner);
    }

    private static Pen Edge(double width, bool crystal, byte peak, bool dark = false)
    {
        Color hue = dark ? Color.FromRgb(16, 29, 49) :
            crystal ? Color.FromRgb(215, 247, 255) : Color.FromRgb(238, 247, 255);
        Color Shade(byte alpha) => Color.FromArgb(alpha, hue.R, hue.G, hue.B);
        var brush = new LinearGradientBrush
        {
            StartPoint = dark ? new Point(1, 1) : new Point(0, 0),
            EndPoint = dark ? new Point(0, 0) : new Point(0.9, 0.9)
        };
        brush.GradientStops.Add(new GradientStop(Shade(peak), 0));
        brush.GradientStops.Add(new GradientStop(Shade((byte)(peak / 2)), 0.24));
        brush.GradientStops.Add(new GradientStop(Shade(0), 0.64));
        brush.GradientStops.Add(new GradientStop(Shade(dark ? (byte)0 : (byte)(peak / 3)), 1));
        var pen = new Pen(brush, width);
        pen.Freeze();
        return pen;
    }
}
