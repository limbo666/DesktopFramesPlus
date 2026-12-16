using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public static partial class Framemanager
    {
        private static bool hiddenByIdle;
        internal static bool AreFramesGloballyHidden => _areFramesAutoHidden;

        public static void ForceHideFrames() => HideFrames(idle: false);

        private static void HideFrames(bool idle)
        {
            IconHoverAnimation.Reset();
            var frames = Application.Current.Windows.OfType<NonActivatingWindow>()
                .Where(frame => frame.Visibility == Visibility.Visible && !FramePeek.IsActive(frame)).ToArray();
            if (idle && frames.Length == 0) return;

            int sequence = ++_hideSequenceId;
            hiddenByIdle = idle;
            _areFramesAutoHidden = true;
            _masterAutoHideTimer?.Stop();
            if (!idle && SettingsManager.HideDesktopElementsOnAllFramesHide)
                DesktopIconManager.SetDesktopIconsVisible(false);

            int remaining = frames.Length;
            void OnFrameHidden()
            {
                if (--remaining == 0 && sequence == _hideSequenceId && idle &&
                    SettingsManager.HideDesktopElementsOnAllFramesHide)
                    DesktopIconManager.SetDesktopIconsVisible(false);
            }

            var effect = idle ? SettingsManager.IdleFrameVisibilityEffect : SettingsManager.TrayFrameVisibilityEffect;
            foreach (var frame in frames)
                FrameVisibilityTransition.Run(frame, show: false, effect, idle, SettingsManager.HideFlashEffect, OnFrameHidden);

            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate,
                $"Global frame hide requested ({(idle ? "idle" : "tray")}, {effect}).");
        }

        public static void InitializeAutoHideTimer()
        {
            if (_masterAutoHideTimer == null)
            {
                _masterAutoHideTimer = new DispatcherTimer();
                _masterAutoHideTimer.Tick += (s, e) => ExecuteAutoHideSequence();
            }
            ResetAutoHideTimer();
        }

        public static void ResetAutoHideTimer()
        {
            if (_masterAutoHideTimer == null) return;
            _masterAutoHideTimer.Stop();
            if (!_areFramesAutoHidden && SettingsManager.AutoHideFrames && SettingsManager.AutoHideTime > 0)
            {
                _masterAutoHideTimer.Interval = TimeSpan.FromSeconds(SettingsManager.AutoHideTime);
                _masterAutoHideTimer.Start();
            }
        }

        public static void WakeUpFrames()
        {
            bool restoreGlobalHide = _areFramesAutoHidden;
            _hideSequenceId++;
            _areFramesAutoHidden = false;
            ResetAutoHideTimer();

            if (restoreGlobalHide && SettingsManager.HideDesktopElementsOnAllFramesHide && !SettingsManager.HideDesktopElementsOnStart)
                DesktopIconManager.SetDesktopIconsVisible(true);

            var frames = Application.Current.Windows.OfType<NonActivatingWindow>().ToArray();
            if (!restoreGlobalHide)
            {
                foreach (var frame in frames) frame.WakeFromIdleFade();
                return;
            }

            var effect = hiddenByIdle ? SettingsManager.IdleFrameVisibilityEffect : SettingsManager.TrayFrameVisibilityEffect;
            foreach (var frame in frames)
            {
                if (FramePeek.IsActive(frame)) continue;
                if (frame.Tag is string id && FrameDataManager.FindFrameById(id) is { } data &&
                    string.Equals(ReadFrameSetting(data, "IsHidden"), "true", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (frame.IsVisible && frame.Opacity > 0 && !frame.IsGlobalVisibilityTransitionActive)
                {
                    frame.WakeFromIdleFade();
                    continue;
                }
                FrameVisibilityTransition.Run(frame, show: true, effect, hiddenByIdle);
            }
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.FrameUpdate, "Global frame wake requested.");
        }

        internal static void RestoreWidgetTintAfterReveal(NonActivatingWindow frame)
        {
            if (frame.IsVisible && !frame.IsMouseOver && SettingsManager.ApplyTintToIcons &&
                frame.Tag is string id && _activePlugins.ContainsKey(id))
                frame.Opacity = Math.Max(0.2, SettingsManager.TintValue / 100.0);
        }

        private static void ExecuteAutoHideSequence()
        {
            _masterAutoHideTimer?.Stop();
            if (_areFramesAutoHidden) return;

            bool isDialogOpen = Application.Current.Windows.OfType<Window>().Any(w =>
                w.Visibility == Visibility.Visible && w is not NonActivatingWindow && w.Width > 0 &&
                !string.IsNullOrWhiteSpace(w.Title));

            if (isDialogOpen)
            {
                ResetAutoHideTimer();
                return;
            }

            HideFrames(idle: true);
        }
    }
}
