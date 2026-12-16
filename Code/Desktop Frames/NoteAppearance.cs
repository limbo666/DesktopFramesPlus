using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Desktop_Frames;

public static partial class NoteFramemanager
{
    private static readonly ConditionalWeakTable<TextBox, NoteAppearance> noteAppearances = new();
    private static readonly DependencyProperty ReadingAmountProperty = DependencyProperty.RegisterAttached(
        "ReadingAmount", typeof(double), typeof(NoteFramemanager), new PropertyMetadata(1.0, ReadingAmountChanged));

    private static void ReadingAmountChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is TextBox editor && noteAppearances.TryGetValue(editor, out var appearance))
            appearance.Draw((double)e.NewValue);
    }

    private sealed class NoteAppearance
    {
        private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(700);
        private const double EditingSelectionOpacity = 0.35;
        private const double ReadingSelectionOpacity = 0.15;
        private readonly TextBox editor;
        private readonly DispatcherTimer idleTimer;
        private readonly SolidColorBrush fill = new();
        private readonly SolidColorBrush readingFill = new();
        private readonly SolidColorBrush inkBrush = new();
        private readonly SolidColorBrush outline = new();
        private readonly SolidColorBrush selection = new();
        private readonly SolidColorBrush selectionText = new();
        private readonly SolidColorBrush codeFill = new();
        private readonly SolidColorBrush codeInk = new();
        private readonly SolidColorBrush markdownRule = new();
        private Color editingSurface;
        private double readingOpacity;
        private double readingShade = 1;
        private Color darkBackdrop;
        private Color lightBackdrop;
        private Color ink;
        private Color preferred;
        private bool hasReadingSurface;
        private readonly Border? readingSurface;
        private double target = 1;
        private readonly Decorator? markdownHost;
        private readonly ScrollViewer? sourceHost;
        private FlowDocumentScrollViewer? markdownReader;
        private ContextMenu? markdownMenu;
        private ContextMenu? plainMenu;
        private string? renderedSource;
        private double renderedFontSize;
        private bool markdownEnabled;
        private bool renderSucceeded;

        internal bool IsMarkdownReading => markdownReader?.Visibility == Visibility.Visible;

        public NoteAppearance(TextBox editor)
        {
            this.editor = editor;
            idleTimer = new DispatcherTimer(DispatcherPriority.Background, editor.Dispatcher) { Interval = IdleDelay };
            idleTimer.Tick += (_, _) =>
            {
                idleTimer.Stop();
                if (editor.ContextMenu?.IsOpen != true)
                    TransitionTo(1, animate: editor.IsVisible);
            };

            editor.Background = fill;
            editor.Foreground = inkBrush;
            editor.CaretBrush = inkBrush;
            editor.BorderBrush = outline;
            editor.SelectionBrush = selection;
            editor.SelectionTextBrush = selectionText;

            editor.ApplyTemplate();
            markdownHost = editor.Template?.FindName("MarkdownHost", editor) as Decorator;
            sourceHost = editor.Template?.FindName("PART_ContentHost", editor) as ScrollViewer;
            if (editor.Template?.FindName("EditorSurface", editor) is Border editorSurface)
                editorSurface.Margin = Framemanager.ContentInset;
            readingSurface = editor.Template?.FindName("ReadingSurface", editor) as Border;
            if (readingSurface != null)
            {
                hasReadingSurface = true;
                readingSurface.Background = readingFill;
                RefreshReadingCorners();
            }
        }

        private void RefreshReadingCorners()
        {
            if (readingSurface == null || (editor.Parent as DockPanel)?.Parent is not Border frameBorder) return;
            double inset = frameBorder.BorderThickness.Bottom / 2;
            readingSurface.CornerRadius = new CornerRadius(0, 0,
                Math.Max(0, frameBorder.CornerRadius.BottomRight - inset),
                Math.Max(0, frameBorder.CornerRadius.BottomLeft - inset));
        }

        public void SetPalette(Color theme, Color textColor)
        {
            RefreshReadingCorners();
            bool glassSurface = GlassTuning.Style != FrameSurfaceStyle.Classic;
            if (glassSurface) theme = GlassTuning.ResolveTint(theme);
            bool light = !glassSurface && GetRelativeLuminance(theme) >= 0.30;
            ink = light ? Colors.Black : Colors.White;
            preferred = textColor.A == 0 ? ink : textColor;
            Color paper = light ? Color.FromRgb(255, 250, 239) : Color.FromRgb(34, 34, 39);
            editingSurface = Blend(paper, theme, 0.26);
            codeFill.Color = light
                ? Blend(Color.FromRgb(242, 222, 181), theme, 0.18)
                : Blend(Color.FromRgb(82, 59, 42), theme, 0.18);
            codeInk.Color = light ? Color.FromRgb(60, 42, 18) : Color.FromRgb(255, 231, 176);
            selection.Color = glassSurface ? Color.FromRgb(31, 57, 91)
                : light ? Color.FromRgb(173, 198, 246) : Color.FromRgb(77, 114, 186);
            selectionText.Color = ink;
            double frameOpacity = Math.Clamp(SettingsManager.TintValue / 100.0, 0, 1);
            darkBackdrop = Blend(Colors.Black, theme, frameOpacity);
            lightBackdrop = Blend(Colors.White, theme, frameOpacity);
            readingShade = 1;
            if (glassSurface)
            {
                var glass = FrameSurfaceAppearance.GlassPalette(theme);
                darkBackdrop = glass.DarkestBackdrop;
                lightBackdrop = glass.LightestBackdrop;
                readingShade = GlassTuning.For(GlassTuning.Style).NoteShade / 100.0;
            }

            // Reveal the frame's own background as far as the body and selection contrast allow.
            readingOpacity = 1;
            for (int step = 19; step >= 0; step--)
            {
                double opacity = step / 20.0;
                if (!HasContrast(ink, opacity, ReadingSelectionOpacity)) break;
                readingOpacity = opacity;
            }

            Draw((double)editor.GetValue(ReadingAmountProperty));
        }

        public void Edit()
        {
            if (!editor.IsVisible) return;

            TransitionTo(0, animate: true);
            RestartEditTimer();
        }

        private void RestartEditTimer()
        {
            idleTimer.Stop();
            if (target == 0 && editor.IsVisible && editor.ContextMenu?.IsOpen != true)
                idleTimer.Start();
        }

        private ContextMenu WatchEditorMenu(ContextMenu menu)
        {
            menu.Opened += (_, _) => idleTimer.Stop();
            menu.Closed += (_, _) => RestartEditTimer();
            return menu;
        }

        public void Stop()
        {
            idleTimer.Stop();
            TransitionTo(1, animate: false);
        }

        internal void SetMarkdown(bool enabled)
        {
            if (markdownHost == null || sourceHost == null) return;
            if (enabled != markdownEnabled || editor.ContextMenu == null)
            {
                markdownEnabled = enabled;
                if (enabled)
                    editor.ContextMenu = markdownMenu ??= WatchEditorMenu(BuildMarkdownEditorMenu(editor));
                else
                {
                    editor.ContextMenu = plainMenu ??= WatchEditorMenu(BuildPlainEditorMenu(editor));
                    markdownHost.Child = null;
                    markdownReader = null;
                    renderedSource = null;
                }
            }
            RefreshMarkdown();
        }

        internal void PreviewMarkdown()
        {
            idleTimer.Stop();
            TransitionTo(1, animate: true);
        }

        internal void RefreshMarkdown()
        {
            if (!markdownEnabled || target != 1 || markdownHost == null || sourceHost == null || editor.Text.Length == 0)
            {
                if (markdownReader != null) markdownReader.Visibility = Visibility.Collapsed;
                if (sourceHost != null) sourceHost.Opacity = 1;
                return;
            }

            if (markdownReader == null)
            {
                markdownReader = new FlowDocumentScrollViewer
                {
                    Focusable = false, IsSelectionEnabled = false, IsToolBarVisible = false,
                    Cursor = System.Windows.Input.Cursors.Arrow,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                };
                markdownReader.SetBinding(FlowDocumentScrollViewer.VerticalScrollBarVisibilityProperty,
                    new Binding(nameof(editor.VerticalScrollBarVisibility)) { Source = editor });
                markdownHost.Child = markdownReader;
            }

            if (renderedSource != editor.Text || renderedFontSize != editor.FontSize)
            {
                renderedSource = editor.Text;
                renderedFontSize = editor.FontSize;
                try
                {
                    markdownReader.Document = NoteMarkdown.Render(editor, (codeFill, codeInk, markdownRule));
                    renderSucceeded = true;
                }
                catch (Exception ex)
                {
                    markdownReader.Document = null;
                    renderSucceeded = false;
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Notes, $"Rendering note Markdown: {ex.Message}");
                }
            }
            markdownReader.Visibility = renderSucceeded ? Visibility.Visible : Visibility.Collapsed;
            sourceHost.Opacity = renderSucceeded ? 0 : 1;
        }

        private ScrollViewer? ReadingScrollViewer => IsMarkdownReading && markdownReader != null
            ? markdownReader.Template?.FindName("PART_ContentHost", markdownReader) as ScrollViewer : null;

        internal bool IsReadingScrollbar()
        {
            var scroll = ReadingScrollViewer;
            return scroll?.Template?.FindName("PART_VerticalScrollBar", scroll) is System.Windows.Controls.Primitives.ScrollBar { IsMouseOver: true };
        }

        internal bool ScrollMarkdown(int delta)
        {
            var scroll = ReadingScrollViewer;
            if (scroll == null) return false;
            int lines = SystemParameters.WheelScrollLines;
            if (lines != 0)
            {
                double distance = lines < 0 ? scroll.ViewportHeight : lines * editor.FontSize * 1.25;
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - delta / 120.0 * distance);
            }
            return true;
        }

        private void TransitionTo(double next, bool animate)
        {
            if (target == next && animate) return;

            double current = (double)editor.GetValue(ReadingAmountProperty);
            target = next;
            RefreshMarkdown();
            editor.BeginAnimation(ReadingAmountProperty, null);
            editor.SetValue(ReadingAmountProperty, next);
            if (!animate || !SystemParameters.ClientAreaAnimation || Math.Abs(current - next) < 0.001) return;

            editor.BeginAnimation(ReadingAmountProperty, new DoubleAnimation(current, next, FadeDuration)
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            });
        }

        public void Draw(double amount)
        {
            double opacity = 1 - (1 - readingOpacity) * amount;
            double selectionOpacity = EditingSelectionOpacity +
                (ReadingSelectionOpacity - EditingSelectionOpacity) * amount;
            if (!HasContrast(ink, opacity, selectionOpacity))
            {
                double lower = opacity;
                double upper = 1;
                for (int step = 0; step < 8; step++)
                {
                    double middle = (lower + upper) / 2;
                    if (HasContrast(ink, middle, selectionOpacity))
                        upper = middle;
                    else
                        lower = middle;
                }
                opacity = upper;
            }
            // The test control can reduce the reading veil while the editor keeps its full paper surface.
            opacity -= amount * (1 - readingShade) * Math.Max(0, opacity - (1 - amount));

            Color requestedText = Blend(ink, preferred, amount);
            Color text = requestedText;
            if (!HasContrast(text, opacity, selectionOpacity))
            {
                double lower = 0;
                double upper = 1;
                for (int step = 0; step < 8; step++)
                {
                    double middle = (lower + upper) / 2;
                    if (HasContrast(Blend(requestedText, ink, middle), opacity, selectionOpacity))
                        upper = middle;
                    else
                        lower = middle;
                }
                text = Blend(requestedText, ink, upper);
            }

            // Spread the tint needed for contrast across the note body as the inset editor fades.
            // Compositing both layers still gives the opacity used for the contrast calculation.
            double bodyOpacity = hasReadingSurface ? amount * opacity : 0;
            readingFill.Color = editingSurface;
            readingFill.Opacity = bodyOpacity;
            fill.Color = editingSurface;
            fill.Opacity = bodyOpacity == 1 ? 0 : (opacity - bodyOpacity) / (1 - bodyOpacity);
            inkBrush.Color = text;
            markdownRule.Color = Blend(editingSurface, text, 0.55);
            editor.SelectionOpacity = selectionOpacity;
            outline.Color = Blend(editingSurface, ink, editor.IsFocused ? 0.48 : 0.22);
            outline.Opacity = 1 - amount;
        }

        private bool HasContrast(Color text, double opacity, double selectionOpacity)
        {
            Color dark = Blend(darkBackdrop, editingSurface, opacity);
            Color light = Blend(lightBackdrop, editingSurface, opacity);
            Color selectedText = Blend(text, selection.Color, selectionOpacity);
            Color selectedDark = Blend(dark, selection.Color, selectionOpacity);
            Color selectedLight = Blend(light, selection.Color, selectionOpacity);
            return HasContrastAgainstRange(text, dark, light) &&
                HasContrastAgainstRange(selectedText, selectedDark, selectedLight) &&
                // WPF can also paint the selection underneath the selected glyphs.
                HasContrastAgainstRange(ink, selectedDark, selectedLight);
        }

        private static bool HasContrastAgainstRange(Color text, Color dark, Color light)
        {
            double luminance = GetRelativeLuminance(text);
            if (luminance >= GetRelativeLuminance(dark) && luminance <= GetRelativeLuminance(light))
                return false;
            return CalculateContrastRatio(text, dark) >= MinimumTextContrast &&
                CalculateContrastRatio(text, light) >= MinimumTextContrast;
        }
    }
}
