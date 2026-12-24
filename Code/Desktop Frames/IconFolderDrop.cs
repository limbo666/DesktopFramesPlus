using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

/// <summary>A shortcut dropped on a folder tile goes into that folder.</summary>
internal static class IconFolderDrop
{
    // The outer fifth on each side of a tile keeps its reorder meaning.
    private const double ReorderEdge = 0.2;

    internal static bool IsFolderZone(double x, double y, double width, double height) =>
        width > 0 && height > 0 && y >= 0 && y <= height && x >= width * ReorderEdge && x <= width * (1 - ReorderEdge);

    internal static StackPanel? Find(WrapPanel panel, Point point, StackPanel? dragged, Func<StackPanel, JObject?> itemOf)
    {
        // Only .lnk and .url entries have a file to copy.
        if (dragged == null || !CanCopy(itemOf(dragged))) return null;
        foreach (var tile in panel.Children.OfType<StackPanel>())
        {
            if (tile == dragged || !tile.IsVisible || !IsFolder(itemOf(tile))) continue;
            if (panel is DataFrameIconPanel data && !data.IsTileInViewport(tile)) continue;
            var inside = panel.TranslatePoint(point, tile);
            if (IsFolderZone(inside.X, inside.Y, tile.ActualWidth, tile.ActualHeight)) return tile;
        }
        return null;
    }

    private static bool IsFolder(JObject? item) =>
        string.Equals(item?["IsFolder"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    private static bool CanCopy(JObject? item)
    {
        string? path = item?["Filename"]?.ToString();
        if (string.IsNullOrEmpty(path) || FrameCommandItem.IsInternal(path)) return false;
        string extension = Path.GetExtension(path);
        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".url", StringComparison.OrdinalIgnoreCase);
    }

    internal static string FolderPath(string file) =>
        Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            ? FilePathUtilities.GetShortcutTargetUnicodeSafe(file) : file;

    /// <summary>Copies the staged shortcut off the UI thread. Name clashes get a number. A move ends with <paramref name="finishMove"/>.</summary>
    internal static async Task CopyAsync(NonActivatingWindow? window, string folderFile, string staged, Action cleanUp, Action? finishMove)
    {
        string? error = null;
        int copied = 0;
        string destination = folderFile;
        try
        {
            string file = Path.GetFullPath(folderFile, ProfileManager.CurrentProfileDir);
            // Resolving a shortcut uses the Windows Script Host, which expects an STA thread.
            destination = FolderPath(file);
            if (string.IsNullOrEmpty(destination)) destination = file;
            var result = await Task.Run(() => PortalDropCopy.Copy(destination, new[] { staged }));
            copied = result.Copied;
            if (result.Failures.Count > 0) error = result.Failures[0].Reason;
        }
        catch (Exception ex) when (PortalDropCopy.IsFileError(ex)) { error = ex.Message; }
        finally { cleanUp(); }

        // The windows and the frame data belong to the UI thread.
        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (error != null)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Could not copy a shortcut into '{destination}': {error}");
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                    Strings.Get("MsgAddItemFailed", Path.GetFileNameWithoutExtension(staged), error), Strings.DlgError);
            }
            else
            {
                finishMove?.Invoke();
                if (window?.IsVisible == true && finishMove == null)
                    Framemanager.ShowPortalToast(window, Strings.Get("PortalDropCopied", copied));
            }
        });
    }
}
