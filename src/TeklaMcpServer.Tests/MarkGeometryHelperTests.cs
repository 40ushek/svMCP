using System.Collections.Generic;
using TeklaMcpServer.Api.Algorithms.Geometry;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class MarkGeometryHelperTests
{
    [Fact]
    public void PolygonsIntersect_ForPerpendicularBoxesWithoutActualCrossing_ReturnsFalse()
    {
        var vertical = new List<double[]>
        {
            new[] { 1397.3, 4402.69 },
            new[] { 1397.3, 4019.37 },
            new[] { 1508.3, 4019.37 },
            new[] { 1508.3, 4402.69 }
        };

        var horizontal = Rectangle(1216.14, 3777.9, 1599.46, 3888.9);

        Assert.False(PolygonGeometry.Intersects(vertical, horizontal));
        Assert.False(PolygonGeometry.RectanglesOverlap(
            1397.3, 4019.37, 1508.3, 4402.69,
            1216.14, 3777.9, 1599.46, 3888.9));
    }

    [Fact]
    public void PolygonsIntersect_ForCrossingRotatedBoxes_ReturnsTrue()
    {
        var first = new List<double[]>
        {
            new[] { 587.13, 4289.42 },
            new[] { 627.51, 4186.03 },
            new[] { 1018.64, 4338.77 },
            new[] { 978.26, 4442.16 }
        };

        var second = Rectangle(700, 4240, 1090, 4350);

        Assert.True(PolygonGeometry.Intersects(first, second));
    }

    [Fact]
    public void TryGetMinimumTranslationVector_ForCrossingBoxes_ReturnsPositiveDepth()
    {
        var first = Rectangle(0, 0, 4, 2);

        var second = Rectangle(3, 1, 7, 3);

        Assert.True(PolygonGeometry.TryGetMinimumTranslationVector(first, second, out var axisX, out var axisY, out var depth));
        Assert.True(depth > 0);
        Assert.True(System.Math.Abs(axisX) > 0 || System.Math.Abs(axisY) > 0);
    }
}
