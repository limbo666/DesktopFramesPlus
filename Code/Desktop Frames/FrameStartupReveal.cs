using System;
using System.Collections.Generic;
using System.Windows.Threading;

namespace Desktop_Frames;

internal sealed class FrameStartupReveal(FrameVisibilityEffect effect)
{
    private readonly List<(NonActivatingWindow Window, bool Widget)> frames = new();
    private int next;

    internal void Add(NonActivatingWindow frame, bool widget) => frames.Add((frame, widget));

    internal void Start()
    {
        if (frames.Count == 0) return;
        // Keep startup stagger bounded even when a profile contains many frames.
        int batch = (int)Math.Ceiling(frames.Count / 9.0);
        var timer = new DispatcherTimer(DispatcherPriority.Loaded) { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) =>
        {
            if (!Framemanager.AreFramesGloballyHidden)
            {
                int end = Math.Min(frames.Count, next + batch);
                for (; next < end; next++)
                {
                    var (frame, widget) = frames[next];
                    if (frame.IsVisible && frame.Opacity == 0 && !FrameVisibilityTransition.IsRunning(frame))
                    {
                        FrameVisibilityTransition.Run(frame, show: true, effect,
                            completed: widget ? () => Framemanager.RestoreWidgetTintAfterReveal(frame) : null);
                    }
                }
                if (next < frames.Count) return;
            }
            timer.Stop();
            frames.Clear();
        };
        timer.Start();
    }
}
