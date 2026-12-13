using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames;

internal sealed class FrameContextMenu : ContextMenu
{
    private static readonly HashSet<FrameContextMenu> OpenMenus = new();
    private static readonly Style MenuStyle = (Style)((ResourceDictionary)Application.LoadComponent(
        new Uri("/Desktop Frames;component/FrameContextMenu.xaml", UriKind.Relative)))["FrameContextMenuStyle"];

    private readonly object? originalFrame;
    private string? frameId;
    private (Color Color, FrameSurfaceStyle Style, FrameSurfaceAppearance.Palette? Palette,
        int Radius, int Rim, int Glow)? activeTheme;

    internal FrameContextMenu(object? frame = null)
    {
        originalFrame = frame;
        frameId = Framemanager.ReadFrameSetting(frame, "Id");
        Style = MenuStyle;
        ApplyTheme(Utility.GetFrameThemeColor(Framemanager.ReadFrameSetting(frame, "CustomColor")));
    }

    protected override void OnOpened(RoutedEventArgs e)
    {
        if (frameId == null && PlacementTarget is { } target)
            frameId = (Window.GetWindow(target) as NonActivatingWindow)?.Tag?.ToString();
        object? frame = (object?)FrameDataManager.FindFrameById(frameId) ?? originalFrame;
        ApplyTheme(Utility.GetFrameThemeColor(Framemanager.ReadFrameSetting(frame, "CustomColor")));
        OpenMenus.Add(this);
        base.OnOpened(e);
    }

    protected override void OnClosed(RoutedEventArgs e)
    {
        OpenMenus.Remove(this);
        base.OnClosed(e);
    }

    internal static void RefreshOpen(string? id, Color color)
    {
        if (id == null) return;
        foreach (var menu in OpenMenus)
            if (menu.frameId == id)
                menu.ApplyTheme(color);
    }

    private void ApplyTheme(Color color)
    {
        color = color.A == 0 ? Colors.Gray : Color.FromRgb(color.R, color.G, color.B);
        var style = GlassTuning.Style;
        var glass = style == FrameSurfaceStyle.Classic ? null : GlassTuning.For(style);
        FrameSurfaceAppearance.Palette? palette = glass == null ? null : FrameSurfaceAppearance.GlassPalette(color);
        int radius = Math.Min(glass?.CornerRadius ?? 0, 14);
        var theme = (color, style, palette, radius, glass?.Rim ?? 0, glass?.EdgeGlow ?? 0);
        if (activeTheme == theme) return;
        activeTheme = theme;

        bool dark = glass != null || Utility.IsDarkThemeColor(color);
        byte tone = dark ? (byte)255 : (byte)0;
        var resources = new ResourceDictionary
        {
            ["FrameMenu.Surface"] = Brush(color),
            ["FrameMenu.Rail"] = Brush(Color.FromRgb(21, 21, 21)),
            ["FrameMenu.Text"] = dark ? Brushes.White : Brushes.Black,
            ["FrameMenu.MutedText"] = Brush(Color.FromArgb(155, tone, tone, tone)),
            ["FrameMenu.Highlight"] = Brush(Color.FromArgb(dark ? (byte)65 : (byte)35, tone, tone, tone)),
            ["FrameMenu.Outline"] = Brush(Color.FromArgb(100, tone, tone, tone)),
            ["FrameMenu.Separator"] = Brush(Color.FromArgb(68, tone, tone, tone)),
            ["FrameMenu.Corners"] = new CornerRadius(0),
            ["FrameMenu.ItemCorners"] = new CornerRadius(0),
            ["FrameMenu.RailCorners"] = new CornerRadius(0),
            ["FrameMenu.Padding"] = new Thickness(1)
        };

        if (glass != null && palette is { } material)
        {
            // Dense glass keeps small menu text legible over both light and dark windows.
            Color baseShade = Color.FromRgb(12, 19, 30);
            double colorWeight = Math.Clamp(0.70 - material.Dim * 0.18, 0, 1);
            Color top = FrameSurfaceAppearance.Blend(baseShade, material.Top, colorWeight);
            top = FrameSurfaceAppearance.Blend(top, Colors.White, material.Reflection * 0.035);
            Color bottom = FrameSurfaceAppearance.Blend(baseShade, material.Bottom, colorWeight * 0.88);
            top.A = bottom.A = (byte)Math.Round(240 + material.Opacity * 11);

            var surface = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
            surface.Freeze();
            resources["FrameMenu.Surface"] = surface;
            resources["FrameMenu.Rail"] = Brush(FrameSurfaceAppearance.Blend(baseShade, material.Bottom, 0.22));
            resources["FrameMenu.Outline"] = Brush(Color.FromArgb(
                (byte)(56 + glass.Rim * 0.75 + glass.EdgeGlow * 0.35), 195, 228, 252));
            resources["FrameMenu.Highlight"] = Brush(Color.FromArgb(38, 214, 235, 255));
            resources["FrameMenu.MutedText"] = Brush(Color.FromArgb(190, 255, 255, 255));
            resources["FrameMenu.Corners"] = new CornerRadius(radius);
            resources["FrameMenu.ItemCorners"] = new CornerRadius(Math.Min(radius, 4));
            resources["FrameMenu.Padding"] = new Thickness(1 + radius / 3);
            double railRadius = Math.Max(0, radius - 1 - radius / 3);
            resources["FrameMenu.RailCorners"] = new CornerRadius(railRadius, 0, 0, railRadius);
        }

        Resources = resources;
    }

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
