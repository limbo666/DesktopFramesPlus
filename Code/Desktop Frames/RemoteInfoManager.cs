using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Reflection;
using Newtonsoft.Json;

namespace Desktop_Frames
{
    public static class RemoteInfoManager
    {
        // YOUR REAL GITHUB URL
        private const string MANIFEST_URL = "https://raw.githubusercontent.com/limbo666/DesktopFramesPlus/refs/heads/main/ngdfcs/getversion.json";

        private static bool _hasChecked = false;

        public static void Initialize()
        {
            if (_hasChecked) return;
            _hasChecked = true;

            // Run in background
            Task.Run(async () =>
            {
                string debugUrlFile = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "developer_repo.txt");

                // 3-second delay for dev testing, 25-second for production release
                if (System.IO.File.Exists(debugUrlFile))
                {
                    await Task.Delay(3000);
                }
                else
                {
                    await Task.Delay(25000);
                }

                await PerformCheck();
            });
        }

        private static async Task PerformCheck()
        {
            try
            {
                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopFrames/2.7"); // Identify app
                    client.Timeout = TimeSpan.FromSeconds(10);

                    string targetUrl = MANIFEST_URL;
                    string debugUrlFile = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "developer_repo.txt");

                    // OVERRIDE: Read secret URL and sanitize
                    if (System.IO.File.Exists(debugUrlFile))
                    {
                        try
                        {
                            string rawContent = System.IO.File.ReadAllText(debugUrlFile).Trim();

                            // Sanitize: Check if it's not empty and is a valid HTTP/HTTPS URL
                            if (!string.IsNullOrWhiteSpace(rawContent) &&
                                (rawContent.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                 rawContent.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                            {
                                targetUrl = rawContent;
                                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, $"RemoteInfoManager: Using validated developer repo.");
                            }
                            else
                            {
                                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General, "RemoteInfoManager: developer_repo.txt is empty or malformed. Falling back to default URL.");
                            }
                        }
                        catch (Exception ex)
                        {
                            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"RemoteInfoManager: Failed to read developer_repo.txt: {ex.Message}. Falling back to default URL.");
                        }
                    }

                    // Add Cache Buster
                    string urlWithNoCache = $"{targetUrl}?t={DateTime.Now.Ticks}";

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, $"RemoteInfoManager: Downloading manifest from {urlWithNoCache}");

                    string json = await client.GetStringAsync(urlWithNoCache);

                    if (string.IsNullOrWhiteSpace(json)) return;

                    var manifest = JsonConvert.DeserializeObject<RemoteManifest>(json);
                    if (manifest == null) return;

                    // 1. Process Updates & Killswitch
                    ProcessMeta(manifest.Meta);

                    // 2. Process Settings (Silent)
                    if (manifest.Settings != null)
                    {
                        if (manifest.Settings.EnableBackgroundLogging)
                            SettingsManager.EnableBackgroundValidationLogging = true;
                    }

                    // 3. Process Announcements (UI)
                    if (manifest.Announcements != null && manifest.Announcements.Count > 0)
                    {
                        foreach (var msg in manifest.Announcements)
                        {
                            if (ShouldShowMessage(msg))
                            {
                                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                                {
                                    // SHOW THE NOTIFICATION WINDOW
                                    NotificationFormManager.Show(msg);
                                });
                                break; // Show only one announcement per session
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Fail silently on network errors
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General, $"RemoteInfoManager Error: {ex.Message}");
            }
        }

        private static void ProcessMeta(RemoteMeta meta)
        {
            if (meta == null) return;

            if (meta.ForceKillSwitch)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(App.RequestShutdown);
                return;
            }

            // VERSION CHECK (4-Part Support: Major.Minor.Build.Revision)
            Version currentVer = Assembly.GetEntryAssembly().GetName().Version;

            if (Version.TryParse(meta.LatestVersion, out Version remoteVer))
            {
                // This comparison checks version
                if (remoteVer > currentVer)
                {
                    // Construct a fake "Announcement" for the update so we can reuse the UI
                    var updateMsg = new RemoteAnnouncement
                    {
                        Id = $"UPDATE_{remoteVer}", // Unique ID ensures they see it once/max count
                        Title = Strings.UpdateAvailable,
                        Body = $"A new version ({remoteVer}) is available.\nYou are currently using {currentVer}.",
                        Type = meta.CriticalUpdate ? "Alert" : "Info",
                        Link = !string.IsNullOrEmpty(meta.DownloadUrl) ? meta.DownloadUrl : "https://github.com/limbo666/DesktopFramesPlus/releases",
                        CanUserDismiss = !meta.CriticalUpdate,
                        MaxDisplayCount = meta.CriticalUpdate ? 50 : 3 // Nag more for critical
                    };

                    if (ShouldShowMessage(updateMsg))
                    {
                        System.Windows.Application.Current.Dispatcher.Invoke(() =>
                        {
                            NotificationFormManager.Show(updateMsg);
                        });
                    }
                }
            }
        }

        private static bool ShouldShowMessage(RemoteAnnouncement msg)
        {
            if (string.IsNullOrEmpty(msg.Id)) return false;

            // 1. Check Dismissal
            if (RegistryHelper.IsMessageDismissed(msg.Id)) return false;

            // 2. Check Max Count
            int currentCount = RegistryHelper.GetMessageDisplayCount(msg.Id);
            if (currentCount >= msg.MaxDisplayCount) return false;

            // 3. Check Version Targeting
            Version currentVer = Assembly.GetEntryAssembly().GetName().Version;

            if (Version.TryParse(msg.TargetVersionMin, out Version minVer) && currentVer < minVer) return false;
            if (Version.TryParse(msg.TargetVersionMax, out Version maxVer) && currentVer > maxVer) return false;

            return true;
        }
    }
}