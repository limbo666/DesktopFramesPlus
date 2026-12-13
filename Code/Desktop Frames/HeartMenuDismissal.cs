using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Desktop_Frames;

internal static class HeartMenuDismissal
{
    private static readonly TimeSpan OutsideDelay = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(125);

    internal static void Attach(ContextMenu menu, Func<Point> getScreenPosition)
    {
        long? outsideSince = null;
        var timer = new DispatcherTimer(DispatcherPriority.Background, menu.Dispatcher)
        {
            Interval = SampleInterval
        };

        timer.Tick += (_, _) =>
        {
            // Mouse capture can keep IsMouseOver true after the pointer has left a popup.
            if (ContainsPointer(menu, getScreenPosition()))
            {
                outsideSince = null;
                return;
            }

            outsideSince ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(outsideSince.Value) >= OutsideDelay)
            {
                timer.Stop();
                menu.IsOpen = false;
            }
        };

        menu.Opened += (_, _) =>
        {
            outsideSince = null;
            timer.Start();
        };
        menu.Closed += (_, _) =>
        {
            timer.Stop();
            outsideSince = null;
        };
        menu.PreviewKeyDown += (_, _) => outsideSince = null;
    }

    private static bool ContainsPointer(FrameworkElement element, Point screenPosition) =>
        element.IsVisible && PresentationSource.FromVisual(element) != null &&
        new Rect(element.RenderSize).Contains(element.PointFromScreen(screenPosition));

    private static bool ContainsPointer(ItemsControl menu, Point screenPosition)
    {
        if (ContainsPointer((FrameworkElement)menu, screenPosition)) return true;

        foreach (object child in menu.Items)
        {
            if (child is not MenuItem { IsSubmenuOpen: true } item) continue;

            // A submenu uses a separate popup, which has its own screen-to-local transform.
            if (item.Template?.FindName("PART_Popup", item) is Popup { IsOpen: true, Child: FrameworkElement surface } &&
                ContainsPointer(surface, screenPosition))
                return true;

            if (ContainsPointer(item, screenPosition)) return true;
        }

        return false;
    }
}
