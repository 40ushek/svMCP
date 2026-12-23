using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionGroupSpacingAnalyzerTests
{
    [Fact]
    public void AnalyzeStacks_BuildsHorizontalStackFromParallelOverlappingGroups()
    {
        var first = CreateGroup(
        [
            CreateMember(1, 10, -20, 100, -10, 0, -10, 100, -10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var second = CreateGroup(
        [
            CreateMember(2, 10, -40, 100, -30, 0, -25, 100, -25)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var analyses = DimensionGroupSpacingAnalyzer.AnalyzeStacks([first, second]);

        var analysis = Assert.Single(analyses);
        Assert.False(analysis.HasOverlaps);
        Assert.Equal(15, analysis.MinimumDistance!.Value, 3);
        var pair = Assert.Single(analysis.Pairs);
        Assert.Equal(1, pair.FirstDimensionId);
        Assert.Equal(2, pair.SecondDimensionId);
        Assert.Equal(15, pair.Distance, 3);
    }

    [Fact]
    public void BuildMoveUnits_UsesTopDirectionForBottomHorizontalStackOrdering()
    {
        var first = CreateGroup(
        [
            CreateMember(1, 10, -20, 100, -10, 0, -10, 100, -10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var second = CreateGroup(
        [
            CreateMember(2, 10, -40, 100, -30, 0, -25, 100, -25)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var stack = Assert.Single(DimensionGroupSpacingAnalyzer.BuildStacks([first, second]));
        var units = DimensionGroupSpacingAnalyzer.BuildMoveUnits(stack);

        Assert.Equal(2, units.Count);
        Assert.Equal(1, units[0].DimensionId);
        Assert.Equal(2, units[1].DimensionId);
        Assert.Equal(10, units[0].MinOffset, 3);
        Assert.Equal(25, units[1].MinOffset, 3);
    }

    [Fact]
    public void AnalyzeStacks_DoesNotMergeGroupsWithDifferentTopDirections()
    {
        var horizontalTop = CreateGroup(
        [
            CreateMember(1, 10, 10, 100, 20, 0, 10, 100, 10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), 1);

        var horizontalBottom = CreateGroup(
        [
            CreateMember(2, 10, 30, 100, 40, 0, 25, 100, 25)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var analyses = DimensionGroupSpacingAnalyzer.AnalyzeStacks([horizontalTop, horizontalBottom]);

        Assert.Equal(2, analyses.Count);
        Assert.All(analyses, analysis => Assert.Empty(analysis.Pairs));
    }

    [Fact]
    public void AnalyzeStacks_DoesNotMergeGroupsWithoutDirectionExtentOverlap()
    {
        var left = CreateGroup(
        [
            CreateMember(1, 0, 10, 100, 20, 0, 10, 100, 10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var farRight = CreateGroup(
        [
            CreateMember(2, 300, 30, 400, 40, 300, 25, 400, 25)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var analyses = DimensionGroupSpacingAnalyzer.AnalyzeStacks([left, farRight]);

        Assert.Equal(2, analyses.Count);
        Assert.All(analyses, analysis => Assert.Empty(analysis.Pairs));
    }

    [Fact]
    public void BuildStacks_UsesTheExtentOfAllGroupMembers()
    {
        var wide = CreateGroup(
        [
            CreateMember(1, 0, 10, 100, 20, 0, 10, 100, 10),
            CreateMember(2, 100, 10, 200, 20, 100, 10, 200, 10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);
        wide.ReferenceLine = wide.Members[0].ReferenceLine;
        var other = CreateGroup(
            [CreateMember(3, 150, 300, 180, 310, 150, 300, 180, 300)],
            "horizontal", DimensionType.Horizontal, (1, 0), -1);
        other.ReferenceLine = other.Members[0].ReferenceLine;

        var stack = Assert.Single(DimensionGroupSpacingAnalyzer.BuildStacks([wide, other]));

        Assert.Equal(2, stack.Groups.Count);
    }

    [Fact]
    public void Analyze_UsesReferenceLineSpacingForHorizontalGroup()
    {
        var group = CreateGroup(
        [
            CreateMember(1, 10, 10, 100, 20, 0, 10, 100, 10),
            CreateMember(2, 10, 30, 100, 40, 0, 25, 100, 25)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var analysis = DimensionGroupSpacingAnalyzer.Analyze(group);

        Assert.False(analysis.HasOverlaps);
        Assert.NotNull(analysis.MinimumDistance);
        Assert.Equal(15, analysis.MinimumDistance.Value, 3);
        var pair = Assert.Single(analysis.Pairs);
        Assert.Equal(1, pair.FirstDimensionId);
        Assert.Equal(2, pair.SecondDimensionId);
        Assert.Equal(15, pair.Distance, 3);
    }

    [Fact]
    public void Analyze_CoincidentReferenceLinesProduceZeroGap()
    {
        var group = CreateGroup(
        [
            CreateMember(1, 10, 10, 100, 25, 0, 10, 100, 10),
            CreateMember(2, 10, 20, 100, 35, 0, 10, 100, 10)
        ], "horizontal", DimensionType.Horizontal, (1, 0), -1);

        var analysis = DimensionGroupSpacingAnalyzer.Analyze(group);

        Assert.False(analysis.HasOverlaps);
        Assert.NotNull(analysis.MinimumDistance);
        Assert.Equal(0, analysis.MinimumDistance.Value, 3);
        Assert.False(Assert.Single(analysis.Pairs).IsOverlap);
    }

    [Fact]
    public void Analyze_VerticalGroup_UsesReferenceLineXAxis()
    {
        var group = CreateGroup(
        [
            CreateMember(1, 10, 10, 20, 80, 10, 0, 10, 80),
            CreateMember(2, 30, 10, 40, 80, 25, 0, 25, 80)
        ], "vertical", DimensionType.Vertical, (0, 1), 1);

        var analysis = DimensionGroupSpacingAnalyzer.Analyze(group);

        Assert.False(analysis.HasOverlaps);
        Assert.NotNull(analysis.MinimumDistance);
        Assert.Equal(15, analysis.MinimumDistance.Value, 3);
    }

    [Fact]
    public void Analyze_UsesReferenceLineGeometryEvenWithoutOrientationSpecificHints()
    {
        var group = CreateGroup(
        [
            CreateMember(1, 10, 10, 100, 20, 0, 10, 100, 10),
            CreateMember(2, 10, 30, 100, 40, 0, 25, 100, 25)
        ], string.Empty, DimensionType.Horizontal, default, -1);

        group.Direction = null;

        var analysis = DimensionGroupSpacingAnalyzer.Analyze(group);

        Assert.False(analysis.HasOverlaps);
        Assert.NotNull(analysis.MinimumDistance);
        Assert.Equal(15, analysis.MinimumDistance.Value, 3);
    }

    [Fact]
    public void BuildPlanningUnits_AlignsCloseAxisParallelUnitsAndUsesShortestLeadLineAnchor()
    {
        var stack = new DimensionGroupLineStack
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = "horizontal",
            TopDirection = -1,
            Direction = (1, 0)
        };

        stack.Groups.Add(CreateReferenceLineGroup(1, -1, (1, 0), 10, 8, 2));
        stack.Groups.Add(CreateReferenceLineGroup(2, -1, (1, 0), 12, 8, 6));
        stack.Groups.Add(CreateReferenceLineGroup(3, -1, (1, 0), 30, 8, 4));

        var planningUnits = DimensionGroupSpacingAnalyzer.BuildPlanningUnits(stack);

        Assert.Equal(2, planningUnits.Count);

        var aligned = Assert.Single(planningUnits.Where(unit => unit.Units.Count == 2));
        Assert.Equal(1, aligned.AnchorDimensionId);
        Assert.Equal("aligned", aligned.Status);
        Assert.Equal(new[] { 1, 2 }, aligned.Units.Select(static unit => unit.DimensionId).OrderBy(static id => id).ToArray());
        Assert.All(aligned.Units, unit => Assert.Equal(10, unit.PlanningReferenceLine!.StartY, 3));
    }

    [Fact]
    public void BuildPlanningUnits_FallsBackWhenAnchorSelectionIsAmbiguous()
    {
        var stack = new DimensionGroupLineStack
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = "horizontal",
            TopDirection = -1,
            Direction = (1, 0)
        };

        stack.Groups.Add(CreateReferenceLineGroup(1, -1, (1, 0), 10, 8, 4));
        stack.Groups.Add(CreateReferenceLineGroup(2, -1, (1, 0), 12, 8, 4));

        var planningUnits = DimensionGroupSpacingAnalyzer.BuildPlanningUnits(stack);

        Assert.Equal(2, planningUnits.Count);
        Assert.All(planningUnits, unit =>
        {
            Assert.Equal("fallback", unit.Status);
            Assert.Contains("ambiguous", unit.Reason);
            Assert.Single(unit.Units);
        });
    }

    [Fact]
    public void BuildPlanningUnits_FallsBackForNonAxisAlignedStack()
    {
        var stack = new DimensionGroupLineStack
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = "angled",
            TopDirection = -1,
            Direction = (0.707, 0.707)
        };

        stack.Groups.Add(CreateReferenceLineGroup(1, -1, (0.707, 0.707), 10, 8, 2));
        stack.Groups.Add(CreateReferenceLineGroup(2, -1, (0.707, 0.707), 12, 8, 6));

        var planningUnits = DimensionGroupSpacingAnalyzer.BuildPlanningUnits(stack);

        Assert.Equal(2, planningUnits.Count);
        Assert.All(planningUnits, unit =>
        {
            Assert.Equal("fallback", unit.Status);
            Assert.Contains("axis-aligned", unit.Reason);
        });
    }

    private static DimensionGroup CreateGroup(
        DimensionGroupMember[] members,
        string orientation,
        DimensionType dimensionType,
        (double X, double Y) direction,
        int topDirection)
    {
        var group = new DimensionGroup
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = orientation,
            DomainDimensionType = dimensionType,
            Direction = direction,
            TopDirection = topDirection
        };

        group.Members.AddRange(members);
        group.SortMembers();
        group.RefreshMetrics();
        return group;
    }

    private static DimensionGroupMember CreateMember(
        int dimensionId,
        double minX,
        double minY,
        double maxX,
        double maxY,
        double lineStartX,
        double lineStartY,
        double lineEndX,
        double lineEndY)
    {
        return new DimensionGroupMember
        {
            DimensionId = dimensionId,
            ViewScale = 1,
            SortKey = lineStartX + lineStartY,
            Bounds = new DrawingBoundsInfo
            {
                MinX = minX,
                MinY = minY,
                MaxX = maxX,
                MaxY = maxY
            },
            ReferenceLine = new DrawingLineInfo
            {
                StartX = lineStartX,
                StartY = lineStartY,
                EndX = lineEndX,
                EndY = lineEndY
            }
        };
    }

    private static DimensionGroup CreateReferenceLineGroup(
        int dimensionId,
        int topDirection,
        (double X, double Y) direction,
        double lineOffset,
        double distance,
        double leadLineLength)
    {
        DrawingLineInfo referenceLine;
        DrawingLineInfo leadLine;
        if (System.Math.Abs(direction.Y) <= System.Math.Abs(direction.X) * 0.01)
        {
            referenceLine = new DrawingLineInfo
            {
                StartX = 0,
                StartY = lineOffset,
                EndX = 100,
                EndY = lineOffset
            };
            leadLine = new DrawingLineInfo
            {
                StartX = 0,
                StartY = 0,
                EndX = 0,
                EndY = leadLineLength
            };
        }
        else
        {
            referenceLine = new DrawingLineInfo
            {
                StartX = lineOffset,
                StartY = 0,
                EndX = lineOffset,
                EndY = 100
            };
            leadLine = new DrawingLineInfo
            {
                StartX = 0,
                StartY = 0,
                EndX = leadLineLength,
                EndY = 0
            };
        }

        var group = new DimensionGroup
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = System.Math.Abs(direction.Y) <= System.Math.Abs(direction.X) * 0.01 ? "horizontal" : "vertical",
            TopDirection = topDirection,
            Direction = direction
        };
        group.Members.Add(new DimensionGroupMember
        {
            DimensionId = dimensionId,
            ViewScale = 1,
            Orientation = group.Orientation,
            Distance = distance,
            DirectionX = direction.X,
            DirectionY = direction.Y,
            TopDirection = topDirection,
            ReferenceLine = referenceLine,
            LeadLineMain = leadLine,
            Bounds = TeklaDrawingDimensionsApi.CreateBoundsFromLine(referenceLine)
        });
        group.RefreshMetrics();
        return group;
    }
}
