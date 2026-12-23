using System;
using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class ViewShorteningCoordinateMapperTests
{
    [Theory]
    [InlineData(0d)]
    [InlineData(1d)]
    [InlineData(10d)]
    [InlineData(250d)]
    [InlineData(1000d)]
    public void VisiblePointsRoundTripAcrossSeveralCutsWithKeptSpaces(double space)
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[] {
            new ViewShorteningVisibleBox(0, 0, 100, 100),
            new ViewShorteningVisibleBox(300, 300, 500, 500),
            new ViewShorteningVisibleBox(800, 800, 1000, 1000)
        }, space);
        foreach (var raw in new[] { -20d, 0, 50, 100, 300, 301, 495, 500, 800, 801, 1000, 1020 })
        {
            var visual = mapper.ConvertPointToVisual(raw, raw);
            var restored = mapper.ConvertPointToRaw(visual[0], visual[1]);
            // With zero kept space both sides of a cut share one visual boundary;
            // the existing inverse selects the earlier edge, so it is not a unique inverse there.
            if (space == 0 && raw is 300 or 800) continue;
            Assert.Equal(raw, restored[0], 6);
            Assert.Equal(raw, restored[1], 6);
        }
    }

    [Fact]
    public void ReverseMappingKeepsTheEndOfTheSecondVisibleIntervalAfterANonzeroGap()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[] {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500),
            new ViewShorteningVisibleBox(800, 0, 1000, 500)
        }, 10);
        Assert.Equal(305, mapper.ConvertPointToVisual(495, 250)[0], 6);
        Assert.Equal(495, mapper.ConvertPointToRaw(305, 250)[0], 6);
    }

    [Fact]
    public void AKeptGapCanBeWiderThanTheRawCut()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[] {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(120, 0, 220, 500)
        }, 50);
        Assert.Equal(150, mapper.ConvertPointToVisual(120, 250)[0], 6);
        Assert.Equal(120, mapper.ConvertPointToRaw(150, 250)[0], 6);
    }

    [Theory]
    [InlineData(11070.921, 285.809, 1, 5402.18)] // set 17966
    [InlineData(7700.817, 650.102, 1, 4119.19)] // set 17828
    [InlineData(5119.056, 5448.166, -1, -2881.33)] // set 17768
    public void M55ObservedLineIsOffsetFromTheVisualPoint(double rawStart, double distance, int sign, double observedLine)
    {
        // Read-only presentation probe, 2026-11-15, M.55 Unten (4567), scale 1:10.
        // Presentation coordinates were multiplied by scale; raw starts came from segment
        // connectivity. The first cut is narrower than the retained paper gap of 5 mm.
        var intervals = new[] {
            (-10.714929, 687.403458), (711.275365, 1562.048324),
            (2482.777905, 3060.919973), (4818.542349, 5780.919341),
            (7510.425015, 7811.209525), (8090.919441, 8500.919086),
            (9845.137871, 10517.280962), (10766.168928, 11235.58808)
        };
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(
            Array.ConvertAll(intervals, interval => new ViewShorteningVisibleBox(interval.Item1, -298.832866, interval.Item2, 85.66)), 50);
        var predictedLine = mapper.ConvertPointToVisual(rawStart, 0)[0] + sign * distance;
        Assert.InRange(Math.Abs(predictedLine - observedLine), 0, 0.01);
    }

    [Fact]
    public void ConvertPoint_SubtractsPriorGapsOnX()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500),
            new ViewShorteningVisibleBox(800, 0, 1000, 500)
        });

        var converted = mapper.ConvertPoint(850, 250);

        Assert.True(mapper.HasShorteningX);
        Assert.False(mapper.HasShorteningY);
        Assert.Equal(350, converted[0], 6);
        Assert.Equal(250, converted[1], 6);

        mapper.ConvertPoint(850, 250, out var convertedX, out var convertedY);
        Assert.Equal(350, convertedX, 6);
        Assert.Equal(250, convertedY, 6);
    }

    [Fact]
    public void ConvertPointToRaw_AddsPriorGapsOnX()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500),
            new ViewShorteningVisibleBox(800, 0, 1000, 500)
        });

        var raw = mapper.ConvertPointToRaw(350, 250);

        Assert.True(mapper.HasShorteningX);
        Assert.False(mapper.HasShorteningY);
        Assert.Equal(850, raw[0], 6);
        Assert.Equal(250, raw[1], 6);

        mapper.ConvertPointToRaw(350, 250, out var rawX, out var rawY);
        Assert.Equal(850, rawX, 6);
        Assert.Equal(250, rawY, 6);
    }

    [Fact]
    public void ConvertPointToRaw_ForSecondVisualInterval_AddsFirstGap()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        });

        var raw = mapper.ConvertPointToRaw(150, 250);

        Assert.Equal(350, raw[0], 6);
        Assert.Equal(250, raw[1], 6);
    }

    [Fact]
    public void ConvertPointToVisual_WithSpaceBetweenCutParts_LeavesSpaceInVisualGap()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        }, spaceBetweenCutParts: 1.0);

        var visual = mapper.ConvertPointToVisual(300, 250);

        Assert.Equal(101, visual[0], 6);
        Assert.Equal(250, visual[1], 6);
    }

    [Fact]
    public void ConvertPointToRaw_WithSpaceBetweenCutParts_AddsOnlyRemovedPartOfGap()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        }, spaceBetweenCutParts: 1.0);

        var raw = mapper.ConvertPointToRaw(101, 250);

        Assert.Equal(300, raw[0], 6);
        Assert.Equal(250, raw[1], 6);
    }

    [Fact]
    public void ConvertPoint_SubtractsPriorGapsOnBothAxes()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 100),
            new ViewShorteningVisibleBox(300, 0, 500, 100),
            new ViewShorteningVisibleBox(300, 400, 500, 700)
        });

        var converted = mapper.ConvertPoint(350, 450);

        Assert.True(mapper.HasShorteningX);
        Assert.True(mapper.HasShorteningY);
        Assert.Equal(150, converted[0], 6);
        Assert.Equal(150, converted[1], 6);
    }

    [Fact]
    public void ConvertPolygon_ConvertsEveryCorner()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        });

        var converted = mapper.ConvertPolygon(new List<double[]>
        {
            new[] { 320.0, 10.0 },
            new[] { 360.0, 10.0 },
            new[] { 360.0, 30.0 },
            new[] { 320.0, 30.0 }
        });

        Assert.Equal(4, converted.Count);
        Assert.Equal(120, converted[0][0], 6);
        Assert.Equal(160, converted[1][0], 6);
        Assert.Equal(30, converted[2][1], 6);
    }

    [Fact]
    public void ConvertPolygonToRaw_ConvertsEveryCorner()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        });

        var raw = mapper.ConvertPolygonToRaw(new List<double[]>
        {
            new[] { 120.0, 10.0 },
            new[] { 160.0, 10.0 },
            new[] { 160.0, 30.0 },
            new[] { 120.0, 30.0 }
        });

        Assert.Equal(4, raw.Count);
        Assert.Equal(320, raw[0][0], 6);
        Assert.Equal(360, raw[1][0], 6);
        Assert.Equal(30, raw[2][1], 6);
    }

    [Fact]
    public void ConvertPoint_WithSingleVisibleInterval_ReturnsOriginalCoordinates()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 500, 500)
        });

        var converted = mapper.ConvertPoint(350, 450);

        Assert.False(mapper.HasShortening);
        Assert.Equal(350, converted[0], 6);
        Assert.Equal(450, converted[1], 6);
    }

    [Fact]
    public void ConvertPoint_ForPointInsideGap_CollapsesIntoShortenedCoordinateSpace()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 100, 500),
            new ViewShorteningVisibleBox(300, 0, 500, 500)
        });

        var converted = mapper.ConvertPoint(200, 250);

        Assert.Equal(0, converted[0], 6);
        Assert.Equal(250, converted[1], 6);
    }

    [Fact]
    public void ConvertPolygon_ThrowsForInvalidPoint()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 500, 500)
        });

        Assert.Throws<ArgumentException>(() => mapper.ConvertPolygon(new List<double[]>
        {
            new[] { 10.0, 20.0 },
            new[] { 30.0 }
        }));
    }

    [Fact]
    public void ConvertPointToRaw_KeepsCutPartSpaceForLaterIntervals()
    {
        var mapper = ViewShorteningCoordinateMapper.FromVisibleBoxes(new[]
        {
            new ViewShorteningVisibleBox(0, 0, 10, 50),
            new ViewShorteningVisibleBox(100, 0, 110, 50),
            new ViewShorteningVisibleBox(200, 0, 210, 50)
        }, 5);

        foreach (var raw in new[] { 4.0, 102.0, 108.0, 203.0 })
        {
            var visual = mapper.ConvertPoint(raw, 25);
            Assert.Equal(raw, mapper.ConvertPointToRaw(visual[0], 25)[0], 6);
        }
    }
}
