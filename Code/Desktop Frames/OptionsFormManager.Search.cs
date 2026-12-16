using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

public static partial class OptionsFormManager
{
    private static readonly object OptionsHeading = new();
    private static readonly Regex SearchWords = new(@"[\s\p{P}\p{S}]+");
    private static readonly Dictionary<string, string> SearchAliases = new(StringComparer.Ordinal)
    {
        ["StartWithWindows"] = "startup login sign in boot autostart",
        ["ScreenEdgeGap"] = "screen monitor padding edge margin",
        ["FrameSnapGap"] = "frame snap gap spacing distance between fences",
        ["EnableSnapNearFrames"] = "magnet magnetic align dock",
        ["FrameSurfaceComboBox"] = "glass frost blur translucent crystal theme skin",
        ["GlassCreatorButton"] = "custom glass blur frosted theme preset editor",
        ["EnableChameleon"] = "wallpaper adaptive color theme",
        ["DefaultPortalViewComboBox"] = "folder portal list details icons",
        ["IconHoverEffectComboBox"] = "mouse over highlight animation",
        ["LaunchEffectComboBox"] = "shortcut click animation",
        ["TrayFrameVisibilityEffect"] = "show hide tray animation effect",
        ["IdleFrameVisibilityEffect"] = "show hide inactivity animation effect",
        ["AnimateFramesOnStartup"] = "startup launch open animation",
        ["IdleFrameHeadersComboBox"] = "title heart shield inactive hide dim",
        ["AutoRollTimeSlider"] = "rollup roll up collapse expand inactivity",
        ["EnableAutoOrganize"] = "desktop organizer sort rules tidy",
        ["EnableLocalCli"] = "command line terminal ai integration",
        ["CollectUsageStats"] = "telemetry privacy analytics activity tracking use frequency",
        ["AllowCliUsageStats"] = "command line ai privacy analytics permission",
        ["EnableAutoBackup"] = "daily automatic schedule copies restore",
        ["EnableLogging"] = "debug troubleshooting diagnostics log file"
    };

    private sealed record SearchEntry(int Page, string Title, string Path, string Keywords,
        FrameworkElement Target, FrameworkElement Highlight);

    private static void AddSettingsSearch(Grid header, StackPanel categories, Window window)
    {
        var tabs = categories.Children.OfType<Button>().ToArray();
        var label = Strings.Get("OptionsSearch");
        var input = new TextBox
        {
            Name = "OptionsSearchBox", MaxLength = 100, FontSize = 13, Height = 26,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 0, 7, 0)
        };
        AutomationProperties.SetName(input, label);
        input.ToolTip = Strings.Get("OptionsSearchHint");
        var placeholder = new TextBlock
        {
            Text = label, FontSize = 13, Foreground = Brushes.DimGray, IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0)
        };
        var search = new Grid
        {
            Width = 252, Margin = new Thickness(0, 0, 12, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        search.Children.Add(input);
        search.Children.Add(placeholder);
        // The title bar also drags the window. Keep clicks on search inside the editor.
        search.MouseLeftButtonDown += (_, e) => e.Handled = true;
        header.Children.Add(search);

        var results = new ListBox
        {
            Name = "OptionsSearchResults", MaxHeight = 310, BorderThickness = new Thickness(0),
            Background = Brushes.White
        };
        AutomationProperties.SetName(results, Strings.Get("OptionsSearchResults"));
        ScrollViewer.SetHorizontalScrollBarVisibility(results, ScrollBarVisibility.Disabled);
        var empty = new TextBlock
        {
            Text = Strings.Get("OptionsSearchEmpty"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10)
        };
        AutomationProperties.SetLiveSetting(empty, AutomationLiveSetting.Polite);
        var panel = new Grid();
        panel.Children.Add(results);
        panel.Children.Add(empty);
        var popup = new Popup
        {
            Placement = PlacementMode.Bottom, PlacementTarget = input, HorizontalOffset = -145,
            VerticalOffset = 4, AllowsTransparency = true,
            Child = new Border
            {
                Width = 397, Background = Brushes.White, BorderBrush = Brushes.Silver,
                BorderThickness = new Thickness(1), Child = panel
            }
        };
        search.Children.Add(popup);

        AdornerLayer? highlightLayer = null;
        OptionsSearchHighlight? highlight = null;
        var highlightTimer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        void ClearHighlight()
        {
            highlightTimer.Stop();
            if (highlight != null) highlightLayer?.Remove(highlight);
            highlight = null;
            highlightLayer = null;
        }
        highlightTimer.Tick += (_, _) => ClearHighlight();

        void Refresh()
        {
            placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var words = SearchWords.Split(input.Text.Trim()).Where(word => word.Length > 0).ToArray();
            results.Items.Clear();
            popup.IsOpen = words.Length > 0;
            if (!popup.IsOpen) return;

            var matches = SettingsSearchEntries(tabs)
                .Select(entry => (Entry: entry, Rank: SearchRank(entry, words)))
                .Where(result => result.Rank > 0)
                .OrderByDescending(result => result.Rank)
                .Take(30);
            foreach (var (entry, _) in matches)
            {
                var item = new StackPanel { Margin = new Thickness(6, 4, 6, 4) };
                item.Children.Add(new TextBlock { Text = entry.Title, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
                item.Children.Add(new TextBlock { Text = entry.Path, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brushes.DimGray });
                var option = new ListBoxItem { Content = item, Tag = entry, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(option, $"{entry.Title} · {entry.Path}");
                results.Items.Add(option);
            }
            results.Visibility = results.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility = results.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            results.SelectedIndex = results.Items.Count == 0 ? -1 : 0;
        }

        void Navigate(ListBoxItem? selection)
        {
            if (selection?.Tag is not SearchEntry entry) return;
            popup.IsOpen = false;
            input.Clear();
            ClearHighlight();
            SelectTab(entry.Page, tabs[entry.Page]);
            window.UpdateLayout();
            entry.Highlight.BringIntoView();
            if (entry.Target.Focusable && entry.Target.IsEnabled)
                entry.Target.Focus();
            else
                tabs[entry.Page].Focus();
            if (AdornerLayer.GetAdornerLayer(entry.Highlight) is not { } layer) return;
            highlightLayer = layer;
            highlight = new OptionsSearchHighlight(entry.Highlight, (Color)tabs[entry.Page].Tag);
            layer.Add(highlight);
            highlightTimer.Start();
        }

        input.TextChanged += (_, _) => Refresh();
        input.GotKeyboardFocus += (_, _) => { if (!popup.IsOpen && input.Text.Length > 0) Refresh(); };
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Navigate(results.SelectedItem as ListBoxItem);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                input.Clear();
                popup.IsOpen = false;
                tabs[_tabControl.SelectedIndex].Focus();
            }
            else if (e.Key is Key.Up or Key.Down && results.Items.Count != 0)
            {
                e.Handled = true;
                if (!popup.IsOpen) Refresh();
                if (results.Items.Count == 0) return;
                results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, results.Items.Count - 1);
                results.ScrollIntoView(results.SelectedItem);
            }
            else if (e.Key == Key.Tab)
                popup.IsOpen = false;
        };
        results.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(results, source) is ListBoxItem item)
            {
                e.Handled = true;
                Navigate(item);
            }
        };
        results.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Navigate(results.SelectedItem as ListBoxItem);
            else { input.Clear(); popup.IsOpen = false; input.Focus(); }
        };
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            input.Focus();
            input.SelectAll();
            if (!popup.IsOpen && input.Text.Length > 0) Refresh();
        };
        window.PreviewMouseDown += (_, _) =>
        {
            if (!search.IsMouseOver && !panel.IsMouseOver) popup.IsOpen = false;
        };
        window.Deactivated += (_, _) => popup.IsOpen = false;
        window.Closed += (_, _) => { popup.IsOpen = false; ClearHighlight(); };
    }

    private static IEnumerable<SearchEntry> SettingsSearchEntries(Button[] tabs)
    {
        for (int page = 0; page < tabs.Length; page++)
        {
            string title = Caption(tabs[page].Content);
            var viewer = (ScrollViewer)((TabItem)_tabControl.Items[page]).Content;
            var body = (StackPanel)viewer.Content;
            var firstRow = body.Children.OfType<FrameworkElement>().FirstOrDefault() ?? body;
            yield return new SearchEntry(page, title, Strings.OptionsTitle, "", tabs[page], firstRow);
            string path = title;
            foreach (var element in body.Children.OfType<FrameworkElement>())
            {
                if (element.Visibility != Visibility.Visible) continue;
                if (element is TextBlock header && ReferenceEquals(header.Tag, OptionsHeading))
                {
                    path = $"{title} → {header.Text}";
                    if (!string.Equals(title, header.Text, StringComparison.OrdinalIgnoreCase))
                        yield return new SearchEntry(page, header.Text, title, "", header, header);
                    continue;
                }
                foreach (var entry in SearchControls(element, page, path))
                    yield return entry;
            }
        }
    }

    private static IEnumerable<SearchEntry> SearchControls(FrameworkElement element, int page, string path,
        string rowTitle = "", FrameworkElement? row = null)
    {
        if (element.Visibility != Visibility.Visible || element.Name == "EnableNoteWatermark") yield break;
        if (element is Control control && control is ButtonBase or ComboBox or Slider)
        {
            string label = AutomationProperties.GetName(control);
            if (label.Length == 0)
                label = control is RadioButton or ComboBox or Slider ? rowTitle
                    : control is ContentControl content ? Caption(content.Content) : "";
            if (label.Length == 0) yield break;
            var anchor = control is RadioButton or ComboBox or Slider ? row ?? control : control;
            yield return new SearchEntry(page, label, path, SearchAliases.GetValueOrDefault(control.Name, ""), control, anchor);
            yield break;
        }
        if (element is not Panel panel) yield break;

        string panelLabel = panel.Children.OfType<Label>().Select(label => Caption(label.Content)).FirstOrDefault()
            ?? panel.Children.OfType<TextBlock>().Select(block => block.Text.Trim()).FirstOrDefault() ?? "";
        var hotkey = panel is Grid ? panel.Children.OfType<StackPanel>()
            .SelectMany(stack => stack.Children.OfType<CheckBox>())
            .FirstOrDefault(box => box.Name.EndsWith("Ctrl", StringComparison.Ordinal)) : null;
        if (hotkey != null && panelLabel.Length > 0)
        {
            yield return new SearchEntry(page, panelLabel, path, "shortcut key modifier", hotkey, panel);
            yield break;
        }
        if (panel.Tag is "MenuIconGroup" or "LockIconGroup" && rowTitle.Length > 0)
        {
            var buttons = panel.Children.OfType<RadioButton>();
            var target = buttons.FirstOrDefault(button => button.IsChecked == true) ?? buttons.FirstOrDefault();
            string alias = (string)panel.Tag == "MenuIconGroup" ? "heart menu symbol" : "shield lock symbol";
            if (target != null) yield return new SearchEntry(page, rowTitle, path, alias, target, panel);
            yield break;
        }
        foreach (var child in panel.Children.OfType<FrameworkElement>())
        {
            foreach (var entry in SearchControls(child, page, path, panelLabel.Length == 0 ? rowTitle : panelLabel,
                         panelLabel.Length == 0 ? row : panel))
                yield return entry;
        }
    }

    private static string Caption(object? content) => content switch
    {
        string text => text.Trim(),
        TextBlock block => block.Text.Trim(),
        _ => ""
    };

    private static int SearchRank(SearchEntry entry, string[] words)
    {
        CompareInfo compare = (Strings.OverrideCulture ?? CultureInfo.CurrentUICulture).CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace |
                                       CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;
        int rank = 0;
        foreach (string word in words)
        {
            if (compare.IndexOf(entry.Title, word, options) >= 0) rank += 8;
            else if (compare.IndexOf(entry.Keywords, word, options) >= 0) rank += 4;
            else if (compare.IndexOf(entry.Path, word, options) >= 0) rank += 1;
            else return 0;
        }
        if (compare.Compare(entry.Title, string.Join(" ", words), options) == 0) rank += 20;
        return rank;
    }

    private sealed class OptionsSearchHighlight : Adorner
    {
        private readonly Pen outline;

        internal OptionsSearchHighlight(FrameworkElement target, Color accent) : base(target)
        {
            IsHitTestVisible = false;
            outline = new Pen(new SolidColorBrush(accent), 2);
            outline.Freeze();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            var anchor = (FrameworkElement)AdornedElement;
            var bounds = new Rect(0, 0, Math.Min(anchor.ActualWidth, ContentRight(anchor, anchor)), anchor.ActualHeight);
            bounds.Inflate(2, 2);
            drawing.DrawRoundedRectangle(null, outline, bounds, 3, 3);
        }

        private static double ContentRight(FrameworkElement element, FrameworkElement anchor)
        {
            if (!element.IsVisible) return 0;
            if (element is Panel panel)
                return panel.Children.OfType<FrameworkElement>().Select(child => ContentRight(child, anchor))
                    .DefaultIfEmpty(0).Max();

            double width = element.ActualWidth;
            // Text and inline choices can stretch across a row while drawing only at the left.
            // Buttons and fields can draw across their full arranged width, including spanned columns.
            if (element is TextBlock or Label or CheckBox or RadioButton)
                width = Math.Clamp(element.DesiredSize.Width - element.Margin.Left - element.Margin.Right, 0, width);

            var right = new Point(width, 0);
            return ReferenceEquals(element, anchor) ? right.X : element.TransformToAncestor(anchor).Transform(right).X;
        }
    }
}
