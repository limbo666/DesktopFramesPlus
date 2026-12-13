using System;
using System.IO;
using System.Linq;
using System.Windows;
using Desktop_Frames;
using Desktop_Frames.Layouts;
using Newtonsoft.Json.Linq;

namespace DesktopFrames.CommandLine;

internal static partial class CliWorkspaceCommands
{
    private static CliResponse DesktopFrames(CliRequest request, string action)
    {
        NoInput(request);
        var desktop = CliDesktopVisibility.ReadDesktop();
        var frames = Application.Current.Windows.OfType<NonActivatingWindow>()
            .Where(window => window.Tag is string id && id.Length > 0).ToArray();
        if (action != "status" && Framemanager.AreFramesGloballyHidden != (action == "hide"))
        {
            if (!desktop.IsOnInputDesktop)
                throw new OrganizerRuleConflictException("The Windows desktop is unavailable in the current session.");
            if (frames.Any(LayoutManager.IsEditing))
                throw new OrganizerRuleConflictException("A frame is being moved or resized. Wait for the edit to finish and retry.");
            EnsureWorkspaceIdle();
            if (action == "hide") Framemanager.ForceHideFrames();
            else Framemanager.WakeUpFrames();
            TrayManager.Instance?.UpdateTrayIcon();
        }

        return Ok(new
        {
            Profile = ActiveProfile, Desktop = desktop.State, desktop.IsOnInputDesktop,
            GloballyHidden = Framemanager.AreFramesGloballyHidden,
            VisibleFrames = frames.Count(window => CliDesktopVisibility.ReadFrame(desktop, window).VisibleOnDesktop),
            TransitioningFrames = frames.Count(window => window.IsGlobalVisibilityTransitionActive)
        });
    }

    private static CliResponse DesktopIcons(CliRequest request, string action)
    {
        NoInput(request);
        bool? visible = DesktopIconManager.ReadDesktopIconVisibility();
        if (action != "status")
        {
            if (!CliDesktopVisibility.ReadDesktop().IsOnInputDesktop || visible == null)
                throw new OrganizerRuleConflictException("The Windows desktop is unavailable in the current session.");
            bool requested = action == "show";
            DesktopIconManager.SetDesktopIconsVisible(requested);
            visible = DesktopIconManager.ReadDesktopIconVisibility();
            if (visible != requested)
                throw new OrganizerRuleConflictException("Windows did not apply the requested icon visibility.");
        }
        return Ok(new
        {
            Profile = ActiveProfile, Available = visible.HasValue, Visible = visible,
            SettingsManager.HideDesktopElementsOnStart, SettingsManager.HideDesktopElementsOnAllFramesHide,
            SettingsManager.ShowDesktopDot, FramesGloballyHidden = Framemanager.AreFramesGloballyHidden
        });
    }

    private static CliResponse FrameAutoRoll(CliRequest request, string id, string action)
    {
        var frame = FindFrame(id);
        if (action == "status") NoInput(request);
        else
        {
            var input = Input<RevisionScope>(request);
            RequireProfile(input);
            EnsureWorkspaceIdle(id);
            frame = FindFrame(id);
            RequireRevision(input.Revision, frame.Revision);
            bool enabled = action == "enable";
            if (True(frame.Data["AutoRoll"]) != enabled)
            {
                Persist(frame, "AutoRoll", new JValue(enabled ? "true" : "false"));
                Framemanager.ApplyFrameAutoRoll(id, FindWindow(id), enabled);
                frame = FindFrame(id);
            }
        }
        return Ok(new
        {
            Profile = ActiveProfile, frame.Id, frame.Revision, Enabled = True(frame.Data["AutoRoll"]),
            ManuallyRolled = True(frame.Data["IsRolled"]), AutoRolled = Framemanager.IsFrameAutoRolled(id),
            DelaySeconds = SettingsManager.AutoRollTime
        });
    }

    private static object FrameDeletionPreview(FrameRecord frame) => new
    {
        Profile = ActiveProfile, frame.Id, frame.Type, Title = frame.Data["Title"]?.ToString(), frame.Revision,
        Locked = True(frame.Data["IsLocked"]), WouldCreateProfileBackup = true, WouldDeleteTargetFiles = false
    };

    private static CliResponse DeleteFrame(CliRequest request, string id)
    {
        var input = Input<FrameDeletion>(request);
        RequireProfile(input);
        if (!input.Confirm) throw new ArgumentException("Set confirm to true after reviewing frame delete-preview.");
        EnsureWorkspaceIdle(id);
        var frame = FindFrame(id);
        RequireRevision(input.Revision, frame.Revision);
        if (True(frame.Data["IsLocked"]))
            throw new OrganizerRuleConflictException("Unlock the frame explicitly before deleting it.");

        string profile = ProfileManager.CurrentProfileDir;
        FrameDataManager.SaveFrameData();
        string backup = ProfileBackupStorage.Create(profile,
            $"Before CLI frame deletion {DateTime.Now:yyyy-MM-dd HHmmssfff}",
            message => LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration, message));
        var backedUpFrames = JsonData.FrameList(ProfileBackupStorage.ReadFrames(backup, profile));
        if (!backedUpFrames.OfType<JObject>().Any(record => record["Id"]?.ToString() == frame.Id))
            throw new IOException("The profile backup does not contain the frame. Nothing was deleted.");

        var frames = FrameDataManager.FrameData;
        int index = frames.FindIndex(item => ReferenceEquals(item, frame.Raw));
        if (index < 0) throw new OrganizerRuleConflictException("The frame is no longer available.");
        frames.RemoveAt(index);
        try { FrameDataManager.SaveFrameData(); }
        catch
        {
            frames.Insert(index, frame.Raw);
            throw;
        }
        Framemanager.CloseDeletedFrame(frame.Raw, frame.Id);
        return Ok(new { Profile = ActiveProfile, frame.Id, Deleted = true, Backup = backup, TargetFilesDeleted = false });
    }

    private sealed class FrameDeletion : RevisionScope
    {
        public bool Confirm { get; set; }
    }
}
