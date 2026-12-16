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
    internal static async Task<CliResponse> TransferShortcutAsync(CliRequest request, string id, bool export,
        Dispatcher dispatcher, CancellationToken cancellation)
    {
        var input = export ? Input<ItemScope>(request) : Input<ItemArguments>(request);
        string? arguments = (input as ItemArguments)?.Arguments;
        if (!export && arguments == null)
            throw new ArgumentException("Supply arguments. Use an empty string to clear them.");

        var prepared = await dispatcher.InvokeAsync(() =>
        {
            var (list, index) = ReadShortcutForTransfer(input, id);
            var item = list.Items[index];
            string path = RequiredText(item["Filename"]?.ToString(), "shortcut path");
            if (FrameCommandItem.IsInternal(path))
                throw new ArgumentException("This entry is an in-app command or spacer and has no shortcut file.");
            if (!export && (True(item["IsFolder"]) || True(item["IsLink"])))
                throw new ArgumentException("URL and folder shortcuts do not accept CLI launch arguments.");
            return (Path: Path.GetFullPath(path, ProfileManager.CurrentProfileDir), list.Tab, Index: index,
                Profile: ActiveProfile, Arguments: item["Arguments"]?.ToString());
        }, DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);

        if (export)
        {
            cancellation.ThrowIfCancellationRequested();
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string destination = ExportShortcutFile(prepared.Path, desktop, prepared.Arguments);
            return Ok(new { prepared.Profile, Id = id, prepared.Tab, prepared.Index, Path = destination });
        }

        using var updated = StageItem(prepared.Path, arguments);
        cancellation.ThrowIfCancellationRequested();
        return await dispatcher.InvokeAsync(() =>
        {
            EnsureWorkspaceIdle(id);
            var (list, index) = ReadShortcutForTransfer(input, id);
            string folder = ProfileManager.GetProfileFilePath("Shortcuts");
            Directory.CreateDirectory(folder);
            string managedPath = CopyPasteManager.CopyWithUniqueName(updated.Path, folder, updated.Name + ".lnk");
            try
            {
                var item = (JObject)list.Items[index].DeepClone();
                item["Filename"] = Path.Combine("Shortcuts", Path.GetFileName(managedPath));
                item["Arguments"] = arguments;
                list.Items[index] = item;
                if (!IconDragDropManager.SaveItemOrder(list.Frame.Raw, list.Tab, list.Items))
                    throw new OrganizerRuleConflictException("The item list changed before the shortcut could be updated.");
            }
            catch
            {
                File.Delete(managedPath);
                throw;
            }
            RefreshFrames(id);
            return Ok(ItemsResult(DataFrame(id), list.Tab));
        }, DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
    }

    private static (ItemList List, int Index) ReadShortcutForTransfer(ItemScope input, string id)
    {
        RequireProfile(input);
        var list = ReadItems(DataFrame(id), input.Tab);
        RequireRevision(input.Revision, list.Revision);
        if (input.Index is not int index || index < 0 || index >= list.Items.Count)
            throw new ArgumentException("Index is outside the item list.");
        return (list, index);
    }

    private static string ExportShortcutFile(string source, string desktop, string? arguments)
    {
        if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
            throw new DirectoryNotFoundException("The Windows desktop folder is unavailable.");
        string extension = Path.GetExtension(source);
        if (File.Exists(source) && (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".url", StringComparison.OrdinalIgnoreCase)))
            return CopyPasteManager.CopyWithUniqueName(source, desktop, Path.GetFileName(source));

        using var shortcut = StageItem(source,
            string.IsNullOrEmpty(arguments) || Directory.Exists(source) ? null : arguments);
        return CopyPasteManager.CopyWithUniqueName(shortcut.Path, desktop, shortcut.Name + ".lnk");
    }

    private sealed class ItemArguments : ItemScope
    {
        public string? Arguments { get; set; }
    }
}
