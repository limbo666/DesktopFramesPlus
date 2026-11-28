using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DesktopFrames.CommandLine;

internal static class Program
{
    private const string Help = """
        Desktop Frames+ command line
        Maintained by Nikos Georgousis. Desktop Frames+ originated as BirdyFences by HakanKokcu.
        Enable local CLI access in Desktop Frames+ Options > General > Integration.

        Discovery
          dfp [--installation <folder>] status | capabilities
          dfp profile list | get <profile>
          dfp settings get | schema
          dfp settings set --input <file>
          dfp frame list | get <frame-id>
          dfp plugin list
          dfp plugin get <frame-id>
          dfp plugin set <frame-id> --input <file>

        Workspace
          dfp profile create <profile>
          dfp profile rename <from> <to>
          dfp profile switch <profile> --input <file>
          dfp frame create --input <file>
          dfp frame rename | move | resize <frame-id> --input <file>
          dfp frame show | hide | roll | unroll | lock | unlock <frame-id> --input <file>
          dfp note read <frame-id>
          dfp note append | replace <frame-id> --input <file>
          dfp tab list <frame-id>
          dfp tab select <frame-id> --input <file>
          dfp item list <frame-id>
          dfp item add | remove | launch <frame-id> --input <file>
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
        if (args is ["--version"])
        {
            Console.WriteLine($"Desktop Frames+ CLI {typeof(Program).Assembly.GetName().Version} · Nikos Georgousis");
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
            Console.WriteLine(JsonSerializer.Serialize(response, CliProtocol.Json));
            return response.Ok ? 0 : 1;
        }
        catch (TimeoutException) { return Fail("app_unavailable", "Start Desktop Frames+ in the same session and enable local CLI access in Options > General > Integration."); }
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
