using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed record BuiltInActionIcon(string Category, string Name, bool HasStates, string? ToggleColor = null)
{
    internal string Id => $"{Category}/{Name}";
    internal string Label => ToggleColor == null ? Name.Replace('-', ' ')
        : Strings.Get("CommandIconToggleColor", Strings.Get("Color" + ToggleColor));
}

internal static class BuiltInActionIcons
{
    internal static IReadOnlyDictionary<string, BuiltInActionIcon> Choices { get; } = BuildCatalog();

    internal static BitmapSource? GetImage(string? id, bool isOn = true, bool forDarkBackground = false, int pixelSize = 64)
    {
        if (id == null || !Choices.TryGetValue(id, out var icon)) return null;

        string suffix = icon.HasStates ? (isOn ? "-on" : "-off") : "";
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = Math.Clamp(pixelSize, 1, 192);
        string sprite = icon.ToggleColor == null ? icon.Id : "general/toggle";
        bitmap.UriSource = new Uri($"pack://application:,,,/Desktop Frames;component/Resources/ActionIcons/{sprite}{suffix}.png");
        bitmap.EndInit();
        bitmap.Freeze();
        Color? track = isOn ? icon.ToggleColor switch
        {
            "Green" => Color.FromRgb(29, 155, 76),
            "Red" => Color.FromRgb(212, 59, 54),
            "White" => Colors.White,
            "Yellow" => Color.FromRgb(240, 181, 0),
            "Purple" => Color.FromRgb(126, 63, 194),
            _ => null
        } : null;
        BitmapSource art = track is { } tint ? TintToggleTrack(bitmap, tint) : bitmap;
        return forDarkBackground && track != Colors.White ? ForDarkBackground(art) : art;
    }

    private static BitmapSource TintToggleTrack(BitmapSource bitmap, Color track)
    {
        var source = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);
        int outline = Math.Max(1, width / 25);
        bool white = track == Colors.White;
        var whiteOutline = Color.FromRgb(72, 80, 92);

        bool Clear(int x, int y) => x < 0 || x >= width || y < 0 || y >= height || pixels[y * stride + x * 4 + 3] < 120;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int index = y * stride + x * 4;
            if (pixels[index + 3] == 0) continue;
            // The same alpha mask defines the outer edge and the right-side thumb opening.
            Color paint = white && (Clear(x - outline, y) || Clear(x + outline, y) ||
                Clear(x, y - outline) || Clear(x, y + outline)) ? whiteOutline : track;
            int shade = (pixels[index] - 188) / 4;
            pixels[index] = (byte)Math.Clamp(paint.B + shade, 0, 255);
            pixels[index + 1] = (byte)Math.Clamp(paint.G + shade, 0, 255);
            pixels[index + 2] = (byte)Math.Clamp(paint.R + shade, 0, 255);
        }

        var result = BitmapSource.Create(width, height, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static BitmapSource ForDarkBackground(BitmapSource bitmap)
    {
        var source = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int stride = source.PixelWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);

        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] == 0) continue;

            int blue = pixels[i], green = pixels[i + 1], red = pixels[i + 2];
            int min = Math.Min(blue, Math.Min(green, red));
            int max = Math.Max(blue, Math.Max(green, red));
            // Reverse neutral tones for dark surfaces. Brighten saturated accents while preserving their hue.
            double accent = Math.Clamp((max - min - 20) / 64.0, 0, 1);
            double neutral = 248 - 0.88 * (0.2126 * red + 0.7152 * green + 0.0722 * blue);
            for (int channel = i; channel < i + 3; channel++)
                pixels[channel] = (byte)Math.Round(neutral * (1 - accent) + (0.68 * pixels[channel] + 81.6) * accent);
        }

        var adjusted = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
            PixelFormats.Bgra32, null, pixels, stride);
        adjusted.Freeze();
        return adjusted;
    }

    private static IReadOnlyDictionary<string, BuiltInActionIcon> BuildCatalog()
    {
        var icons = new Dictionary<string, BuiltInActionIcon>(StringComparer.Ordinal);
        Add("general", """
            tools share play formula tap sliders
            link play-window terminal checklist settings arrow-right
            pointer download upload cloud-upload open-external replay
            power lightbulb engine processor computer update-settings
            battery speedometer search service layers add-link
            toggle-on toggle-off info help refresh control-panel
            """);
        Add("utilities", """
            maintenance lightning rocket windows puzzle automation
            folder add-folder save undo redo trash
            copy cut clipboard edit-file check-file code-file
            play-pause stop record previous next repeat
            wifi ethernet database server cloud-sync network
            shield lock key eye binoculars performance
            """);
        Add("devices", """
            power lightbulb pendant-light fan motor beacon
            pump boiler water-tank thermometer clock calendar
            tools hard-hat bell camera hub monitor-wall
            smart-home refrigerator washing-machine air-conditioner radiator outlet
            siren motion-sensor smoke-detector fire exit home-security
            storage printer mobile-wifi users display-transfer network-speed
            """);
        Add("states", """
            lightbulb beacon pendant-light motor fan
            pump boiler water-tank radiator air-conditioner
            device network link display display-power
            """, hasStates: true);
        var purpleToggle = new BuiltInActionIcon("states", "toggle", HasStates: true, ToggleColor: "Purple");
        icons.Add(purpleToggle.Id, purpleToggle);
        foreach (string color in new[] { "Blue", "Green", "Red", "White", "Yellow" })
        {
            var toggle = new BuiltInActionIcon("states", "toggle-" + color.ToLowerInvariant(), HasStates: true, ToggleColor: color);
            icons.Add(toggle.Id, toggle);
        }
        Add("states", """
            archive sound headphones microphone
            door lock bell siren camera
            motion-sensor battery smoke-detector fire security
            printer mobile-wifi database display-transfer performance
            """, hasStates: true);
        return new ReadOnlyDictionary<string, BuiltInActionIcon>(icons);

        void Add(string category, string names, bool hasStates = false)
        {
            foreach (string name in names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var icon = new BuiltInActionIcon(category, name, hasStates);
                icons.Add(icon.Id, icon);
            }
        }
    }
}
