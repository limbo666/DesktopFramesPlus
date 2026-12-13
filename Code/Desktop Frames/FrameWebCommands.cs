using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal enum FrameWebAction { Open, Get, Post }

internal static class FrameWebCommands
{
    internal const int MaxAddressLength = 2048;
    internal const int MaxBodyLength = 4096;
    internal static bool IsRequest(FrameWebAction? action) => action is FrameWebAction.Get or FrameWebAction.Post;
    internal static bool NeedsConfirmation(FrameWebAction action, bool? setting) =>
        setting ?? (action == FrameWebAction.Post);
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseDefaultCredentials = false,
        MaxConnectionsPerServer = 4,
        MaxResponseHeadersLength = 16
    }) { Timeout = TimeSpan.FromSeconds(10) };

    internal static Uri? Address(string? text, FrameWebAction action) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= MaxAddressLength &&
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.IsWellFormedOriginalString() && uri.Scheme is "http" or "https" &&
        uri.Host.Length > 0 && uri.UserInfo.Length == 0 &&
        (action == FrameWebAction.Open || uri.Fragment.Length == 0) ? uri : null;

    internal static bool IsValidBody(string? body)
    {
        if (body?.Length > MaxBodyLength) return false;
        if (string.IsNullOrWhiteSpace(body)) return true;
        try { using var json = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 }); return true; }
        catch (JsonException) { return false; }
    }

    internal static async Task RunAsync(FrameWebAction action, FrameCommandItem command)
    {
        Uri uri = Address(command.Target, action) ?? throw new InvalidOperationException(Strings.Get("CommandWebInvalidUrl"));
        if (action == FrameWebAction.Open)
        {
            using var browser = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
            return;
        }

        string title = Strings.Get(action == FrameWebAction.Get ? "CommandWebGet" : "CommandWebPost");
        if (NeedsConfirmation(action, command.ConfirmBeforeSending))
        {
            string destination = uri.GetLeftPart(UriPartial.Path);
            if (destination.Length > 180) destination = destination[..179] + "…";
            string prompt = Strings.Get(action == FrameWebAction.Post ? "CommandWebConfirmPost" : "CommandWebConfirmGet", destination);
            if (!MessageBoxesManager.ShowActionConfirmation(prompt, title, Strings.Get("CommandWebSend")))
                return;
        }

        int status = await SendAsync(action, uri, command.Body);
        if (command.ShowResult == false)
        {
            if (status is < 200 or >= 300)
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.UI, $"Custom {action} returned HTTP {status}.");
            return;
        }
        string result = Strings.Get("CommandWebStatus", status);
        if (status is >= 200 and < 300)
            MessageBoxesManager.ShowAutoClosingMessageBoxForm(result, title, 2200);
        else
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(result, title);
    }

    internal static async Task<int> SendAsync(FrameWebAction action, Uri uri, string? body, CancellationToken cancellation = default)
    {
        if (action is not (FrameWebAction.Get or FrameWebAction.Post) || Address(uri.AbsoluteUri, action) == null)
            throw new InvalidOperationException(Strings.Get("CommandWebInvalidUrl"));
        if (action == FrameWebAction.Post && !IsValidBody(body))
            throw new InvalidOperationException(Strings.Get("CommandWebInvalidBody"));
        using var request = new HttpRequestMessage(action == FrameWebAction.Get ? HttpMethod.Get : HttpMethod.Post, uri);
        if (action == FrameWebAction.Post && !string.IsNullOrWhiteSpace(body))
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        try
        {
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation)
                .ConfigureAwait(false);
            return (int)response.StatusCode;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new TimeoutException(Strings.Get("CommandWebTimeout"));
        }
        catch (HttpRequestException)
        {
            // Endpoints and request bodies can contain private values. Keep them out of the application log.
            throw new InvalidOperationException(Strings.Get("CommandWebConnectionError"));
        }
    }
}
