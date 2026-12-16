using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace Desktop_Frames;

internal sealed record ShortcutBuiltInIcon(string Id, bool IsOn)
{
    private const string CacheFolder = "DesktopFramesBuiltInIcons";
    private const string RevisedToggleName = "toggle-v2";
    private static readonly int[] IconSizes = [16, 24, 32, 48, 64, 96, 192];
    internal string Label => BuiltInActionIcons.Choices[Id].Label;

    internal static ShortcutBuiltInIcon? FromLocation(string? location)
    {
        if (string.IsNullOrEmpty(location)) return null;
        var (path, index) = FrameIconArtwork.SplitIconLocation(location);
        if (index != 0 || !path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) return null;
        var parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !parts[^3].Equals(CacheFolder, StringComparison.OrdinalIgnoreCase)) return null;
        string category = parts[^2].ToLowerInvariant();
        string name = parts[^1][..^4].ToLowerInvariant();
        bool on = !name.EndsWith(".off", StringComparison.Ordinal);
        bool paired = !on || name.EndsWith(".on", StringComparison.Ordinal);
        if (paired) name = name[..(on ? ^3 : ^4)];
        // Recognize both the original and corrected toggle cache filenames.
        if (category == "states" && name == RevisedToggleName) name = "toggle";
        string id = $"{category}/{name}";
        return BuiltInActionIcons.Choices.TryGetValue(id, out var item) && paired == item.HasStates
            ? new ShortcutBuiltInIcon(id, on) : null;
    }

    internal BitmapSource Image(int pixels) => BuiltInActionIcons.GetImage(Id, IsOn, pixelSize: pixels)!;

    internal string ShellLocation()
    {
        var icon = BuiltInActionIcons.Choices[Id];
        string folder = Path.Combine(AppContext.BaseDirectory, CacheFolder, icon.Category);
        Directory.CreateDirectory(folder);
        string variant = icon.HasStates ? (IsOn ? ".on" : ".off") : "";
        string cacheName = Id == "states/toggle" ? RevisedToggleName : icon.Name;
        string path = Path.Combine(folder, cacheName + variant + ".ico");
        if (!File.Exists(path))
        {
            string staging = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write))
                    WriteIcon(stream);
                try { File.Move(staging, path, overwrite: false); }
                catch (IOException) when (File.Exists(path)) { } // Another instance wrote the same icon.
            }
            finally { File.Delete(staging); }
        }
        return $"{path},0";
    }

    private void WriteIcon(Stream stream)
    {
        byte[][] images = IconSizes.Select(size =>
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Image(size)));
            using var png = new MemoryStream();
            encoder.Save(png);
            return png.ToArray();
        }).ToArray();

        using var ico = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        ico.Write((ushort)0);
        ico.Write((ushort)1);
        ico.Write((ushort)IconSizes.Length);
        int offset = 6 + 16 * IconSizes.Length;
        for (int i = 0; i < IconSizes.Length; i++)
        {
            ico.Write((byte)IconSizes[i]);
            ico.Write((byte)IconSizes[i]);
            ico.Write((ushort)0);
            ico.Write((ushort)1);
            ico.Write((ushort)32);
            ico.Write(images[i].Length);
            ico.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) ico.Write(image);
    }
}
