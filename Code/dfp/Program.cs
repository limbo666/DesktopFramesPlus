using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DesktopFrames.CommandLine;

internal static class Program
{
    private const string Help = """
        Desktop Frames+ command line
        Developed and maintained by Nikos Georgousis.
        Credits: Desktop Frames+ began with BirdyFences by HakanKokcu.
        Enable local CLI access in Desktop Frames+ Options > Integration & Privacy.

        Discovery
          dfp [--installation <folder>] status | capabilities
          dfp status visible
          dfp profile list | get <profile>
          dfp settings get | schema
          dfp settings set --input <file>
          dfp appearance list | status
          dfp desktop frames status | show | hide
          dfp desktop icons status | show | hide
          dfp log status
          dfp usage status | summary
          dfp usage list [<frame-id>]
          dfp frame list | get <frame-id>
          dfp frame verify <frame-id> [fit]
          dfp frame appearance schema
          dfp frame appearance get <frame-id>
          dfp plugin list
          dfp plugin get <frame-id>
          dfp plugin set <frame-id> --input <file>

        Workspace
          dfp profile create <profile>
          dfp profile rename <from> <to>
          dfp profile switch <profile> --input <file>
          dfp frame create --input <file>
          dfp frame appearance set <frame-id> --input <file>
          dfp frame rename | move | resize <frame-id> --input <file>
          dfp frame show | hide | roll | unroll | lock | unlock <frame-id> --input <file>
          dfp frame auto-roll status <frame-id>
          dfp frame auto-roll enable | disable <frame-id> --input <file>
          dfp frame delete-preview <frame-id>
          dfp frame delete <frame-id> --input <file>
          dfp note read <frame-id>
          dfp note append | replace <frame-id> --input <file>
          dfp note alarm list
          dfp note alarm status <frame-id>
          dfp note alarm set | reset | snooze | postpone | disable | dismiss | clear <frame-id> --input <file>
          dfp sound list
          dfp sound play <name>
          dfp tab list <frame-id>
          dfp tab add | select | rename | move | remove <frame-id> --input <file>
          dfp item list <frame-id> [tab-index]
          dfp item add | rename | reorder | remove | launch <frame-id> --input <file>
          dfp item export | set-arguments <frame-id> --input <file>
          dfp item move --input <file>
          dfp portal status | list <frame-id>
          dfp portal navigate | home | refresh | set-path | filter | view <frame-id> --input <file>
          dfp layout list | monitors
          dfp layout get | preview <snapshot-id>
          dfp layout save --input <file>
          dfp layout apply | pin | unpin <snapshot-id> --input <file>

        Desktop Organizer
          dfp organizer status
          dfp organizer rule list
          dfp organizer rule get <rule-id>
          dfp organizer rule create --input <file>
          dfp organizer rule update | enable | disable | delete <rule-id> --input <file>
          dfp organizer preview [--input <file>]

        Workspace writes take profile and, where applicable, revision from
        the preceding read. See the CLI guide for command payloads.
        Settings writes take the per-setting scope from settings schema.
        Use appearance list for built-in styles and saved presets. Set FrameSurface
        or FrameSurfacePreset through settings set; null clears the saved preset.
        Use appearance status to inspect the effective engine and renderer fallbacks.
        Desktop frames show/hide uses the tray behavior and preserves individually
        hidden frames. Use desktop frames status to check whether motion has settled.
        Desktop icon show/hide acts immediately. HideDesktopElementsOnStart and
        HideDesktopElementsOnAllFramesHide control the saved visibility policy.
        Auto Roll is independent of manual roll; use status before writing.
        Read profile and revision from frame delete-preview, then set confirm=true
        to delete. The command verifies a profile backup and preserves target files.
        Use frame verify after a write to check interactive visibility.
        For Notes, frame appearance controls NoteFontFamily, NoteFontSize,
        TextColor (idle text), WordWrap, SpellCheck, and NoteMarkup
        (Plain or Markdown). Note read, append, and replace report noteMarkup
        and use source text. Set NoteMarkup through frame appearance set.
        In preview, Markdown links and pasted HTTP(S) URLs open in the browser.
        Alarm writes take profile and revision from note alarm status.
        Set accepts mode once (at, local yyyy-MM-ddTHH:mm), repeat (time
        HH:mm and optional days), or countdown (minutes). Use sound list for
        sound names, or silent in a schedule. New alarms default to bell.
        Set extendedReminder to true for additional visual reminders.
        Sound play emits one signal.
        Tab and item indices start at zero. Tab remove with shortcuts
        requires destinationIndex to preserve them in a different tab.
        Item edits can target tab, and item move accepts sourceTab and destinationTab.
        Item export copies a shortcut to the Windows desktop. Item add can
        take arguments, and item set-arguments accepts an empty string to clear them.

        Organizer writes require profile and revision from organizer rule list.
        Rule fields are name, extensions (array), nameContains, destination,
        conflict (rename, skip, overwrite), autoCreatePortal, enabled, and
        position (zero-based priority). New rules are disabled by default.

        Preview accepts files (file names only) and an optional draft rule.
        Include profile and revision with a draft, and replaceId to preview
        an edit. Without files, preview examines the current desktop.

        Use --input - for JSON on stdin. Responses are JSON.
        """;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? clientVersion = typeof(Program).Assembly.GetName().Version?.ToString();
        if (args is ["--version"])
        {
            Console.WriteLine($"Desktop Frames+ CLI {clientVersion} · Nikos Georgousis");
            return 0;
        }
        if (args.Length == 0 || Array.Exists(args, arg => arg is "-h" or "--help"))
        {
            Console.WriteLine(Help);
            return 0;
        }

        try
        {
            string installation = AppContext.BaseDirectory;
            JsonElement? input = null;
            var command = new List<string>();
            bool installationSet = false;
            for (int index = 0; index < args.Length; index++)
            {
                string argument = args[index];
                switch (argument)
                {
                    case "--installation" when !installationSet && index + 1 < args.Length:
                        installation = args[++index];
                        installationSet = true;
                        break;
                    case "--input" when !input.HasValue && index + 1 < args.Length:
                        input = ReadInput(args[++index]);
                        break;
                    default:
                        if (argument.StartsWith("--", StringComparison.Ordinal))
                            throw new ArgumentException($"Unknown, repeated, or incomplete option '{argument}'.");
                        command.Add(argument);
                        break;
                }
            }
            if (command.Count == 0)
                throw new ArgumentException("Specify a command. See dfp --help.");

            using var pipe = new NamedPipeClientStream(".", CliProtocol.PipeName(installation), PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(2500);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(34));
            await CliProtocol.WriteAsync(pipe, new CliRequest(CliProtocol.Version, command.ToArray(), input), timeout.Token);
            var response = await CliProtocol.ReadAsync<CliResponse>(pipe, timeout.Token);
            if (command[0] == "status" && response.Data is JsonElement { ValueKind: JsonValueKind.Object } status)
            {
                var payload = JsonObject.Create(status)!;
                payload["clientVersion"] = clientVersion;
                response = response with { Data = payload };
            }
            Console.WriteLine(JsonSerializer.Serialize(response, CliProtocol.Json));
            return response.Ok ? 0 : 1;
        }
        catch (TimeoutException) { return Fail("app_unavailable", "Start Desktop Frames+ in the same session and enable local CLI access in Options > Integration & Privacy."); }
        catch (OperationCanceledException) { return Fail("timeout", "Desktop Frames+ did not respond in time. Read current state before retrying a write."); }
        catch (JsonException ex) { return Fail("invalid_json", ex.Message); }
        catch (ArgumentException ex) { return Fail("invalid_argument", ex.Message); }
        catch (InvalidDataException ex) { return Fail("invalid_data", ex.Message); }
        catch (IOException ex) { return Fail("io_error", ex.Message); }
        catch (UnauthorizedAccessException ex) { return Fail("access_denied", ex.Message); }
    }

    private static JsonElement ReadInput(string path)
    {
        using var stream = path == "-" ? Console.OpenStandardInput() : File.OpenRead(path);
        using var contents = new MemoryStream();
        byte[] chunk = new byte[8192];
        int count;
        while ((count = stream.Read(chunk, 0, chunk.Length)) != 0)
        {
            if (contents.Length + count > CliProtocol.MaximumMessageBytes)
                throw new InvalidDataException("JSON input exceeds 2 MiB.");
            contents.Write(chunk, 0, count);
        }

        using var reader = new StreamReader(contents, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        contents.Position = 0;
        using var json = JsonDocument.Parse(reader.ReadToEnd());
        return json.RootElement.Clone();
    }

    private static int Fail(string code, string message)
    {
        Console.WriteLine(JsonSerializer.Serialize(CliResponse.Failure(code, message), CliProtocol.Json));
        return 1;
    }
}
