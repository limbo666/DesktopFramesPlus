using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed class DataFrameScrollViewer : ScrollViewer
{
    private OverflowControls? controls;

    internal DataFrameScrollViewer(Border frame, WrapPanel icons)
    {
        Loaded += (_, _) =>
        {
            if (controls != null || AdornerLayer.GetAdornerLayer(frame) is not { } layer) return;
            controls = new OverflowControls(frame, this);
            layer.Add(controls);
            RefreshOverflowControls();
        };
        Unloaded += (_, _) =>
        {
            if (controls == null) return;
            (VisualTreeHelper.GetParent(controls) as AdornerLayer)?.Remove(controls);
            controls = null;
        };
        icons.IsVisibleChanged += (_, _) => RefreshOverflowControls();
        SizeChanged += (_, _) => controls?.InvalidateArrange();
    }

    protected override void OnScrollChanged(ScrollChangedEventArgs e)
    {
        base.OnScrollChanged(e);
        RefreshOverflowControls();
    }

    internal void RefreshOverflowControls() => controls?.Refresh();

    internal bool IsBottomScrollButtonAt(Point screenPoint) =>
        controls?.IsBottomButtonAt(screenPoint) == true;

    private sealed class OverflowControls : Adorner
    {
        private static readonly Pen Outline = CreatePen(Color.FromArgb(155, 0, 0, 0), 2.5);
        private static readonly Pen Stroke = CreatePen(Color.FromArgb(218, 255, 255, 255), 1.25);
        private static readonly DrawingImage UpChevron = CreateChevron(true);
        private static readonly DrawingImage DownChevron = CreateChevron(false);
        private static readonly ControlTemplate ButtonTemplate = CreateButtonTemplate();
        private readonly DataFrameScrollViewer viewer;
        private readonly Button up;
        private readonly Button down;
        private readonly VisualCollection children;

        internal OverflowControls(Border frame, DataFrameScrollViewer viewer) : base(frame)
        {
            this.viewer = viewer;
            up = CreateButton(true);
            down = CreateButton(false);
            up.Click += (_, _) => viewer.LineUp();
            down.Click += (_, _) => viewer.LineDown();
            children = new VisualCollection(this) { up, down };
        }

        internal void Refresh()
        {
            bool enabled = viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Hidden &&
                           viewer.Content is UIElement { IsVisible: true };
            up.Visibility = enabled && viewer.VerticalOffset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            down.Visibility = enabled && viewer.VerticalOffset < viewer.ScrollableHeight - 0.5
                ? Visibility.Visible : Visibility.Collapsed;
        }

        internal bool IsBottomButtonAt(Point screenPoint) =>
            down.IsVisible && PresentationSource.FromVisual(down) != null &&
            new Rect(down.RenderSize).Contains(down.PointFromScreen(screenPoint));

        protected override int VisualChildrenCount => children.Count;
        protected override Visual GetVisualChild(int index) => children[index];

        protected override Size MeasureOverride(Size constraint)
        {
            up.Measure(new Size(36, viewer.Margin.Top));
            down.Measure(new Size(36, Math.Max(0, viewer.Margin.Bottom - 2)));
            return base.MeasureOverride(constraint);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Point origin = viewer.TranslatePoint(new Point(0, 0), AdornedElement);
            double width = Math.Min(36, viewer.ActualWidth);
            double left = origin.X + (viewer.ActualWidth - width) / 2;
            up.Arrange(new Rect(left, origin.Y - viewer.Margin.Top, width, viewer.Margin.Top));
            // Leave the outer edge available for native resizing.
            down.Arrange(new Rect(left, origin.Y + viewer.ActualHeight, width, Math.Max(0, viewer.Margin.Bottom - 2)));
            return finalSize;
        }

        private Button CreateButton(bool scrollUp)
        {
            string label = Strings.Get(scrollUp ? "ScrollIconRowUp" : "ScrollIconRowDown");
            var button = new Button
            {
                Template = ButtonTemplate,
                Focusable = false,
                Cursor = Cursors.Hand,
                ToolTip = label,
                Visibility = Visibility.Collapsed,
                Content = new Image { Source = scrollUp ? UpChevron : DownChevron, Width = 11, Height = 5, IsHitTestVisible = false }
            };
            AutomationProperties.SetName(button, label);
            button.PreviewMouseWheel += (_, e) =>
            {
                if (e.Delta > 0) viewer.LineUp();
                if (e.Delta < 0) viewer.LineDown();
                e.Handled = true;
            };
            return button;
        }

        private static ControlTemplate CreateButtonTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border), "ButtonSurface");
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            var highlight = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            highlight.Freeze();
            hover.Setters.Add(new Setter(Border.BackgroundProperty, highlight, "ButtonSurface"));
            template.Triggers.Add(hover);
            return template;
        }

        private static DrawingImage CreateChevron(bool up)
        {
            double direction = up ? -1 : 1;
            var left = new Point(-4, -direction * 1.5);
            var middle = new Point(0, direction * 1.5);
            var right = new Point(4, left.Y);
            var lines = new DrawingGroup();
            using (DrawingContext drawing = lines.Open())
            {
                drawing.DrawLine(Outline, left, middle);
                drawing.DrawLine(Outline, middle, right);
                drawing.DrawLine(Stroke, left, middle);
                drawing.DrawLine(Stroke, middle, right);
            }
            var image = new DrawingImage(lines);
            image.Freeze();
            return image;
        }

        private static Pen CreatePen(Color color, double thickness)
        {
            var pen = new Pen(new SolidColorBrush(color), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            return pen;
        }
    }
}
