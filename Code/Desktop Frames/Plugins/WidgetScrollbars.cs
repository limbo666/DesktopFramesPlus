using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames.Plugins;

internal static class WidgetScrollbars
{
    internal static ScrollBarVisibility Visibility => SettingsManager.DisableFrameScrollbars
        ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;

    internal static void Apply(DependencyObject viewport, bool horizontal = false)
    {
        if (viewport == null) return;
        var visibility = Visibility;
        ScrollViewer.SetVerticalScrollBarVisibility(viewport, visibility);
        if (horizontal) ScrollViewer.SetHorizontalScrollBarVisibility(viewport, visibility);
    }
}
