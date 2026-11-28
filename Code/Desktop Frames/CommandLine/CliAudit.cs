using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Desktop_Frames;

namespace DesktopFrames.CommandLine;

internal static class CliAudit
{
    private const long MaxLogBytes = 512 * 1024;
    private static readonly object Gate = new();

    internal static bool HasHistory(string path) => File.Exists(path) || File.Exists(path + ".previous");

    internal static void DeleteHistory(string path)
    {
        lock (Gate)
        {
            File.Delete(path);
            File.Delete(path + ".previous");
        }
    }

    internal static void Write(string path, CliRequest? request, string profile, string outcome, long elapsedMs)
    {
        try
        {
            string command = CommandName(request?.Args);
            var targets = new HashSet<Guid>();
            foreach (var token in request?.Args?.Skip(2) ?? Array.Empty<string>())
                if (Guid.TryParse(token, out var id)) targets.Add(id);
            if (request?.Input is JsonElement { ValueKind: JsonValueKind.Object } input)
            {
                foreach (string key in new[] { "sourceFrame", "destinationFrame" })
                    if (input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                        Guid.TryParse(value.GetString(), out var id)) targets.Add(id);
            }

            string entry = JsonSerializer.Serialize(new
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                RequestId = Guid.NewGuid().ToString("N"),
                Command = command,
                Profile = profile,
                Targets = targets,
                Outcome = outcome,
                ElapsedMs = elapsedMs
            }, CliProtocol.Json);

            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length >= MaxLogBytes)
                    File.Move(path, path + ".previous", overwrite: true);
                File.AppendAllText(path, entry + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                $"CLI audit entry could not be saved: {ex.Message}");
        }
    }

    private static string CommandName(string[]? args)
    {
        if (args is ["status"] or ["capabilities"]) return args[0];
        if (args is not { Length: >= 2 }) return "unknown";
        if (args[0] is not ("profile" or "settings" or "frame" or "note" or "tab" or
            "item" or "portal" or "layout" or "plugin" or "organizer")) return "unknown";
        if (args is ["organizer", "rule", var action, ..] &&
            action is ("list" or "get" or "create" or "update" or "enable" or "disable" or "delete"))
            return $"organizer rule {action}";
        return args[1] is ("get" or "list" or "create" or "rename" or "switch" or "set" or
            "show" or "hide" or "roll" or "unroll" or "lock" or "unlock" or "read" or "append" or
            "replace" or "select" or "add" or "move" or "remove" or "launch" or "resize" or "status" or
            "navigate" or "home" or "refresh" or "set-path" or "filter" or "view" or "preview" or
            "save" or "apply" or "pin" or "unpin") ? $"{args[0]} {args[1]}" : "unknown";
    }
}
