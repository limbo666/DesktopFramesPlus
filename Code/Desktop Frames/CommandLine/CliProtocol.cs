using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopFrames.CommandLine;

internal sealed record CliRequest(int Version, string[] Args, JsonElement? Input);
internal sealed record CliError(string Code, string Message);
internal sealed record CliResponse(bool Ok, object? Data, CliError? Error)
{
    internal static CliResponse Success(object? data) => new(true, data, null);
    internal static CliResponse Failure(string code, string message) => new(false, null, new(code, message));
}

internal static class CliProtocol
{
    internal const int Version = 1;
    internal const int MaximumMessageBytes = 2 * 1024 * 1024;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    internal static string InstallationKey(string installationDirectory)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installationDirectory)).ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..24];
    }

    internal static string PipeName(string installationDirectory)
    {
        using var process = Process.GetCurrentProcess();
        return $"desktop-frames-{process.SessionId}-{InstallationKey(installationDirectory)}";
    }

    internal static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellation)
    {
        byte[] header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size < 1 || size > MaximumMessageBytes)
            throw new InvalidDataException("Invalid CLI message length.");

        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data, cancellation).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(data, Json) ?? throw new JsonException("The CLI message is empty.");
    }

    internal static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancellation)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(message, Json);
        if (data.Length > MaximumMessageBytes)
            throw new InvalidDataException("The CLI message exceeds 2 MiB.");

        byte[] header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, data.Length);
        await stream.WriteAsync(header, cancellation).ConfigureAwait(false);
        await stream.WriteAsync(data, cancellation).ConfigureAwait(false);
        await stream.FlushAsync(cancellation).ConfigureAwait(false);
    }
}
