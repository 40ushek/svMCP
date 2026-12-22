using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DrawingPackingEstimatorTests
{
    [Fact]
    public void CheckRelaxedMaxRectsFit_ReturnsTrue_WhenAnyOrderCanPack()
    {
        var frames = new List<(double w, double h)>
        {
            (60, 60),
            (40, 40),
            (40, 40)
        };

        var result = DrawingPackingEstimator.CheckRelaxedMaxRectsFit(
            frames,
            sheetWidth: 110,
            sheetHeight: 110,
            margin: 0,
            gap: 0,
            reservedAreas: new List<ReservedRect>());

        Assert.True(result.Fits);
        Assert.Equal(3, result.FrameCount);
        Assert.True(result.Attempts > 0);
        Assert.False(string.IsNullOrWhiteSpace(result.Order));
    }

    [Fact]
    public void CheckRelaxedMaxRectsFit_ReturnsFalse_WhenReservedAreaBlocksSheet()
    {
        var frames = new List<(double w, double h)>
        {
            (30, 30)
        };
        var reserved = new List<ReservedRect>
        {
            new(0, 0, 100, 100)
        };

        var result = DrawingPackingEstimator.CheckRelaxedMaxRectsFit(
            frames,
            sheetWidth: 100,
            sheetHeight: 100,
            margin: 0,
            gap: 0,
            reservedAreas: reserved);

        Assert.False(result.Fits);
        Assert.Equal(1, result.ReservedAreaCount);
        Assert.True(result.Attempts > 0);
    }

    [Theory]
    [InlineData(300, 0, 420, 100, 286, 80, true)]
    [InlineData(300, 0, 420, 100, 287, 80, false)]
    [InlineData(0, 0, 120, 100, 286, 80, true)]
    [InlineData(0, 0, 120, 100, 287, 80, false)]
    public void CheckRelaxedMaxRectsFit_KeepsASingleGapOnEverySideOfAnObstacle(
        double minX, double minY, double maxX, double maxY, double width, double height, bool expected)
    {
        // Sheet 420, margin 10: beside a table ending at 300 (or starting at 120) 286 mm are left after a 4 mm gap.
        var result = DrawingPackingEstimator.CheckRelaxedMaxRectsFit(
            [(width, height)], 420, 100, margin: 10, gap: 4, [new ReservedRect(minX, minY, maxX, maxY)]);

        Assert.Equal(expected, result.Fits);
    }

    [Fact]
    public void CreateBlockedRectangles_KeepsGapAllAroundForItemsWithoutTheirOwn()
    {
        var blocked = Assert.Single(DrawingPackingEstimator.CreateBlockedRectangles(
            new ReservedRect(0, 0, 100, 100), [new ReservedRect(40, 40, 60, 60)], gap: 5, itemsCarryGap: false));

        Assert.Equal(35, blocked.X, 6);
        Assert.Equal(35, blocked.Y, 6);
        Assert.Equal(30, blocked.Width, 6);
        Assert.Equal(30, blocked.Height, 6);
    }

    [Fact]
    public void CreateBlockedRectangles_CountsObstaclesInsideTheTrailingGapOfTheBin()
    {
        // 2 mm to the right of the bin and 2 mm below it, with a 5 mm gap.
        ReservedRect[] obstacles = [new(102, 40, 120, 60), new(40, -20, 60, -2)];

        var blocked = DrawingPackingEstimator
            .CreateBlockedRectangles(new ReservedRect(0, 0, 100, 100), obstacles, gap: 5)
            .ToList();

        Assert.Equal(2, blocked.Count);
        Assert.Equal((102.0, 3.0), (blocked[0].X, blocked[0].Width));
        Assert.Equal((102.0, 3.0), (blocked[1].Y, blocked[1].Height));
    }
}
