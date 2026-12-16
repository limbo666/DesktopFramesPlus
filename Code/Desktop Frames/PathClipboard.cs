using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Desktop_Frames.Localization;
using IWshShortcut = IWshRuntimeLibrary.IWshShortcut;
using WshShell = IWshRuntimeLibrary.WshShell;
using Forms = System.Windows.Forms;

namespace Desktop_Frames;

internal static class PathClipboard
{
    internal enum PathKind { Item, Target, TargetFolder, PortalFolderOrTarget }

    private static readonly SemaphoreSlim ShortcutReader = new(1, 1);
    private static readonly SemaphoreSlim ClipboardWriter = new(1, 1);
    private static long latestRequest;

    internal static async Task CopyAsync(string path, PathKind kind)
    {
        var dispatcher = Application.Current.Dispatcher;
        long request = Interlocked.Increment(ref latestRequest);
        string? failure = null;
        try
        {
            // Snapshot the working directory before a profile switch can change it.
            string itemPath = Path.GetFullPath(path);
            Task<string>? pendingTarget = null;
            if (kind != PathKind.Item && IsShortcut(itemPath))
            {
                pendingTarget = RunOnSta(ShortcutReader, () => ReadStoredTarget(itemPath), "PathCopyTargetSlow");
            }
            string target;
            try
            {
                target = pendingTarget == null ? itemPath :
                    await pendingTarget.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Observe a late completion without letting it update the clipboard.
                _ = pendingTarget!.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                throw new IOException(Strings.Get("PathCopyTargetSlow"));
            }

            string text = SelectPath(itemPath, target, kind);
            if (request != Interlocked.Read(ref latestRequest)) return;
            await RunOnSta(ClipboardWriter, () =>
            {
                if (request != Interlocked.Read(ref latestRequest)) return false;
                WriteClipboard(text);
                return true;
            }, "PathCopyClipboardBusy").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or ExternalException or ThreadStateException)
        {
            failure = ex.Message;
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling, $"Could not copy path for '{path}': {failure}");
        }

        if (failure == null || request != Interlocked.Read(ref latestRequest) || dispatcher.HasShutdownStarted) return;
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                if (request == Interlocked.Read(ref latestRequest))
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgCopyPathFailed + Environment.NewLine + failure, Strings.DlgError);
            }).Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (dispatcher.HasShutdownStarted) { }
    }

    internal static string SelectPath(string itemPath, string target, PathKind kind)
    {
        bool folder = kind == PathKind.TargetFolder || (kind == PathKind.PortalFolderOrTarget && !IsShortcut(itemPath));
        if (!folder) return target;
        if (!Path.IsPathFullyQualified(target)) throw new IOException(Strings.Get("PathCopyNoFolder"));

        string trimmed = Path.TrimEndingDirectorySeparator(target);
        string? root = Path.GetPathRoot(trimmed);
        if (string.Equals(trimmed, Path.TrimEndingDirectorySeparator(root!), StringComparison.OrdinalIgnoreCase))
            return root!;
        return Path.GetDirectoryName(trimmed) ?? throw new IOException(Strings.Get("PathCopyNoFolder"));
    }

    internal static string ReadStoredTarget(string itemPath)
    {
        // Check the link file itself. Its saved destination can be missing or offline.
        _ = File.GetAttributes(itemPath);
        if (ShellShortcutDrop.ReadShortcutTarget(itemPath) is { } nativeTarget) return nativeTarget;
        var shell = new WshShell();
        object? link = null;
        try
        {
            link = shell.CreateShortcut(itemPath);
            var shortcut = (IWshShortcut)link;
            string? target = shortcut.TargetPath?.Trim();
            if (string.IsNullOrEmpty(target))
                throw new IOException(Strings.Get("PathCopyNoTarget"));

            if (string.Equals(Path.GetFileName(target), "explorer.exe", StringComparison.OrdinalIgnoreCase))
            {
                string? argument = shortcut.Arguments?.Trim().Trim('"');
                if (!string.IsNullOrEmpty(argument) && Path.IsPathFullyQualified(argument) &&
                    argument.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !argument.Contains('"'))
                    return argument;
            }
            return target;
        }
        finally
        {
            if (link != null) Marshal.ReleaseComObject(link);
            Marshal.ReleaseComObject(shell);
        }
    }

    internal static void WriteClipboard(string text)
    {
        var data = new Forms.DataObject();
        data.SetData(Forms.DataFormats.UnicodeText, autoConvert: false, text);
        try { Forms.Clipboard.SetDataObject(data, copy: true, retryTimes: 4, retryDelay: 75); }
        catch (ExternalException ex) { throw new IOException(Strings.Get("PathCopyClipboardBusy"), ex); }
    }

    private static bool IsShortcut(string path) => Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase);

    private static Task<T> RunOnSta<T>(SemaphoreSlim slot, Func<T> work, string busyMessage)
    {
        if (!slot.Wait(0)) throw new IOException(Strings.Get(busyMessage));
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            T value = default!;
            Exception? error = null;
            try { value = work(); }
            catch (Exception ex) { error = ex; }
            finally { slot.Release(); }
            if (error == null) result.SetResult(value);
            else result.SetException(error);
        }) { IsBackground = true, Name = "Desktop Frames path copy" };
        try
        {
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch
        {
            slot.Release();
            throw;
        }
        return result.Task;
    }
}
