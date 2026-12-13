using DesktopFrames;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Desktop_Frames.Localization;

namespace Desktop_Frames
{
    public partial class App : Application
    {
        private TrayManager _trayManager;
        private TargetChecker _targetChecker;
        private static bool _desktopIsShown = false;
        private static Mutex _mutex;
        private const string UNIQUE_APP_NAME = "Global\\DesktopFramesPlus_Mutex_UniqueId_v2";



        private void Application_Startup(object sender, StartupEventArgs e)
        {
            if (PortableUpdate.HandleStartup(e.Args)) return;
            var appOptions = AppOptionsStore.Current.Load();
            bool isNewInstance;
            try { _mutex = new Mutex(false, UNIQUE_APP_NAME, out isNewInstance); }
            catch (Exception ex) when (AppOptionsStore.IsStorageError(ex))
            {
                MessageBox.Show(Strings.Get("MsgProfileSystemError", ex.Message), Strings.DlgError);
                Shutdown();
                return;
            }
            if (!isNewInstance && !appOptions.AllowsMultipleInstances)
            {
                // --- DEBUGGING GHOSTS START ---
                try
                {
                    string debugLog = $"[{DateTime.Now}] Instance 2 Started.\n";
                    debugLog += $"Args (e.Args): {string.Join(" | ", e.Args)}\n";
                    debugLog += $"Args (Environment): {string.Join(" | ", Environment.GetCommandLineArgs())}\n";

                    bool isDrawCommand = e.Args.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0)
                                         || Environment.GetCommandLineArgs().Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isDrawCommand)
                    {
                        RegistryHelper.WriteTrigger($"CMD_DRAW|{Guid.NewGuid()}");
                    }
                    else
                    {
                        RegistryHelper.WriteTrigger(null);
                    }
                }
                catch { }
                // --- DEBUGGING GHOSTS END ---

                Shutdown();
                return;
            }
            // --- SINGLE INSTANCE PROTECTION END ---

            try
            {
                ProfileManager.Initialize();
                System.IO.Directory.SetCurrentDirectory(ProfileManager.CurrentProfileDir);
                SettingsManager.LoadSettings();
                Strings.SetLanguage(SettingsManager.Language);
                if (isNewInstance && SettingsManager.DeletePreviousLogOnStart)
                    LogManager.ClearAtStartup();
                // --- NEW: Sanitize Registry on Startup ---
                RegistryHelper.DeleteTrigger();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup,
                    $"Starting Desktop Frames+ {typeof(App).Assembly.GetName().Version}. Profile '{ProfileManager.CurrentProfileName}', runtime {Environment.Version}, Newtonsoft.Json {typeof(JToken).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]}.");

                // 3. Continue Normal Startup
                {
                    // --- NEW: Self-Heal Context Menu Path ---
                    // Ensures the registry key points to the current EXE location
                    RegistryHelper.RefreshContextMenuPath();

                    // Initialize InterCore system
                    InterCore.Initialize();

                    // --- CHAMELEON ENGINE ---
                    WallpaperColorManager.Initialize();
                    // --- AUTO-ORGANIZE ENGINE ---
                    AutoOrganizeManager.Initialize();
                    WallpaperColorManager.WallpaperColorChanged += (s, ev) =>
                    {
                        // Magically update all visuals live when Windows wallpaper changes
                        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            Utility.UpdateFrameVisuals();
                        }));
                    };

                    // Initialize TrayManager BEFORE frames
                    _trayManager = new TrayManager();
                    _trayManager.InitializeTray();


         

                    // Initialize TargetChecker
                    _targetChecker = new TargetChecker(1000);
                    _targetChecker.Start();

                    // Start the Background Icon Loader Engine
                    LazyIconLoader.Start();

                    // Load frames (Now loads from Profile/frames.json)
                    Framemanager.LoadAndCreateFrames(_targetChecker, animateStartup: true);
                    NoteAlarms.LoadActiveProfile();

                    // --- PRODUCTION START LOGIC ---
                    if (SettingsManager.EnableProfileAutomation)
                    {
                        AutomationManager.Start();
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup, "Startup: Profile Automation Engine ignited.");
                    }

                    // Ensure UI reflects the current state of profiles and automation
                    _trayManager.UpdateProfilesMenu();
                    _trayManager.UpdateTrayIcon();
                    _trayManager.UpdateHiddenFramesMenu();

                    // Initialize global hotkey monitoring
                    try
                    {
                        GlobalHotkeyManager.WindowsPlusDDetected += OnWindowsPlusDDetected;
                        GlobalHotkeyManager.StartMonitoring();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Startup,
                            "GlobalHotkeyManager: Successfully initialized hotkey monitoring");
                    }
                    catch (System.Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Startup,
                            $"GlobalHotkeyManager: Failed to initialize: {ex.Message}");
                    }



                    // --- NEW: Start Desktop Double-Click Listener ---
                    try
                    {
                        DesktopMouseHook.Start();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Startup, "DesktopMouseHook started.");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Startup, $"Failed to start DesktopMouseHook: {ex.Message}");
                    }



                    UsageStatistics.Initialize(Dispatcher, AppContext.BaseDirectory);
                    DesktopFrames.CommandLine.CliIntegration.Initialize(Dispatcher,
                        e.Args.Contains("--enable-cli", StringComparer.OrdinalIgnoreCase));
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup,
                        $"Workspace ready. Profile '{ProfileManager.CurrentProfileName}', {FrameDataManager.FrameData.Count} saved frames.");

                    if (!appOptions.CanWrite)
                        Dispatcher.BeginInvoke(new Action(() => MessageBoxesManager.ShowOKOnlyMessageBoxForm(
                            Strings.Get("MsgAppOptionsFallback"), Strings.DlgError)));
                    if (appOptions.RecoveryNotice != null)
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Settings,
                            $"AppOptions startup recovery: {appOptions.RecoveryNotice}");
                    // --- NEW: Direct Draw Mode Check ---
                    // If this MAIN instance was started via Context Menu, trigger draw mode now.
                    // Use the same robust check as above.
                    var allArgs = Environment.GetCommandLineArgs();
                    bool isDrawStartup = e.Args.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0)
                                         || allArgs.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isDrawStartup)
                    {
                        // Wait 500ms for UI to settle, then draw
                        Task.Delay(500).ContinueWith(t => Dispatcher.Invoke(() => Framemanager.StartDrawMode()));
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.LogError(LogManager.LogCategory.Startup, "Desktop Frames+ could not complete startup", ex);
                MessageBox.Show($"Critical Startup Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }

        internal static void RequestShutdown()
        {
            if (NoteFramemanager.TryFlushPendingNotes(showError: true))
                Current.Shutdown();
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            base.OnSessionEnding(e);
            if (!e.Cancel && !NoteFramemanager.TryFlushPendingNotes())
                e.Cancel = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (PortableUpdate.TestShell || Environment.GetCommandLineArgs().Contains("--update-probe"))
            {
                base.OnExit(e);
                return;
            }
            NoteAlarms.Stop();
            DesktopFrames.CommandLine.CliIntegration.Stop();
            UsageStatistics.Stop();
            AutoOrganizeManager.Stop();
            InterCore.Cleanup();
            try
            {
                GlobalHotkeyManager.StopMonitoring();
            }
            catch { }

            // --- NEW: Stop Desktop Double-Click Listener ---
            try
            {
                DesktopMouseHook.Stop();
            }
            catch { }

            _trayManager?.Dispose();
            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Startup, "Desktop Frames+ stopped.");
            LogManager.FlushAsync().Wait(TimeSpan.FromMilliseconds(750));
            _mutex?.Dispose();
            base.OnExit(e);
        }

        private static void OnWindowsPlusDDetected(object sender, System.EventArgs e)
        {
            try
            {
                _desktopIsShown = !_desktopIsShown;
                if (_desktopIsShown)
                {
                    var restoreTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(800)
                    };
                    restoreTimer.Tick += (timerSender, timerArgs) =>
                    {
                        restoreTimer.Stop();
                        RestoreAllframeWindows();
                    };
                    restoreTimer.Start();
                }

                var resetTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(10)
                };
                resetTimer.Tick += (timerSender, timerArgs) =>
                {
                    resetTimer.Stop();
                    _desktopIsShown = false;
                };
                resetTimer.Start();
            }
            catch { }
        }

        private static void RestoreAllframeWindows()
        {
            try
            {
                var frameWindows = System.Windows.Application.Current.Windows
                    .OfType<NonActivatingWindow>()
                    .ToList();

                foreach (var frameWindow in frameWindows)
                {
                    try
                    {
                        if (frameWindow.WindowState == WindowState.Minimized)
                            frameWindow.WindowState = WindowState.Normal;

                        if (!frameWindow.IsVisible)
                            frameWindow.Show();

                        frameWindow.Topmost = true;
                        frameWindow.Topmost = false;
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
