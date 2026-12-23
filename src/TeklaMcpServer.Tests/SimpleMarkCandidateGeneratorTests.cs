using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Algorithms.Marks;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class SimpleMarkCandidateGeneratorTests
{
    [Theory]
    [InlineData(true, 100, 200)]
    [InlineData(false, 50, 50)]
    public void GenerateCandidates_LocalMark_RingsTheSourceCenterOrElseTheCurrentPosition(
        bool withSourceCenter, double expectedX, double expectedY)
    {
        var item = Item(50, 50, 20, 10, sourceCenter: withSourceCenter ? (100, 200) : null);

        var ring = ExceptCurrent(item, new MarkLayoutOptions { MaxDistanceFromAnchor = 0 });

        Assert.Equal(expectedX, ring.Average(c => c.X), 1);
        Assert.Equal(expectedY, ring.Average(c => c.Y), 1);
    }

    [Fact]
    public void GenerateCandidates_LocalMark_AnchorDistanceFilterUsesSourceCenter()
    {
        // The current position is about 158 from the source center, far outside the limit of 20.
        var ring = ExceptCurrent(
            Item(50, 50, 20, 10, sourceCenter: (100, 200)),
            new MarkLayoutOptions
            {
                MaxDistanceFromAnchor = 20,
                CandidateOffset = 0,
                Gap = 0,
                CandidateDistanceMultipliers = [1.0]
            });

        Assert.All(ring, c =>
        {
            var dx = c.X - 100;
            var dy = c.Y - 200;
            Assert.True(System.Math.Sqrt(dx * dx + dy * dy) <= 20,
                $"Candidate ({c.X},{c.Y}) is too far from source center (100,200)");
        });
    }

    [Fact]
    public void GenerateCandidates_LeaderMarkWithHorizontalSource_GeneratesTopBottomMidAndShiftedVariants()
    {
        var candidates = AroundPart((140, 80), anchor: (50, 10), partWidth: 100, partHeight: 20);

        Assert.Contains(candidates, c => c.Priority == 0 && c.X == 140 && c.Y == 80);
        AssertHas(candidates, (50, 31), (50, -11), (72, 31), (28, 31), (72, -11), (28, -11));
    }

    [Fact]
    public void GenerateCandidates_LeaderMarkWithVerticalSource_GeneratesLeftRightMidAndShiftedVariants() =>
        AssertHas(
            AroundPart((90, 140), anchor: (10, 50), partWidth: 20, partHeight: 100),
            (-16, 50), (36, 50), (-16, 62), (-16, 38), (36, 62), (36, 38));

    [Fact]
    public void GenerateCandidates_LeaderMarkWithCompactSource_GeneratesFourSideMidCandidates() =>
        AssertHas(
            AroundPart((70, 70), anchor: (30, 30), partWidth: 40, partHeight: 40),
            (20, 51), (20, -11), (-16, 20), (56, 20));

    [Fact]
    public void GenerateCandidates_LeaderMarkWithoutSourcePolygon_FallsBackToLocalCandidates()
    {
        var candidates = Generate(
            Item(100, 100, 20, 10, anchor: (50, 50), sourcePartId: 123, leader: true),
            new MarkLayoutOptions { Gap = 0, CandidateOffset = 0, CandidateDistanceMultipliers = [1.0] });

        AssertHas(candidates, (100, 100), (106, 103), (94, 97));
        Assert.DoesNotContain(candidates, c => c.X == 60 && c.Y == 55);
        Assert.DoesNotContain(candidates, c => c.X == 56 && c.Y == 53);
    }

    private static List<MarkCandidate> Generate(MarkLayoutItem item, MarkLayoutOptions options) =>
        new SimpleMarkCandidateGenerator().GenerateCandidates(item, options).ToList();

    private static List<MarkCandidate> ExceptCurrent(MarkLayoutItem item, MarkLayoutOptions options)
    {
        var candidates = Generate(item, options).Where(c => !(c.X == item.CurrentX && c.Y == item.CurrentY)).ToList();
        Assert.NotEmpty(candidates);
        return candidates;
    }

    /// <summary>Candidates of a 20 x 10 leader mark whose part has its lower left corner at the origin.</summary>
    private static List<MarkCandidate> AroundPart(
        (double X, double Y) current, (double X, double Y) anchor, double partWidth, double partHeight) =>
        Generate(
            Item(current.X, current.Y, 20, 10, anchor: anchor, sourcePartId: 42, leader: true),
            new MarkLayoutOptions
            {
                Gap = 2,
                CandidateOffset = 4,
                PartPolygonsByModelId = new() { [42] = Rectangle(0, 0, partWidth, partHeight) }
            });

    private static void AssertHas(List<MarkCandidate> candidates, params (double X, double Y)[] expected) =>
        Assert.All(expected, point => Assert.Contains(candidates, c => c.X == point.X && c.Y == point.Y));
}
