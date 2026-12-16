using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Desktop_Frames;

internal sealed class FrameOrigamiMesh
{
    private static readonly Point hub = new(0.43, 0.48);
    private static readonly Point[] perimeter =
        [new(0, 0), new(0.62, 0), new(1, 0), new(1, 1), new(0.34, 1), new(0, 1), new(0, 0.62)];
    private static readonly double[] delays = [0, 0.08, 0.19, 0.035, 0.15, 0.06, 0.105];
    private readonly double width;
    private readonly double height;
    internal MeshGeometry3D Mesh { get; }

    internal FrameOrigamiMesh(double width, double height)
    {
        this.width = width;
        this.height = height;
        var texture = new PointCollection(perimeter.Length * 6);
        var triangles = new Int32Collection(perimeter.Length * 6);
        AddPieces(0, 0, (x, y, _) => texture.Add(new Point(x, y)));
        for (int i = 0; i < texture.Count; i++) triangles.Add(i);
        texture.Freeze();
        triangles.Freeze();
        Mesh = new MeshGeometry3D { TextureCoordinates = texture, TriangleIndices = triangles };
        Update(0);
    }

    internal void Update(double progress)
    {
        var points = new Point3DCollection(Mesh.TriangleIndices.Count);
        AddPieces(progress, Math.Min(width, height), (x, y, depth) =>
        {
            double perspective = 1 + depth / (3 * width);
            points.Add(new Point3D((x - 0.5) * width * perspective, (0.5 - y) * height * perspective, -depth));
        });
        points.Freeze();
        Mesh.Positions = points;
    }

    // Seven unequal wedges cover the flat frame. Each folds around a crease from the hub to its outer edge.
    private static void AddPieces(double progress, double size, Action<double, double, double> add)
    {
        double gatheredSize = 1 - 0.84 * SmoothStep((progress - 0.18) / 0.82);
        for (int piece = 0; piece < perimeter.Length; piece++)
        {
            Point left = perimeter[piece], right = perimeter[(piece + 1) % perimeter.Length];
            Point creaseTip = left + (right - left) * 0.5;
            Point center = hub + (creaseTip - hub) * (2d / 3);
            double delay = delays[piece];
            double phase = Math.Clamp((progress - delay) / (1 - delay), 0, 1);
            double fold = SmoothStep(phase / 0.82);
            double pieceSize = 1 - 0.24 * fold;
            double depth = size * fold * gatheredSize;
            Point leftFold = left + (creaseTip - left) * (0.74 * fold);
            Point rightFold = right + (creaseTip - right) * (0.65 * fold);
            double leftDepth = piece % 2 == 0 ? 0.05 : 0.52;
            double rightDepth = piece % 2 == 0 ? 0.52 : 0.05;

            void Vertex(Point point, double z)
            {
                var placed = hub + (center + (point - center) * pieceSize - hub) * gatheredSize;
                add(placed.X, placed.Y, depth * z);
            }

            Vertex(hub, 0.24);
            Vertex(creaseTip, 0.24);
            Vertex(leftFold, leftDepth);
            Vertex(hub, 0.24);
            Vertex(rightFold, rightDepth);
            Vertex(creaseTip, 0.24);
        }
    }

    private static double SmoothStep(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
