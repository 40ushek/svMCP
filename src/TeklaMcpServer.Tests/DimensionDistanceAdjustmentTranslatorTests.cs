using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionDistanceAdjustmentTranslatorTests
{
    [Fact]
    public void BuildPlan_ForStack_UsesMergedMoveUnitsByDimensionId()
    {
        var plan = BuildPlan([Group(1, 10, 8), Group(1, 20, 8), Group(2, 30, 8)], secondShift: 12.5);

        var proposal = Assert.Single(plan.Proposals);
        Assert.True(proposal.CanApply);
        Assert.Equal(2, proposal.DimensionId);
        Assert.Equal(12.5, proposal.DistanceDelta, 3);
    }

    [Fact]
    public void BuildPlan_ForStack_AddsNormalizationDeltaForCloseAlignedCluster()
    {
        var plan = BuildPlan([Group(1, 10, 8, 2), Group(2, 12, 10, 6)]);

        var proposal = Assert.Single(plan.Proposals);
        Assert.True(proposal.CanApply);
        Assert.Equal(2, proposal.DimensionId);
        Assert.Equal(10, proposal.CurrentDistance, 3);
        Assert.Equal(-2, proposal.NormalizationDelta, 3);
        Assert.Equal(0, proposal.SpacingDelta, 3);
        Assert.Equal(-2, proposal.DistanceDelta, 3);
        Assert.Equal(8, proposal.TargetDistance, 3);
    }

    [Fact]
    public void BuildPlan_ForStack_SkipsNormalizationWhenDistanceSpreadExceedsTolerance() =>
        Assert.Empty(BuildPlan([Group(1, 10, 8, 2), Group(2, 12, 12.5, 6)]).Proposals);

    [Fact]
    public void BuildPlan_ForStack_CombinesNormalizationAndSpacingDelta()
    {
        var plan = BuildPlan([Group(1, 10, -8, 2), Group(2, 12, -6, 6)], secondShift: 5);

        var proposal = Assert.Single(plan.Proposals);
        Assert.True(proposal.CanApply);
        Assert.Equal(2, proposal.DimensionId);
        Assert.Equal(-2, proposal.NormalizationDelta, 3);
        Assert.Equal(-5, proposal.SpacingDelta, 3);
        Assert.Equal(-7, proposal.DistanceDelta, 3);
        Assert.Equal(-13, proposal.TargetDistance, 3);
    }

    /// <summary>The plan for a stack below the view, with dimension 2 shifted along the axis when asked.</summary>
    private static DimensionDistanceAdjustmentPlan BuildPlan(DimensionGroup[] groups, double? secondShift = null)
    {
        var axisPlan = new DimensionGroupArrangementPlan
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = "horizontal",
            TargetGapPaper = 5
        };
        if (secondShift is { } shift)
            axisPlan.Proposals.Add(new DimensionMoveProposal { DimensionId = 2, AxisShift = shift });

        return DimensionDistanceAdjustmentTranslator.BuildPlan(Stack(-1, (1, 0), groups), axisPlan);
    }

    private static DimensionGroup Group(int dimensionId, double lineOffset, double distance, double? leadLineLength = null) =>
        LineGroup(dimensionId, -1, (1, 0), lineOffset, distance, leadLineLength);
}
