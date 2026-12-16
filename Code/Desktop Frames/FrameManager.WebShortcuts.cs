using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        // --- HELPER: Manual Icon Extraction for .url Files ---
        private static (string Path, int Index) GetUrlCustomIcon(string urlPath)
        {
            try
            {
                if (!System.IO.File.Exists(urlPath)) return (null, 0);
                var lines = System.IO.File.ReadAllLines(urlPath);
                string iconFile = null;
                int iconIndex = 0;

                foreach (var line in lines)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                        iconFile = trimmed.Substring(9).Trim();
                    else if (trimmed.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(trimmed.Substring(10).Trim(), out iconIndex);
                }

                if (!string.IsNullOrEmpty(iconFile)) return (iconFile, iconIndex);
            }
            catch { }
            return (null, 0);
        }

        // Extracts the URL from a .url file
        private static string ExtractUrlFromUrlFile(string urlFilePath)
        {
            try
            {
                if (!System.IO.File.Exists(urlFilePath))
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"URL file not found: {urlFilePath}");
                    return null;
                }

                string[] lines = System.IO.File.ReadAllLines(urlFilePath);
                foreach (string line in lines)
                {
                    if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    {
                        string url = line.Substring(4).Trim(); // Remove "URL=" prefix
                        return url;
                    }
                }

                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling, $"No URL= line found in .url file: {urlFilePath}");
                return null;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error reading .url file {urlFilePath}: {ex.Message}");
                return null;
            }
        }

        private static string? ExtractUrlFromDropData(IDataObject dataObject)
        {
            string? ReadText(string format, Encoding encoding)
            {
                if (!dataObject.GetDataPresent(format)) return null;
                return dataObject.GetData(format) switch
                {
                    string text => text,
                    MemoryStream stream => encoding.GetString(stream.ToArray()),
                    byte[] bytes => encoding.GetString(bytes),
                    _ => null
                };
            }

            try
            {
                string? url = ReadValidUrl(ReadText("UniformResourceLocatorW", Encoding.Unicode)) ??
                    ReadValidUrl(ReadText("UniformResourceLocator", Encoding.ASCII));
                if (url != null) return url;

                if (ReadText("text/x-moz-url", Encoding.Unicode) is string mozUrl)
                {
                    url = ReadValidUrl(mozUrl.Split('\n', 2)[0]);
                    if (url != null) return url;
                }

                if (ReadText(DataFormats.Html, Encoding.UTF8) is string html)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(html, @"\bhref\s*=\s*['""]([^'""]+)['""]",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (match.Success)
                    {
                        url = ReadValidUrl(System.Net.WebUtility.HtmlDecode(match.Groups[1].Value));
                        if (url != null) return url;
                    }
                }

                return ReadValidUrl(ReadText(DataFormats.UnicodeText, Encoding.Unicode)) ??
                    ReadValidUrl(ReadText(DataFormats.Text, Encoding.ASCII));
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Error extracting URL from drop data: {ex.Message}");
                return null;
            }
        }

        private static string? ReadValidUrl(string? value)
        {
            string? url = value?.TrimEnd('\0').Trim();
            // The URL must occupy a single line in the InternetShortcut file.
            return !string.IsNullOrEmpty(url) && !url.Any(char.IsControl) &&
                Uri.TryCreate(url, UriKind.Absolute, out var uri) && !uri.IsFile ? url : null;
        }

        private static void AddUrlShortcutToFrame(string url, NonActivatingWindow window, WrapPanel panel)
        {
            string frameId = window.Tag?.ToString() ?? "";
            object? frame = FrameDataManager.FindFrameById(frameId);
            if (frame is not JObject && frame is not IDictionary<string, object>)
                throw new InvalidOperationException(Strings.DlgLoadError);

            var uri = new Uri(url);
            string displayName = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
            if (displayName.Length == 0) displayName = uri.Scheme;
            string fileName = string.Join("_", displayName.Split(Path.GetInvalidFileNameChars()));
            string shortcutName = GetAvailableDroppedShortcutName(fileName + ".url", fileName);
            var item = new JObject
            {
                ["Filename"] = shortcutName,
                ["IsFolder"] = false,
                ["IsLink"] = true,
                ["DisplayName"] = displayName,
                ["AlwaysRunAsAdmin"] = false
            };

            CommitDroppedShortcut(frame, item, stage =>
            {
                string content = $"[InternetShortcut]\r\nURL={url}\r\nIconIndex=0\r\n";
                Encoding encoding = CoreUtilities.ContainsUnicodeCharacters(url) ? Encoding.Unicode : Encoding.ASCII;
                File.WriteAllText(stage, content, encoding);
            });

            int previousCount = panel.Children.Count;
            AddIcon(item, panel, frame);
            if (panel.Children.Count <= previousCount || panel.Children[previousCount] is not StackPanel tile) return;

            ClickEventAdder(tile, shortcutName, false);
            AttachIconContextMenu(tile, item, frame, window);
        }
    }
}
