using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionGroupArrangementPlannerTests
{
    private static readonly (double, double) Horizontal = (1, 0);
    private static readonly (double, double) Vertical = (0, 1);

    [Fact]
    public void BuildPlan_ForStack_MergesMultipleGroupsOfSameDimensionIdIntoSingleMoveUnit()
    {
        var plan = DimensionGroupArrangementPlanner.BuildPlan(
            Stack(-1, Horizontal, HorizontalAt(1, -1, 10), HorizontalAt(1, -1, 20), HorizontalAt(2, -1, 25)), 10);

        var proposal = Assert.Single(plan.Proposals);
        Assert.Equal(1, proposal.DimensionId);
        Assert.Equal(5, proposal.AxisShift, 3);
    }

    [Fact]
    public void BuildPlan_ForStack_UsesAlignedClusterAsSinglePlanningUnit()
    {
        var stack = Stack(-1, Horizontal,
            LineGroup(1, -1, Horizontal, 10, 8, leadLineLength: 2),
            LineGroup(2, -1, Horizontal, 12, 8, leadLineLength: 6),
            LineGroup(3, -1, Horizontal, 14, 8, leadLineLength: 4));

        Assert.False(DimensionGroupArrangementPlanner.BuildPlan(stack, 5).HasChanges);
    }

    [Fact]
    public void BuildPlan_ForStack_PrefersDecisionContextViewScale()
    {
        var decisionContext = new DimensionDecisionContext { View = new DrawingViewContext { ViewId = 10, ViewScale = 20 } };

        var plan = DimensionGroupArrangementPlanner.BuildPlan(
            Stack(-1, Horizontal, HorizontalAt(1, -1, 10), HorizontalAt(2, -1, 20)), 5, decisionContext);

        Assert.Equal(100, plan.TargetGapDrawing, 3);
    }

    /// <summary>Parts end at 100 and the gap is 10: too close lines go out, far ones come in only when allowed.</summary>
    [Theory]
    [InlineData(105, 115, 10, false, 5, 5)]
    [InlineData(120, 135, 1, true, -10, -15)]
    public void BuildPlan_ForStack_HoldsTheFirstLineAtTheGapFromPartsBounds(
        double firstY, double secondY, double contextScale, bool allowInward, double firstShift, double secondShift)
    {
        var plan = DimensionGroupArrangementPlanner.BuildPlan(
            Stack(1, Horizontal, HorizontalAt(1, 1, firstY), HorizontalAt(2, 1, secondY)),
            10,
            PartsContext(0, CreateContext(1, Line(0, firstY, 100, firstY), contextScale), CreateContext(2, Line(0, secondY, 100, secondY), contextScale)),
            allowInwardCorrectionFromPartsBounds: allowInward);

        Assert.Collection(
            plan.Proposals.OrderBy(static p => p.DimensionId),
            first =>
            {
                Assert.Equal(1, first.DimensionId);
                Assert.Equal(firstShift, first.AxisShift, 3);
            },
            second =>
            {
                Assert.Equal(2, second.DimensionId);
                Assert.Equal(secondShift, second.AxisShift, 3);
            });
    }

    [Fact]
    public void BuildPlan_ForStack_DoesNotPullTowardPartsBounds_WhenNearestChainIsTooFar_AndOptionDisabled()
    {
        var plan = DimensionGroupArrangementPlanner.BuildPlan(
            Stack(1, Horizontal, HorizontalAt(1, 1, 120)), 10, PartsContext(0, CreateContext(1, Line(0, 120, 100, 120), 1)));

        Assert.False(plan.HasChanges);
    }

    [Fact]
    public void BuildPlan_ForStack_UsesPositiveSignedOffsetForVerticalLeftPartsBoundsCorrection()
    {
        var context = CreateContext(1, Line(-120, 0, -120, 100), 1);
        context.Item.TopDirection = 1;

        var plan = DimensionGroupArrangementPlanner.BuildPlan(
            Stack(1, Vertical, LineGroup(1, 1, Vertical, -120, 120)), 10, PartsContext(-5, context));

        Assert.False(plan.HasChanges);
    }

    [Fact]
    public void BuildPlan_ForStack_KeepsTouchingDimensionsOnOneLine()
    {
        var stack = Assert.Single(DimensionGroupSpacingAnalyzer.BuildStacks([
            LineGroup(1, 1, Horizontal, 100, 100, leadLineLength: 100, end: 1000),
            LineGroup(2, 1, Horizontal, 100, 100, leadLineLength: 100, start: 1000, end: 2000)]));
        Assert.False(DimensionGroupArrangementPlanner.BuildPlan(stack, 80).HasChanges);
    }

    private static DimensionGroup HorizontalAt(int dimensionId, int topDirection, double y) =>
        LineGroup(dimensionId, topDirection, Horizontal, y, distance: 0);

    private static DimensionDecisionContext PartsContext(double partsMinX, params DimensionContext[] dimensions)
    {
        var context = new DimensionDecisionContext
        {
            View = new DrawingViewContext { ViewId = 10, ViewScale = 1, PartsBounds = Bounds(partsMinX, 0, 100, 100) }
        };
        context.Dimensions.AddRange(dimensions);
        return context;
    }

    private static DimensionContext CreateContext(int dimensionId, DrawingLineInfo referenceLine, double viewScale)
    {
        var context = new DimensionContext
        {
            DimensionId = dimensionId,
            ViewId = 10,
            ViewScale = viewScale,
            Item = new DimensionItem { DimensionId = dimensionId, ViewId = 10 }
        };
        context.Geometry.ReferenceLine = referenceLine;
        return context;
    }
}
