using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Desktop_Frames;

internal sealed class FrameFlipVisual : Adorner, IDisposable
{
    private const int PixelBudget = 360_000;
    private static readonly DependencyProperty WarpProgressProperty = DependencyProperty.Register(
        "WarpProgress", typeof(double), typeof(FrameFlipVisual),
        new PropertyMetadata(0d, (element, e) => ((FrameFlipVisual)element).UpdateMesh((double)e.NewValue)));
    private readonly AdornerLayer layer;
    private readonly FrameworkElement target;
    private readonly Viewport3D viewport;
    private readonly AxisAngleRotation3D? rotation;
    private readonly FrameSnapshotWarp? warp;
    private readonly FrameOrigamiMesh? origami;
    private readonly double edgeAngle;
    private readonly double originalOpacity;
    private readonly bool originalHitTest;
    private bool disposed;
    internal bool IsGenie { get; }
    internal bool DelaysFade => IsGenie || origami != null;
    internal int Duration => origami != null ? 520 : IsGenie ? 460 : warp == null ? 340 : 380;

    internal static FrameFlipVisual? TryCreate(NonActivatingWindow window, FrameVisibilityEffect effect)
    {
        if (RenderCapability.Tier == 0 ||
            window.Content is not FrameworkElement target || target.ActualWidth < 16 || target.ActualHeight < 16 ||
            AdornerLayer.GetAdornerLayer(target) is not { } layer) return null;

        try
        {
            double width = target.ActualWidth, height = target.ActualHeight;
            var dpi = VisualTreeHelper.GetDpi(target);
            double factor = Math.Min(1, Math.Sqrt(PixelBudget / (width * height * dpi.DpiScaleX * dpi.DpiScaleY)));
            double scaleX = dpi.DpiScaleX * factor, scaleY = dpi.DpiScaleY * factor;
            var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Floor(width * scaleX)),
                Math.Max(1, (int)Math.Floor(height * scaleY)), 96 * scaleX, 96 * scaleY, PixelFormats.Pbgra32);
            FrameSurfaceAppearance.RenderTransitionSnapshot(window, target, bitmap);
            bitmap.Freeze();
            return new FrameFlipVisual(target, layer, bitmap, width, height, effect);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException or OutOfMemoryException)
        {
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"3D frame capture skipped: {ex.Message}");
            return null;
        }
    }

    private FrameFlipVisual(FrameworkElement target, AdornerLayer layer, BitmapSource snapshot, double width, double height,
        FrameVisibilityEffect effect)
        : base(target)
    {
        this.target = target;
        this.layer = layer;
        originalOpacity = target.Opacity;
        originalHitTest = target.IsHitTestVisible;
        IsHitTestVisible = false;
        Focusable = false;
        IsGenie = effect == FrameVisibilityEffect.Genie3D;
        double x = width / 2, y = height / 2;
        bool accordion = effect == FrameVisibilityEffect.Accordion3D;
        bool foldsPaper = effect == FrameVisibilityEffect.Origami3D;
        var material = new DiffuseMaterial(new ImageBrush(snapshot));
        material.Freeze();
        var scene = new Model3DGroup();
        if (accordion || foldsPaper)
        {
            byte ambient = foldsPaper ? (byte)183 : (byte)205;
            byte directional = (byte)(255 - ambient);
            scene.Children.Add(new AmbientLight(Color.FromRgb(ambient, ambient, ambient)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(directional, directional, directional), new Vector3D(0, -0.5, -1)));
        }
        else if (IsGenie)
        {
            scene.Children.Add(new AmbientLight(Color.FromRgb(225, 225, 225)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(32, 32, 32), new Vector3D(0.3, -0.3, -1)));
        }
        else scene.Children.Add(new AmbientLight(Colors.White));

        if (foldsPaper)
        {
            origami = new FrameOrigamiMesh(width, height);
            scene.Children.Add(new GeometryModel3D(origami.Mesh, material));
        }
        else if (accordion || IsGenie)
        {
            warp = new FrameSnapshotWarp(width, height, accordion);
            scene.Children.Add(new GeometryModel3D(warp.Mesh, material));
        }
        else
        {
            // The free edge of each hinged effect recedes, keeping the projection inside the window.
            (Vector3D axis, double pivotX, double pivotY, double angle) = effect switch
            {
                FrameVisibilityEffect.Swing3D => (new Vector3D(0, 1, 0), -x, 0d, 78d),
                FrameVisibilityEffect.Tip3D => (new Vector3D(1, 0, 0), 0d, y, 76d),
                _ => (new Vector3D(0, 1, 0), 0d, 0d, 72d)
            };
            rotation = new AxisAngleRotation3D(axis, 0);
            edgeAngle = angle;
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection { new(-x, y, 0), new(-x, -y, 0), new(x, -y, 0), new(x, y, 0) },
                TextureCoordinates = new PointCollection { new(0, 0), new(0, 1), new(1, 1), new(1, 0) },
                TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
            };
            mesh.Freeze();
            scene.Children.Add(new GeometryModel3D(mesh, material) { Transform = new RotateTransform3D(rotation, pivotX, pivotY, 0) });
        }
        double distance = width * 3;
        viewport = new Viewport3D
        {
            IsHitTestVisible = false,
            ClipToBounds = true,
            Camera = new PerspectiveCamera(new Point3D(0, 0, distance), new Vector3D(0, 0, -1),
                new Vector3D(0, 1, 0), 2 * Math.Atan(x / distance) * 180 / Math.PI)
        };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        AddVisualChild(viewport);
        layer.Add(this);
        target.SetCurrentValue(UIElement.OpacityProperty, 0d);
        target.SetCurrentValue(UIElement.IsHitTestVisibleProperty, false);
    }

    internal void Animate(bool show, bool resume)
    {
        if (rotation == null)
        {
            double from = resume ? (double)GetValue(WarpProgressProperty) : show ? 1 : 0;
            BeginAnimation(WarpProgressProperty, AnimateValue(from, show ? 0 : 1));
        }
        else
        {
            double from = resume ? rotation.Angle : show ? edgeAngle : 0;
            rotation.BeginAnimation(AxisAngleRotation3D.AngleProperty, AnimateValue(from, show ? 0 : edgeAngle));
        }
    }

    private DoubleAnimation AnimateValue(double from, double to) =>
        new(from, to, new System.Windows.Duration(TimeSpan.FromMilliseconds(Duration)))
        {
            EasingFunction = DelaysFade ? null : new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };

    private void UpdateMesh(double progress)
    {
        warp?.Update(progress);
        origami?.Update(progress);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? viewport : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size MeasureOverride(Size constraint)
    {
        viewport.Measure(AdornedElement.RenderSize);
        return AdornedElement.RenderSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        viewport.Arrange(new Rect(finalSize));
        return finalSize;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        layer.Remove(this);
        if (rotation == null) BeginAnimation(WarpProgressProperty, null);
        else rotation.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
        viewport.Children.Clear();
        target.SetCurrentValue(UIElement.OpacityProperty, originalOpacity);
        target.SetCurrentValue(UIElement.IsHitTestVisibleProperty, originalHitTest);
    }
}
