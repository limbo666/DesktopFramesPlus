using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

public static partial class Framemanager
{
    private sealed record PortalDropOperation(PortalFramemanager Portal, CancellationTokenSource Cancellation);
    private static readonly Dictionary<NonActivatingWindow, PortalDropOperation> PortalDropsInProgress = new();
    internal static bool HasActivePortalDrops => PortalDropsInProgress.Count > 0;

    private static bool TryBeginPortalDrop(NonActivatingWindow window, out string destination)
    {
        destination = "";
        if (PortalDropsInProgress.ContainsKey(window))
        {
            ShowPortalToast(window, Strings.Get("PortalDropBusy"));
            return false;
        }

        string? id = window.Tag?.ToString();
        var portal = id == null ? null : _portalFrames
            .FirstOrDefault(entry => entry.Key?.Id?.ToString() == id).Value;
        if (portal == null || string.IsNullOrWhiteSpace(portal.CurrentFolder))
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgNoPortalDestination, Strings.DlgError);
            return false;
        }

        try { destination = Path.GetFullPath(portal.CurrentFolder); }
        catch (Exception ex) when (PortalDropCopy.IsFileError(ex))
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgAddItemFailed", portal.CurrentFolder, ex.Message), Strings.DlgError);
            return false;
        }
        PortalDropsInProgress.Add(window, new(portal, new CancellationTokenSource()));
        return true;
    }

    private static async Task<bool> CompletePortalDropAsync(NonActivatingWindow window, string destination, string[] paths)
    {
        var operation = PortalDropsInProgress[window];
        using var cancellation = operation.Cancellation;
        operation.Portal.SetCopyStatus(Strings.Get("PortalDropWorking"), () =>
        {
            if (!MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.Get("PortalDropCancelConfirm"),
                    Strings.Get("PortalDropCancelTitle"))) return;
            // The confirmation dialog runs a nested dispatcher. The copy may have completed meanwhile.
            if (!PortalDropsInProgress.TryGetValue(window, out var current) || !ReferenceEquals(current, operation)) return;
            cancellation.Cancel();
            operation.Portal.SetCopyStatus(Strings.Get("PortalDropCancelling"));
        });
        PortalDropCopy.Result? result = null;
        string? error = null;
        try
        {
            result = await Task.Run(() => PortalDropCopy.Copy(destination, paths, cancellation.Token)).ConfigureAwait(false);
        }
        catch (Exception ex) when (PortalDropCopy.IsFileError(ex))
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Portals, $"Portal drop failed: {ex.Message}");
            error = ex.Message;
        }

        if (result != null)
        {
            foreach (var failure in result.Failures)
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Portals,
                    $"Portal copy failed for '{failure.Source}' into '{destination}': {failure.Reason}");
            if (result.Failures.Count > 0)
            {
                var first = result.Failures[0];
                error = Strings.Get("PortalDropReport", destination, result.Copied, result.Failures.Count, first.Source, first.Reason);
                if (result.Cancelled) error = Strings.Get("PortalDropCancelled", result.Copied) + Environment.NewLine + error;
            }
        }

        try
        {
            await window.Dispatcher.InvokeAsync(() =>
            {
                PortalDropsInProgress.Remove(window);
                operation.Portal.SetCopyStatus(null);
                if (error != null) MessageBoxesManager.ShowOKOnlyMessageBoxForm(error, Strings.DlgError);
                else if (window.IsVisible && result != null)
                    ShowPortalToast(window, Strings.Get(result.Cancelled ? "PortalDropCancelled" : "PortalDropCopied", result.Copied));
            }).Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (window.Dispatcher.HasShutdownStarted) { }
        return error == null && result is { Cancelled: false, Copied: > 0 };
    }
}
