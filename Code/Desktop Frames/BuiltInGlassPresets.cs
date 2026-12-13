using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames;

internal static class BuiltInGlassPresets
{
    private const int CornerRadius = 9;
    internal static IReadOnlyList<SavedGlassPreset> All { get; } = Array.AsReadOnly<SavedGlassPreset>(
    [
        new("Dark Smoked Glass", FrameSurfaceStyle.Frosted, GlassEngine.CompositionLive, "Gray", 85,
            new(Blur: 18, Wallpaper: 44, Dim: 54, BodyTint: 31, ColorInfluence: 46, Rim: 68,
                Reflection: 100, HeaderShade: 72, NoteShade: 54, CornerRadius: CornerRadius, Shadow: 62),
            "builtin/dark-smoked-glass"),
        new("Dark Crystal", FrameSurfaceStyle.Crystal, GlassEngine.CompositionHybrid, "White", 60,
            new(Blur: 0, Wallpaper: 80, Dim: 50, BodyTint: 20, ColorInfluence: 50, Rim: 87,
                Reflection: 43, HeaderShade: 19, NoteShade: 100, CornerRadius: CornerRadius, Shadow: 85, EdgeGlow: 64),
            "builtin/dark-crystal"),
        new("Hazy Window", FrameSurfaceStyle.Crystal, GlassEngine.CompositionWallpaper, "White", 100,
            new(Blur: 89, Wallpaper: 4, Dim: 10, BodyTint: 2, ColorInfluence: 100, Rim: 87,
                Reflection: 43, HeaderShade: 31, NoteShade: 100, CornerRadius: CornerRadius, Shadow: 100, EdgeGlow: 75),
            "builtin/hazy-window"),
        new("Dark Glass", FrameSurfaceStyle.Frosted, GlassEngine.CompositionWallpaper, "White", 40,
            new(Blur: 69, Wallpaper: 35, Dim: 90, BodyTint: 30, ColorInfluence: 91, Rim: 68,
                Reflection: 57, HeaderShade: 53, NoteShade: 100, CornerRadius: CornerRadius, Shadow: 100, EdgeGlow: 25),
            "builtin/dark-glass"),
        new("Through the Smoke", FrameSurfaceStyle.Crystal, GlassEngine.CompositionWallpaper, "White", 100,
            new(Blur: 46, Wallpaper: 80, Dim: 40, BodyTint: 2, ColorInfluence: 100, Rim: 87,
                Reflection: 57, HeaderShade: 68, NoteShade: 50, CornerRadius: CornerRadius, Shadow: 57, EdgeGlow: 50),
            "builtin/through-the-smoke"),
        new("Teal Vitraux", FrameSurfaceStyle.Frosted, GlassEngine.CompositionWallpaper, "Teal", 100,
            new(Blur: 32, Wallpaper: 55, Dim: 44, BodyTint: 48, ColorInfluence: 29, Rim: 79,
                Reflection: 54, HeaderShade: 8, NoteShade: 100, CornerRadius: CornerRadius),
            "builtin/teal-vitraux"),
        new("Thin Air", FrameSurfaceStyle.Frosted, GlassEngine.CompositionLive, "Gray", 12,
            new(Blur: 0, Wallpaper: 0, Dim: 10, BodyTint: 18, ColorInfluence: 100, Rim: 68,
                Reflection: 100, HeaderShade: 92, NoteShade: 100, CornerRadius: CornerRadius, Shadow: 35),
            "builtin/thin-air"),
        new("Use Ajax", FrameSurfaceStyle.Crystal, GlassEngine.CompositionHybrid, "Gray", 100,
            new(Blur: 48, Wallpaper: 24, Dim: 46, BodyTint: 16, ColorInfluence: 100, Rim: 87,
                Reflection: 43, HeaderShade: 31, NoteShade: 100, CornerRadius: CornerRadius, Shadow: 23, EdgeGlow: 75),
            "builtin/use-ajax")
    ]);

    internal static SavedGlassPreset? Find(string? key) =>
        All.FirstOrDefault(preset => string.Equals(preset.Key, key, StringComparison.OrdinalIgnoreCase));

    internal static bool HasName(string name) =>
        All.Any(preset => string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase));
}
