using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Desktop_Frames;

internal sealed class DataFrameIconPanel : WrapPanel, IScrollInfo
{
    private static readonly Size UnconstrainedTile = new(double.PositiveInfinity, double.PositiveInfinity);
    private readonly List<Row> rows = new();
    private readonly List<(int Row, double Top)> stops = new();
    private readonly RectangleGeometry visibleArea = new();
    private double gridWidth;
    private double viewportPixels;
    private double contentHeight;
    private int offset;

    internal HorizontalAlignment GridAlignment { get; private set; } = HorizontalAlignment.Center;
    internal bool HasHorizontalClip => gridWidth > RenderSize.Width + 0.5;

    internal void SetGridAlignment(HorizontalAlignment alignment)
    {
        if (GridAlignment == alignment) return;
        GridAlignment = alignment;
        InvalidateArrange();
    }

    internal DataFrameIconPanel() => Clip = visibleArea;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
            child.Measure(UnconstrainedTile);

        BuildRows(availableSize);
        UpdateScrollRange(availableSize.Height);
        return new Size(Math.Min(gridWidth, availableSize.Width), Math.Min(contentHeight, availableSize.Height));
    }

    private void BuildRows(Size available)
    {
        rows.Clear();
        gridWidth = 0;
        contentHeight = 0;
        int first = 0;
        double rowWidth = 0, rowHeight = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            UIElement child = InternalChildren[i];
            if (child.Visibility == Visibility.Collapsed) continue;
            Size size = child.DesiredSize;
            if (rowWidth > 0 && rowWidth + size.Width > available.Width + 0.001)
            {
                AddRow(first, i, rowWidth, rowHeight, available.Height);
                first = i;
                rowWidth = rowHeight = 0;
            }
            rowWidth += size.Width;
            rowHeight = Math.Max(rowHeight, child is DataFrameIconTile tile ? tile.NormalHeight : size.Height);
        }
        if (rowHeight > 0) AddRow(first, InternalChildren.Count, rowWidth, rowHeight, available.Height);
    }

    private void AddRow(int first, int end, double width, double naturalHeight, double availableHeight)
    {
        bool compact = availableHeight > 0 && naturalHeight > availableHeight + 0.001;
        double height = 0;
        for (int i = first; i < end; i++)
        {
            UIElement child = InternalChildren[i];
            if (child.Visibility == Visibility.Collapsed) continue;
            if (child is DataFrameIconTile tile)
            {
                tile.SetCompact(compact);
                tile.Measure(UnconstrainedTile);
            }
            height = Math.Max(height, child.DesiredSize.Height);
        }
        rows.Add(new Row(first, end, contentHeight, height));
        gridWidth = Math.Max(gridWidth, width);
        contentHeight += height;
    }

    private void UpdateScrollRange(double pixels)
    {
        viewportPixels = double.IsInfinity(pixels) ? contentHeight : pixels;
        stops.Clear();
        // End on the first whole row that lets the final row fit on screen.
        double lastPageTop = contentHeight - viewportPixels;
        // A tile taller than the whole viewport still needs to be readable in pieces.
        for (int i = 0; i < rows.Count && viewportPixels > 0; i++)
        {
            Row row = rows[i];
            stops.Add((i, row.Top));
            if (row.Top >= lastPageTop - 0.001) break;
            double lastSlice = row.Bottom - viewportPixels;
            for (double slice = row.Top; slice < lastSlice - 0.001;)
            {
                slice = Math.Min(slice + Math.Max(1, viewportPixels), lastSlice);
                stops.Add((i, slice));
                if (slice >= lastPageTop - 0.001) break;
            }
            if (stops[^1].Top >= lastPageTop - 0.001) break;
        }

        offset = Math.Clamp(offset, 0, LastOffset);
        // ScrollViewer uses logical stops, while arrangement and clipping use pixels.
        double visibleRows = stops.Count == 0 ? 0 : rows.Count - stops[^1].Row;
        double extent = LastOffset + visibleRows;
        if (ViewportHeight == visibleRows && ExtentHeight == extent && ScrollOwner?.VerticalOffset == offset) return;
        ViewportHeight = visibleRows;
        ExtentHeight = extent;
        ScrollOwner?.InvalidateScrollInfo();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double spare = Math.Max(0, finalSize.Width - gridWidth);
        double left = GridAlignment switch
        {
            HorizontalAlignment.Left => 0,
            HorizontalAlignment.Right => spare,
            _ => spare / 2
        };
        double top = stops.Count == 0 ? 0 : stops[offset].Top;
        foreach (Row row in rows)
        {
            double x = left;
            for (int i = row.First; i < row.End; i++)
            {
                UIElement child = InternalChildren[i];
                if (child.Visibility == Visibility.Collapsed) continue;
                child.Arrange(new Rect(x, row.Top - top, child.DesiredSize.Width, row.Height));
                x += child.DesiredSize.Width;
            }
        }

        viewportPixels = Math.Min(viewportPixels, finalSize.Height);
        double end = stops.Count == 0 ? top : PageBottom(offset);
        visibleArea.Rect = new Rect(0, 0, finalSize.Width, Math.Max(0, end - top));
        return finalSize;
    }

    private double PageBottom(int stop)
    {
        var (first, top) = stops[stop];
        double limit = top + viewportPixels;
        if (rows[first].Bottom > limit + 0.001) return limit;
        double bottom = rows[first].Bottom;
        for (int i = first + 1; i < rows.Count && rows[i].Bottom <= limit + 0.001; i++)
            bottom = rows[i].Bottom;
        return bottom;
    }

    internal bool IsTileInViewport(UIElement tile)
    {
        Rect bounds = tile.TransformToAncestor(this).TransformBounds(new Rect(tile.RenderSize));
        return bounds.Bottom > 0 && bounds.Top < visibleArea.Rect.Bottom;
    }

    private int LastOffset => Math.Max(0, stops.Count - 1);

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => RenderSize.Width;
    public double ViewportWidth => ExtentWidth;
    public double HorizontalOffset => 0;
    public double ExtentHeight { get; private set; }
    public double ViewportHeight { get; private set; }
    public double VerticalOffset => offset;

    public void SetVerticalOffset(double value)
    {
        int next = (int)Math.Round(Math.Clamp(value, 0, LastOffset), MidpointRounding.AwayFromZero);
        if (offset == next) return;
        offset = next;
        InvalidateArrange();
        ScrollOwner?.InvalidateScrollInfo();
    }

    public void LineUp() => SetVerticalOffset(offset - 1);
    public void LineDown() => SetVerticalOffset(offset + 1);
    public void MouseWheelUp() => LineUp();
    public void MouseWheelDown() => LineDown();

    public void PageDown()
    {
        if (offset == LastOffset) return;
        double bottom = PageBottom(offset);
        int next = offset + 1;
        while (next < LastOffset && stops[next].Top < bottom - 0.001) next++;
        SetVerticalOffset(next);
    }

    public void PageUp()
    {
        if (offset == 0) return;
        double top = stops[offset].Top;
        int next = offset - 1;
        while (next > 0 && top - stops[next - 1].Top <= viewportPixels + 0.001) next--;
        SetVerticalOffset(next);
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (visual == this || !IsAncestorOf(visual) || rectangle.IsEmpty || stops.Count == 0)
            return Rect.Empty;

        rectangle = visual.TransformToAncestor(this).TransformBounds(rectangle);
        double previousTop = stops[offset].Top;
        rectangle.Offset(0, previousTop);
        if (rectangle.Top < previousTop || rectangle.Bottom > PageBottom(offset))
        {
            int next = stops.FindLastIndex(stop => stop.Top <= rectangle.Top + 0.001);
            SetVerticalOffset(next);
        }
        rectangle.Offset(0, -stops[offset].Top);
        rectangle.Intersect(new Rect(0, 0, RenderSize.Width, PageBottom(offset) - stops[offset].Top));
        return rectangle;
    }

    public void SetHorizontalOffset(double offset) { }
    public void LineLeft() { }
    public void LineRight() { }
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }

    private readonly record struct Row(int First, int End, double Top, double Height)
    {
        internal double Bottom => Top + Height;
    }
}
