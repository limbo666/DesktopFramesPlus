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

    private static string IntegrationRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Desktop Frames Plus", "Integration");

    private static string DirectoryPath => Path.Combine(IntegrationRoot, CliProtocol.InstallationKey(installation));
    internal static string LogPath => HistoryFor(IntegrationRoot, installation);
    internal static string RecoveredLogPath => CliAudit.RecoveredPath(LogPath);
    private static string OptionsPath => Path.Combine(DirectoryPath, "options.json");
    internal static string ClientPath => Path.Combine(installation, "dfp.exe");

    internal static bool Enabled { get; private set; }
    internal static bool HasClient => File.Exists(ClientPath);
    internal static bool Listening => host?.Listening == true;
    internal static bool HasLog => CliAudit.HasHistory(LogPath);
    internal static bool HasRecoveredLog => File.Exists(RecoveredLogPath);

    internal static CliAudit.RecoveryResult RecoverHistory(string previousInstallation)
    {
        var result = RecoverHistory(IntegrationRoot, installation, previousInstallation);
        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Integration,
            $"Recovered {result.Added} CLI history entries into this installation; {result.Skipped} unreadable entries skipped.");
        return result;
    }

    internal static CliAudit.RecoveryResult RecoverHistory(string root, string currentInstallation, string previousInstallation)
    {
        string previous = previousInstallation.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(previous) || previous.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            previous.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new ArgumentException(Desktop_Frames.Localization.Strings.Get("CliRecoveryInvalidPath"));
        return CliAudit.RecoverHistory(HistoryFor(root, previous), HistoryFor(root, currentInstallation));
    }

    private static string HistoryFor(string root, string folder) =>
        Path.Combine(root, CliProtocol.InstallationKey(folder), "cli-history.jsonl");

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
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Integration,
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

    internal sealed record ClientTestResult(bool Connected, Version? ClientVersion = null);

    internal static Version? ReadInstalledClientVersion()
    {
        if (!HasClient) return null;
        try
        {
            string? version = FileVersionInfo.GetVersionInfo(ClientPath).FileVersion;
            return Version.TryParse(version, out var parsed) ? parsed : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    internal static async Task<ClientTestResult> TestClientAsync()
    {
        if (!Enabled || !HasClient) return new(false);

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
            if (!process.Start()) return new(false);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            await errors;
            var response = JsonSerializer.Deserialize<CliResponse>(await output, CliProtocol.Json);
            Version? version = null;
            if (response?.Data is JsonElement { ValueKind: JsonValueKind.Object } data &&
                data.TryGetProperty("clientVersion", out JsonElement reported) && reported.ValueKind == JsonValueKind.String)
                Version.TryParse(reported.GetString(), out version);
            return new(process.ExitCode == 0 && response?.Ok == true, version);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return new(false);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or
                                   InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new(false);
        }
    }

    private sealed record LocalOptions(bool Enabled);
}
