using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Desktop_Frames;

namespace DesktopFrames.CommandLine;

internal static class CliIntegration
{
    private static CliHost? host;
    private static Dispatcher? ui;
    private static string installation = AppContext.BaseDirectory;

    private static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Desktop Frames Plus", "Integration", CliProtocol.InstallationKey(installation));

    internal static string LogPath => Path.Combine(DirectoryPath, "cli-history.jsonl");
    private static string OptionsPath => Path.Combine(DirectoryPath, "options.json");
    internal static string ClientPath => Path.Combine(installation, "dfp.exe");

    internal static bool Enabled { get; private set; }
    internal static bool HasClient => File.Exists(ClientPath);
    internal static bool Listening => host?.Listening == true;
    internal static bool HasLog => CliAudit.HasHistory(LogPath);

    internal static void Initialize(Dispatcher dispatcher, bool sessionOptIn)
    {
        ui = dispatcher;
        bool enabled = false;
        try
        {
            if (File.Exists(OptionsPath))
                enabled = JsonSerializer.Deserialize<LocalOptions>(File.ReadAllText(OptionsPath), CliProtocol.Json)?.Enabled == true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                $"CLI settings could not be loaded: {ex.Message}");
        }
        Apply(enabled || sessionOptIn);
    }

    internal static void SetEnabled(bool enabled)
    {
        Directory.CreateDirectory(DirectoryPath);
        string temporary = OptionsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new LocalOptions(enabled), CliProtocol.Json));
            File.Move(temporary, OptionsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        Apply(enabled);
    }

    private static void Apply(bool enabled)
    {
        Enabled = enabled;
        if (enabled && ui != null)
            host ??= new CliHost(ui, installation);
        else
            Stop();
    }

    internal static void Stop()
    {
        host?.Dispose();
        host = null;
    }

    internal static void DeleteLog() => CliAudit.DeleteHistory(LogPath);

    internal static string? ExistingLogPath() => File.Exists(LogPath) ? LogPath :
        File.Exists(LogPath + ".previous") ? LogPath + ".previous" : null;

    internal static async Task<bool> TestClientAsync()
    {
        if (!Enabled || !HasClient) return false;

        var start = new ProcessStartInfo(ClientPath)
        {
            WorkingDirectory = installation,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("status");
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) return false;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            await errors;
            var response = JsonSerializer.Deserialize<CliResponse>(await output, CliProtocol.Json);
            return process.ExitCode == 0 && response?.Ok == true;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return false;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or
                                   InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private sealed record LocalOptions(bool Enabled);
}
