using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionGroupSpacingAnalyzerTests
{
    [Fact]
    public void BuildMoveUnits_UsesTopDirectionForBottomHorizontalStackOrdering()
    {
        var first = CreateGroup(CreateMember(1, Bounds(10, -20, 100, -10), Line(0, -10, 100, -10)));
        var second = CreateGroup(CreateMember(2, Bounds(10, -40, 100, -30), Line(0, -25, 100, -25)));

        var stack = Assert.Single(DimensionGroupSpacingAnalyzer.BuildStacks([first, second]));
        var units = DimensionGroupSpacingAnalyzer.BuildMoveUnits(stack);

        Assert.Equal(2, units.Count);
        Assert.Equal(1, units[0].DimensionId);
        Assert.Equal(2, units[1].DimensionId);
        Assert.Equal(10, units[0].MinOffset, 3);
        Assert.Equal(25, units[1].MinOffset, 3);
    }

    [Fact]
    public void BuildStacks_UsesTheExtentOfAllGroupMembers()
    {
        var wide = CreateGroup(
            CreateMember(1, Bounds(0, 10, 100, 20), Line(0, 10, 100, 10)),
            CreateMember(2, Bounds(100, 10, 200, 20), Line(100, 10, 200, 10)));
        wide.ReferenceLine = wide.Members[0].ReferenceLine;
        var other = CreateGroup(CreateMember(3, Bounds(150, 300, 180, 310), Line(150, 300, 180, 300)));
        other.ReferenceLine = other.Members[0].ReferenceLine;

        var stack = Assert.Single(DimensionGroupSpacingAnalyzer.BuildStacks([wide, other]));

        Assert.Equal(2, stack.Groups.Count);
    }

    [Fact]
    public void BuildPlanningUnits_AlignsCloseAxisParallelUnitsAndUsesShortestLeadLineAnchor()
    {
        var planningUnits = DimensionGroupSpacingAnalyzer.BuildPlanningUnits(Stack(-1, (1, 0),
            LineGroup(1, -1, (1, 0), 10, 8, 2),
            LineGroup(2, -1, (1, 0), 12, 8, 6),
            LineGroup(3, -1, (1, 0), 30, 8, 4)));

        Assert.Equal(2, planningUnits.Count);

        var aligned = Assert.Single(planningUnits.Where(unit => unit.Units.Count == 2));
        Assert.Equal(1, aligned.AnchorDimensionId);
        Assert.Equal("aligned", aligned.Status);
        Assert.Equal(new[] { 1, 2 }, aligned.Units.Select(static unit => unit.DimensionId).OrderBy(static id => id).ToArray());
        Assert.All(aligned.Units, unit => Assert.Equal(10, unit.PlanningReferenceLine!.StartY, 3));
    }

    [Theory]
    [InlineData(1, 0, 4, 4, "ambiguous")] // equal lead lines: no single anchor
    [InlineData(0.707, 0.707, 2, 6, "axis-aligned")]
    public void BuildPlanningUnits_FallsBackWhenUnitsCannotBeAligned(
        double directionX, double directionY, double firstLead, double secondLead, string reason)
    {
        var direction = (directionX, directionY);

        var planningUnits = DimensionGroupSpacingAnalyzer.BuildPlanningUnits(Stack(-1, direction,
            LineGroup(1, -1, direction, 10, 8, firstLead),
            LineGroup(2, -1, direction, 12, 8, secondLead)));

        Assert.Equal(2, planningUnits.Count);
        Assert.All(planningUnits, unit =>
        {
            Assert.Equal("fallback", unit.Status);
            Assert.Contains(reason, unit.Reason);
            Assert.Single(unit.Units);
        });
    }

    /// <summary>Horizontal dimensions below the view.</summary>
    private static DimensionGroup CreateGroup(params DimensionItem[] members)
    {
        var group = new DimensionGroup
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = "horizontal",
            DomainDimensionType = DimensionType.Horizontal,
            Direction = (1, 0),
            TopDirection = -1
        };

        group.Members.AddRange(members);
        group.SortMembers();
        group.RefreshMetrics();
        return group;
    }

    private static DimensionItem CreateMember(int dimensionId, DrawingBoundsInfo bounds, DrawingLineInfo line) => new()
    {
        DimensionId = dimensionId,
        ViewScale = 1,
        SortKey = line.StartX + line.StartY,
        Bounds = bounds,
        ReferenceLine = line
    };
}
