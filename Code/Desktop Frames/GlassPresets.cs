using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames;

internal sealed record GlassPreset(string Id, FrameSurfaceStyle Style, GlassParameters Values, string? Tint = null);

internal static class GlassPresets
{
    private const FrameSurfaceStyle C = FrameSurfaceStyle.Crystal;
    private const FrameSurfaceStyle F = FrameSurfaceStyle.Frosted;

    internal static IReadOnlyList<GlassPreset> All { get; } = Array.AsReadOnly<GlassPreset>(
    [
        // The first five preserve the settings reported from the previous test build.
        new("Crystal1", C, new(37, 70, 6, 61, 56, 87, 100, 30, 11), "White"),
        new("Crystal2", C, new(25, 45, 22, 22, 69, 44, 100, 31, 58), "White"),
        new("Smoked", F, new(95, 68, 64, 8, 79, 92, 98, 63, 4), "White"),
        new("Frosted1", F, new(12, 73, 33, 48, 65, 96, 100, 29, 32), "White"),
        new("Frosted2", F, new(100, 80, 14, 33, 69, 91, 60, 39, 51), "White"),
        new("ClearEdge95", C, new(8, 95, 12, 13, 18, 98, 100, 13, 78)),

        // Compare wall detail, readability, tint, and optical accents independently.
        new("ClearEdge", C, new(8, 82, 12, 13, 18, 98, 100, 13, 78)),
        new("BrightBackdrop", C, new(26, 78, 35, 18, 24, 81, 78, 21, 100)),
        new("SilverCrystal", C, new(21, 83, 27, 38, 67, 93, 85, 16, 74), "White"),
        new("BlueCrystal", C, new(30, 81, 17, 47, 86, 88, 98, 24, 68), "Teal"),
        new("DarkCrystal", C, new(22, 65, 57, 27, 51, 56, 86, 39, 58), "Black"),
        new("SoftFrost", F, new(58, 91, 19, 32, 29, 68, 58, 19, 81)),
        new("DenseFrost", F, new(100, 99, 38, 48, 34, 79, 54, 25, 100)),
        new("ThinAcrylic", F, new(73, 93, 25, 21, 42, 51, 46, 16, 89, 29)),
        new("DenseAcrylic", F, new(91, 96, 41, 46, 62, 45, 39, 24, 100, 48), "Bismark"),
        new("WarmGlass", F, new(47, 85, 29, 51, 92, 72, 50, 23, 80, 13), "Beige")
    ]);

    internal static IEnumerable<GlassPreset> ForComparison()
    {
        string[] shortlist = ["Crystal1", "Crystal2", "Smoked", "Frosted1", "Frosted2",
            "ClearEdge95", "DarkCrystal", "SoftFrost", "WarmGlass"];
        return All.OrderBy(preset =>
        {
            int position = Array.IndexOf(shortlist, preset.Id);
            return position < 0 ? shortlist.Length : position;
        });
    }
}
