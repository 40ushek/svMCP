using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Algorithms.Marks;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class MarkLayoutAxisTests
{
    private static readonly SimpleMarkCandidateGenerator Generator = new();
    private static readonly MarkOverlapResolver Resolver = new();

    [Fact]
    public void GenerateCandidates_ForAxisBoundMark_KeepsCandidatesOnAxis()
    {
        var candidates = Generator.GenerateCandidates(
            Item(100, 200, 40, 20, anchor: (0, 0), axis: (0, 1)), new MarkLayoutOptions());

        Assert.All(candidates, candidate => Assert.Equal(100, candidate.X, 6));
        Assert.Contains(candidates, candidate => candidate.Y > 200);
        Assert.Contains(candidates, candidate => candidate.Y < 200);
    }

    [Fact]
    public void GenerateCandidates_ForAxisBoundMarkWithDifferentAnchor_UsesCurrentPositionAxis()
    {
        var candidates = Generator.GenerateCandidates(
            Item(100, 200, 40, 20, anchor: (70, 180), axis: (1, 0)), new MarkLayoutOptions());

        Assert.All(candidates, candidate => Assert.Equal(200, candidate.Y, 6));
        Assert.Contains(candidates, candidate => candidate.X > 100);
        Assert.Contains(candidates, candidate => candidate.X < 100);
    }

    [Fact]
    public void GenerateCandidates_ForAxisBoundMark_RespectsAnchorDistanceLimit()
    {
        var candidates = Generator.GenerateCandidates(
            Item(100, 200, 40, 20, anchor: (90, 200), axis: (1, 0)),
            new MarkLayoutOptions { MaxDistanceFromAnchor = 25.0 });

        Assert.All(candidates, candidate => Assert.Equal(200, candidate.Y, 6));
        Assert.DoesNotContain(candidates, candidate => candidate.X > 100);
        Assert.Contains(candidates, candidate => candidate.X < 100);
        Assert.Contains(candidates, candidate => candidate.X == 100 && candidate.Y == 200);
    }

    [Theory]
    [InlineData(1, -1)]
    [InlineData(10, -25)] // axes that are not unit vectors
    public void Resolve_ForParallelAxisMarks_MovesOnlyAlongAxis(double firstAxisDy, double secondAxisDy)
    {
        var resolved = Resolver.Resolve(
            [
                Placement(1, 100, 100, 40, 80, axis: (0, firstAxisDy)),
                Placement(2, 100, 130, 40, 80, axis: (0, secondAxisDy))
            ],
            new MarkLayoutOptions { Gap = 2.0 },
            out _);
        var a = resolved.Single(x => x.Id == 1);
        var b = resolved.Single(x => x.Id == 2);

        Assert.Equal(100, a.X, 6);
        Assert.Equal(100, b.X, 6);
        Assert.True(a.Y < 100);
        Assert.True(b.Y > 130);
        Assert.Equal(0, Resolver.CountOverlaps(resolved));
    }

    [Fact]
    public void Resolve_ForOrthogonalAxisMarks_MovesEachAlongOwnAxis()
    {
        var resolved = Resolver.Resolve(OrthogonalAxisMarks(), new MarkLayoutOptions { Gap = 2.0 }, out _);
        var a = resolved.Single(x => x.Id == 1);
        var b = resolved.Single(x => x.Id == 2);

        Assert.Equal(100, a.Y, 6);
        Assert.Equal(120, b.X, 6);
        Assert.NotEqual(100, a.X);
        Assert.Equal(0, Resolver.CountOverlaps(resolved));
    }

    [Fact]
    public void Resolve_ForOrthogonalAxisMarks_RespectsAnchorDistanceLimit()
    {
        var placements = OrthogonalAxisMarks();

        var resolved = Resolver.Resolve(
            placements,
            new MarkLayoutOptions { Gap = 2.0, MaxDistanceFromAnchor = 10.0, MaxResolverIterations = 1 },
            out _);

        AssertWithinAnchorDistance(placements, resolved, 10.0);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public void Resolve_ForAxisBoundMarksWithDifferentAnchor_StaysOnAxisAndRespectsAnchorLimit(
        double secondAxisDx, bool placedMarks)
    {
        MarkLayoutPlacement[] placements =
        [
            Placement(1, 100, 200, 80, 20, anchor: (90, 200), axis: (1, 0)),
            Placement(2, 120, 200, 80, 20, anchor: (110, 200), axis: (secondAxisDx, 0))
        ];
        var options = new MarkLayoutOptions { Gap = 2.0, MaxResolverIterations = 24, MaxDistanceFromAnchor = 40.0 };

        var resolved = placedMarks
            ? Resolver.ResolvePlacedMarks(placements, options, out _)
            : Resolver.Resolve(placements, options, out _);

        var first = resolved.Single(x => x.Id == 1);
        var second = resolved.Single(x => x.Id == 2);
        Assert.Equal(0, Resolver.CountOverlaps(resolved));
        Assert.Equal(200, first.Y, 6);
        Assert.Equal(200, second.Y, 6);
        Assert.True(first.X < 100);
        Assert.True(second.X > 120);
        AssertWithinAnchorDistance(placements, resolved, 40.0);
    }

    [Fact]
    public void CountOverlaps_ForPerpendicularFramesWithoutPolygonIntersection_ReturnsZero()
    {
        Assert.Equal(0, Resolver.CountOverlaps(
        [
            Placement(1, 1452.8, 4211.03, 111.0, 383.32, withCorners: true),
            Placement(2, 1407.8, 3833.4, 383.32, 111.0, withCorners: true)
        ]));
    }

    [Fact]
    public void ResolvePlacedMarks_MovesOnlyConflictingComponent()
    {
        var resolved = Resolver.ResolvePlacedMarks(
            [Placement(1, 0, 0, 80, 40), Placement(2, 20, 0, 80, 40), Placement(3, 300, 300, 80, 40)],
            new MarkLayoutOptions { Gap = 2.0, MaxResolverIterations = 20 },
            out _);

        var first = resolved.Single(x => x.Id == 1);
        var second = resolved.Single(x => x.Id == 2);
        var third = resolved.Single(x => x.Id == 3);

        Assert.Equal(0, Resolver.CountOverlaps(resolved));
        Assert.True(System.Math.Abs(first.X) > 0.01 || System.Math.Abs(first.Y) > 0.01);
        Assert.True(System.Math.Abs(second.X - 20) > 0.01 || System.Math.Abs(second.Y) > 0.01);
        Assert.Equal(300, third.X, 6);
        Assert.Equal(300, third.Y, 6);
    }

    [Fact]
    public void ResolvePlacedMarks_RespectsMaxDistanceFromAnchor()
    {
        MarkLayoutPlacement[] placements = [Placement(1, 0, 0, 120, 40), Placement(2, 10, 0, 120, 40)];

        var resolved = Resolver.ResolvePlacedMarks(
            placements,
            new MarkLayoutOptions { Gap = 2.0, MaxResolverIterations = 20, MaxDistanceFromAnchor = 18.0 },
            out _);

        AssertWithinAnchorDistance(placements, resolved, 18.0);
    }

    [Fact]
    public void ResolvePlacedMarks_ForLeaderAndBaselineConflict_PrefersLeaderMovement()
    {
        var resolved = Resolver.ResolvePlacedMarks(
            [Placement(1, 0, 0, 40, 20, leader: true), Placement(2, 10, 0, 40, 20, axis: (0, 1))],
            new MarkLayoutOptions { Gap = 2.0, MaxResolverIterations = 24, MaxDistanceFromAnchor = 40.0 },
            out _);

        var leader = resolved.Single(x => x.Id == 1);
        var baseline = resolved.Single(x => x.Id == 2);

        Assert.True(Distance(leader.X, leader.Y, 0, 0) >= Distance(baseline.X, baseline.Y, 10, 0));
        Assert.Equal(10, baseline.X, 6);
    }

    [Fact]
    public void AxisMarkPairSeparation_UsesLocalCornerPolygons()
    {
        var corners = Rectangle(-5, -20, 5, 20);

        var handled = AxisMarkPairSeparation.TryCompute(
            SeparationMark(1, 0, 10, 10, 1, corners), SeparationMark(2, 30, 10, 10, -1, corners), gap: 2.0, out var result);

        Assert.True(handled);
        Assert.Equal(AxisMarkPairSeparationMode.ParallelAxes, result.Mode);
        Assert.True(result.HasMovement);
        Assert.Equal(0, result.DeltaAx, 6);
        Assert.Equal(0, result.DeltaBx, 6);
        Assert.True(result.DeltaAy < 0);
        Assert.True(result.DeltaBy > 0);
    }

    [Fact]
    public void AxisMarkPairSeparation_FallsBackToAabbWhenLocalCornersAreMissing()
    {
        var handled = AxisMarkPairSeparation.TryCompute(
            SeparationMark(1, 0, 20, 40, 1, []), SeparationMark(2, 30, 20, 40, -1, []), gap: 2.0, out var result);

        Assert.True(handled);
        Assert.Equal(AxisMarkPairSeparationMode.ParallelAxes, result.Mode);
        Assert.True(result.HasMovement);
    }

    [Fact]
    public void AxisMarkPairSeparation_DoesNotHandleLeaderPairs()
    {
        Assert.False(AxisMarkPairSeparation.TryCompute(
            SeparationMark(1, 0, 20, 40, 1, [], leader: true), SeparationMark(2, 30, 20, 40, -1, []), gap: 2.0, out _));
    }

    private static MarkLayoutPlacement[] OrthogonalAxisMarks() =>
        [Placement(1, 100, 100, 120, 40, axis: (1, 0)), Placement(2, 120, 120, 40, 120, axis: (0, 1))];

    private static AxisMarkPairSeparationMark SeparationMark(
        int id, double y, double width, double height, double axisDy, List<double[]> corners, bool leader = false) =>
        new(id, x: 0, y, width, height, hasLeaderLine: leader, hasAxis: true, axisDx: 0, axisDy, canMove: true, corners);

    private static double Distance(double x, double y, double toX, double toY) =>
        System.Math.Sqrt(((x - toX) * (x - toX)) + ((y - toY) * (y - toY)));

    private static void AssertWithinAnchorDistance(
        IReadOnlyList<MarkLayoutPlacement> placements, IReadOnlyList<MarkLayoutPlacement> resolved, double limit)
    {
        Assert.Equal(placements.Count, resolved.Count);
        Assert.All(resolved, mark =>
        {
            var source = placements.Single(x => x.Id == mark.Id);
            Assert.True(Distance(mark.X, mark.Y, source.AnchorX, source.AnchorY) <= limit + 0.001);
        });
    }
}
