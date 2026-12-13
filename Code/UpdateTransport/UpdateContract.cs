using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace DesktopFrames.Updates;

internal sealed record UpdateEnvelope(string Payload, string Signature);
internal sealed record UpdatePackage(int Schema, string Version, string Url, long Size, string Sha256);
internal sealed record UpdateRequest(string Installation, int Pid, long Started, string Version, bool TestShell, bool FailProbe, bool EnableCli);
internal sealed record UpdateFile(string Name, bool Existed);
internal sealed record UpdateJournal(string Transaction, List<UpdateFile> Files);

internal static class UpdateContract
{
    internal const string Storage = ".dfp-update";
    internal const string TrustFile = "developer_update_public.pem";
    internal const string DeveloperFeed = "https://raw.githubusercontent.com/limbo666/DesktopFramesPlus/refs/heads/main/ngdfcs/dev.json";
    internal const string App = "Desktop Frames.exe";
    internal const string Helper = "dfp-update.exe";
    internal const long MaxPackageSize = 128 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    internal static readonly string[] HelperFiles = [Helper, "dfp-update.dll", "dfp-update.deps.json", "dfp-update.runtimeconfig.json"];
    internal static readonly string[] CliFiles = ["dfp.exe", "dfp.dll", "dfp.deps.json", "dfp.runtimeconfig.json"];
    private static readonly HashSet<string> Shipped = new(StringComparer.OrdinalIgnoreCase)
    {
        App, "Desktop Frames.dll", "Desktop Frames.deps.json", "Desktop Frames.runtimeconfig.json",
        "Markdig.dll", "Newtonsoft.Json.dll",
        "NAudio.dll", "NAudio.Asio.dll", "NAudio.Core.dll", "NAudio.Midi.dll", "NAudio.Wasapi.dll", "NAudio.WinForms.dll", "NAudio.WinMM.dll",
        "Licenses/Desktop Frames Plus.txt", "Licenses/BirdyFences-MIT.txt", "Licenses/Markdig-LICENSE.txt",
        "Licenses/NAudio.txt", "Licenses/Newtonsoft.Json.md",
        "de/Desktop Frames.resources.dll", "el/Desktop Frames.resources.dll", "es/Desktop Frames.resources.dll", "fr/Desktop Frames.resources.dll",
        "it/Desktop Frames.resources.dll", "ja/Desktop Frames.resources.dll", "nl/Desktop Frames.resources.dll",
        "pl/Desktop Frames.resources.dll", "pt/Desktop Frames.resources.dll", "ru/Desktop Frames.resources.dll", "zh-Hans/Desktop Frames.resources.dll"
    };
    static UpdateContract() => Shipped.UnionWith(HelperFiles);
    internal static IEnumerable<string> RequiredReleaseFiles => Shipped;
    private static bool IsCliFile(string name) => CliFiles.Contains(name, StringComparer.OrdinalIgnoreCase);

    internal static bool Local(Uri uri) => uri.Scheme == Uri.UriSchemeHttp &&
        (uri.Host == "127.0.0.1" || uri.Host == "localhost") && uri.UserInfo.Length == 0;

    internal static bool IsDeveloperFeed(Uri uri) => Local(uri) || uri.AbsoluteUri == DeveloperFeed;

    internal static bool AllowedPackage(Uri feed, Uri uri, bool redirect = false) =>
        uri.UserInfo.Length == 0 && (Local(feed) ? !redirect && Local(uri) && uri.Authority == feed.Authority :
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
        (uri.Host == "github.com" && uri.AbsolutePath.StartsWith("/limbo666/DesktopFramesPlus/releases/download/", StringComparison.Ordinal)
         || redirect && uri.Host == "release-assets.githubusercontent.com"));

    internal static UpdatePackage ReadSigned(UpdateEnvelope envelope, string publicKey, Uri feed, Version current)
    {
        if (string.IsNullOrWhiteSpace(envelope.Payload) || string.IsNullOrWhiteSpace(envelope.Signature) ||
            envelope.Payload.Length > 16_384 || envelope.Signature.Length > 512)
            throw new InvalidDataException("The update signature is incomplete.");
        byte[] payload = Convert.FromBase64String(envelope.Payload);
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKey);
        if (key.KeySize != 256 || !key.VerifyData(payload, Convert.FromBase64String(envelope.Signature), HashAlgorithmName.SHA256))
            throw new InvalidDataException("The update signature could not be verified.");
        var package = JsonSerializer.Deserialize<UpdatePackage>(payload, Json);
        if (package == null || package.Schema != 1 || !Version.TryParse(package.Version, out var version) ||
            version.Revision < 0 || version <= current || package.Size is < 1 or > MaxPackageSize ||
            package.Sha256?.Length != 64 || !package.Sha256.All(Uri.IsHexDigit) ||
            !Uri.TryCreate(package.Url, UriKind.Absolute, out var uri) || !AllowedPackage(feed, uri))
            throw new InvalidDataException("The signed update is incompatible with this installation.");
        return package;
    }

    internal static void VerifyArchive(string archivePath, UpdatePackage package)
    {
        using var file = File.OpenRead(archivePath);
        if (file.Length != package.Size || !Convert.ToHexString(SHA256.HashData(file)).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The downloaded ZIP does not match the signed package.");
    }

    internal static List<string> Extract(string archivePath, string stage)
    {
        using var file = File.OpenRead(archivePath);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0) continue;
            string name = entry.FullName.Replace('\\', '/');
            if ((!Shipped.Contains(name) && !IsCliFile(name)) || !names.Add(name) || (expanded += entry.Length) > 256 * 1024 * 1024)
                throw new InvalidDataException($"Unexpected file in update ZIP: {name}");
            string path = Path.Combine(stage, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path);
        }
        if (!Shipped.IsSubsetOf(names))
            throw new InvalidDataException("The update ZIP is missing required Desktop Frames+ files.");
        return names.OrderBy(name => name.Equals(App, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
    }

    internal static bool HasMatchingCli(string stage, Version version)
    {
        try
        {
            if (!CliFiles.All(name => File.Exists(Path.Combine(stage, name)))) return false;
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(Path.Combine(stage, "dfp.exe")).FileVersion, out var executable) ||
                executable != version || AssemblyName.GetAssemblyName(Path.Combine(stage, "dfp.dll")).Version != version)
                return false;
            foreach (string name in CliFiles.Where(name => name.EndsWith(".json", StringComparison.Ordinal)))
            {
                using var input = File.OpenRead(Path.Combine(stage, name));
                using var document = JsonDocument.Parse(input);
                if (!document.RootElement.TryGetProperty(name.EndsWith(".deps.json", StringComparison.Ordinal) ? "targets" : "runtimeOptions", out _))
                    return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or ArgumentException or UnauthorizedAccessException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    internal static string ManagedPath(string root, string name)
    {
        if (!Shipped.Contains(name) && !IsCliFile(name)) throw new InvalidDataException("The update journal listed an unmanaged file.");
        string path = root;
        foreach (string part in name.Split('/'))
        {
            path = Path.Combine(path, part);
            RejectLink(path);
        }
        return path;
    }

    internal static void RejectLink(string path)
    {
        if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"The update cannot use a redirected file or folder: {path}");
    }

    internal static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Invalid update state.");

    internal static void Write<T>(string path, T value)
    {
        string temp = path + ".new";
        using (var file = File.Create(temp))
        {
            JsonSerializer.Serialize(file, value, Json);
            file.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}
