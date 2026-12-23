global using static TeklaMcpServer.Tests.TestShapes;

using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Tests;

/// <summary>Short spellings of the plain geometry records most tests start from.</summary>
internal static class TestShapes
{
    public static DrawingLineInfo Line(double startX, double startY, double endX, double endY) =>
        new() { StartX = startX, StartY = startY, EndX = endX, EndY = endY };

    public static DrawingBoundsInfo Bounds(double minX, double minY, double maxX, double maxY) =>
        new() { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY };

    public static DrawingPointInfo Point(double x, double y, int order = 0) => new() { X = x, Y = y, Order = order };

    /// <summary>Corners counter-clockwise from the lower left one.</summary>
    public static List<double[]> Rectangle(double minX, double minY, double maxX, double maxY) =>
        [[minX, minY], [maxX, minY], [maxX, maxY], [minX, maxY]];
}
