using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Desktop_Frames;

internal sealed class FrameSnapshotWarp
{
    private readonly double width;
    private readonly double height;
    private readonly bool accordion;
    private const int AccordionStrips = 3;
    private const int GenieRows = 18;
    private const int GenieColumns = 2;
    internal MeshGeometry3D Mesh { get; }

    internal FrameSnapshotWarp(double width, double height, bool accordion)
    {
        this.width = width;
        this.height = height;
        this.accordion = accordion;
        Mesh = accordion ? CreateAccordionMesh() : CreateGenieMesh();
        Update(0);
    }

    private static MeshGeometry3D CreateAccordionMesh()
    {
        var texture = new PointCollection(AccordionStrips * 4);
        var triangles = new Int32Collection(AccordionStrips * 6);
        for (int i = 0; i < AccordionStrips; i++)
        {
            double top = i / (double)AccordionStrips, bottom = (i + 1) / (double)AccordionStrips;
            texture.Add(new Point(0, top));
            texture.Add(new Point(0, bottom));
            texture.Add(new Point(1, bottom));
            texture.Add(new Point(1, top));
            int index = i * 4;
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index);
            triangles.Add(index + 2);
            triangles.Add(index + 3);
        }
        texture.Freeze();
        triangles.Freeze();
        return new MeshGeometry3D { TextureCoordinates = texture, TriangleIndices = triangles };
    }

    internal void Update(double progress)
    {
        var points = accordion ? AccordionPose(progress) : GeniePose(progress);
        points.Freeze();
        Mesh.Positions = points;
    }

    private Point3DCollection AccordionPose(double progress)
    {
        double halfWidth = width / 2, top = height / 2;
        double angle = progress * 76 * Math.PI / 180;
        double foldedHeight = height * Math.Cos(angle);
        double foldDepth = Math.Min(height / AccordionStrips, width) * Math.Sin(angle);
        var points = new Point3DCollection(AccordionStrips * 4);
        double upperY = top, upperZ = 0;
        for (int i = 1; i <= AccordionStrips; i++)
        {
            double lowerY = top - i / (double)AccordionStrips * foldedHeight;
            double lowerZ = i % 2 == 0 ? 0 : -foldDepth;
            // Separate vertices keep the shading crisp at each accordion hinge.
            points.Add(new(-halfWidth, upperY, upperZ));
            points.Add(new(-halfWidth, lowerY, lowerZ));
            points.Add(new(halfWidth, lowerY, lowerZ));
            points.Add(new(halfWidth, upperY, upperZ));
            upperY = lowerY;
            upperZ = lowerZ;
        }
        return points;
    }

    private static MeshGeometry3D CreateGenieMesh()
    {
        const int stride = GenieColumns + 1;
        var texture = new PointCollection((GenieRows + 1) * stride);
        var triangles = new Int32Collection(GenieRows * GenieColumns * 6);
        for (int row = 0; row <= GenieRows; row++)
        for (int column = 0; column <= GenieColumns; column++)
        {
            texture.Add(new(column / (double)GenieColumns, row / (double)GenieRows));
            if (row == GenieRows || column == GenieColumns) continue;
            int top = row * stride + column, bottom = top + stride;
            triangles.Add(top);
            triangles.Add(bottom);
            triangles.Add(bottom + 1);
            triangles.Add(top);
            triangles.Add(bottom + 1);
            triangles.Add(top + 1);
        }
        texture.Freeze();
        triangles.Freeze();
        return new MeshGeometry3D { TextureCoordinates = texture, TriangleIndices = triangles };
    }

    private Point3DCollection GeniePose(double progress)
    {
        double gather = SmoothStep(progress / 0.37);
        double draw = SmoothStep((progress - 0.13) / 0.87);
        double remaining = 1 - 0.985 * draw;
        double halfWidth = width / 2, halfHeight = height / 2;
        double cameraDistance = width * 3;
        double depthScale = Math.Min(width, height) * 0.18 * gather;
        var points = new Point3DCollection((GenieRows + 1) * (GenieColumns + 1));
        for (int row = 0; row <= GenieRows; row++)
        {
            double sourceHeight = 1 - row / (double)GenieRows;
            double distance = remaining * sourceHeight * (1 - 0.34 * draw * (1 - sourceHeight));
            double y = height * distance - halfHeight;
            // Define the funnel in frame coordinates. Texture rows move through it as the frame shortens.
            double left = 1 - 0.956 * gather * (1 - SmoothStep(distance / 0.55));
            double right = 1 - 0.956 * gather * (1 - SmoothStep(distance / 0.68));
            for (int column = 0; column <= GenieColumns; column++)
            {
                double across = column / (double)GenieColumns;
                double x = halfWidth * (-left + across * (left + right));
                double depth = depthScale * (1 - SmoothStep(distance / 0.68)) * (0.35 + 2.6 * across * (1 - across));
                // Offset the vertices in depth while keeping their projected silhouette inside the frame.
                double perspective = 1 + depth / cameraDistance;
                points.Add(new(x * perspective, y * perspective, -depth));
            }
        }
        return points;
    }

    private static double SmoothStep(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
