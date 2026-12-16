using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Reflection;
using Newtonsoft.Json;
using DesktopFrames.Updates;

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
                                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Integration, $"RemoteInfoManager: Using validated developer repo.");
                            }
                            else
                            {
                                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration, "RemoteInfoManager: developer_repo.txt is empty or malformed. Falling back to default URL.");
                            }
                        }
                        catch (Exception ex)
                        {
                            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration, $"RemoteInfoManager: Failed to read developer_repo.txt: {ex.Message}. Falling back to default URL.");
                        }
                    }

                    // Add Cache Buster
                    var target = new Uri(targetUrl);
                    if (PortableUpdate.TestShell && !UpdateContract.IsDeveloperFeed(target)) return;
                    var request = new UriBuilder(target);
                    string query = request.Query.TrimStart('?');
                    request.Query = (query.Length == 0 ? "" : query + "&") + $"t={DateTime.Now.Ticks}";


                    string json = await client.GetStringAsync(request.Uri);

                    if (string.IsNullOrWhiteSpace(json)) return;

                    var manifest = JsonConvert.DeserializeObject<RemoteManifest>(json);
                    if (manifest == null) return;

                    // 1. Process Updates & Killswitch
                    Func<Task>? install = null;
                    if (Version.TryParse(manifest.Meta?.LatestVersion, out var advertised))
                    {
                        try { install = PortableUpdate.BuildAction(target, JsonConvert.DeserializeObject<DeveloperUpdateFeed>(json)?.UpdatePackage, advertised); }
                        catch (JsonException) { } // Legacy notices still work if the optional package is malformed.
                    }
                    ProcessMeta(manifest.Meta, install);

                    // 3. Process Announcements (UI)
                    if (!PortableUpdate.TestShell && manifest.Announcements != null && manifest.Announcements.Count > 0)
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
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration, $"RemoteInfoManager Error: {ex.Message}");
            }
        }

        private sealed class DeveloperUpdateFeed
        {
            public UpdateEnvelope? UpdatePackage { get; set; }
        }

        private static void ProcessMeta(RemoteMeta meta, Func<Task>? install)
        {
            if (meta == null) return;

            if (meta.ForceKillSwitch && !PortableUpdate.TestShell)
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

                    if (PortableUpdate.TestShell || ShouldShowMessage(updateMsg))
                    {
                        System.Windows.Application.Current.Dispatcher.Invoke(() =>
                        {
                            if (install == null) NotificationFormManager.Show(updateMsg);
                            else new NotificationFormManager(updateMsg, install).Show();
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
