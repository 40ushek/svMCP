using System.Linq;
using TeklaMcpServer.Api.Algorithms.Marks;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class TeklaDrawingMarkLayoutAdapterTests
{
    [Fact]
    public void TryCreateLayoutItem_ConvertsViewLocalCornersToCenterRelativeLocalCorners()
    {
        var markContext = CreateMarkContext();
        var marksViewContext = CreateMarksViewContext();

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext: null, out var item);

        Assert.True(created);
        Assert.Equal(100, item.CurrentX);
        Assert.Equal(200, item.CurrentY);
        Assert.Equal(
            new[]
            {
                new[] { -20.0, -10.0 },
                new[] { 20.0, -10.0 },
                new[] { 20.0, 10.0 },
                new[] { -20.0, 10.0 },
            },
            item.LocalCorners,
            CornerComparer.Instance);
    }

    [Fact]
    public void TryCreateLayoutItem_UsesViewBoundsWithLayoutMargin()
    {
        var markContext = CreateMarkContext();
        var marksViewContext = CreateMarksViewContext();

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext: null, out var item);

        Assert.True(created);
        Assert.Equal(-70, item.BoundsMinX);
        Assert.Equal(70, item.BoundsMaxX);
        Assert.Equal(-50, item.BoundsMinY);
        Assert.Equal(50, item.BoundsMaxY);
    }

    [Fact]
    public void TryCreateLayoutItem_UsesBaselineAxisFromMarkContext()
    {
        var markContext = CreateMarkContext();
        var marksViewContext = CreateMarksViewContext();

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext: null, out var item);

        Assert.True(created);
        Assert.True(item.HasAxis);
        Assert.Equal(1, item.AxisDx, 6);
        Assert.Equal(0, item.AxisDy, 6);
    }

    [Fact]
    public void TryCreateLayoutItem_DoesNotExposeAxisForNonBaselineMarks()
    {
        var markContext = CreateMarkContext();
        markContext.PlacingType = "LeaderLinePlacing";
        var marksViewContext = CreateMarksViewContext();

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext: null, out var item);

        Assert.True(created);
        Assert.False(item.HasAxis);
        Assert.Equal(0, item.AxisDx, 6);
        Assert.Equal(0, item.AxisDy, 6);
    }

    [Fact]
    public void TryCreateLayoutItem_UsesMarkContextSourceForPartCenterLookup()
    {
        var markContext = CreateMarkContext();
        markContext.SourceKind = nameof(MarkLayoutSourceKind.Part);
        markContext.ModelId = 42;
        var marksViewContext = CreateMarksViewContext();
        var viewContext = new DrawingViewContext();
        viewContext.Parts.Add(new PartInView
        {
            Success = true,
            ModelId = 42,
            SolidGeometryComplete = true,
            SolidVertices = [new[] { 120.0, 220.0 }, new[] { 140.0, 220.0 }, new[] { 140.0, 240.0 }, new[] { 120.0, 240.0 }],
            BboxMin = [120.0, 220.0],
            BboxMax = [140.0, 240.0]
        });

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext, out var item);

        Assert.True(created);
        Assert.Equal(MarkLayoutSourceKind.Part, item.SourceKind);
        Assert.Equal(42, item.SourceModelId);
        Assert.NotNull(item.SourceCenterX);
        Assert.NotNull(item.SourceCenterY);
        Assert.Equal(130, item.SourceCenterX.Value, 6);
        Assert.Equal(230, item.SourceCenterY.Value, 6);
    }

    [Fact]
    public void TryCreateLayoutItem_ReturnsFalseForDegenerateGeometry()
    {
        var markContext = CreateMarkContext();
        markContext.Geometry.Width = 0.05;
        markContext.Geometry.Height = 0.05;
        var marksViewContext = CreateMarksViewContext();

        var created = TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, marksViewContext, viewContext: null, out _);

        Assert.False(created);
    }

    [Fact]
    public void TryCreateLayoutItem_BaselinePlacementPreservesAxisBoundOverlapResolution()
    {
        var resolver = new MarkOverlapResolver();
        var marksViewContext = CreateMarksViewContext();
        var firstContext = CreateMarkContext();
        var secondContext = CreateMarkContext();
        secondContext.MarkId = 8;
        secondContext.Anchor = Point(110, 200, 0);
        secondContext.CurrentCenter = Point(120, 200, 0);
        secondContext.Geometry.Center = Point(120, 200, 0);
        secondContext.Geometry.Bounds = Bounds(100, 190, 140, 210);
        secondContext.Geometry.Corners.Clear();
        secondContext.Geometry.Corners.AddRange(
        [
            Point(100, 190, 0),
            Point(140, 190, 1),
            Point(140, 210, 2),
            Point(100, 210, 3)
        ]);

        Assert.True(TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(firstContext, marksViewContext, viewContext: null, out var firstItem));
        Assert.True(TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(secondContext, marksViewContext, viewContext: null, out var secondItem));

        var placements = new[]
        {
            CreatePlacement(firstItem),
            CreatePlacement(secondItem)
        };

        var resolved = resolver.ResolvePlacedMarks(
            placements,
            new MarkLayoutOptions
            {
                Gap = 2.0,
                MaxResolverIterations = 24,
                MaxDistanceFromAnchor = 40.0
            },
            out _);

        var first = resolved.Single(item => item.Id == firstItem.Id);
        var second = resolved.Single(item => item.Id == secondItem.Id);

        Assert.Equal(0, resolver.CountOverlaps(resolved));
        Assert.Equal(firstItem.CurrentY, first.Y, 6);
        Assert.Equal(secondItem.CurrentY, second.Y, 6);
        Assert.True(first.X < firstItem.CurrentX);
        Assert.True(second.X > secondItem.CurrentX);
    }

    [Fact]
    public void TryResolvePreferredLeaderAnchorTarget_UsesBestCandidateFromLeaderSnapshot()
    {
        var polygon = Rectangle(0, 0, 100.0, 50.0);
        var markContext = TeklaDrawingMarkLayoutAdapterTestFactory.CreateLeaderMarkContext(
            anchorX: 90.0,
            anchorY: 2.0,
            leaderEndX: 140.0,
            leaderEndY: 12.0);

        var resolved = TeklaDrawingMarkLayoutAdapter.TryResolvePreferredLeaderAnchorTarget(
            markContext,
            centerX: 140.0,
            centerY: 2.0,
            viewScale: 1.0,
            polygon,
            out var targetX,
            out var targetY);

        Assert.True(resolved);
        Assert.Equal(90.0, targetX, 6);
        Assert.Equal(12.0, targetY, 6);
    }

    [Fact]
    public void TryResolvePreferredLeaderAnchorTarget_FallsBackToDirectResolver_WhenLeaderSnapshotMissing()
    {
        var polygon = Rectangle(0, 0, 100.0, 50.0);
        var markContext = TeklaDrawingMarkLayoutAdapterTestFactory.CreateLeaderMarkContext(
            anchorX: 90.0,
            anchorY: 25.0,
            leaderEndX: 140.0,
            leaderEndY: 25.0);
        markContext.LeaderSnapshot = null;

        var resolved = TeklaDrawingMarkLayoutAdapter.TryResolvePreferredLeaderAnchorTarget(
            markContext,
            centerX: 140.0,
            centerY: 25.0,
            viewScale: 1.0,
            polygon,
            out var targetX,
            out var targetY);

        Assert.True(resolved);
        Assert.Equal(90.0, targetX, 6);
        Assert.Equal(25.0, targetY, 6);
    }

    [Fact]
    public void TryResolvePreferredLeaderAnchorTarget_SkipsCandidateThatWouldLengthenLine()
    {
        var polygon = Rectangle(0, 0, 100.0, 50.0);
        var markContext = TeklaDrawingMarkLayoutAdapterTestFactory.CreateLeaderMarkContext(
            anchorX: 97.0,
            anchorY: 25.0,
            leaderEndX: 95.0,
            leaderEndY: 25.0);

        var resolved = TeklaDrawingMarkLayoutAdapter.TryResolvePreferredLeaderAnchorTarget(
            markContext,
            centerX: 140.0,
            centerY: 25.0,
            viewScale: 1.0,
            polygon,
            out _,
            out _);

        Assert.False(resolved);
    }

    private static MarksViewContext CreateMarksViewContext() => new()
    {
        ViewId = 11,
        ViewBounds = Bounds(-60, -40, 60, 40)
    };

    private static MarkLayoutPlacement CreatePlacement(MarkLayoutItem item) => new()
    {
        Id = item.Id,
        X = item.CurrentX,
        Y = item.CurrentY,
        Width = item.Width,
        Height = item.Height,
        AnchorX = item.AnchorX,
        AnchorY = item.AnchorY,
        HasLeaderLine = item.HasLeaderLine,
        HasAxis = item.HasAxis,
        AxisDx = item.AxisDx,
        AxisDy = item.AxisDy,
        CanMove = true,
        LocalCorners = item.LocalCorners.Select(corner => new[] { corner[0], corner[1] }).ToList()
    };

    [Theory]
    [InlineData("BaseLinePlacing", true)]
    [InlineData("AlongLinePlacing", true)]
    [InlineData("LeaderLinePlacing", false)]
    public void TryCreateLayoutItem_KeepsAxisForLinePlacings(string placingType, bool expectedAxis)
    {
        var markContext = CreateMarkContext();
        markContext.PlacingType = placingType;

        Assert.True(TeklaDrawingMarkLayoutAdapter.TryCreateLayoutItem(markContext, CreateMarksViewContext(), null, out var item));
        Assert.Equal(expectedAxis, item.HasAxis);
    }

    private static MarkContext CreateMarkContext() => new MarkContext
    {
        MarkId = 7,
        SourceKind = nameof(MarkLayoutSourceKind.Unknown),
        ModelId = 42,
        ViewId = 11,
        ViewScale = 1.0,
        PlacingType = "BaseLinePlacing",
        Anchor = Point(90, 200, 0),
        CurrentCenter = Point(100, 200, 0),
        HasLeaderLine = false,
        CanMove = true,
        Geometry = new MarkGeometryContext
        {
            Bounds = Bounds(80, 190, 120, 210),
            Center = Point(100, 200, 0),
            Width = 40,
            Height = 20,
            IsReliable = true
        },
        Axis = new MarkAxisContext
        {
            Direction = new DrawingVectorInfo { X = 1, Y = 0 }
        }
    }.WithCorners(
        Point(80, 190, 0),
        Point(120, 190, 1),
        Point(120, 210, 2),
        Point(80, 210, 3));
}

internal static class TeklaDrawingMarkLayoutAdapterTestExtensions
{
    internal static MarkContext WithCorners(this MarkContext markContext, params DrawingPointInfo[] corners)
    {
        markContext.Geometry.Corners.AddRange(corners);
        return markContext;
    }
}

internal static partial class TeklaDrawingMarkLayoutAdapterTestFactory
{
    internal static MarkContext CreateLeaderMarkContext(
        double anchorX,
        double anchorY,
        double leaderEndX,
        double leaderEndY)
    {
        return new MarkContext
        {
            MarkId = 17,
            SourceKind = nameof(MarkLayoutSourceKind.Part),
            ModelId = 42,
            ViewId = 11,
            ViewScale = 1.0,
            PlacingType = "LeaderLinePlacing",
            Anchor = Point(anchorX, anchorY, 0),
            CurrentCenter = Point(140.0, leaderEndY, 0),
            HasLeaderLine = true,
            CanMove = true,
            Geometry = new MarkGeometryContext
            {
                Bounds = Bounds(120.0, leaderEndY - 10.0, 160.0, leaderEndY + 10.0),
                Center = Point(140.0, leaderEndY, 0),
                Width = 40.0,
                Height = 20.0,
                IsReliable = true
            },
            LeaderSnapshot = new LeaderSnapshot
            {
                MarkId = 17,
                AnchorPoint = Point(anchorX, anchorY, 0),
                LeaderEndPoint = Point(leaderEndX, leaderEndY, 0),
                InsertionPoint = Point(160.0, leaderEndY + 5.0, 0),
                LeaderLength = System.Math.Sqrt(System.Math.Pow(anchorX - leaderEndX, 2) + System.Math.Pow(anchorY - leaderEndY, 2)),
                Delta = new DrawingVectorInfo { X = 20.0, Y = 5.0 }
            }
        }.WithCorners(
            Point(120.0, leaderEndY - 10.0, 0),
            Point(160.0, leaderEndY - 10.0, 1),
            Point(160.0, leaderEndY + 10.0, 2),
            Point(120.0, leaderEndY + 10.0, 3));
    }
}

internal sealed class CornerComparer : IEqualityComparer<double[]>
{
    public static CornerComparer Instance { get; } = new();

    public bool Equals(double[]? x, double[]? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (x == null || y == null || x.Length != y.Length)
            return false;

        return x.Zip(y).All(pair => System.Math.Abs(pair.First - pair.Second) < 0.000001);
    }

    public int GetHashCode(double[] obj) => 0;
}
