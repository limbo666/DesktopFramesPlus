using System;
using System.Windows.Media;

namespace Desktop_Frames;

internal sealed record GlassParameters(
    int Blur, int Wallpaper, int Dim, int BodyTint, int ColorInfluence,
    int Rim, int Reflection, int HeaderShade, int NoteShade, int Grain = 0,
    int CornerRadius = 12, bool HideBorder = true, int Shadow = 0, int EdgeGlow = 0)
{
    internal static GlassParameters Frosted { get; } = new(88, 98, 40, 35, 38, 84, 76, 17, 100,
        Shadow: 42, EdgeGlow: 25);
    internal static GlassParameters Crystal { get; } = new(22, 50, 6, 66, 60, 87, 100, 30, 52,
        CornerRadius: 9, Shadow: 60, EdgeGlow: 31);

    internal static GlassParameters Defaults(FrameSurfaceStyle style) =>
        style == FrameSurfaceStyle.Crystal ? Crystal : Frosted;
}

internal static class GlassTuning
{
    internal const string CrystalTint = "White";
    internal const int CrystalTintLevel = 85;
    private static readonly Color crystalTint = ParseTint(CrystalTint);
    private static SavedGlassPreset? configured;
    private static Color? configuredTint;
    private static FrameSurfaceStyle? preview;
    private static Color? previewTint;
    private static int? previewTintLevel;
    private static GlassEngine previewEngine;
    private static FrameSurfaceStyle ConfiguredStyle => configured?.Style ??
        (SettingsManager.FrameSurface == FrameSurfaceStyle.Classic ? FrameSurfaceStyle.Classic : FrameSurfaceStyle.Crystal);
    internal static FrameSurfaceStyle Style => preview ?? ConfiguredStyle;
    internal static bool IsPreviewing => preview.HasValue;
    internal static GlassEngine Engine => preview.HasValue ? previewEngine : configured?.Engine ?? GlassEngine.Wpf;
    internal static GlassParameters Frosted { get; private set; } = GlassParameters.Frosted;
    internal static GlassParameters Crystal { get; private set; } = GlassParameters.Crystal;
    internal static GlassParameters For(FrameSurfaceStyle style) => preview.HasValue
        ? style == FrameSurfaceStyle.Crystal ? Crystal : Frosted
        : configured?.Values ?? GlassParameters.Defaults(style);

    internal static Color ResolveTint(Color frameTint) => preview.HasValue
        ? previewTint ?? frameTint
        : configuredTint ?? (ConfiguredStyle == FrameSurfaceStyle.Crystal ? crystalTint : frameTint);

    internal static int TintLevel => preview.HasValue
        ? previewTintLevel ?? SettingsManager.TintValue
        : configured?.TintLevel ?? (ConfiguredStyle == FrameSurfaceStyle.Crystal ? CrystalTintLevel : SettingsManager.TintValue);

    internal static void ReloadConfiguredPreset()
    {
        configured = GlassPresetStore.Find(SettingsManager.FrameSurfacePreset);
        configuredTint = configured == null ? null : ParseTint(configured.Tint);
    }

    internal static void ShowConfiguredAppearance()
    {
        GlassCreatorWindow.StopPendingPreview();
        GlassTuningWindow.StopPendingPreview();
        ReloadConfiguredPreset();
        End();
    }

    internal static Color ParseTint(string tint)
    {
        return IsHexTint(tint) ? (Color)ColorConverter.ConvertFromString(tint) : Utility.GetColorFromName(tint);
    }

    internal static bool IsHexTint(string tint) => tint.Length == 7 && tint[0] == '#' &&
        uint.TryParse(tint.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture, out _);

    internal static void Preview(FrameSurfaceStyle style, GlassParameters frosted, GlassParameters crystal,
        string? tint, GlassEngine engine, int? tintLevel)
    {
        preview = style;
        previewEngine = engine;
        previewTint = style == FrameSurfaceStyle.Classic || tint == null ? null : ParseTint(tint);
        previewTintLevel = style == FrameSurfaceStyle.Classic ? null : tintLevel;
        Frosted = frosted;
        Crystal = crystal;
        Utility.UpdateFrameVisuals();
    }

    internal static void End()
    {
        preview = null;
        previewEngine = GlassEngine.Wpf;
        previewTint = null;
        previewTintLevel = null;
        Frosted = GlassParameters.Frosted;
        Crystal = GlassParameters.Crystal;
        Utility.UpdateFrameVisuals();
        FrameSurfaceAppearance.NotifyEngineChanged();
    }
}
