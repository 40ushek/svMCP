using System.Collections.Generic;
using TeklaMcpServer.Api.Algorithms.Marks;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class SimpleMarkCostEvaluatorTests
{
    [Fact]
    public void EvaluateCandidate_PrefersCandidateCloserToSourceCenter_ForNonLeaderMark()
    {
        var item = Item(100, 100, 20, 10, sourceCenter: (200, 100));
        var options = OnlyCost(o => o.SourceDistanceWeight = 1.0);

        Assert.True(Cost(item, 180, 100, options) < Cost(item, 120, 100, options));
    }

    [Fact]
    public void EvaluateCandidate_IgnoresSourceCenter_ForLeaderLineMark()
    {
        var item = Item(100, 100, 20, 10, sourceCenter: (1000, 1000), leader: true);
        var options = OnlyCost(o => o.SourceDistanceWeight = 10.0);

        Assert.Equal(Cost(item, 80, 100, options), Cost(item, 120, 100, options), 6);
    }

    [Fact]
    public void EvaluateCandidate_PrefersCandidateInsideOwnPartGeometry_ForNonLeaderPartMark()
    {
        var item = Item(100, 100, 20, 10, sourceCenter: (100, 100), sourcePartId: 42);
        var options = OnlyCost(o =>
        {
            o.SourceOutsideOwnPartPenalty = 100.0;
            o.PartPolygonsByModelId = MarkSourceResolver.BuildPartPolygons([Part(42, 80, 80, 120, 120)]);
        });

        Assert.True(Cost(item, 100, 100, options) < Cost(item, 140, 100, options));
    }

    [Fact]
    public void EvaluateCandidate_PenalizesCandidateOverlappingForeignPart()
    {
        var item = Item(100, 100, 20, 10, sourceCenter: (100, 100), sourcePartId: 42, withCorners: true);
        var options = OnlyCost(o =>
        {
            o.ForeignPartOverlapPenalty = 100.0;
            o.PartPolygonsByModelId = MarkSourceResolver.BuildPartPolygons(
                [Part(42, 80, 80, 120, 120), Part(99, 140, 90, 180, 110)]);
        });

        Assert.True(Cost(item, 100, 100, options) < Cost(item, 150, 100, options));
    }

    [Fact]
    public void EvaluateCandidate_PenalizesCandidateWhoseLeaderCrossesAnotherLeader()
    {
        var item = Item(100, 100, 10, 10, anchor: (0, 0), leader: true);
        // The placed mark's leader goes from (0,100) to (100,0).
        var placed = Placement(2, 0, 100, 10, 10, anchor: (100, 0), leader: true, canMove: false);
        var options = OnlyCost(o => o.LeaderCrossingPenalty = 500.0);

        var noCross = Cost(item, 100, 0, options, placed);
        var withCross = Cost(item, 100, 100, options, placed);

        Assert.Equal(500.0, withCross - noCross, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // no corners: the plain width and height are used
    public void EvaluateCandidate_PenalizesCandidateOverlappingFixedBlocker(bool withCorners)
    {
        var item = Item(0, 0, 20, 10, withCorners: withCorners);
        var options = OnlyCost(o =>
        {
            o.OverlapPenalty = 1_000_000.0;
            o.FixedTextBoxPolygons = [Rectangle(80, 45, 120, 55)];
        });

        Assert.Equal(1_000_000.0, Cost(item, 100, 50, options) - Cost(item, 0, 0, options), 1);
    }

    private static double Cost(
        MarkLayoutItem item, double x, double y, MarkLayoutOptions options, params MarkLayoutPlacement[] placed) =>
        new SimpleMarkCostEvaluator().EvaluateCandidate(
            item, new MarkCandidate { X = x, Y = y }, new List<MarkLayoutPlacement>(placed), options);

    /// <summary>Options with every cost switched off except the ones <paramref name="enable"/> turns on.</summary>
    private static MarkLayoutOptions OnlyCost(System.Action<MarkLayoutOptions> enable)
    {
        var options = new MarkLayoutOptions
        {
            CurrentPositionWeight = 0,
            CandidatePriorityWeight = 0,
            CrowdingPenaltyWeight = 0,
            PreferredSidePenaltyWeight = 0,
            LeaderLengthWeight = 0,
            OverlapPenalty = 0
        };
        enable(options);
        return options;
    }

    private static PartInView Part(int modelId, double minX, double minY, double maxX, double maxY) =>
        new() { Success = true, ModelId = modelId, BboxMin = [minX, minY], BboxMax = [maxX, maxY] };
}
