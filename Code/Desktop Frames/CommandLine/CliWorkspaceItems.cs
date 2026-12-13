using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Desktop_Frames;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    internal static async Task<CliResponse> AddItemAsync(CliRequest request, string frameId, Dispatcher dispatcher,
        CancellationToken cancellation)
    {
        var input = Input<ItemAdd>(request);
        await dispatcher.InvokeAsync(() =>
        {
            RequireProfile(input);
            RequireRevision(input.Revision, ReadItems(DataFrame(frameId), input.Tab).Revision);
        }, DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);

        using var shortcut = StageItem(input.Path, input.Arguments);
        cancellation.ThrowIfCancellationRequested();
        return await dispatcher.InvokeAsync(() => CommitItemAdd(input, frameId, shortcut),
            DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
    }

    private static StagedItem StageItem(string? path, string? arguments = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new ArgumentException("Specify an absolute path to a file, folder, .lnk, or .url.");

        string source = Path.GetFullPath(path);
        bool isFolder = Directory.Exists(source);
        if (!isFolder && !File.Exists(source))
            throw new FileNotFoundException("The shortcut source could not be found.", source);
        string extension = isFolder ? "" : Path.GetExtension(source);
        bool isLink = string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
        bool nativeLink = string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase);
        bool isNetwork = Framemanager.IsNetworkPath(source);
        if (nativeLink && !isNetwork && !Utility.IsStoreAppShortcut(source))
        {
            string target = FilePathUtilities.GetShortcutTargetUnicodeSafe(source);
            isFolder = !string.IsNullOrWhiteSpace(target) && Directory.Exists(target);
        }
        if (arguments != null && (isLink || isFolder))
            throw new ArgumentException("URL and folder shortcuts do not accept CLI launch arguments.");

        string name = isFolder && !nativeLink ? Path.GetFileName(Path.TrimEndingDirectorySeparator(source)) :
            Path.GetFileNameWithoutExtension(source);
        if (string.IsNullOrWhiteSpace(name))
            name = "Shortcut";

        var temp = Directory.CreateTempSubdirectory("DesktopFrames-CliShortcut-");
        string stagedPath = Path.Combine(temp.FullName, isLink ? "source.url" : "source.lnk");
        var staged = new StagedItem(temp.FullName, stagedPath, name, isFolder, isLink, isNetwork);
        try
        {
            if (isLink || nativeLink)
                File.Copy(source, stagedPath);
            else
                FilePathUtilities.WriteShortcutFile(stagedPath, source, isFolder);
            if (arguments != null) FilePathUtilities.SetShortcutArguments(stagedPath, arguments);
            return staged;
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    private static CliResponse CommitItemAdd(ItemAdd input, string id, StagedItem shortcut)
    {
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var list = ReadItems(DataFrame(id), input.Tab);
        RequireRevision(input.Revision, list.Revision);
        int position = input.Index ?? list.Items.Count;
        if (position < 0 || position > list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");

        string folder = ProfileManager.GetProfileFilePath("Shortcuts");
        Directory.CreateDirectory(folder);
        string extension = shortcut.IsLink ? ".url" : ".lnk";
        string managedPath = CopyPasteManager.CopyWithUniqueName(shortcut.Path, folder, shortcut.Name + extension);

        try
        {
            var item = new JObject
            {
                ["Filename"] = Path.Combine("Shortcuts", Path.GetFileName(managedPath)),
                ["DisplayName"] = input.Name == null ? shortcut.Name : RequiredText(input.Name, "name"),
                ["IsFolder"] = shortcut.IsFolder,
                ["IsLink"] = shortcut.IsLink,
                ["IsNetwork"] = shortcut.IsNetwork
            };
            if (input.Arguments != null) item["Arguments"] = input.Arguments;
            list.Items.Insert(position, item);
            if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
                throw new OrganizerRuleConflictException("The item list changed before the shortcut could be added.");
        }
        catch
        {
            File.Delete(managedPath);
            throw;
        }

        RefreshFrames(id);
        return Ok(ItemsResult(DataFrame(id), list.Tab));
    }

    private static CliResponse RemoveItem(CliRequest request, string id)
    {
        var input = Input<ItemEdit>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var list = ReadItems(DataFrame(id), input.Tab);
        RequireRevision(input.Revision, list.Revision);
        if (input.Name != null || input.DestinationIndex.HasValue)
            throw new ArgumentException("Item remove accepts an index. Use item rename or item reorder for edits.");
        if (input.Index is not int index || index < 0 || index >= list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");

        list.Items.RemoveAt(index);
        if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
            throw new OrganizerRuleConflictException("The item list changed before the shortcut could be removed.");

        RefreshFrames(id);
        return Ok(ItemsResult(DataFrame(id), list.Tab));
    }

    private static CliResponse EditItem(CliRequest request, string id, string operation)
    {
        var input = Input<ItemEdit>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var list = ReadItems(DataFrame(id), input.Tab);
        RequireRevision(input.Revision, list.Revision);
        if (input.Index is not int index || index < 0 || index >= list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");

        var item = list.Items[index];
        if (operation == "rename")
        {
            if (input.DestinationIndex.HasValue) throw new ArgumentException("Use item reorder to change shortcut order.");
            if (FrameCommandItem.IsInternal(item["Filename"]?.ToString()) &&
                CustomFrameCommands.Find(FrameCommandItem.Read(item).Action)?.IsSpacer == true)
                throw new ArgumentException("This entry is a spacer and has no visible name.");
            var renamed = (JObject)item.DeepClone();
            renamed["DisplayName"] = RequiredText(input.Name, "name");
            list.Items[index] = renamed;
        }
        else
        {
            if (input.Name != null) throw new ArgumentException("Use item rename to change the shortcut label.");
            if (input.DestinationIndex is not int position || position < 0 || position >= list.Items.Count)
                throw new ArgumentException("Destination index is outside the item list.");
            list.Items.RemoveAt(index);
            list.Items.Insert(position, item);
        }

        if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
            throw new OrganizerRuleConflictException("The item list changed before the shortcut could be updated.");
        RefreshFrames(id);
        return Ok(ItemsResult(DataFrame(id), list.Tab));
    }

    private sealed record StagedItem(string DirectoryPath, string Path, string Name, bool IsFolder, bool IsLink,
        bool IsNetwork) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                File.Delete(Path);
                Directory.Delete(DirectoryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration,
                    $"Could not remove CLI shortcut staging file: {ex.Message}");
            }
        }
    }

    private sealed class ItemAdd : ItemScope
    {
        public string? Path { get; set; }
        public string? Name { get; set; }
        public string? Arguments { get; set; }
    }

    private class ItemScope : RevisionScope
    {
        public int? Tab { get; set; }
        public int? Index { get; set; }
    }

    private sealed class ItemEdit : ItemScope
    {
        public string? Name { get; set; }
        public int? DestinationIndex { get; set; }
    }
}
