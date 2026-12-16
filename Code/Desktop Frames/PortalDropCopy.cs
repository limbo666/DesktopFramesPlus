using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Desktop_Frames.Localization;
using Microsoft.Win32.SafeHandles;

namespace Desktop_Frames;

internal static class PortalDropCopy
{
    internal sealed record Failure(string Source, string Reason);
    internal sealed record Result(int Copied, IReadOnlyList<Failure> Failures, bool Cancelled = false);

    internal static Result Copy(string destination, IReadOnlyList<string> sources, CancellationToken cancellation = default)
    {
        if (cancellation.IsCancellationRequested) return new(0, [], true);
        if (!Directory.Exists(destination))
            throw new DirectoryNotFoundException(Strings.Get("MsgDestinationFolderGone", destination));

        int copied = 0;
        var failures = new List<Failure>();
        foreach (string source in sources)
        {
            try
            {
                CopyItem(source, destination, cancellation);
                copied++;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                return new(copied, failures, true);
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                failures.Add(new(source, ex.Message));
            }
        }
        return new(copied, failures);
    }

    private static void CopyItem(string source, string destination, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(source)) throw new IOException(Strings.Get("MsgInvalidFileOrFolder", source));
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var attributes = File.GetAttributes(source);
        bool folder = (attributes & FileAttributes.Directory) != 0;
        string name = Path.GetFileName(source);
        if (name.Length == 0 || (folder && string.Equals(source,
                Path.TrimEndingDirectorySeparator(Path.GetPathRoot(source)!), StringComparison.OrdinalIgnoreCase)))
            throw new IOException(Strings.Get("PortalDropRoot"));
        RejectLink(folder ? new DirectoryInfo(source) : new FileInfo(source), attributes);

        if (folder)
        {
            string physicalSource = ResolveDirectory(source);
            destination = ResolveDirectory(destination);
            string sourcePrefix = EnsureDirectorySeparator(physicalSource);
            if (string.Equals(destination, physicalSource, StringComparison.OrdinalIgnoreCase) ||
                EnsureDirectorySeparator(destination).StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException(Strings.Get("PortalDropInsideSource"));
            source = physicalSource;
        }

        // A temporary sibling allows a complete item to be published with a same-volume rename.
        // The portal's existing temporary-file filter keeps this directory out of the frame.
        string stageName = ".tmp-dfp-portal-" + Guid.NewGuid().ToString("N");
        string stage = Path.Combine(destination, stageName);
        Directory.CreateDirectory(stage);
        try
        {
            HideStage(stage);
            string payload = Path.Combine(stage, "content");
            if (folder) CopyTree(source, payload, stageName, cancellation);
            else CopyFile(source, payload, cancellation);
            Publish(payload, destination, name, folder, cancellation);
        }
        finally
        {
            CleanStage(stage);
        }
    }

    private static void CopyTree(string source, string destination, string stageName, CancellationToken cancellation)
    {
        var pending = new Stack<(DirectoryInfo Source, string Destination)>();
        pending.Push((new DirectoryInfo(source), destination));
        while (pending.TryPop(out var folder))
        {
            cancellation.ThrowIfCancellationRequested();
            RejectLink(folder.Source, folder.Source.Attributes);
            Directory.CreateDirectory(folder.Destination);
            foreach (var entry in folder.Source.EnumerateFileSystemInfos())
            {
                cancellation.ThrowIfCancellationRequested();
                // A server can expose the same location under two share names.
                if (string.Equals(entry.Name, stageName, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(Strings.Get("PortalDropInsideSource"));
                FileAttributes attributes = entry.Attributes;
                RejectLink(entry, attributes);
                string path = Path.Combine(folder.Destination, entry.Name);
                if (entry is DirectoryInfo directory) pending.Push((directory, path));
                else CopyFile(entry.FullName, path, cancellation);
            }
        }
    }

    private static void RejectLink(FileSystemInfo entry, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.ReparsePoint) != 0 && (entry is DirectoryInfo || entry.LinkTarget != null))
            throw new IOException(Strings.Get("PortalDropLink", entry.FullName));
    }

    private static void Publish(string stage, string destination, string name, bool folder, CancellationToken cancellation)
    {
        string stem = folder ? name : Path.GetFileNameWithoutExtension(name);
        string extension = folder ? "" : Path.GetExtension(name);
        for (int suffix = 0; ; suffix++)
        {
            cancellation.ThrowIfCancellationRequested();
            string target = Path.Combine(destination, suffix == 0 ? name : $"{stem} ({suffix}){extension}");
            if (File.Exists(target) || Directory.Exists(target)) continue;
            try
            {
                if (folder) Directory.Move(stage, target);
                else File.Move(stage, target);
                return;
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 80 or 183)
            {
                // A different copy claimed the candidate before this rename.
            }
        }
    }

    private static void CopyFile(string source, string destination, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!cancellation.CanBeCanceled)
        {
            File.Copy(source, destination);
            return;
        }

        const uint Continue = 0;
        const uint Cancel = 1;
        const uint FailIfExists = 1;
        uint Progress(long total, long copied, long streamSize, long streamCopied, uint stream, uint reason,
            IntPtr sourceHandle, IntPtr targetHandle, IntPtr context) => cancellation.IsCancellationRequested ? Cancel : Continue;

        if (CopyFileExW(ExtendedPath(source), ExtendedPath(destination), Progress, IntPtr.Zero, IntPtr.Zero, FailIfExists))
            return;

        var error = new Win32Exception(Marshal.GetLastWin32Error());
        cancellation.ThrowIfCancellationRequested();
        throw new IOException(error.Message, error);
    }

    private static string ExtendedPath(string path) => path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
        ? path : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;

    private static void HideStage(string stage)
    {
        try { File.SetAttributes(stage, File.GetAttributes(stage) | FileAttributes.Hidden); }
        catch (Exception ex) when (IsFileError(ex))
        {
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Portals,
                $"Could not hide Portal copy staging '{stage}': {ex.Message}");
        }
    }

    private static void CleanStage(string stage)
    {
        try
        {
            if ((File.GetAttributes(stage) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(Strings.Get("PortalDropLink", stage));
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (string file in Directory.EnumerateFiles(stage, "*", options))
            {
                FileAttributes attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
            Directory.Delete(stage, recursive: true);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Portals,
                $"Could not clean Portal copy staging '{stage}': {ex.Message}");
        }
    }

    internal static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static string EnsureDirectorySeparator(string path) => Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

    private static string ResolveDirectory(string path)
    {
        // Open the existing folder through the filesystem so junctions, mount points,
        // and alternate names are accounted for when comparing source and destination.
        using var handle = CreateFileW(path, 0, FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero, FileMode.Open, 0x02000000, IntPtr.Zero); // FILE_FLAG_BACKUP_SEMANTICS
        if (handle.IsInvalid) throw ResolveError(path);

        var buffer = new StringBuilder(512);
        while (true)
        {
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0) throw ResolveError(path);
            if (length < buffer.Capacity) return Path.TrimEndingDirectorySeparator(buffer.ToString());
            buffer.Capacity = checked((int)length + 1);
        }
    }

    private static IOException ResolveError(string path)
    {
        var error = new Win32Exception(Marshal.GetLastWin32Error());
        return new IOException(Strings.Get("PortalDropResolve", path, error.Message), error);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, FileMode creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint capacity, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint CopyProgress(long total, long copied, long streamSize, long streamCopied, uint stream, uint reason,
        IntPtr sourceHandle, IntPtr targetHandle, IntPtr context);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CopyFileExW(string source, string target, CopyProgress progress, IntPtr context, IntPtr cancel, uint flags);
}
