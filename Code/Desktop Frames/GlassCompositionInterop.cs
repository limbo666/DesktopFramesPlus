using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;

namespace Desktop_Frames;

internal enum GlassEngine { Wpf, CompositionWallpaper, CompositionLive, CompositionHybrid }

/// <summary>Minimal ABI bindings for the Windows.UI.Composition desktop Visual Layer.</summary>
internal static class GlassCompositionInterop
{
    private static readonly Guid Compositor = new("B403CA50-7F8C-4E83-985F-CC45060036D8");
    private static readonly Guid DesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
    private static readonly Guid CompositionTarget = new("A1BEA8BA-D726-4663-8129-6B5E7927FFA6");
    private static readonly Guid Visual = new("117E202D-A859-4C89-873B-C2AA566788E3");
    private static readonly Guid SpriteVisual = new("08E05581-1AD1-4F97-9757-402D76E4233B");
    private static readonly Guid CompositionBrush = new("AB0D7608-30C0-40E9-B568-B60A6BD1FB46");
    private static readonly Guid HostBackdrop = new("C9DD8EF0-6EB1-4E3C-A658-675D9C64D4AB");
    private static readonly Guid BlurredWallpaper = new("0D8FB190-F122-5B8D-9FDD-543B0D8EB7F3");

    // Slots include the three IUnknown and three IInspectable methods for WinRT interfaces.
    private const int CreateSpriteVisualSlot = 22;
    private const int CreateBackdropSlot = 6;
    private const int SetRootSlot = 7;
    private const int SetBrushSlot = 7;
    private const int SetOpacitySlot = 23;
    private const int SetSizeSlot = 36;

    private static Reference? sharedCompositor;
    private static Reference? queue;
    private static bool initialized;

    internal static (Reference Target, Reference Root) Attach(nint window, GlassEngine engine)
    {
        var compositor = GetCompositor();
        using var desktop = compositor.Query(DesktopInterop);
        Check(Call<CreateTarget>(desktop, 3)(desktop.Value, window, 0, out nint targetPointer), "CreateDesktopWindowTarget");
        using var targetObject = new Reference(targetPointer);
        var target = targetObject.Query(CompositionTarget);
        Reference? root = null;
        try
        {
            Check(Call<ReturnObject>(compositor, CreateSpriteVisualSlot)(compositor.Value, out nint spritePointer), "CreateSpriteVisual");
            using var spriteObject = new Reference(spritePointer);
            using var sprite = spriteObject.Query(SpriteVisual);
            root = spriteObject.Query(Visual);
            using var backdropFactory = compositor.Query(engine == GlassEngine.CompositionLive ? HostBackdrop : BlurredWallpaper);
            Check(Call<ReturnObject>(backdropFactory, CreateBackdropSlot)(backdropFactory.Value, out nint backdropPointer), "Create backdrop brush");
            if (backdropPointer == 0) throw new COMException("No wallpaper backdrop", unchecked((int)0x80004005));
            using var backdrop = new Reference(backdropPointer);
            using var brush = backdrop.Query(CompositionBrush);
            Check(Call<SetObject>(sprite, SetBrushSlot)(sprite.Value, brush.Value), "Set brush");
            SetRoot(target, root);
            return (target, root);
        }
        catch
        {
            root?.Dispose();
            target.Dispose();
            throw;
        }
    }

    internal static void SetSize(Reference visual, int width, int height) =>
        Check(Call<SetVector2>(visual, SetSizeSlot)(visual.Value, new Vector2(width, height)), "Set size");

    internal static void SetOpacity(Reference visual, float opacity) =>
        Check(Call<SetFloat>(visual, SetOpacitySlot)(visual.Value, opacity), "Set opacity");

    internal static void SetRoot(Reference target, Reference? visual) =>
        Check(Call<SetObject>(target, SetRootSlot)(target.Value, visual?.Value ?? 0), "Set root");

    private static Reference GetCompositor()
    {
        if (sharedCompositor != null) return sharedCompositor;

        if (!initialized)
        {
            Check(RoInitialize(0), "Initialize Windows Runtime");
            initialized = true;
            Application.Current.Exit += (_, _) => Shutdown();
        }
        if (queue == null)
        {
            Check(CreateDispatcherQueueController(new QueueOptions(12, 2, 0), out nint controller), "CreateDispatcherQueueController");
            queue = new Reference(controller);
        }

        const string className = "Windows.UI.Composition.Compositor";
        Check(WindowsCreateString(className, className.Length, out nint classId), "Create runtime class name");
        try
        {
            Check(RoActivateInstance(classId, out nint instance), "Activate Compositor");
            using var activated = new Reference(instance);
            sharedCompositor = activated.Query(Compositor);
            return sharedCompositor;
        }
        finally { WindowsDeleteString(classId); }
    }

    private static void Shutdown()
    {
        sharedCompositor?.Dispose();
        sharedCompositor = null;
        if (queue != null)
        {
            if (Call<ReturnObject>(queue, 7)(queue.Value, out nint action) >= 0 && action != 0)
                Marshal.Release(action);
            queue.Dispose();
            queue = null;
        }
        if (initialized) RoUninitialize();
        initialized = false;
    }

    private static T Call<T>(Reference obj, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj.Value), slot * IntPtr.Size));

    internal static void Check(int result, string operation)
    {
        if (result < 0) throw new COMException(operation, result);
    }

    internal sealed class Reference(nint value) : IDisposable
    {
        internal nint Value { get; private set; } = value;

        internal Reference Query(Guid service)
        {
            Check(Marshal.QueryInterface(Value, ref service, out nint result), $"Query {service}");
            return new Reference(result);
        }

        public void Dispose()
        {
            if (Value == 0) return;
            Marshal.Release(Value);
            Value = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct QueueOptions(int Size, int ThreadType, int ApartmentType);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int CreateTarget(nint self, nint hwnd, int topmost, out nint result);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int ReturnObject(nint self, out nint result);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int SetObject(nint self, nint value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int SetVector2(nint self, Vector2 value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int SetFloat(nint self, float value);

    [DllImport("CoreMessaging.dll")] private static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint value);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint value);
    [DllImport("combase.dll")] private static extern int RoActivateInstance(nint className, out nint instance);
    [DllImport("combase.dll")] private static extern int RoInitialize(int type);
    [DllImport("combase.dll")] private static extern void RoUninitialize();
}
