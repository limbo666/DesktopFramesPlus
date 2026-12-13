using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Desktop_Frames;

internal sealed class TabHeaderStrip : Grid
{
    private const string SelectedFill = "TabHeader.SelectedFill";
    private const string IdleFill = "TabHeader.IdleFill";
    private const string AddFill = "TabHeader.AddFill";
    private const string HoverFill = "TabHeader.HoverFill";
    private const string Text = "TabHeader.Text";
    private const string IdleText = "TabHeader.IdleText";
    private const string HoverText = "TabHeader.HoverText";
    private const string Outline = "TabHeader.Outline";
    private const string IdleOutline = "TabHeader.IdleOutline";
    private const string SelectedShadow = "TabHeader.SelectedShadow";
    internal const string ArrowBrush = "TabHeader.ArrowBrush";

    private static readonly DependencyProperty IsActiveTabProperty = DependencyProperty.RegisterAttached(
        "IsActiveTab", typeof(bool), typeof(TabHeaderStrip), new PropertyMetadata(false));

    private static readonly ControlTemplate HeaderTemplate = CreateTemplate();
    private static readonly Style TabStyle = CreateStyle(IdleFill, canSelect: true);
    internal static readonly Style AddStyle = CreateStyle(AddFill, canSelect: false);
    private (Color Color, FrameSurfaceAppearance.Palette? Glass)? appearance;

    internal void ApplyTheme(Color color)
    {
        color = color.A == 0 ? Colors.Gray : Color.FromRgb(color.R, color.G, color.B);
        FrameSurfaceAppearance.Palette? glass = GlassTuning.Style == FrameSurfaceStyle.Classic
            ? null : FrameSurfaceAppearance.GlassPalette(color);
        var theme = (glass.HasValue ? Colors.Transparent : color, glass);
        if (appearance == theme) return;
        appearance = theme;

        Color track, selected, idle, hover, outline, idleOutline;
        if (glass is { } palette)
        {
            double density = 0.30 + palette.Dim * 0.28 + palette.Opacity * 0.08;
            track = FrameSurfaceAppearance.Blend(palette.Bottom, Color.FromRgb(11, 19, 30), density);
            idle = FrameSurfaceAppearance.Blend(track, palette.Top, 0.26);
            hover = FrameSurfaceAppearance.Blend(idle, Color.FromRgb(193, 223, 247), 0.18);
            selected = FrameSurfaceAppearance.Blend(palette.Top, Color.FromRgb(224, 240, 253), 0.76);
            outline = FrameSurfaceAppearance.Blend(selected, Colors.White, 0.45);
            idleOutline = FrameSurfaceAppearance.Blend(idle, outline, 0.25);
        }
        else
        {
            bool dark = Utility.IsDarkThemeColor(color);
            track = FrameSurfaceAppearance.Blend(color, Colors.Black, 0.13);
            selected = color;
            idle = FrameSurfaceAppearance.Blend(color, Colors.Black, dark ? 0.22 : 0.12);
            hover = FrameSurfaceAppearance.Blend(idle, dark ? Colors.White : Colors.Black, dark ? 0.16 : 0.12);
            outline = Color.FromArgb(dark ? (byte)120 : (byte)80, dark ? (byte)255 : (byte)0,
                dark ? (byte)255 : (byte)0, dark ? (byte)255 : (byte)0);
            idleOutline = FrameSurfaceAppearance.Blend(idle, dark ? Colors.White : Colors.Black, 0.18);
        }

        Background = Brush(track);
        Resources = new ResourceDictionary
        {
            [SelectedFill] = Brush(selected),
            [IdleFill] = Brush(idle),
            [AddFill] = Brush(idle),
            [HoverFill] = Brush(hover),
            [Text] = Ink(selected),
            [IdleText] = Ink(idle),
            [HoverText] = Ink(hover),
            [Outline] = Brush(outline),
            [IdleOutline] = Brush(idleOutline),
            [ArrowBrush] = Ink(track),
            [SelectedShadow] = glass == null && Utility.IsDarkThemeColor(selected) ? new DropShadowEffect
                { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Color = Colors.Black, Opacity = 0.5 } : null
        };
    }

    private static Brush Ink(Color background) => Utility.IsDarkThemeColor(background) ? Brushes.White : Brushes.Black;

    internal static void InitializeTab(Button button, bool active)
    {
        button.Style = TabStyle;
        SetActive(button, active);
    }

    internal static void SetActive(Button button, bool active) => button.SetValue(IsActiveTabProperty, active);

    private static Style CreateStyle(string idleFill, bool canSelect)
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.TemplateProperty, HeaderTemplate));
        style.Setters.Add(new Setter(Control.OverridesDefaultStyleProperty, true));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
        style.Setters.Add(UseResource(Control.BackgroundProperty, idleFill));
        style.Setters.Add(UseResource(Control.ForegroundProperty, IdleText));
        style.Setters.Add(UseResource(Control.BorderBrushProperty, IdleOutline));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));

        var hover = new MultiTrigger();
        hover.Conditions.Add(new Condition(IsMouseOverProperty, true));
        hover.Conditions.Add(new Condition(IsEnabledProperty, true));
        hover.Conditions.Add(new Condition(IsActiveTabProperty, false));
        hover.Setters.Add(UseResource(Control.BackgroundProperty, HoverFill));
        hover.Setters.Add(UseResource(Control.ForegroundProperty, HoverText));
        hover.Setters.Add(UseResource(Control.BorderBrushProperty, Outline));
        style.Triggers.Add(hover);

        if (canSelect)
        {
            var selected = new Trigger { Property = IsActiveTabProperty, Value = true };
            selected.Setters.Add(UseResource(Control.BackgroundProperty, SelectedFill));
            selected.Setters.Add(UseResource(Control.ForegroundProperty, Text));
            selected.Setters.Add(UseResource(Control.BorderBrushProperty, Outline));
            selected.Setters.Add(UseResource(EffectProperty, SelectedShadow));
            selected.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1, 1, 1, 0)));
            selected.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(selected);
        }

        return style;
    }

    private static Setter UseResource(DependencyProperty property, string key) =>
        new(property, new DynamicResourceExtension(key));

    private static ControlTemplate CreateTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Border");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4, 4, 0, 0));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
