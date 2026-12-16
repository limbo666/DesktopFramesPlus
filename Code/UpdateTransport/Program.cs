using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DesktopFrames.Updates;

return args.Length == 0 ? 2 : args[0] switch
{
    "make-feed" when args.Length == 6 => MakeFeed(args[1], args[2], args[3], args[4], args[5]),
    "apply" when args.Length == 2 => Apply(Path.GetFullPath(args[1])),
    "recover" when args.Length == 2 => Recover(Path.GetFullPath(args[1])),
    _ => 2
};

static int MakeFeed(string zip, string version, string url, string output, string testInstall)
{
    if (!Version.TryParse(version, out var tag) || tag.Revision < 0 ||
        !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !UpdateContract.Local(uri))
        throw new ArgumentException("Use a four-part version and a loopback HTTP package URL.");
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    using var archive = File.OpenRead(zip);
    var package = new UpdatePackage(1, version, url, archive.Length, Convert.ToHexString(SHA256.HashData(archive)));
    byte[] payload = JsonSerializer.SerializeToUtf8Bytes(package, UpdateContract.Json);
    var envelope = new UpdateEnvelope(Convert.ToBase64String(payload),
        Convert.ToBase64String(key.SignData(payload, HashAlgorithmName.SHA256)));
    var feed = new JsonObject
    {
        ["Meta"] = new JsonObject { ["LatestVersion"] = version, ["CriticalUpdate"] = false, ["ForceKillSwitch"] = false },
        ["UpdatePackage"] = JsonSerializer.SerializeToNode(envelope, UpdateContract.Json)
    };
    File.WriteAllText(Path.Combine(testInstall, UpdateContract.TrustFile), key.ExportSubjectPublicKeyInfoPem());
    File.WriteAllText(output, feed.ToJsonString(UpdateContract.Json));
    return 0;
}

static int Apply(string transaction)
{
    var root = Directory.GetParent(Directory.GetParent(transaction)!.FullName)!.FullName;
    string storage = Path.Combine(root, UpdateContract.Storage);
    string journal = Path.Combine(storage, "active.json");
    UpdateRequest? request = null;
    bool launch = false;
    try
    {
        using (Acquire(root, storage))
        {
            request = UpdateContract.Read<UpdateRequest>(Path.Combine(transaction, "request.json"));
            if (!Path.GetFullPath(request.Installation).Equals(root, StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(Path.GetFileName(transaction), "N", out _))
                throw new InvalidDataException("Invalid update location.");
            UpdateContract.RejectLink(transaction);
            if (File.Exists(journal)) throw new IOException("A previous update needs recovery before applying another.");
            Process? runningParent = null;
            try { runningParent = Process.GetProcessById(request.Pid); }
            catch (ArgumentException) { } // The desktop app may have already exited.
            using (var parent = runningParent)
            {
                if (parent != null && !parent.HasExited && (parent.StartTime.ToUniversalTime().Ticks != request.Started ||
                    !SameApp(parent, root) || !parent.WaitForExit(20_000)))
                    throw new IOException("Desktop Frames+ did not close for the update.");
            }
            EnsureClosed(root);
            launch = true;
            var feed = new Uri(File.ReadAllText(Path.Combine(root, "developer_repo.txt")).Trim());
            if (!UpdateContract.IsDeveloperFeed(feed)) throw new InvalidDataException("The developer feed has changed.");
            var oldVersion = Version.Parse(FileVersionInfo.GetVersionInfo(Path.Combine(root, UpdateContract.App)).FileVersion!);
            var envelope = UpdateContract.Read<UpdateEnvelope>(Path.Combine(transaction, "envelope.json"));
            var package = UpdateContract.ReadSigned(envelope, File.ReadAllText(Path.Combine(root, UpdateContract.TrustFile)), feed, oldVersion);
            if (package.Version != request.Version) throw new InvalidDataException("The queued version does not match the signed update.");
            string zip = Path.Combine(transaction, "package.zip");
            UpdateContract.VerifyArchive(zip, package);

            string next = Path.Combine(transaction, "next");
            string previous = Path.Combine(transaction, "previous");
            var changes = new List<UpdateFile>();
            var packageFiles = UpdateContract.Extract(zip, next);
            var desktopFiles = packageFiles.Except(UpdateContract.CliFiles, StringComparer.OrdinalIgnoreCase);
            foreach (string name in desktopFiles)
                changes.Add(BackUpFile(root, previous, name));

            var state = new UpdateJournal(Path.GetFileName(transaction), changes);
            UpdateContract.Write(journal, state);
            try
            {
                foreach (var change in changes)
                {
                    string target = UpdateContract.ManagedPath(root, change.Name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(Path.Combine(next, change.Name), target, overwrite: true);
                }
                var probeInfo = StartInfo(root);
                probeInfo.ArgumentList.Add("--update-probe");
                probeInfo.ArgumentList.Add(package.Version);
                if (request.TestShell && request.FailProbe) probeInfo.ArgumentList.Add("--fail-update-probe");
                using var probe = Process.Start(probeInfo) ?? throw new IOException("The update startup check could not start.");
                if (!probe.WaitForExit(15_000))
                {
                    probe.Kill();
                    probe.WaitForExit();
                    throw new IOException("The update startup check timed out.");
                }
                if (probe.ExitCode != 0) throw new IOException("The updated build failed its startup check.");

                File.Delete(journal);
            }
            catch
            {
                Restore(root, storage, state);
                File.Delete(journal);
                throw;
            }
            string cliStatus = UpdateCli(root, storage, transaction, packageFiles, Version.Parse(package.Version));
            Result(storage, $"Installed {package.Version}. Startup check passed. {cliStatus}");
        }
        Restart(root, request);
        return 0;
    }
    catch (Exception ex)
    {
        Result(storage, $"Update did not complete. {ex.Message}" + (File.Exists(journal) ? " Recovery is required." : " The previous installation is available."));
        if (launch && request != null && !File.Exists(journal))
            try { Restart(root, request); } catch { }
        return 1;
    }
}

static string UpdateCli(string root, string storage, string transaction, List<string> packageFiles, Version version)
{
    if (!packageFiles.Intersect(UpdateContract.CliFiles, StringComparer.OrdinalIgnoreCase).Any())
        return "CLI omitted. Existing CLI files were kept.";

    string next = Path.Combine(transaction, "next");
    string journal = Path.Combine(storage, "cli-active.json");
    if (File.Exists(journal)) return "An earlier CLI update needs recovery.";
    if (!UpdateContract.HasMatchingCli(next, version))
        return "CLI was incomplete or out of date. Existing CLI files were kept.";

    var replaced = new List<UpdateFile>();
    try
    {
        string previous = Path.Combine(transaction, "previous");
        var files = UpdateContract.CliFiles.Select(name => BackUpFile(root, previous, name)).ToList();
        var state = new UpdateJournal(Path.GetFileName(transaction), files);
        UpdateContract.Write(journal, state);
        foreach (var file in files)
        {
            File.Move(Path.Combine(next, file.Name), UpdateContract.ManagedPath(root, file.Name), overwrite: true);
            replaced.Add(file);
        }
        File.Delete(journal);
        return "CLI updated.";
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        try
        {
            Restore(root, storage, new UpdateJournal(Path.GetFileName(transaction), replaced));
            File.Delete(journal);
            return "CLI could not be replaced. Existing CLI files were kept.";
        }
        catch (Exception recovery) when (recovery is IOException or UnauthorizedAccessException)
        {
            return "CLI recovery is pending. " + recovery.Message;
        }
    }
}

static UpdateFile BackUpFile(string root, string previous, string name)
{
    string target = UpdateContract.ManagedPath(root, name);
    bool existed = File.Exists(target);
    if (existed)
    {
        string backup = Path.Combine(previous, name);
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.Copy(target, backup);
    }
    return new UpdateFile(name, existed);
}

static int Recover(string root)
{
    string storage = Path.Combine(root, UpdateContract.Storage);
    try
    {
        using var gate = Acquire(root, storage);
        EnsureClosed(root);
        foreach (string name in new[] { "active.json", "cli-active.json" })
        {
            string journal = Path.Combine(storage, name);
            if (!File.Exists(journal)) continue;
            Restore(root, storage, UpdateContract.Read<UpdateJournal>(journal));
            File.Delete(journal);
        }
        Result(storage, "Update recovery completed.");
        return 0;
    }
    catch (Exception ex) { Result(storage, "Recovery could not complete. " + ex.Message); return 1; }
}

static FileStream Acquire(string root, string storage)
{
    UpdateContract.RejectLink(root);
    UpdateContract.RejectLink(storage);
    string gate = Path.Combine(storage, "apply.lock");
    UpdateContract.RejectLink(gate);
    return new FileStream(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}

static void Restore(string root, string storage, UpdateJournal state)
{
    if (!Guid.TryParseExact(state.Transaction, "N", out _)) throw new InvalidDataException("Invalid recovery location.");
    string transaction = Path.Combine(storage, state.Transaction);
    UpdateContract.RejectLink(transaction);
    string previous = Path.Combine(transaction, "previous");
    UpdateContract.RejectLink(previous);
    string replacement = Path.Combine(transaction, "restore.tmp");
    foreach (var change in state.Files.AsEnumerable().Reverse())
    {
        string target = UpdateContract.ManagedPath(root, change.Name);
        if (!change.Existed)
        {
            if (File.Exists(target)) File.Delete(target);
            continue;
        }
        string backup = UpdateContract.ManagedPath(previous, change.Name);
        // Skip identical originals, including a locked file that was never replaced.
        if (File.Exists(target) && SameFile(backup, target)) continue;
        File.Copy(backup, replacement, overwrite: true);
        File.Move(replacement, target, overwrite: true);
    }
}

static bool SameFile(string first, string second)
{
    using var original = File.OpenRead(first);
    using var installed = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    return original.Length == installed.Length && SHA256.HashData(original).AsSpan().SequenceEqual(SHA256.HashData(installed));
}

static void EnsureClosed(string root)
{
    foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(UpdateContract.App)))
        using (process)
            if (SameApp(process, root)) throw new IOException("Another Desktop Frames+ instance is open in this folder.");
}

static bool SameApp(Process process, string root)
{
    try { return string.Equals(process.MainModule?.FileName, Path.Combine(root, UpdateContract.App), StringComparison.OrdinalIgnoreCase); }
    catch (InvalidOperationException) when (process.HasExited) { return false; }
}

static ProcessStartInfo StartInfo(string root) => new(Path.Combine(root, UpdateContract.App))
{
    WorkingDirectory = root, UseShellExecute = false
};

static void Restart(string root, UpdateRequest request)
{
    var info = StartInfo(root);
    if (request.TestShell) info.ArgumentList.Add("--update-test");
    if (request.EnableCli) info.ArgumentList.Add("--enable-cli");
    using var restarted = Process.Start(info);
}

static void Result(string storage, string text)
{
    try { File.WriteAllText(Path.Combine(storage, "last-result.txt"), text); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
