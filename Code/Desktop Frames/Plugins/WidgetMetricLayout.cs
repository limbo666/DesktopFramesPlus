using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames.Plugins;

internal static class WidgetMetricLayout
{
    private static readonly Brush Surface = FrozenBrush(Color.FromArgb(180, 24, 32, 40));
    private static readonly Brush Track = FrozenBrush(Color.FromRgb(83, 100, 114));

    internal static ScrollViewer CreatePanel(StackPanel rows) => new()
    {
        VerticalScrollBarVisibility = WidgetScrollbars.Visibility,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Content = rows
    };

    internal static Border CreateRow(string label, string detail, string initialValue, Brush fill,
        out TextBlock value, out TextBlock detailText, out ColumnDefinition filled,
        out ColumnDefinition unfilled, out Border fillBorder)
    {
        var heading = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });

        var labels = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        labels.Children.Add(new TextBlock
        {
            Text = label, Foreground = Brushes.WhiteSmoke, FontSize = 12,
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        });
        detailText = null;
        if (!string.IsNullOrEmpty(detail))
        {
            detailText = new TextBlock
            {
                Text = detail, Foreground = Brushes.LightGray, FontSize = 10,
                Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap
            };
            labels.Children.Add(detailText);
        }
        heading.Children.Add(labels);

        value = new TextBlock
        {
            Text = initialValue, Foreground = Brushes.White, FontSize = 12, FontFamily = new FontFamily("Consolas"),
            TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(value, 1);
        heading.Children.Add(value);

        var bar = new Grid();
        filled = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
        unfilled = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
        bar.ColumnDefinitions.Add(filled);
        bar.ColumnDefinitions.Add(unfilled);
        fillBorder = new Border { Background = fill, CornerRadius = new CornerRadius(3) };
        bar.Children.Add(fillBorder);

        return new Border
        {
            Background = Surface, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 2, 5),
            Child = new StackPanel
            {
                Children = { heading, new Border { Background = Track, Height = 9, CornerRadius = new CornerRadius(3), Child = bar } }
            }
        };
    }

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
