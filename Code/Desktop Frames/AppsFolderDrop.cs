using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Desktop_Frames
{
    internal sealed class AppsFolderDrop : IDisposable
    {
        private const string ShellIdListFormat = "Shell IDList Array";
        private const int MaxPayloadBytes = 1024 * 1024;
        private const int MaxItems = 256;
        private readonly List<string> files = new();
        private string directory;

        internal IReadOnlyList<string> Files => files;

        internal static bool OffersShellItems(System.Windows.IDataObject data) =>
            data.GetDataPresent(ShellIdListFormat, autoConvert: false);

        internal static AppsFolderDrop Read(System.Windows.IDataObject data)
        {
            var drop = new AppsFolderDrop();
            try
            {
                var bytes = ReadPayload(data);
                if (bytes != null) drop.CreateLinks(bytes);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameCreation,
                    $"Could not import AppsFolder drop: {ex.Message}");
            }
            return drop;
        }

        internal static string ReadShortcutTarget(string path)
        {
            if (!Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                return null;

            IntPtr item = IntPtr.Zero;
            IntPtr appsFolder = IntPtr.Zero;
            var link = new ShellLink();
            try
            {
                ((IPersistFile)link).Load(Path.GetFullPath(path), 0);
                ((IShellLink)link).GetIDList(out item);
                if (item == IntPtr.Zero ||
                    SHParseDisplayName("shell:AppsFolder", IntPtr.Zero, out appsFolder, 0, out _) < 0 ||
                    appsFolder == IntPtr.Zero || !ILIsParent(appsFolder, item, true))
                    return null;

                const uint absoluteParsingName = 0x80028000;
                if (SHGetNameFromIDList(item, absoluteParsingName, out var target) < 0 || target == IntPtr.Zero)
                    return "shell:AppsFolder";
                try { return Marshal.PtrToStringUni(target) ?? "shell:AppsFolder"; }
                finally { Marshal.FreeCoTaskMem(target); }
            }
            catch (COMException) { return null; }
            finally
            {
                Marshal.FreeCoTaskMem(item);
                Marshal.FreeCoTaskMem(appsFolder);
                Marshal.ReleaseComObject(link);
            }
        }

        private static byte[] ReadPayload(System.Windows.IDataObject data)
        {
            if (data is ComDataObject native)
            {
                var format = new FORMATETC
                {
                    cfFormat = unchecked((short)DataFormats.GetDataFormat(ShellIdListFormat).Id),
                    dwAspect = DVASPECT.DVASPECT_CONTENT,
                    lindex = -1,
                    tymed = TYMED.TYMED_HGLOBAL
                };
                if (native.QueryGetData(ref format) == 0)
                {
                    native.GetData(ref format, out var medium);
                    try
                    {
                        if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero) return null;
                        ulong size = GlobalSize(medium.unionmember).ToUInt64();
                        if (size == 0 || size > MaxPayloadBytes) return null;
                        var address = GlobalLock(medium.unionmember);
                        if (address == IntPtr.Zero) return null;
                        try
                        {
                            byte[] bytes = new byte[(int)size];
                            Marshal.Copy(address, bytes, 0, bytes.Length);
                            return bytes;
                        }
                        finally { GlobalUnlock(medium.unionmember); }
                    }
                    finally { ReleaseStgMedium(ref medium); }
                }
            }

            return data.GetData(ShellIdListFormat, autoConvert: false) switch
            {
                MemoryStream stream when stream.Length <= MaxPayloadBytes => stream.ToArray(),
                byte[] bytes when bytes.Length <= MaxPayloadBytes => bytes,
                _ => null
            };
        }

        private void CreateLinks(byte[] bytes)
        {
            // CIDA holds an absolute parent PIDL followed by one relative PIDL per item.
            if (bytes.Length < 12) return;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            if (count == 0 || count > MaxItems) return;
            int headerSize = 4 + 4 * ((int)count + 1);
            if (headerSize > bytes.Length) return;

            if (!TryReadPidlOffset(bytes, 4, headerSize, out int parentOffset)) return;
            var childOffsets = new int[(int)count];
            for (int i = 0; i < childOffsets.Length; i++)
                if (!TryReadPidlOffset(bytes, 8 + 4 * i, headerSize, out childOffsets[i])) return;

            if (SHParseDisplayName("shell:AppsFolder", IntPtr.Zero, out var appsFolder, 0, out _) < 0 ||
                appsFolder == IntPtr.Zero) return;
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var start = pinned.AddrOfPinnedObject();
                var parent = IntPtr.Add(start, parentOffset);
                foreach (int offset in childOffsets)
                {
                    var item = ILCombine(parent, IntPtr.Add(start, offset));
                    if (item == IntPtr.Zero) continue;
                    try
                    {
                        if (ILIsParent(appsFolder, item, true)) SaveLink(item);
                    }
                    finally { ILFree(item); }
                }
            }
            finally
            {
                pinned.Free();
                Marshal.FreeCoTaskMem(appsFolder);
            }
        }

        private static bool TryReadPidlOffset(byte[] bytes, int index, int headerSize, out int offset)
        {
            offset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(index, 4));
            if (offset < headerSize || offset > bytes.Length - 2) return false;

            for (int position = offset; position <= bytes.Length - 2;)
            {
                int length = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(position, 2));
                if (length == 0) return true;
                if (length < 2 || length > bytes.Length - position) return false;
                position += length;
            }
            return false;
        }

        private void SaveLink(IntPtr item)
        {
            const uint normalDisplayName = 0;
            if (SHGetNameFromIDList(item, normalDisplayName, out var name) < 0 || name == IntPtr.Zero) return;
            string displayName;
            try { displayName = Marshal.PtrToStringUni(name); }
            finally { Marshal.FreeCoTaskMem(name); }
            if (string.IsNullOrWhiteSpace(displayName)) return;

            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char character in invalid)
                displayName = displayName.Replace(character, '_');
            displayName = displayName.Trim().TrimEnd('.');
            if (displayName.Length == 0) return;
            if (displayName.Length > 100) displayName = displayName.Substring(0, 100);

            if (directory == null)
                directory = Directory.CreateTempSubdirectory("DesktopFrames-Apps-").FullName;
            string path = Path.Combine(directory, displayName + ".lnk");
            for (int suffix = 2; File.Exists(path); suffix++)
                path = Path.Combine(directory, $"{displayName} ({suffix}).lnk");

            var link = new ShellLink();
            try
            {
                ((IShellLink)link).SetIDList(item);
                ((IPersistFile)link).Save(path, true);
                files.Add(path);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
            {
                DeleteTemporaryLink(path);
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.FrameCreation,
                    $"Could not create an AppsFolder shortcut for '{displayName}': {ex.Message}");
            }
            finally { Marshal.ReleaseComObject(link); }
        }

        public void Dispose()
        {
            foreach (string file in files) DeleteTemporaryLink(file);
            if (directory == null) return;
            try { Directory.Delete(directory); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void DeleteTemporaryLink(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath(IntPtr buffer, int length, IntPtr findData, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr item, uint mask, out uint attributes);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetNameFromIDList(IntPtr item, uint displayNameType, out IntPtr name);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern IntPtr ILCombine(IntPtr parent, IntPtr child);
        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ILIsParent(IntPtr parent, IntPtr child, [MarshalAs(UnmanagedType.Bool)] bool immediate);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern void ILFree(IntPtr item);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    }
}

