using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    public sealed class FrameIconImage : Image
    {
        private Transform? hoverArtworkTransform;
        internal Action<int, int, bool> LoadArtwork { get; set; }
        internal Action? RefreshBuiltInArtwork { get; set; }
        internal (DateTime Write, bool Broken)? LastCheck { get; set; }
        private int generation;
        private int lastPixels;
        private bool network;
        private volatile bool grayscale;
        internal bool Grayscale => grayscale;

        internal void SetHoverArtworkTransform(Transform? transform)
        {
            hoverArtworkTransform = transform;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (hoverArtworkTransform == null)
            {
                base.OnRender(drawingContext);
                return;
            }
            // Keep a fixed hit rectangle even when the artwork has moved away from an edge.
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            drawingContext.PushTransform(hoverArtworkTransform);
            base.OnRender(drawingContext);
            drawingContext.Pop();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
            hoverArtworkTransform == null ? base.HitTestCore(hitTestParameters) :
            new Rect(RenderSize).Contains(hitTestParameters.HitPoint)
                ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

        protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            TryHover();
        }

        protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            TryHover();
        }

        private void TryHover()
        {
            if (Source != null && (LoadArtwork != null || RefreshBuiltInArtwork != null))
                IconHoverAnimation.Enter(this);
        }

        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            IconHoverAnimation.Leave(this);
        }

        protected override void OnPreviewMouseDown(System.Windows.Input.MouseButtonEventArgs e)
        {
            IconHoverAnimation.Reset();
            base.OnPreviewMouseDown(e);
        }

        internal void SetGrayscale(bool value)
        {
            if (grayscale == value) return;
            grayscale = value;
            if (started) Request(false, force: true);
        }


        public static readonly DependencyProperty ShellPathProperty = DependencyProperty.Register(
            nameof(ShellPath), typeof(string), typeof(FrameIconImage), new PropertyMetadata(null,
                (source, change) => ((FrameIconImage)source).SetShellPath(change.NewValue as string)));

        public string ShellPath
        {
            get => (string)GetValue(ShellPathProperty);
            set => SetValue(ShellPathProperty, value);
        }

        private bool started;
        private void SetShellPath(string path)
        {
            Interlocked.Increment(ref generation);
            lastPixels = 0;
            Source = null;
            if (string.IsNullOrEmpty(path)) { LoadArtwork = null; return; }
            LoadArtwork = (pixels, request, refresh) =>
            {
                var bitmap = FrameIconArtwork.Shell(path, pixels, refresh) ?? Utility.GetShellIcon(path, false);
                Dispatcher.BeginInvoke(new Action(() => { if (IsCurrent(request)) Source = bitmap; }));
            };
            StartLoading(path.StartsWith(@"\\", StringComparison.Ordinal));
        }

        internal void StartLoading(bool isNetwork)
        {
            network = isNetwork;
            if (started) { Request(false); return; }
            started = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            Loaded += (_, _) => Request(false);
            SizeChanged += (_, _) => Request(false);
            Unloaded += (_, _) => { Interlocked.Increment(ref generation); lastPixels = 0; };
            Request(false);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            RefreshBuiltInArtwork?.Invoke();
            Request(false);
        }

        internal void RefreshArtwork() => Request(true);
        internal bool IsCurrent(int request) => request == Volatile.Read(ref generation);

        private void Request(bool refresh, bool force = false)
        {
            if (!IsLoaded || LoadArtwork == null) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            int pixels = Math.Clamp((int)Math.Ceiling(Math.Max(Width * dpi.DpiScaleX, Height * dpi.DpiScaleY)), 1, 256);
            if (!refresh && !force && pixels == lastPixels) return;
            lastPixels = pixels;
            int request = Interlocked.Increment(ref generation);
            FrameIconArtwork.Enqueue(network, () =>
            {
                if (IsCurrent(request)) LoadArtwork(pixels, request, refresh);
            });
        }
    }

    internal static class FrameIconArtwork
    {
        private static readonly BlockingCollection<Action> local = StartWorker();
        private static readonly BlockingCollection<Action> remote = StartWorker();
        private static readonly Dictionary<(string Path, int? Index, int Pixels), (DateTime Stamp, BitmapSource Icon)> cache = new();

        private static BlockingCollection<Action> StartWorker()
        {
            var work = new BlockingCollection<Action>();
            var worker = new Thread(() =>
            {
                foreach (var action in work.GetConsumingEnumerable())
                {
                    try { action(); }
                    catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, ex.Message); }
                }
            }) { IsBackground = true, Name = "Frame icon loader" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return work;
        }

        internal static void Enqueue(bool network, Action action) => (network ? remote : local).Add(action);

        internal static void ClearCache() { lock (cache) cache.Clear(); }

        internal static BitmapSource Shell(string path, int pixels, bool refresh) => Get(path, null, pixels, refresh);

        internal static (string Path, int Index) SplitIconLocation(string location)
        {
            int index = 0;
            int comma = location.LastIndexOf(',');
            if (comma >= 0 && int.TryParse(location.Substring(comma + 1), out index))
                location = location.Substring(0, comma);
            return (location.Trim().Trim('"'), index);
        }

        internal static BitmapSource ShortcutResource(string shortcut, string location, int pixels, bool refresh)
        {
            var (path, index) = SplitIconLocation(location);
            return Resource(shortcut, path, index, pixels, refresh);
        }

        internal static BitmapSource Resource(string shortcut, string path, int index, int pixels, bool refresh)
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (path.Length == 0) return null;
            if (index == 0 && ShortcutBuiltInIcon.FromLocation(path) is { } icon) return icon.Image(pixels);
            try { return Get(Path.GetFullPath(path, Path.GetDirectoryName(Path.GetFullPath(shortcut))), index, pixels, refresh); }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        private static BitmapSource Get(string path, int? index, int pixels, bool refresh)
        {
            try
            {
                path = Path.GetFullPath(path);
                var key = (path.ToUpperInvariant(), index, pixels);
                var stamp = File.GetLastWriteTimeUtc(path);
                lock (cache)
                    if (!refresh && cache.TryGetValue(key, out var hit) && hit.Stamp == stamp) return hit.Icon;

                var icon = index.HasValue ? ReadResource(path, index.Value, pixels) : ReadShell(path, pixels);
                if (icon == null) return null;
                icon.Freeze();
                lock (cache)
                {
                    if (cache.Count >= 512 && !cache.ContainsKey(key)) cache.Clear();
                    cache[key] = (stamp, icon);
                }
                return icon;
            }
            catch (Exception) { return null; }
        }

        private static BitmapSource ReadResource(string path, int index, int pixels)
        {
            var nativeSize = FindNativeIconSize(path, index, pixels);
            if (nativeSize is NativeSize size)
            {
                var nativeIcon = ExtractIcon(path, index, size.Width, size.Height);
                if (nativeIcon != null) return DownscaleToFit(nativeIcon, pixels);
            }
            return ExtractIcon(path, index, pixels, pixels);
        }

        private static BitmapSource ExtractIcon(string path, int index, int width, int height)
        {
            uint count = PrivateExtractIcons(path, index, width, height, out var handle, out _, 1, 0);
            if (handle == IntPtr.Zero) return null;
            try
            {
                return count == 1
                    ? Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())
                    : null;
            }
            finally { DestroyIcon(handle); }
        }

        private static NativeSize? FindNativeIconSize(string path, int index, int pixels)
        {
            if (Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new BinaryReader(stream);
                    if (stream.Length < 6 || reader.ReadUInt16() != 0 || reader.ReadUInt16() != 1) return null;
                    int count = reader.ReadUInt16();
                    if (stream.Length < 6 + 16L * count) return null;
                    var sizes = new List<NativeSize>(count);
                    for (int i = 0; i < count; i++)
                    {
                        sizes.Add(DecodeIconSize(reader.ReadByte(), reader.ReadByte()));
                        stream.Position += 14;
                    }
                    return SelectNativeIconSize(sizes, pixels);
                }
                catch (IOException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
            }

            // Map the file for resource inspection only. The module's code is never loaded for execution.
            const uint loadAsDataFile = 0x00000002;
            var module = LoadLibraryEx(path, IntPtr.Zero, loadAsDataFile);
            if (module == IntPtr.Zero) return null;
            try
            {
                var groupType = new IntPtr(14); // RT_GROUP_ICON
                IntPtr resource = IntPtr.Zero;
                if (index < 0)
                {
                    if (index < -ushort.MaxValue) return null;
                    resource = FindResource(module, new IntPtr(-index), groupType);
                }
                else
                {
                    int remaining = index;
                    EnumResourceNames(module, groupType, (handle, type, name, _) =>
                    {
                        if (remaining-- != 0) return true;
                        resource = FindResource(handle, name, type);
                        return false;
                    }, IntPtr.Zero);
                }
                if (resource == IntPtr.Zero) return null;

                uint length = SizeofResource(module, resource);
                if (length < 6) return null;
                var loaded = LoadResource(module, resource);
                if (loaded == IntPtr.Zero) return null;
                var group = LockResource(loaded);
                if (group == IntPtr.Zero || Marshal.ReadInt16(group, 0) != 0 || Marshal.ReadInt16(group, 2) != 1)
                    return null;

                int entries = unchecked((ushort)Marshal.ReadInt16(group, 4));
                if (length < 6 + 14L * entries) return null;
                var sizes = new List<NativeSize>(entries);
                for (int i = 0; i < entries; i++)
                {
                    int offset = 6 + 14 * i;
                    sizes.Add(DecodeIconSize(Marshal.ReadByte(group, offset), Marshal.ReadByte(group, offset + 1)));
                }
                return SelectNativeIconSize(sizes, pixels);
            }
            finally { FreeLibrary(module); }
        }

        private static NativeSize DecodeIconSize(byte width, byte height) =>
            new NativeSize { Width = width == 0 ? 256 : width, Height = height == 0 ? 256 : height };

        private static NativeSize? SelectNativeIconSize(List<NativeSize> sizes, int pixels)
        {
            NativeSize? selected = null;
            int selectedSide = 0;
            foreach (var size in sizes)
            {
                int side = Math.Max(size.Width, size.Height);
                if (side == pixels) return size;
                if (selected == null ||
                    (selectedSide < pixels && side > selectedSide) ||
                    (selectedSide > pixels && side > pixels && side < selectedSide))
                {
                    selected = size;
                    selectedSide = side;
                }
            }
            return selected;
        }

        internal static BitmapSource AppsFolderIcon(string target, int pixels)
        {
            if (string.IsNullOrEmpty(target) || target.Equals("shell:AppsFolder", StringComparison.OrdinalIgnoreCase))
                return null;
            return ReadShell(target.Contains(":") ? target : @"shell:AppsFolder\" + target, pixels);
        }

        private static BitmapSource ReadShell(string path, int pixels)
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) < 0) return null;
            try
            {
                const int biggerSizeOk = 1;
                const int iconOnly = 4;
                if (factory.GetImage(new NativeSize { Width = pixels, Height = pixels }, iconOnly | biggerSizeOk, out var handle) < 0)
                    return null;
                try
                {
                    // Keep the alpha bytes when copying the icon out of the native bitmap.
                    if (GetObject(handle, Marshal.SizeOf<NativeBitmap>(), out var bm) == 0) return null;
                    int height = Math.Abs(bm.Height);
                    var info = new BitmapHeader { Size = 40, Width = bm.Width, Height = -height, Planes = 1, Bits = 32 };
                    var data = new byte[checked(bm.Width * height * 4)];
                    var dc = GetDC(IntPtr.Zero);
                    try
                    {
                        if (GetDIBits(dc, handle, 0, (uint)height, data, ref info, 0) != height) return null;
                    }
                    finally { ReleaseDC(IntPtr.Zero, dc); }
                    NormalizeShellAlpha(data);
                    var bitmap = BitmapSource.Create(bm.Width, height, 96, 96, PixelFormats.Pbgra32, null, data, bm.Width * 4);
                    return DownscaleToFit(bitmap, pixels);
                }
                finally { DeleteObject(handle); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }

        private static void NormalizeShellAlpha(byte[] pixels)
        {
            for (int offset = 0; offset < pixels.Length; offset += 4)
            {
                int alpha = pixels[offset + 3];
                // A channel above alpha cannot be premultiplied. Leave valid edge
                // pixels alone and repair colours that would bleed through in WPF.
                if (pixels[offset] <= alpha && pixels[offset + 1] <= alpha && pixels[offset + 2] <= alpha)
                    continue;

                for (int channel = 0; channel < 3; channel++)
                {
                    int index = offset + channel;
                    pixels[index] = (byte)((pixels[index] * alpha + 127) / 255);
                }
            }
        }

        private static BitmapSource DownscaleToFit(BitmapSource source, int pixels)
        {
            int longestSide = Math.Max(source.PixelWidth, source.PixelHeight);
            if (longestSide <= pixels) return source;

            double scale = (double)pixels / longestSide;
            int width = Math.Max(1, (int)Math.Round(source.PixelWidth * scale));
            int height = Math.Max(1, (int)Math.Round(source.PixelHeight * scale));
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var drawing = visual.RenderOpen())
                drawing.DrawImage(source, new Rect(0, 0, width, height));

            var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual);
            return result;
        }

        internal static BitmapSource ToGrayscale(BitmapSource source)
        {
            if (source.Format != PixelFormats.Pbgra32)
                source = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);

            int stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            for (int offset = 0; offset < pixels.Length; offset += 4)
            {
                byte gray = (byte)((72 * pixels[offset] + 715 * pixels[offset + 1] + 213 * pixels[offset + 2] + 500) / 1000);
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = gray;
            }
            return BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
                PixelFormats.Pbgra32, null, pixels, stride);
        }

        [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeBitmap
        {
            public int Type, Width, Height, WidthBytes;
            public ushort Planes, Bits;
            public IntPtr Data;
        }
        [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader
        {
            public uint Size;
            public int Width, Height;
            public ushort Planes, Bits;
            public uint Compression, ImageSize;
            public int XPels, YPels;
            public uint Used, Important;
        }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
        [return: MarshalAs(UnmanagedType.Bool)]
        private delegate bool EnumResourceNameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr state);

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll", EntryPoint = "EnumResourceNamesW")]
        private static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumResourceNameCallback callback, IntPtr state);
        [DllImport("kernel32.dll", EntryPoint = "FindResourceW")]
        private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll")] private static extern uint SizeofResource(IntPtr module, IntPtr resource);
        [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
        [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr resourceData);
        [DllImport("user32.dll", EntryPoint = "PrivateExtractIconsW", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string path, int index, int width, int height, out IntPtr icon, out uint id, uint count, uint flags);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr bitmap);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr bitmap, int size, out NativeBitmap result);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint first, uint lines, [Out] byte[] data, ref BitmapHeader info, uint usage);
    }
}

