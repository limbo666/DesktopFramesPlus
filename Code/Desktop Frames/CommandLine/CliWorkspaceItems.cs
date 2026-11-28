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
            RequireRevision(input.Revision, ReadItems(DataFrame(frameId)).Revision);
        }, DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);

        using var shortcut = StageItem(input.Path);
        cancellation.ThrowIfCancellationRequested();
        return await dispatcher.InvokeAsync(() => CommitItemAdd(input, frameId, shortcut),
            DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
    }

    private static StagedItem StageItem(string? path)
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
        var list = ReadItems(DataFrame(id));
        RequireRevision(input.Revision, list.Revision);
        int position = input.Index ?? list.Items.Count;
        if (position < 0 || position > list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");

        string folder = ProfileManager.GetProfileFilePath("Shortcuts");
        Directory.CreateDirectory(folder);
        string extension = shortcut.IsLink ? ".url" : ".lnk";
        string name = shortcut.Name + extension;
        for (int suffix = 1; Path.Exists(Path.Combine(folder, name)); suffix++)
            name = $"{shortcut.Name} ({suffix}){extension}";
        string managedPath = Path.Combine(folder, name);
        File.Copy(shortcut.Path, managedPath);

        try
        {
            list.Items.Insert(position, new JObject
            {
                ["Filename"] = Path.Combine("Shortcuts", name),
                ["DisplayName"] = input.Name == null ? shortcut.Name : RequiredText(input.Name, "name"),
                ["IsFolder"] = shortcut.IsFolder,
                ["IsLink"] = shortcut.IsLink,
                ["IsNetwork"] = shortcut.IsNetwork
            });
            if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
                throw new OrganizerRuleConflictException("The item list changed before the shortcut could be added.");
        }
        catch
        {
            File.Delete(managedPath);
            throw;
        }

        RefreshFrames(id);
        return Ok(ItemsResult(DataFrame(id)));
    }

    private static CliResponse RemoveItem(CliRequest request, string id)
    {
        var input = Input<ItemRemove>(request);
        RequireProfile(input);
        EnsureWorkspaceIdle(id);
        var list = ReadItems(DataFrame(id));
        RequireRevision(input.Revision, list.Revision);
        if (input.Index is not int index || index < 0 || index >= list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");

        list.Items.RemoveAt(index);
        if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
            throw new OrganizerRuleConflictException("The item list changed before the shortcut could be removed.");

        RefreshFrames(id);
        return Ok(ItemsResult(DataFrame(id)));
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
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Could not remove CLI shortcut staging file: {ex.Message}");
            }
        }
    }

    private sealed class ItemAdd : RevisionScope
    {
        public string? Path { get; set; }
        public string? Name { get; set; }
        public int? Index { get; set; }
    }

    private sealed class ItemRemove : RevisionScope
    {
        public int? Index { get; set; }
    }
}
