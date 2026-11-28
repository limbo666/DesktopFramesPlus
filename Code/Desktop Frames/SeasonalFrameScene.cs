using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop_Frames
{
    internal enum FrameSeason { Halloween, Winter, NewYear }

    internal sealed class SeasonalFrameScene : FrameworkElement
    {
        private static readonly Dictionary<Window, SeasonalFrameScene> scenes = new();
        private static FrameSeason? activeSeason;
        private static string celebrationYear;

        private static readonly Brush sky = Fade(Color.FromArgb(176, 55, 25, 82), Colors.Transparent);
        private static readonly Brush mist = Fade(Colors.Transparent, Color.FromArgb(100, 132, 54, 17));
        private static readonly Brush accent = Solid(Color.FromRgb(242, 174, 87));
        private static readonly Brush moonlight = Solid(Color.FromRgb(255, 224, 156));
        private static readonly Brush ink = Solid(Color.FromRgb(33, 18, 44));
        private static readonly Pen batOutline = Outline(Color.FromRgb(190, 146, 221), 0.8);
        private static readonly Pen pumpkinOutline = Outline(Color.FromRgb(92, 37, 21), 1);
        private static readonly Pen pumpkinRibs = Outline(Color.FromRgb(181, 76, 29), 1);
        private static readonly Brush pumpkin = Fade(Color.FromRgb(249, 161, 58), Color.FromRgb(211, 85, 27));
        private static readonly Brush stem = Solid(Color.FromRgb(129, 128, 70));
        private static readonly Geometry crescent = Shape("M 11,0 A 9,9 0 1 0 17,13 A 8,8 0 0 1 11,0 Z");
        private static readonly Geometry bat = Shape("M 0,4 Q 3,0 7,4 L 9,7 L 10,4 L 12,6 L 14,4 L 15,7 L 17,4 Q 21,0 24,4 Q 19,4 20,9 Q 16,7 12,12 Q 8,7 4,9 Q 5,4 0,4 Z");
        private static readonly Geometry star = Shape("M 3,0 L 3.8,2.2 L 6,3 L 3.8,3.8 L 3,6 L 2.2,3.8 L 0,3 L 2.2,2.2 Z");
        private static readonly Geometry pumpkinStem = Shape("M 14,7 C 14,3 17,0 21,0 L 21,3 C 18,3 17,5 17,7 Z");
        private static readonly Geometry pumpkinBody = Shape("M 16,7 C 20,4 25,5 27,8 C 34,9 35,15 33,21 C 31,26 24,29 17,27 C 10,29 3,26 1,21 C -1,15 1,9 7,8 C 9,5 13,5 16,7 Z");
        private static readonly Geometry ribs = Shape("M 8,9 C 4,13 4,21 9,25 M 26,9 C 30,13 30,21 25,25");
        private static readonly Geometry pumpkinFace = Shape("M 8,17 L 12,11 L 15,17 Z M 19,17 L 22,11 L 26,17 Z M 9,19 Q 17,24 25,19 Q 24,25 17,25 Q 10,25 9,19 Z");

        private static readonly Brush winterSky = Fade(Color.FromArgb(203, 27, 61, 101), Colors.Transparent);
        private static readonly Brush winterMist = Fade(Colors.Transparent, Color.FromArgb(110, 115, 180, 216));
        private static readonly Brush ice = Solid(Color.FromRgb(188, 232, 255));
        private static readonly Pen frost = Outline(Color.FromRgb(185, 231, 255), 1.1);
        private static readonly Pen softFrost = Outline(Color.FromArgb(177, 184, 230, 255), 1);
        private static readonly Geometry snowflake = Shape("M 10,1 L 10,19 M 2.2,5.5 L 17.8,14.5 M 2.2,14.5 L 17.8,5.5 M 7.8,3 L 10,5.5 L 12.2,3 M 7.8,17 L 10,14.5 L 12.2,17 M 2.6,8 L 5.8,7.6 L 5.1,4.3 M 14.9,15.7 L 14.2,12.4 L 17.4,12 M 2.6,12 L 5.8,12.4 L 5.1,15.7 M 14.9,4.3 L 14.2,7.6 L 17.4,8");
        private static readonly Geometry winterBranch = Shape("M 0,19 Q 13,12 29,1 M 7,15 L 8,7 M 7,15 L 16,16 M 14,11 L 16,3 M 14,11 L 23,12 M 21,6 L 29,7");

        private static readonly Brush newYearSky = Fade(Color.FromArgb(218, 41, 25, 80), Colors.Transparent);
        private static readonly Brush newYearMist = Fade(Colors.Transparent, Color.FromArgb(112, 130, 84, 19));
        private static readonly Brush gold = Solid(Color.FromRgb(250, 202, 105));
        private static readonly Brush champagne = Solid(Color.FromRgb(255, 228, 163));
        private static readonly Pen fireworks = Outline(Color.FromRgb(250, 202, 105), 1.1);
        private static readonly Geometry starburst = Shape("M 10,0 L 10,5 M 10,15 L 10,20 M 0,10 L 5,10 M 15,10 L 20,10 M 3,3 L 6.5,6.5 M 13.5,13.5 L 17,17 M 3,17 L 6.5,13.5 M 13.5,6.5 L 17,3");
        private static readonly Typeface yearTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private readonly FrameSeason season;
        private FormattedText yearText;
        private readonly Window window;
        private readonly DockPanel host;
        private readonly Canvas layer;
        private readonly RectangleGeometry clip = new();
        private bool rolled;
        private bool decorationVisible;

        private SeasonalFrameScene(Window window, DockPanel host, bool rolled, FrameSeason season)
        {
            this.window = window;
            this.host = host;
            this.rolled = rolled;
            this.season = season;
            IsHitTestVisible = false;
            layer = new Canvas { Height = 0, Opacity = 0, IsHitTestVisible = false, Clip = clip };
            layer.Children.Add(this);
            DockPanel.SetDock(layer, Dock.Top);
            Panel.SetZIndex(layer, -1);
        }

        internal static void Enable(FrameSeason season, DateTime localDate)
        {
            activeSeason = season;
            // An out-of-season N preview shows the next January's year.
            int year = localDate.Month == 1 ? localDate.Year : localDate.Year + 1;
            celebrationYear = year.ToString(CultureInfo.InvariantCulture);
        }

        internal static void Attach(Window window, DockPanel host, bool rolled)
        {
            if (activeSeason is not FrameSeason season || scenes.ContainsKey(window)) return;

            var scene = new SeasonalFrameScene(window, host, rolled, season);
            host.Children.Insert(0, scene.layer);
            scenes.Add(window, scene);
            host.SizeChanged += scene.HostSizeChanged;
            window.IsVisibleChanged += scene.WindowVisibilityChanged;
            window.Closed += scene.WindowClosed;
            scene.UpdateBounds();
        }

        internal static void SetRollingUp(Window window, bool rollingUp)
        {
            if (!scenes.TryGetValue(window, out var scene)) return;
            scene.rolled = rollingUp;
            scene.UpdateVisibility();
        }

        internal static void Disable()
        {
            activeSeason = null;
            foreach (var scene in new List<SeasonalFrameScene>(scenes.Values)) scene.Detach();
        }

        private void HostSizeChanged(object sender, SizeChangedEventArgs args) => UpdateBounds();
        private void WindowVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) => UpdateVisibility();
        private void WindowClosed(object sender, EventArgs args) => Detach();

        private void UpdateBounds()
        {
            Width = host.ActualWidth;
            Height = host.ActualHeight;
            clip.Rect = new Rect(0, 0, Width, Height);
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            bool windowVisible = window.IsVisible;
            bool show = windowVisible && !rolled && Width >= 56 && Height > 30;
            double target = show ? 1 : 0;
            if (decorationVisible == show && (windowVisible || layer.Opacity == target)) return;

            decorationVisible = show;
            double current = layer.Opacity;
            layer.Opacity = target;
            var fade = windowVisible && current != target
                ? new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(show ? 350 : 250))
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
                }
                : null;
            layer.BeginAnimation(OpacityProperty, fade);
        }

        private void Detach()
        {
            host.SizeChanged -= HostSizeChanged;
            window.IsVisibleChanged -= WindowVisibilityChanged;
            window.Closed -= WindowClosed;
            layer.BeginAnimation(OpacityProperty, null);
            host.Children.Remove(layer);
            scenes.Remove(window);
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double width = RenderSize.Width;
            double height = RenderSize.Height;
            if (width < 56 || height <= 30) return;

            switch (season)
            {
                case FrameSeason.Winter: DrawWinter(drawing, width, height); break;
                case FrameSeason.NewYear: DrawNewYear(drawing, width, height); break;
                default: DrawHalloween(drawing, width, height); break;
            }
        }

        private static void DrawHalloween(DrawingContext drawing, double width, double height)
        {
            drawing.DrawRectangle(sky, null, new Rect(0, 0, width, Math.Min(52, height)));
            drawing.DrawRectangle(accent, null, new Rect(0, 0, width, 1.5));

            if (width >= 112)
            {
                drawing.PushTransform(new TranslateTransform(width - 49, 5));
                drawing.DrawGeometry(moonlight, null, crescent);
                drawing.PushTransform(new TranslateTransform(19, 1));
                drawing.DrawGeometry(accent, null, star);
                drawing.Pop();
                drawing.Pop();
            }

            if (width >= 165)
            {
                drawing.PushTransform(new TranslateTransform(23, 6));
                drawing.DrawGeometry(ink, batOutline, bat);
                drawing.Pop();
            }

            if (height >= 72)
            {
                drawing.DrawRectangle(mist, null, new Rect(0, height - 34, width, 34));
                // Leave the lower-right resize grip clear.
                drawing.PushTransform(new TranslateTransform(width - 49, height - 33));
                drawing.DrawGeometry(stem, null, pumpkinStem);
                drawing.DrawGeometry(pumpkin, pumpkinOutline, pumpkinBody);
                drawing.DrawGeometry(null, pumpkinRibs, ribs);
                drawing.DrawGeometry(moonlight, pumpkinOutline, pumpkinFace);
                drawing.DrawRectangle(ink, null, new Rect(16, 20, 2, 2));
                drawing.Pop();
            }
        }

        private static void DrawWinter(DrawingContext drawing, double width, double height)
        {
            drawing.DrawRectangle(winterSky, null, new Rect(0, 0, width, Math.Min(52, height)));
            drawing.DrawRectangle(ice, null, new Rect(0, 0, width, 1.5));

            if (width >= 112)
            {
                drawing.PushTransform(new TranslateTransform(width - 45, 4));
                drawing.DrawGeometry(null, frost, snowflake);
                drawing.Pop();
            }

            if (width >= 165)
            {
                drawing.PushTransform(new TranslateTransform(21, 2));
                drawing.DrawGeometry(null, softFrost, winterBranch);
                drawing.Pop();
            }

            if (height >= 72)
            {
                drawing.DrawRectangle(winterMist, null, new Rect(0, height - 32, width, 32));
                drawing.PushTransform(new TranslateTransform(width - 54, height - 27));
                drawing.DrawGeometry(null, frost, winterBranch);
                drawing.Pop();
            }
        }

        private void DrawNewYear(DrawingContext drawing, double width, double height)
        {
            drawing.DrawRectangle(newYearSky, null, new Rect(0, 0, width, Math.Min(52, height)));
            drawing.DrawRectangle(gold, null, new Rect(0, 0, width, 1.5));

            if (width >= 112)
            {
                drawing.PushTransform(new TranslateTransform(width - 46, 4));
                drawing.DrawGeometry(null, fireworks, starburst);
                drawing.DrawEllipse(champagne, null, new Point(10, 10), 1.5, 1.5);
                drawing.Pop();
            }

            if (width >= 165)
            {
                drawing.PushTransform(new TranslateTransform(25, 7));
                drawing.DrawGeometry(gold, null, star);
                drawing.DrawEllipse(champagne, null, new Point(10, 8), 1.5, 1.5);
                drawing.DrawEllipse(gold, null, new Point(14, 1), 1, 1);
                drawing.Pop();
            }

            if (height >= 72)
            {
                drawing.DrawRectangle(newYearMist, null, new Rect(0, height - 34, width, 34));
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                if (yearText == null || yearText.PixelsPerDip != dpi)
                {
                    yearText = new FormattedText(celebrationYear, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        yearTypeface, 15, champagne, dpi);
                }
                drawing.DrawText(yearText, new Point(width - yearText.Width - 17, height - yearText.Height - 7));
            }
        }

        private static Pen Outline(Color color, double thickness)
        {
            var pen = new Pen(Solid(color), thickness);
            pen.Freeze();
            return pen;
        }

        private static Geometry Shape(string path)
        {
            var geometry = Geometry.Parse(path);
            geometry.Freeze();
            return geometry;
        }

        private static Brush Solid(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Brush Fade(Color top, Color bottom)
        {
            var brush = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
            brush.Freeze();
            return brush;
        }
    }
}

