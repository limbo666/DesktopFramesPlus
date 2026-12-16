using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Desktop_Frames
{
    internal sealed class ShellShortcutDrop : IDisposable
    {
        private const string ShellIdListFormat = "Shell IDList Array";
        private const string UnicodeDescriptors = "FileGroupDescriptorW";
        private const string AnsiDescriptors = "FileGroupDescriptor";
        private const string FileContents = "FileContents";
        private const string AppsFolder = "shell:AppsFolder";
        private const string AppsNamespace = "::{4234d49b-0245-4df3-b780-3893943456e1}";
        private const string ThisPc = "::{20d04fe0-3aea-1069-a2d8-08002b30309d}";
        private const string Network = "::{f02c1a0d-be21-4350-88b0-7367fc96ef3c}";
        private const uint AbsoluteParsingName = 0x80028000;
        private const int MaxPayloadBytes = 1024 * 1024;
        private const int MaxItems = 256;
        private readonly List<string> files = new();
        private readonly HashSet<string> linkedTargets = new(StringComparer.OrdinalIgnoreCase);
        private string directory;

        internal IReadOnlyList<string> Files => files;

        internal static bool OffersShellItems(System.Windows.IDataObject data) =>
            data.GetDataPresent(ShellIdListFormat, autoConvert: false) ||
            data.GetDataPresent(UnicodeDescriptors, autoConvert: false) ||
            data.GetDataPresent(AnsiDescriptors, autoConvert: false);

        internal static ShellShortcutDrop Read(System.Windows.IDataObject data)
        {
            var drop = new ShellShortcutDrop();
            try
            {
                var bytes = data.GetDataPresent(ShellIdListFormat, autoConvert: false) ? ReadPayload(data) : null;
                if (bytes != null) drop.CreateLinks(bytes);
                if (drop.Files.Count == 0 && data is ComDataObject native) drop.CreateVirtualLinks(native);
            }
            catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Could not import Windows Shell drop: {ex.Message}");
            }
            return drop;
        }

        internal static bool IsNativeShortcut(string path) =>
            Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
            (Utility.IsStoreAppShortcut(path) || ReadShortcutTarget(path) != null);

        internal static string? ReadRawFileTarget(string path)
        {
            const int MaxPathChars = 32768;
            const uint RawPath = 4;
            var link = new ShellLink();
            IntPtr buffer = Marshal.AllocHGlobal(MaxPathChars * sizeof(char));
            try
            {
                ((IPersistFile)link).Load(path, 0);
                Marshal.WriteInt16(buffer, 0);
                ((IShellLink)link).GetPath(buffer, MaxPathChars, IntPtr.Zero, RawPath);
                return Marshal.PtrToStringUni(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                Marshal.ReleaseComObject(link);
            }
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
                if (item == IntPtr.Zero) return null;
                string? target = ReadName(item, AbsoluteParsingName);
                if (IsDesktopItem(target)) return target;
                appsFolder = ParseName(AppsFolder);
                return IsAppChild(appsFolder, item) ? target ?? AppsFolder : null;
            }
            catch (COMException) { return null; }
            finally
            {
                Marshal.FreeCoTaskMem(item);
                Marshal.FreeCoTaskMem(appsFolder);
                Marshal.ReleaseComObject(link);
            }
        }

        private static IntPtr ParseName(string name) =>
            SHParseDisplayName(name, IntPtr.Zero, out var item, 0, out _) >= 0 ? item : IntPtr.Zero;

        private static bool IsAppChild(IntPtr appsFolder, IntPtr item) =>
            appsFolder != IntPtr.Zero && ILIsParent(appsFolder, item, true);

        private static bool IsDesktopItem(string? name)
        {
            if (name?.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) == true) name = name[6..];
            return string.Equals(name, ThisPc, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, Network, StringComparison.OrdinalIgnoreCase);
        }

        private static string? ReadName(IntPtr item, uint type)
        {
            int result = SHGetNameFromIDList(item, type, out var name);
            try { return result >= 0 ? Marshal.PtrToStringUni(name) : null; }
            finally { Marshal.FreeCoTaskMem(name); }
        }

        private static byte[] ReadPayload(System.Windows.IDataObject data)
        {
            if (data is ComDataObject native && ReadNativePayload(native, ShellIdListFormat, -1, TYMED.TYMED_HGLOBAL) is { } raw)
                return raw;

            return data.GetData(ShellIdListFormat, autoConvert: false) switch
            {
                MemoryStream stream when stream.Length <= MaxPayloadBytes => stream.ToArray(),
                byte[] bytes when bytes.Length <= MaxPayloadBytes => bytes,
                _ => null
            };
        }

        private static byte[]? ReadNativePayload(ComDataObject data, string name, int index, TYMED types)
        {
            var format = new FORMATETC
            {
                cfFormat = unchecked((short)DataFormats.GetDataFormat(name).Id),
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = index,
                tymed = types
            };
            if (data.QueryGetData(ref format) != 0) return null;
            STGMEDIUM medium;
            try { data.GetData(ref format, out medium); }
            catch (COMException) { return null; }
            try
            {
                if (medium.unionmember == IntPtr.Zero || (medium.tymed & types) == 0) return null;
                if (medium.tymed == TYMED.TYMED_ISTREAM) return ReadStream(medium.unionmember);
                if (medium.tymed != TYMED.TYMED_HGLOBAL) return null;
                ulong size = GlobalSize(medium.unionmember).ToUInt64();
                if (size == 0 || size > MaxPayloadBytes) return null;
                var address = GlobalLock(medium.unionmember);
                if (address == IntPtr.Zero) return null;
                try
                {
                    var bytes = new byte[(int)size];
                    Marshal.Copy(address, bytes, 0, bytes.Length);
                    return bytes;
                }
                finally { GlobalUnlock(medium.unionmember); }
            }
            finally { ReleaseStgMedium(ref medium); }
        }

        private static byte[]? ReadStream(IntPtr pointer)
        {
            object source = Marshal.GetObjectForIUnknown(pointer);
            var read = Marshal.AllocCoTaskMem(sizeof(int));
            try
            {
                var bytes = new byte[MaxPayloadBytes + 1];
                Marshal.WriteInt32(read, 0);
                ((IStream)source).Read(bytes, bytes.Length, read);
                int count = Marshal.ReadInt32(read);
                return count is > 0 and <= MaxPayloadBytes ? bytes[..count] : null;
            }
            finally
            {
                Marshal.FreeCoTaskMem(read);
                Marshal.ReleaseComObject(source);
            }
        }

        private void CreateVirtualLinks(ComDataObject data)
        {
            // A virtual shortcut can be delivered as a file descriptor and an indexed stream.
            byte[]? descriptors = ReadNativePayload(data, UnicodeDescriptors, -1, TYMED.TYMED_HGLOBAL);
            bool unicode = descriptors != null;
            descriptors ??= ReadNativePayload(data, AnsiDescriptors, -1, TYMED.TYMED_HGLOBAL);
            if (descriptors is not { Length: >= 4 }) return;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(descriptors);
            const int nameOffset = 72;
            int recordSize = nameOffset + (unicode ? 520 : 260);
            if (count > MaxItems || 4 + (int)count * recordSize > descriptors.Length) return;

            var appsFolder = ParseName(AppsFolder);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var nameBytes = descriptors.AsSpan(4 + i * recordSize + nameOffset, recordSize - nameOffset);
                    string name = (unicode ? Encoding.Unicode : Encoding.ASCII).GetString(nameBytes).Split('\0', 2)[0];
                    if (!name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                    byte[]? bytes = ReadNativePayload(data, FileContents, i, TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL);
                    if (bytes is not { Length: >= 76 } || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 76 ||
                        new Guid(bytes.AsSpan(4, 16)) != typeof(ShellLink).GUID) continue;

                    directory ??= Directory.CreateTempSubdirectory("DesktopFrames-Shell-").FullName;
                    string path = Path.Combine(directory, $"{Guid.NewGuid():N}.lnk");
                    try
                    {
                        File.WriteAllBytes(path, bytes);
                        SaveLinkTarget(ReadShortcutTarget(path), appsFolder);
                    }
                    finally { DeleteTemporaryLink(path); }
                }
            }
            finally { Marshal.FreeCoTaskMem(appsFolder); }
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

            var appsFolder = ParseName(AppsFolder);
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
                        SaveSupportedItem(item, appsFolder);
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

        private void SaveSupportedItem(IntPtr item, IntPtr appsFolder)
        {
            string? parsingName = ReadName(item, AbsoluteParsingName);
            if (IsAppChild(appsFolder, item) || IsDesktopItem(parsingName))
            {
                SaveLink(item, parsingName);
                return;
            }

            // A search result can carry a query-folder ID list. Resolve its application
            // identity before saving the link so it works after the search window closes.
            if (SaveAppByParsingName(parsingName, appsFolder) || appsFolder == IntPtr.Zero) return;
            const uint fileSystemPath = 0x80058000;
            if (ReadName(item, fileSystemPath) is { } path && !path.StartsWith(@"\\", StringComparison.Ordinal) &&
                SaveLinkTarget(ReadShortcutTarget(path), appsFolder)) return;
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreFromIDList(item, 0, ref iid, out var store) < 0 || store == null) return;
            try
            {
                if (SaveAppByParsingName(ReadProperty(store, "System.ParsingPath"), appsFolder) ||
                    SaveAppByParsingName(ReadProperty(store, "System.Link.TargetParsingPath"), appsFolder))
                    return;
                SaveAppById(ReadProperty(store, "System.AppUserModel.ID"), appsFolder);
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        private bool SaveLinkTarget(string? target, IntPtr appsFolder)
        {
            if (string.IsNullOrEmpty(target)) return false;
            if (IsDesktopItem(target))
            {
                IntPtr item = ParseName(target);
                if (item == IntPtr.Zero) return false;
                try { SaveLink(item, target); return true; }
                finally { Marshal.FreeCoTaskMem(item); }
            }
            return SaveAppByParsingName(target, appsFolder) || SaveAppById(target, appsFolder);
        }

        private bool SaveAppByParsingName(string? name, IntPtr appsFolder)
        {
            if (name == null || appsFolder == IntPtr.Zero) return false;
            foreach (string prefix in new[] { AppsFolder + @"\", AppsNamespace + @"\" })
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return SaveAppById(name[prefix.Length..], appsFolder);
            }
            return false;
        }

        private bool SaveAppById(string? id, IntPtr appsFolder)
        {
            if (appsFolder == IntPtr.Zero || string.IsNullOrWhiteSpace(id) || id.Length > 256 ||
                id.IndexOfAny(['\\', '/', ':', '\0', '\r', '\n']) >= 0)
                return false;
            IntPtr canonical = ParseName(AppsFolder + @"\" + id);
            if (canonical == IntPtr.Zero) return false;
            try
            {
                if (!IsAppChild(appsFolder, canonical)) return false;
                SaveLink(canonical, ReadName(canonical, AbsoluteParsingName) ?? id);
                return true;
            }
            finally { Marshal.FreeCoTaskMem(canonical); }
        }

        private static string? ReadProperty(IPropertyStore store, string name)
        {
            if (PSGetPropertyKeyFromName(name, out var key) < 0) return null;
            int result = store.GetValue(ref key, out var value);
            try { return result >= 0 && value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : null; }
            finally { PropVariantClear(ref value); }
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

        private void SaveLink(IntPtr item, string? target)
        {
            if (target != null && linkedTargets.Contains(target)) return;
            string? displayName = ReadName(item, 0);
            if (string.IsNullOrWhiteSpace(displayName)) return;

            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char character in invalid)
                displayName = displayName.Replace(character, '_');
            displayName = displayName.Trim().TrimEnd('.');
            if (displayName.Length == 0) return;
            if (displayName.Length > 100) displayName = displayName.Substring(0, 100);

            if (directory == null)
                directory = Directory.CreateTempSubdirectory("DesktopFrames-Shell-").FullName;
            string path = Path.Combine(directory, displayName + ".lnk");
            for (int suffix = 2; File.Exists(path); suffix++)
                path = Path.Combine(directory, $"{displayName} ({suffix}).lnk");

            var link = new ShellLink();
            try
            {
                ((IShellLink)link).SetIDList(item);
                ((IPersistFile)link).Save(path, true);
                files.Add(path);
                if (target != null) linkedTargets.Add(target);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
            {
                DeleteTemporaryLink(path);
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Could not create a Windows Shell shortcut for '{displayName}': {ex.Message}");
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

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            [PreserveSig] int GetValue(ref PropertyKey key, out PropertyVariant value);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid Format;
            public uint Id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyVariant
        {
            public ushort Type;
            public ushort Reserved1, Reserved2, Reserved3;
            public IntPtr Value, Padding;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr item, uint mask, out uint attributes);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetNameFromIDList(IntPtr item, uint displayNameType, out IntPtr name);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetPropertyStoreFromIDList(IntPtr item, uint flags, ref Guid iid, out IPropertyStore store);
        [DllImport("propsys.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int PSGetPropertyKeyFromName(string name, out PropertyKey key);
        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int PropVariantClear(ref PropertyVariant value);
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

