using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static void AttachFrameDropHandlers(dynamic frame, NonActivatingWindow win, WrapPanel wpcont, TargetChecker targetChecker)
        {
            win.PreviewDragOver += (_, e) =>
            {
                IconHoverAnimation.Reset();
                if (GetDroppedFramePackage(e.Data) == null) return;
                e.Effects = BackupManager.IsImportingFrame ? DragDropEffects.None : e.AllowedEffects & DragDropEffects.Copy;
                e.Handled = true;
            };
            win.PreviewDrop += async (_, e) =>
            {
                if (GetDroppedFramePackage(e.Data) is not { } package) return;
                e.Handled = true;
                e.Effects = BackupManager.IsImportingFrame ? DragDropEffects.None : e.AllowedEffects & DragDropEffects.Copy;
                if (e.Effects == DragDropEffects.Copy) await BackupManager.ImportFrameFileAsync(package, win);
            };

            win.DragOver += (sender, e) =>
            {
                string frameType = frame.ItemsType?.ToString();
                if (IconDragDropManager.IsFrameItem(e.Data))
                {
                    e.Effects = DragDropEffects.None;
                    if (frameType == "Data" && wpcont.IsVisible && (e.AllowedEffects & DragDropEffects.Move) != 0)
                    {
                        e.Effects = DragDropEffects.Move;
                        IconDragDropManager.PreviewFrameDrop(wpcont, e.GetPosition(wpcont));
                    }
                    else if (frameType == "Portal" && !PortalDropsInProgress.ContainsKey(win) && e.Data.GetDataPresent(DataFormats.FileDrop))
                        e.Effects = e.AllowedEffects & DragDropEffects.Copy;
                    e.Handled = true;
                    return;
                }

                if (frameType == "Portal" && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = PortalDropsInProgress.ContainsKey(win) ? DragDropEffects.None : e.AllowedEffects & DragDropEffects.Copy;
                    e.Handled = true;
                    return;
                }

                if (frameType != "Data" || !ShellShortcutDrop.OffersShellItems(e.Data)) return;

                var preferred = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.Link;
                e.Effects = ChooseDropEffect(e.AllowedEffects, preferred);
                e.Handled = true;
            };
            win.DragLeave += (_, e) =>
            {
                if (IconDragDropManager.IsFrameItem(e.Data)) IconDragDropManager.LeaveFrameDrop(wpcont);
            };

            win.Drop += async (sender, e) =>
            {
                e.Handled = true;
                bool internalItem = IconDragDropManager.IsFrameItem(e.Data);
                if (internalItem)
                {
                    e.Effects = DragDropEffects.None;
                    string frameType = frame.ItemsType?.ToString();
                    if (frameType == "Data")
                    {
                        try
                        {
                            if ((e.AllowedEffects & DragDropEffects.Move) != 0 &&
                                IconDragDropManager.DropFrameItem(win, wpcont, e.GetPosition(wpcont), targetChecker))
                                e.Effects = DragDropEffects.Move;
                        }
                        catch (Exception ex)
                        {
                            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                                $"Could not move dragged item: {ex.Message}");
                            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgMoveFailed", ex.Message), Strings.DlgError);
                        }
                        return;
                    }
                    if (frameType != "Portal" || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                }
                e.Effects = DragDropEffects.None;
                string kind = frame.ItemsType?.ToString();
                if (kind is not ("Data" or "Portal")) return;
                bool fileDrop = e.Data.GetDataPresent(DataFormats.FileDrop);
                string[]? droppedFiles = null;
                if (fileDrop)
                {
                    try
                    {
                        droppedFiles = e.Data.GetData(DataFormats.FileDrop) as string[];
                    }
                    catch (Exception dataEx)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation,
                            $"Error getting drop data: {dataEx.Message}");
                    }
                }
                if (kind == "Portal")
                {
                    if (droppedFiles is { Length: > 0 } && (e.AllowedEffects & DragDropEffects.Copy) != 0 &&
                        TryBeginPortalDrop(win, out string destination))
                    {
                        e.Effects = DragDropEffects.Copy;
                        // The drag state is gone by the time the copy ends.
                        Action removeSource = internalItem ? IconDragDropManager.MoveCompletion() : null;
                        if (await CompletePortalDropAsync(win, destination, droppedFiles) && removeSource != null)
                            await win.Dispatcher.InvokeAsync(removeSource);
                    }
                    return;
                }

                if (droppedFiles != null)
                {
                    if (AddDroppedPaths(droppedFiles, win, wpcont, targetChecker, out bool hasFilePaths))
                        e.Effects = ChooseDropEffect(e.AllowedEffects, DragDropEffects.Copy);
                    if (hasFilePaths) return;
                }
                var linkEffect = ChooseDropEffect(e.AllowedEffects, DragDropEffects.Link);
                if (linkEffect == DragDropEffects.None) return;
                if (ShellShortcutDrop.OffersShellItems(e.Data))
                {
                    using var shellDrop = ShellShortcutDrop.Read(e.Data);
                    if (AddDroppedPaths(shellDrop.Files, win, wpcont, targetChecker, out _))
                    {
                        e.Effects = linkEffect;
                        return;
                    }
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                        "The drop did not resolve to a supported Windows Shell shortcut.");
                }

                string? droppedUrl = ExtractUrlFromDropData(e.Data);
                if (droppedUrl == null) return;
                try
                {
                    AddUrlShortcutToFrame(droppedUrl, win, wpcont);
                    e.Effects = linkEffect;
                }
                catch (Exception urlEx)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.FrameCreation, $"Error processing URL drop: {urlEx.Message}");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgAddItemFailed", droppedUrl, urlEx.Message), Strings.DlgError);
                }
            };
        }

        private static DragDropEffects ChooseDropEffect(DragDropEffects allowed, DragDropEffects preferred) =>
            (allowed & preferred) != 0 ? preferred :
                allowed & (preferred == DragDropEffects.Link ? DragDropEffects.Copy : DragDropEffects.Link);

        private static bool AddDroppedPaths(IEnumerable<string> paths, NonActivatingWindow window, WrapPanel panel,
            TargetChecker checker, out bool hasFilePaths)
        {
            hasFilePaths = false;
            bool added = false;
            foreach (string path in paths)
            {
                try { _ = File.GetAttributes(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.FrameCreation,
                        $"Drop path is unavailable: {ex.Message}");
                    continue;
                }
                hasFilePaths = true;
                try
                {
                    AddDroppedFileToDataFrame(path, window, panel, checker);
                    added = true;
                }
                catch (Exception ex)
                {
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgAddItemFailed", path, ex.Message), Strings.DlgError);
                }
            }
            return added;
        }

        private static string? GetDroppedFramePackage(IDataObject data)
        {
            try
            {
                if (IconDragDropManager.IsFrameItem(data) || !data.GetDataPresent(DataFormats.FileDrop)) return null;
                return data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && FramePackageImport.IsPackagePath(files[0])
                    ? files[0] : null;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
            {
                return null;
            }
        }

        private static void AddDroppedFileToDataFrame(string droppedFile, NonActivatingWindow window, WrapPanel panel, TargetChecker checker)
        {
            string frameId = window.Tag?.ToString() ?? "";
            object? frame = FrameDataManager.FindFrameById(frameId);
            if (frame is not JObject && frame is not IDictionary<string, object>)
                throw new InvalidOperationException(Strings.DlgLoadError);

            string sourceExtension = Path.GetExtension(droppedFile);
            bool isShortcut = sourceExtension.Equals(".lnk", StringComparison.OrdinalIgnoreCase);
            bool isUrl = sourceExtension.Equals(".url", StringComparison.OrdinalIgnoreCase);
            bool isLink = isUrl || (isShortcut && CoreUtilities.IsWebLinkShortcut(droppedFile));
            string? target = !isShortcut ? droppedFile : isLink ? null : FilePathUtilities.GetShortcutTargetUnicodeSafe(droppedFile);
            bool isFolder = !isLink && Directory.Exists(target);

            string extension = isLink ? ".url" : ".lnk";
            string sourceName = Path.GetFileName(droppedFile);
            string preferredName = isShortcut || isUrl
                ? (sourceName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? sourceName : Path.ChangeExtension(sourceName, extension))
                : sourceName + extension;
            string shortcutName = GetAvailableDroppedShortcutName(preferredName, Path.GetFileNameWithoutExtension(droppedFile));

            string displayName = Path.GetFileNameWithoutExtension(droppedFile);
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = droppedFile.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).LastOrDefault();
                if (string.IsNullOrWhiteSpace(displayName)) displayName = droppedFile;
            }

            var item = new JObject
            {
                ["Filename"] = shortcutName,
                ["IsFolder"] = isFolder,
                ["IsLink"] = isLink,
                ["DisplayName"] = displayName,
                ["AlwaysRunAsAdmin"] = false
            };
            CommitDroppedShortcut(frame, item, stage =>
            {
                // Copy existing shortcuts byte for byte, including Store targets and web icon metadata.
                if (isShortcut || isUrl) File.Copy(droppedFile, stage);
                else FilePathUtilities.WriteShortcutFile(stage, droppedFile, isFolder);
            });

            int previousCount = panel.Children.Count;
            AddIcon(item, panel, frame);
            if (panel.Children.Count <= previousCount || panel.Children[previousCount] is not StackPanel tile) return;

            ClickEventAdder(tile, shortcutName, isFolder, Utility.GetShortcutArguments(shortcutName));
            RegisterIconTargetCheck(checker, tile, shortcutName, isLink, item.Value<bool>("IsNetwork"));
            AttachIconContextMenu(tile, item, frame, window);

            if (SettingsManager.DeleteOriginalShortcutsOnDrop && isShortcut && !isFolder && !isLink)
            {
                try
                {
                    string? folder = Path.GetDirectoryName(droppedFile);
                    if (string.Equals(folder, Environment.GetFolderPath(Environment.SpecialFolder.Desktop), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(folder, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), StringComparison.OrdinalIgnoreCase))
                        File.Delete(droppedFile);
                }
                catch { }
            }
        }

        private static string GetAvailableDroppedShortcutName(string preferredName, string duplicateBaseName)
        {
            string extension = Path.GetExtension(preferredName);
            string shortcutName = Path.Combine("Shortcuts", preferredName);
            for (int suffix = 1; File.Exists(shortcutName) || Directory.Exists(shortcutName); suffix++)
                shortcutName = Path.Combine("Shortcuts", $"{duplicateBaseName} ({suffix}){extension}");
            return shortcutName;
        }

        private static void CommitDroppedShortcut(object frame, JObject item, Action<string> writeShortcut)
        {
            string shortcutPath = Path.GetFullPath(item.Value<string>("Filename")!);
            string directory = Path.GetDirectoryName(shortcutPath)!;
            Directory.CreateDirectory(directory);
            string stage = Path.Combine(directory, $".drop-{Guid.NewGuid():N}{Path.GetExtension(shortcutPath)}");
            bool published = false;
            try
            {
                writeShortcut(stage);
                File.Move(stage, shortcutPath);
                published = true;
                item["IsNetwork"] = IsNetworkPath(shortcutPath);
                SaveDroppedDataItem(frame, item);
            }
            catch
            {
                DeleteFailedDropShortcut(published ? shortcutPath : stage);
                throw;
            }
        }

        private static void SaveDroppedDataItem(object frame, JObject item)
        {
            dynamic current = frame;
            var json = frame as JObject;
            var fields = frame as IDictionary<string, object>;
            int index = IconDragDropManager.ActiveTab(current);
            var tab = current.Tabs is JArray tabs && index >= 0 && index < tabs.Count ? tabs[index] as JObject : null;
            var itemOwner = tab ?? json;
            var rollback = new Stack<Action>();
            try
            {
                JArray? items = itemOwner != null ? itemOwner["Items"] as JArray : current.Items as JArray;
                if (items == null)
                {
                    FrameDataManager.SetFrameValue(itemOwner!, fields!, "Items", new JArray(), rollback);
                    items = itemOwner != null ? (JArray)itemOwner["Items"]! : (JArray)current.Items;
                }

                item["DisplayOrder"] = items.Count;
                items.Add(item);
                rollback.Push(item.Remove);
                if (index == 0 && tab != null)
                    FrameDataManager.SetFrameValue(json!, fields!, "Items", items.DeepClone(), rollback);
                FrameDataManager.SaveFrameData();
            }
            catch
            {
                while (rollback.TryPop(out var restore)) restore();
                throw;
            }
        }

        private static void DeleteFailedDropShortcut(string path)
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameCreation,
                    $"Could not remove shortcut after failed drop: {ex.Message}");
            }
        }
    }
}
