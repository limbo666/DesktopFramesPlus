using System;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames;

internal sealed class DataFrameIconTile : StackPanel
{
    private double verticalPadding;
    private bool compact;
    private double artworkTopTrim;
    private double artworkBottomTrim;

    internal double NormalHeight { get; private set; }

    internal void SetSpacing(int spacing)
    {
        Margin = new Thickness(spacing, 0, spacing, 0);
        if (verticalPadding == spacing) return;
        verticalPadding = spacing;
        InvalidateMeasure();
    }

    internal void SetCompact(bool value)
    {
        if (compact == value) return;
        compact = value;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        Size size = base.MeasureOverride(constraint);
        NormalHeight = size.Height + 2 * verticalPadding;
        artworkTopTrim = artworkBottomTrim = 0;
        if (!compact) return new Size(size.Width, NormalHeight);

        // Reclaim unpainted artwork margins before scrolling within a short row.
        // The network overlay begins near the top of its grid, so keep that inset.
        if (Children.Count > 0 && Children[0].Visibility != Visibility.Collapsed)
        {
            if (Children[0] is FrameIconImage image)
            {
                artworkTopTrim = Math.Max(0, image.Margin.Top - 1);
                artworkBottomTrim = Math.Max(0, image.Margin.Bottom - 1);
            }
            else if (Children[0] is Grid network && network.Children.Count > 0 &&
                     network.Children[0] is FrameIconImage networkImage)
            {
                artworkBottomTrim = Math.Max(0, networkImage.Margin.Bottom - 1);
            }
        }
        return new Size(size.Width, size.Height - artworkTopTrim - artworkBottomTrim);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        double y = compact ? 0 : verticalPadding;
        for (int i = 0; i < Children.Count; i++)
        {
            UIElement child = Children[i];
            if (child.Visibility == Visibility.Collapsed) continue;
            Size desired = child.DesiredSize;
            if (i == 0) y -= artworkTopTrim;
            child.Arrange(new Rect(0, y, Math.Max(arrangeSize.Width, desired.Width), desired.Height));
            y += desired.Height;
            if (i == 0) y -= artworkBottomTrim;
        }
        return arrangeSize;
    }
}
