using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed class DrawFramePrompt : Window
{
    private const double Gap = 12;
    private readonly TextBox name;
    private readonly RadioButton note;

    internal string FrameName => name.Text.Trim();
    internal string FrameType => note.IsChecked == true ? "Note" : "Data";

    internal DrawFramePrompt(string defaultName, Point releasePoint)
    {
        Title = "Desktop Frames +";
        Width = 350;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        Color accent = Utility.GetColorFromName(SettingsManager.SelectedColor);
        if (accent.A == 0) accent = Colors.DimGray;
        var accentBrush = new SolidColorBrush(accent);
        var accentInk = Utility.IsDarkThemeColor(accent) ? Brushes.White : Brushes.Black;
        var borderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224));
        var panel = new StackPanel { Background = Brushes.White };
        var root = new Border { BorderBrush = borderBrush, BorderThickness = new Thickness(1), Child = panel };
        Content = root;
        var header = new Border { Background = accentBrush, Height = 50, Padding = new Thickness(16, 0, 0, 0) };
        header.Child = new TextBlock
        {
            Text = Title, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = accentInk,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        panel.Children.Add(header);

        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        panel.Children.Add(body);
        name = new TextBox { Text = defaultName, MinHeight = 28, Padding = new Thickness(6, 3, 6, 3) };
        body.Children.Add(new Label
        {
            Content = new TextBlock { Text = Strings.Get("DrawFrameName"), TextWrapping = TextWrapping.Wrap },
            Target = name, Padding = new Thickness(0, 0, 0, 6)
        });
        body.Children.Add(name);
        var types = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        types.Children.Add(new RadioButton
        {
            Content = Strings.Get("DrawFrameDataType"), IsChecked = true, Margin = new Thickness(0, 0, 16, 0)
        });
        note = new RadioButton { Content = Strings.Get("DrawFrameNoteType") };
        types.Children.Add(note);
        body.Children.Add(types);

        var footer = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)), BorderBrush = borderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 8, 16, 8)
        };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        footer.Child = actions;
        panel.Children.Add(footer);
        var cancel = new Button
        {
            Content = Strings.BtnCancel, IsCancel = true, MinWidth = 90, Height = 34, Background = Brushes.White,
            BorderBrush = borderBrush, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand
        };
        var ok = new Button
        {
            Content = Strings.Get("ButtonOk"), IsDefault = true, MinWidth = 90, Height = 34,
            Background = accentBrush, Foreground = accentInk, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
            IsEnabled = FrameName.Length != 0
        };
        name.TextChanged += (_, _) => ok.IsEnabled = FrameName.Length != 0;
        ok.Click += (_, _) => { if (FrameName.Length != 0) DialogResult = true; };
        actions.Children.Add(cancel);
        actions.Children.Add(ok);
        Loaded += (_, _) => { name.Focus(); name.SelectAll(); };

        var monitor = System.Windows.Forms.Screen.FromPoint(
            new System.Drawing.Point((int)releasePoint.X, (int)releasePoint.Y)).WorkingArea;
        double scale = Framemanager.GetDesktopDpiScale();
        Rect work = new(monitor.X / scale, monitor.Y / scale, monitor.Width / scale, monitor.Height / scale);
        root.Measure(new Size(Width, double.PositiveInfinity));
        Point location = GetLocation(new Point(releasePoint.X / scale, releasePoint.Y / scale), work, root.DesiredSize);
        Left = location.X;
        Top = location.Y;
    }

    internal static Point GetLocation(Point release, Rect work, Size dialog) => new(
        Place(release.X, work.Left, work.Right, dialog.Width),
        Place(release.Y, work.Top, work.Bottom, dialog.Height));

    private static double Place(double cursor, double min, double max, double length)
    {
        double next = cursor + Gap;
        if (next + length > max) next = cursor - Gap - length;
        return Math.Clamp(next, min, Math.Max(min, max - length));
    }
}
