using System;
using System.IO;
using System.Diagnostics;
using Desktop_Frames;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DesktopFrames.CommandLine;

internal sealed class CliHost : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly string pipeName;
    private readonly CancellationTokenSource shutdown = new();
    private readonly Task listener;
    private volatile bool listening;
    private int disposed;
    internal bool Listening => listening;

    internal CliHost(Dispatcher dispatcher, string installationDirectory)
    {
        this.dispatcher = dispatcher;
        pipeName = CliProtocol.PipeName(installationDirectory);
        var cancellation = shutdown.Token;
        listener = Task.Run(() => ListenAsync(cancellation));
    }

    private async Task ListenAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                listening = true;
                await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(30));
                await ServeAsync(pipe, requestTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (cancellation.IsCancellationRequested)
                {
                    listening = false;
                    return;
                }
            }
            catch (Exception ex)
            {
                listening = false;
                Desktop_Frames.LogManager.Log(Desktop_Frames.LogManager.LogLevel.Warn,
                    Desktop_Frames.LogManager.LogCategory.General, $"CLI listener: {ex.Message}");
                try { await Task.Delay(500, cancellation).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken cancellation)
    {
        CliResponse response;
        CliRequest? request = null;
        var clock = Stopwatch.StartNew();
        string profile = ProfileManager.CurrentProfileName;
        try
        {
            request = await CliProtocol.ReadAsync<CliRequest>(pipe, cancellation).ConfigureAwait(false);
            response = await CliCommands.ExecuteAsync(request, dispatcher, cancellation).ConfigureAwait(false);
        }
        catch (JsonException ex) { response = CliResponse.Failure("invalid_json", ex.Message); }
        catch (ArgumentException ex) { response = CliResponse.Failure("invalid_argument", ex.Message); }
        catch (Desktop_Frames.OrganizerRuleConflictException ex) { response = CliResponse.Failure("conflict", ex.Message); }
        catch (InvalidDataException ex) { response = CliResponse.Failure("invalid_data", ex.Message); }
        catch (UnauthorizedAccessException ex) { response = CliResponse.Failure("access_denied", ex.Message); }
        catch (IOException ex) when (ex is not EndOfStreamException) { response = CliResponse.Failure("io_error", ex.Message); }
        catch (EndOfStreamException) { return; }
        catch (OperationCanceledException)
        {
            if (request != null) CliAudit.Write(CliIntegration.LogPath, request, profile, "cancelled", clock.ElapsedMilliseconds);
            return;
        }
        catch (Exception ex)
        {
            Desktop_Frames.LogManager.Log(Desktop_Frames.LogManager.LogLevel.Error,
                Desktop_Frames.LogManager.LogCategory.General, $"CLI command failed: {ex.Message}");
            response = CliResponse.Failure("internal_error", "The command could not be completed.");
        }

        string outcome = response.Ok ? "ok" : response.Error!.Code;
        try { await CliProtocol.WriteAsync(pipe, response, cancellation).ConfigureAwait(false); }
        catch (InvalidDataException)
        {
            outcome = "response_too_large";
            await CliProtocol.WriteAsync(pipe, CliResponse.Failure(outcome,
                "The result exceeds 2 MiB. Preview a smaller list of files."), cancellation).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            outcome = "response_disconnected";
            throw;
        }
        finally
        {
            CliAudit.Write(CliIntegration.LogPath, request, profile, outcome, clock.ElapsedMilliseconds);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        listening = false;
        shutdown.Cancel();
        _ = listener.ContinueWith(_ => shutdown.Dispose(), TaskScheduler.Default);
    }
}
