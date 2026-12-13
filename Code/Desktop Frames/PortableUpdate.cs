using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopFrames.Updates;

namespace Desktop_Frames;

internal static class PortableUpdate
{
    private static string Root => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    private static string Storage => Path.Combine(Root, UpdateContract.Storage);
    private static Version Current => typeof(App).Assembly.GetName().Version!;
    internal static bool TestShell { get; private set; }
    private static bool downloading;

    internal static bool HandleStartup(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--update-probe")
        {
            try
            {
                if (args.Contains("--fail-update-probe") || Current.ToString() != args[1])
                    throw new InvalidDataException("The desktop application failed its startup check.");
                _ = new Window { Content = new TextBlock { Text = Markdig.Markdown.ToHtml("Desktop Frames+") } };
                _ = Newtonsoft.Json.Linq.JObject.Parse("{}");
                Application.Current.Shutdown(0);
            }
            catch { Application.Current.Shutdown(1); }
            return true;
        }

        if (File.Exists(Path.Combine(Storage, "active.json")) || IsApplying())
        {
            MessageBox.Show("An update is in progress or needs recovery. Wait for it to finish before opening Desktop Frames+.",
                "Desktop Frames+ Update");
            Application.Current.Shutdown(1);
            return true;
        }
        if (!args.Contains("--update-test")) return false;

        TestShell = true;
        var resultFile = Path.Combine(Storage, "last-result.txt");
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = $"Desktop Frames+ {Current}", FontSize = 23, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Disposable update test. The signed update will appear when the local feed is ready.",
            Margin = new Thickness(0, 8, 0, 12), TextWrapping = TextWrapping.Wrap
        });
        if (File.Exists(resultFile))
            panel.Children.Add(new TextBlock { Text = File.ReadAllText(resultFile), TextWrapping = TextWrapping.Wrap });
        var window = new Window
        {
            Title = "Desktop Frames+ · Update test", Content = panel, Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brushes.White
        };
        Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
        Application.Current.MainWindow = window;
        window.Show();
        RemoteInfoManager.Initialize();
        return true;
    }

    private static bool IsApplying()
    {
        string gate = Path.Combine(Storage, "apply.lock");
        if (!File.Exists(gate)) return false;
        try { using var check = File.Open(gate, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return false; }
        catch (IOException) { return true; }
    }

    internal static Func<Task>? BuildAction(Uri feed, UpdateEnvelope? envelope, Version advertised)
    {
        if (envelope == null || !UpdateContract.IsDeveloperFeed(feed) ||
            !File.Exists(Path.Combine(Root, UpdateContract.TrustFile)) ||
            !UpdateContract.HelperFiles.All(file => File.Exists(Path.Combine(Root, file)))) return null;
        try
        {
            var package = UpdateContract.ReadSigned(envelope, File.ReadAllText(Path.Combine(Root, UpdateContract.TrustFile)), feed, Current);
            if (Version.Parse(package.Version) != advertised) throw new InvalidDataException("The signed and advertised update versions differ.");
            return () => DownloadAndRestart(feed, envelope, package);
        }
        catch (Exception ex)
        {
            LogManager.LogError(LogManager.LogCategory.Integration, "Developer update verification failed", ex);
            return null;
        }
    }

    private static async Task DownloadAndRestart(Uri feed, UpdateEnvelope envelope, UpdatePackage package)
    {
        if (downloading) return;
        downloading = true;
        try
        {
            UpdateContract.RejectLink(Root);
            UpdateContract.RejectLink(Storage);
            string transaction = Path.Combine(Storage, Guid.NewGuid().ToString("N"));
            string helperFolder = Path.Combine(transaction, "helper");
            Directory.CreateDirectory(helperFolder);
            string archive = Path.Combine(transaction, "package.zip");
            await Download(feed, package, archive);
            await Task.Run(() => UpdateContract.VerifyArchive(archive, package));

            if (!TestShell && (Framemanager.HasActivePortalDrops || OptionsFormManager.IsOptionsOpen))
                throw new InvalidOperationException("Finish the file copy and close Options before restarting for the update.");
            if (!TestShell && !NoteFramemanager.TryFlushPendingNotes(showError: true)) return;

            foreach (string name in UpdateContract.HelperFiles)
                File.Copy(UpdateContract.ManagedPath(Root, name), Path.Combine(helperFolder, name));

            using var desktop = Process.GetCurrentProcess();
            var request = new UpdateRequest(Root, desktop.Id, desktop.StartTime.ToUniversalTime().Ticks, package.Version, TestShell,
                TestShell && File.Exists(Path.Combine(Root, "developer_update_fail_probe.txt")),
                Environment.GetCommandLineArgs().Contains("--enable-cli", StringComparer.OrdinalIgnoreCase));
            UpdateContract.Write(Path.Combine(transaction, "request.json"), request);
            UpdateContract.Write(Path.Combine(transaction, "envelope.json"), envelope);
            var launcher = new ProcessStartInfo(Path.Combine(helperFolder, UpdateContract.Helper))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = helperFolder
            };
            launcher.ArgumentList.Add("apply");
            launcher.ArgumentList.Add(transaction);
            using var updater = Process.Start(launcher) ?? throw new IOException("The update helper could not start.");
            Application.Current.Shutdown();
        }
        finally { downloading = false; }
    }

    private static async Task Download(Uri feed, UpdatePackage package, string output)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !UpdateContract.Local(feed) };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2));
        Uri address = new(package.Url);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.MovedPermanently or HttpStatusCode.PermanentRedirect)
            {
                if (response.Headers.Location is not { } location ||
                    !UpdateContract.AllowedPackage(feed, address = new Uri(address, location), redirect: true))
                    throw new InvalidDataException("The package redirected to an unexpected location.");
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long length && length != package.Size)
                throw new InvalidDataException("The download length differs from the signed package.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using var file = File.Create(output);
            byte[] buffer = new byte[64 * 1024];
            long copied = 0;
            int bytes;
            while ((bytes = await input.ReadAsync(buffer.AsMemory(), timeout.Token)) != 0)
            {
                if ((copied += bytes) > package.Size) throw new InvalidDataException("The download exceeded the signed size.");
                await file.WriteAsync(buffer.AsMemory(0, bytes), timeout.Token);
            }
            return;
        }
        throw new InvalidDataException("Too many package redirects.");
    }
}
