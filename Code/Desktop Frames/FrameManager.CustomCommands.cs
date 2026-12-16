using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public static partial class Framemanager
{
    private static readonly HashSet<(string?, string)> PendingWebCommands = new();
    private static void EditFrameCommand(NonActivatingWindow window, string? filename = null, StackPanel? tile = null)
    {
        try
        {
            string? id = window.Tag as string;
            object? frame = FrameDataManager.FindFrameById(id);
            if (frame == null || ReadFrameSetting(frame, "ItemsType") != "Data") return;
            int tab = IconDragDropManager.ActiveTab((dynamic)frame);
            JArray? items = IconDragDropManager.Items((dynamic)frame, tab);
            if (items == null) return;
            var original = filename == null ? null : FindCommandItem(items, filename);
            if (filename != null && original == null) return;

            var dialog = new CustomFrameCommandWindow(window, original == null ? null : FrameCommandItem.Read(original));
            if (dialog.ShowDialog() != true || dialog.Result == null) return;
            if (!ReferenceEquals(frame, FrameDataManager.FindFrameById(id)) ||
                IconDragDropManager.ActiveTab((dynamic)frame) != tab ||
                !ReferenceEquals(items, IconDragDropManager.Items((dynamic)frame, tab)))
                throw new InvalidOperationException(Strings.Get("CommandUnavailable"));

            var saved = SaveFrameCommand(frame, tab, original, dialog.Result);
            if (FindWrapPanel(window) is not { } panel) return;
            int slot = tile == null ? panel.Children.Count : panel.Children.IndexOf(tile);
            if (slot < 0)
            {
                RefreshFrameUsingFormApproach(window, frame);
                return;
            }
            if (tile != null) panel.Children.RemoveAt(slot);
            AddMovedIcon(saved, panel, frame, window, slot, null);
        }
        catch (Exception ex) { ReportCommandError(ex); }
    }

    internal static JObject SaveFrameCommand(object frame, int tab, JObject? original, FrameCommandItem command)
    {
        var type = CustomFrameCommands.Find(command.Action);
        if (type == null || !CustomFrameCommands.HasValidTarget(type, command) ||
            (!type.IsSpacer && type.Meter == null && !BuiltInActionIcons.Choices.ContainsKey(command.Icon)))
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        JArray? items = IconDragDropManager.Items((dynamic)frame, tab);
        if (items == null) throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        var order = IconDragDropManager.Ordered(items);
        string? filename = (string?)original?["Filename"];
        var replacement = command.ToItem(FrameCommandItem.IsCommand(filename) ? filename! : FrameCommandItem.NewFilename());
        int index = original == null ? order.Count : order.IndexOf(original);
        if (index < 0) throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        if (index == order.Count) order.Add(replacement);
        else order[index] = replacement;
        if (!IconDragDropManager.SaveItemOrder(frame, tab, order))
            throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
        return replacement;
    }

    private static void RemoveFrameCommand(NonActivatingWindow window, string filename, StackPanel tile)
    {
        try
        {
            object? frame = FrameDataManager.FindFrameById(window.Tag as string);
            if (frame == null) return;
            int tab = IconDragDropManager.ActiveTab((dynamic)frame);
            JArray? items = IconDragDropManager.Items((dynamic)frame, tab);
            if (items == null || FindCommandItem(items, filename) is not { } item) return;
            var order = IconDragDropManager.Ordered(items);
            order.Remove(item);
            if (IconDragDropManager.SaveItemOrder(frame, tab, order) && FindWrapPanel(window) is { } panel)
                panel.Children.Remove(tile);
        }
        catch (Exception ex) { ReportCommandError(ex); }
    }

    private static JObject? FindCommandItem(JArray items, string filename) =>
        items.OfType<JObject>().FirstOrDefault(item => string.Equals((string?)item["Filename"], filename, StringComparison.Ordinal));

    private static async void RunFrameCommand(StackPanel tile, string filename)
    {
        if (!FrameCommandItem.IsCommand(filename)) return;
        bool showResult = true;
        try
        {
            if (FindVisualParent<NonActivatingWindow>(tile) is not { } window ||
                FrameDataManager.FindFrameById(window.Tag as string) is not { } frame) return;
            int tab = IconDragDropManager.ActiveTab((dynamic)frame);
            JArray? items = IconDragDropManager.Items((dynamic)frame, tab);
            if (items == null || FindCommandItem(items, filename) is not { } item) return;

            var command = FrameCommandItem.Read(item);
            var definition = CustomFrameCommands.Find(command.Action);
            if (definition?.Meter != null) return;
            showResult = !FrameWebCommands.IsRequest(definition?.Web) || command.ShowResult != false;
            if (definition == null || !CustomFrameCommands.HasValidTarget(definition, command))
                throw new InvalidOperationException(Strings.Get("CommandUnavailable"));
            if (definition.Visibility is { } visibility)
            {
                CustomFrameCommands.SetFrameVisibility(visibility, command);
                return;
            }
            if (definition.Web is not { } web)
            {
                definition.Run?.Invoke(command.Target);
                return;
            }

            var key = (window.Tag as string, filename);
            if (!PendingWebCommands.Add(key)) return;
            try { await FrameWebCommands.RunAsync(web, command); }
            finally { PendingWebCommands.Remove(key); }
        }
        catch (Exception ex) { ReportCommandError(ex, showResult); }
    }

    private static void ReportCommandError(Exception ex, bool showMessage = true)
    {
        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Custom command: {ex}");
        if (showMessage) MessageBoxesManager.ShowOKOnlyMessageBoxForm(ex.Message, Strings.DlgError);
    }

    private static void AddFrameCommandArtwork(StackPanel tile, FrameIconImage image, JObject item, object frame)
    {
        var command = FrameCommandItem.Read(item);
        var definition = CustomFrameCommands.Find(command.Action);
        bool isSpacer = definition?.IsSpacer == true;
        string? filename = (string?)item["Filename"];
        string label = isSpacer ? "" : string.IsNullOrWhiteSpace(command.Label)
            ? definition?.Label ?? Strings.Get("CommandUnavailable") : command.Label;
        tile.Children.Add(image);
        tile.Background = Brushes.Transparent;
        tile.Tag = new { FilePath = filename, IsFolder = false, Arguments = (string?)null };
        tile.ToolTip = isSpacer ? Strings.TooltipBlankSpacer : label;
        if (isSpacer)
        {
            string resource = command.Action == FrameCommandItem.Dot ? "dot.png" : "empty.png";
            image.Source = IconManager.CreateFrozenBitmap($"pack://application:,,,/Desktop Frames;component/Resources/{resource}");
            image.Effect = Utility.CreateIconEffect(SettingsManager.IconVisibilityEffect);
            tile.Children.Add(new TextBlock { Text = " " });
        }
        else
        {
            if (definition?.Meter == SystemMeterKind.DiskSpace && string.IsNullOrWhiteSpace(command.Label) &&
                SystemMeterSampler.IsDriveRoot(command.Target))
                label = Strings.Get("MeterDiskLabel", command.Target![..2]);
            else if (definition?.Meter is { } disk && SystemMeterSampler.IsDisk(disk) &&
                     string.IsNullOrWhiteSpace(command.Label) && SystemMeterSampler.IsDriveRoot(command.Target))
                label = $"{label} {command.Target![..2]}";
            int limit = Math.Max(1, SettingsManager.MaxDisplayNameLength);
            tile.Children.Add(new TextBlock
            {
                Text = label.Length > limit ? label[..limit] + "…" : label,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 70
            });
            if (definition?.Meter is { } meter)
            {
                SystemMeterArtwork.Attach(tile, image, frame, label, new(meter, command.Target), command.MeterStyle);
                ApplyIconAppearance(tile, frame);
                return;
            }
            (bool On, bool Dark, bool Grayscale, int Size)? previous = null;
            void Refresh()
            {
                var theme = Utility.GetFrameThemeColor(ReadFrameSetting(frame, "CustomColor"));
                bool dark = GlassTuning.Style != FrameSurfaceStyle.Classic
                    ? Utility.IsDarkThemeColor(FrameSurfaceAppearance.GlassPalette(theme).Bottom)
                    : Utility.IsDarkThemeColor(theme);
                bool on = definition?.Visibility == FrameCommandVisibility.Toggle
                    ? CustomFrameCommands.AreTargetFramesShown(command)
                    : definition?.IsOn?.Invoke(command.Target) ?? true;
                bool grayscale = string.Equals(ReadFrameSetting(frame, "GrayscaleIcons"), "true", StringComparison.OrdinalIgnoreCase);
                var dpi = VisualTreeHelper.GetDpi(image);
                int size = Math.Clamp((int)Math.Ceiling(image.Width * dpi.DpiScaleX), 1, 192);
                var current = (on, dark, grayscale, size);
                if (previous == current) return;
                BitmapSource? artwork = BuiltInActionIcons.GetImage(command.Icon, on, dark, size)
                    ?? BuiltInActionIcons.GetImage("general/help", true, dark, size);
                image.Source = grayscale && artwork != null ? FrameIconArtwork.ToGrayscale(artwork) : artwork;
                previous = current;
            }
            image.RefreshBuiltInArtwork = Refresh;
            image.Loaded += (_, _) => Refresh();
            if (command.Action == "desktop-icons")
            {
                image.Loaded += (_, _) => DesktopIconManager.VisibilityChanged += Refresh;
                image.Unloaded += (_, _) => DesktopIconManager.VisibilityChanged -= Refresh;
                tile.MouseEnter += (_, _) => Refresh();
            }
            else if (command.Action == "toggle-frame")
            {
                image.Loaded += (_, _) => TrayManager.WorkspaceVisibilityChanged += Refresh;
                image.Unloaded += (_, _) => TrayManager.WorkspaceVisibilityChanged -= Refresh;
                tile.MouseEnter += (_, _) => Refresh();
            }
        }
        ApplyIconAppearance(tile, frame);
    }

    internal static void RefreshFrameCommandArtwork(NonActivatingWindow window)
    {
        if (FindWrapPanel(window) is not { } panel) return;
        foreach (var tile in panel.Children.OfType<StackPanel>())
            FindTileImage(tile)?.RefreshBuiltInArtwork?.Invoke();
    }
}
