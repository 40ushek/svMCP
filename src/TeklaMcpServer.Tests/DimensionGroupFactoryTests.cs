using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionGroupFactoryTests
{
    [Fact]
    public void BuildGroups_GroupsByViewTypeDirectionAndTopSide()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 5, 8, 105, 12),
            CreateDimension(2, 10, "FrontView", "Horizontal", "horizontal", 45, 1, 0, -1, 0, -1, 0, 120, 15, 18, 125, 22),
            CreateDimension(3, 10, "FrontView", "Horizontal", "horizontal", 30, 1, 0, 1, 0, 1, 0, 100, 25, 28, 105, 32),
            CreateDimension(4, 11, "TopView", "Horizontal", "horizontal", 20, 1, 0, -1, 0, -1, -10, 90, 35, 33, 95, 40)
        ]);

        Assert.Equal(3, groups.Count);

        var frontTop = groups.Single(g =>
            g.ViewId == 10 &&
            g.ViewType == "FrontView" &&
            g.DimensionType == "Horizontal" &&
            g.TopDirection == -1);
        Assert.Equal(2, frontTop.Members.Count);
        Assert.Equal(45, frontTop.MaximumDistance, 3);
    }

    [Fact]
    public void BuildGroups_SortsMembersByReferenceLineOffset()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 25, 35, 105, 42),
            CreateDimension(2, 10, "FrontView", "Horizontal", "horizontal", 45, 1, 0, -1, 0, -1, 0, 100, 5, 15, 105, 22)
        ]);

        var group = Assert.Single(groups);
        Assert.Collection(
            group.Members,
            member => Assert.Equal(2, member.DimensionId),
            member => Assert.Equal(1, member.DimensionId));
    }

    [Fact]
    public void BuildGroups_ComputesDirectionReferenceLineAndBounds()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Vertical", "vertical", 12, 0, 1, 1, 1, 0, 5, 5, 10, 10, 15, 70)
        ]);

        var group = Assert.Single(groups);
        Assert.NotNull(group.Direction);
        Assert.NotNull(group.ReferenceLine);
        Assert.NotNull(group.Bounds);
        Assert.Equal(0, group.Direction!.Value.X, 6);
        Assert.Equal(1, group.Direction!.Value.Y, 6);
        Assert.Equal(17, group.ReferenceLine!.StartX, 3);
        Assert.Equal(5, group.ReferenceLine.StartY, 3);
        Assert.Equal(17, group.Bounds!.MinX, 3);
        Assert.Equal(5, group.Bounds.MinY, 3);
        Assert.Equal(22, group.Bounds.MaxX, 3);
        Assert.Equal(60, group.Bounds.MaxY, 3);
    }

    [Fact]
    public void BuildItems_CreatesDomainItemWithLeadLinesAndLengths()
    {
        var item = Assert.Single(DimensionGroupFactory.BuildItems(
        [
            CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 5, 8, 105, 12)
        ]));

        Assert.Equal(1, item.DimensionId);
        Assert.Equal(DimensionType.Horizontal, item.DomainDimensionType);
        Assert.Equal("Horizontal", item.DimensionType);
        Assert.Single(item.SegmentIds);
        Assert.Equal(10, item.ViewId);
        Assert.NotNull(item.ReferenceLine);
        Assert.NotNull(item.LeadLineMain);
        Assert.NotNull(item.LeadLineSecond);
        Assert.Equal(2, item.PointList.Count);
        Assert.Single(item.LengthList);
        Assert.Single(item.RealLengthList);
    }

    [Fact]
    public void BuildItems_FromReadModel_PreservesSourceReferences()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 5, 8, 105, 12);
        dimension.SourceReferences.Add(new DimensionSourceReference
        {
            SourceKind = DimensionSourceKind.Part,
            DrawingObjectId = 5001,
            ModelId = 101
        });

        var item = Assert.Single(DimensionGroupFactory.BuildItems([dimension]));

        var source = Assert.Single(item.SourceReferences);
        Assert.Equal(DimensionSourceKind.Part, source.SourceKind);
        Assert.Equal(5001, source.DrawingObjectId);
        Assert.Equal(101, source.ModelId);
    }

    [Fact]
    public void BuildItems_MapsRawTeklaTypeToDomainTypeUsingSourceAndGeometry()
    {
        var item = Assert.Single(DimensionGroupFactory.BuildItems(
        [
            CreateDimension(1, 10, "FrontView", "Absolute", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 5, 8, 105, 12)
        ]));

        Assert.Equal("Absolute", item.TeklaDimensionType);
        Assert.Equal(DimensionType.Horizontal, item.DomainDimensionType);
        Assert.Equal("Horizontal", item.DimensionType);
    }

    [Theory]
    [InlineData((int)DimensionSourceKind.Part)]
    [InlineData((int)DimensionSourceKind.Grid)]
    public void BuildItems_MapsFreeGeometryToFreeForAnySource(int source)
    {
        var sourceKind = (DimensionSourceKind)source;
        var item = Assert.Single(DimensionGroupFactory.BuildItems(
        [
            CreateDimension(1, 10, "FrontView", "Relative", "angled", 40, 0.866, 0.5, -1, 0.5, -0.866, 0, 100, 5, 8, 105, 12, 0.0, sourceKind)
        ]));

        Assert.Equal(sourceKind, item.SourceKind);
        Assert.Equal(DimensionGeometryKind.Free, item.GeometryKind);
        Assert.Equal(DimensionType.Free, item.DomainDimensionType);
    }

    [Fact]
    public void BuildItems_ReturnsUnknownWithoutSourceProof()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "Absolute", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 5, 8, 105, 12, 0.0, DimensionSourceKind.Unknown);
        dimension.ClassifiedDimensionType = DimensionType.Unknown;

        var item = Assert.Single(DimensionGroupFactory.BuildItems([dimension]));

        Assert.Equal(DimensionType.Unknown, item.DomainDimensionType);
    }

    [Fact]
    public void BuildGroups_DoesNotMergeParallelDimensionsWithoutCollinearLeadLines()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 0, 0, 100, 5),
            CreateDimension(2, 10, "FrontView", "Horizontal", "horizontal", 45, 1, 0, -1, 0, -1, 20, 120, 20, 15, 120, 25)
        ]);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void BuildGroups_MergesParallelDimensionsWhenLeadLinesAreCollinear()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 0, 0, 100, 5),
            CreateDimension(2, 10, "FrontView", "Horizontal", "horizontal", 45, 1, 0, -1, 0, -1, 100, 200, 100, 15, 200, 25)
        ]);

        var group = Assert.Single(groups);
        Assert.Equal(2, group.Members.Count);
    }

    [Fact]
    public void BuildGroups_DoesNotSplitOnlyBecauseTeklaDimensionTypeDiffers()
    {
        var groups = DimensionGroupFactory.BuildGroups(
        [
            CreateDimension(1, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 0, 0, 100, 5),
            CreateDimension(2, 10, "FrontView", "Absolute", "horizontal", 45, 1, 0, -1, 0, -1, 100, 200, 100, 15, 200, 25)
        ]);

        var group = Assert.Single(groups);
        Assert.Equal(2, group.Members.Count);
    }

    [Fact]
    public void BuildGroups_SplitsSingleSetIntoLineLevelMembers()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "Horizontal", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 0, 0, 100, 5);
        dimension.Segments.Add(HorizontalSegment(1002, 0, 100, lineY: 60, y: 20));

        var groups = DimensionGroupFactory.BuildGroups([dimension]);

        Assert.Equal(2, groups.Count);
        Assert.All(groups, group => Assert.Single(group.Members));
        Assert.Contains(groups, group => Assert.Single(group.Members).SegmentId == 1002);
    }

    [Fact]
    public void BuildGroups_MergesChainSegmentsThatShareMeasuredPoint()
    {
        var first = CreateHorizontal(1, 0, 100);
        var second = CreateHorizontal(2, 100, 220);
        second.Segments[0].LeadLineMain = Line(100, 0, 100, 55);
        second.Segments[0].LeadLineSecond = Line(220, 0, 220, 55);

        AssertOneGroup([first, second], members: 2);
    }

    [Fact]
    public void BuildGroups_MergesTransitiveChainOfSegments() =>
        AssertOneGroup([CreateHorizontal(1, 0, 100), CreateHorizontal(2, 100, 220), CreateHorizontal(3, 220, 360)], members: 3);

    [Fact]
    public void BuildGroups_DoesNotMergeSharedPointAcrossDifferentLineBands()
    {
        var groups = DimensionGroupFactory.BuildGroups(
            [CreateHorizontal(1, 0, 100, lineY: -1400), CreateHorizontal(2, 100, 220, lineY: -2000, distance: 60)]);

        Assert.Equal(2, groups.Count);
    }

    [Theory]
    [InlineData(-1500, 1)]
    [InlineData(-2000, 2)]
    public void BuildGroups_MergesSharedPointWithinSameDimensionOnlyAcrossLocalBandStep(double secondLineY, int expectedGroups)
    {
        var dimension = CreateHorizontal(1, 0, 100, lineY: -1440);
        dimension.Segments.Add(HorizontalSegment(1002, 100, 220, secondLineY));

        var groups = DimensionGroupFactory.BuildGroups([dimension]);

        Assert.Equal(expectedGroups, groups.Count);
        Assert.Equal(2, groups.Sum(group => group.Members.Count));
    }

    [Fact]
    public void BuildGroups_MergesNearbySegmentsOnSameLineBandWithinSameDimension()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "RelativeAndAbsolute", "vertical", 40, 0, 1, 1, -1, 0, 0, 0, 0, 0, 10, 60);
        dimension.MeasuredPoints =
        [
            Point(0, 1172.5, 0),
            Point(0, 1112.5, 1),
            Point(3250, 1052.5, 2),
            Point(0, 912.5, 3),
            Point(0, 838.5, 4),
            Point(0, -1172.5, 5)
        ];
        dimension.Segments =
        [
            CreateVerticalSegment(1001, 0, -1172.5, 0, 838.5, -200),
            CreateVerticalSegment(1002, 0, 912.5, 3250, 1052.5, -200),
            CreateVerticalSegment(1003, 0, 1112.5, 0, 1172.5, -200)
        ];

        var member = Assert.Single(AssertOneGroup([dimension], members: 1).Members);
        Assert.Equal(0, member.StartX, 3);
        Assert.Equal(1172.5, member.StartY, 3);
        Assert.Equal(0, member.EndX, 3);
        Assert.Equal(-1172.5, member.EndY, 3);
    }

    [Fact]
    public void BuildGroups_UsesMeasuredPointOrderForSameDimensionBandTransition()
    {
        var member = Assert.Single(AssertOneGroup([CreateSteppedChain()], members: 1).Members);

        Assert.Equal(0, member.StartX, 3);
        Assert.Equal(0, member.StartY, 3);
        Assert.Equal(220, member.EndX, 3);
        Assert.Equal(0, member.EndY, 3);
    }

    [Fact]
    public void BuildGroups_EliminatesSimpleItemCoveredByMoreInformativeChain()
    {
        var chain = CreateSteppedChain();
        var overall = CreateHorizontal(2, 0, 220, lineY: -1440);
        overall.MeasuredPoints = [Point(0, 0, 0), Point(220, 0, 1)];

        // A plain read (dimensions, contexts) asks for no reduction and keeps the overall.
        Assert.Equal(new[] { 1, 2 }, DimensionGroupFactory.BuildGroups([chain, overall], reductionPolicy: DimensionReductionPolicy.None)
            .SelectMany(group => group.DimensionList).Select(item => item.DimensionId).Distinct().OrderBy(id => id));

        var member = Assert.Single(AssertOneGroup([chain, overall], members: 1).Members);
        Assert.Equal(1, member.DimensionId);
        Assert.Equal(3, member.PointList.Count);
    }

    [Fact]
    public void BuildGroups_DoesNotEliminateDistinctNeighbourItems() =>
        AssertOneGroup([CreateHorizontal(1, 0, 100), CreateHorizontal(2, 100, 220)], members: 2);

    [Fact]
    public void BuildGroups_EliminatesEquivalentSimpleDuplicateItems()
    {
        var group = AssertOneGroup([CreateHorizontal(1, 0, 100), CreateHorizontal(2, 0, 100)], members: 1);

        Assert.Equal(1, group.Members[0].DimensionId);
        Assert.Equal(2, group.RawItemCount);
        Assert.Equal(1, group.ReducedItemCount);
    }

    [Fact]
    public void BuildGroups_DoesNotEliminateEquivalentSimpleItemsOnDifferentMeasuredLines() =>
        AssertOneGroup(
            [CreateHorizontal(1, 0, 100), CreateHorizontal(2, 0, 100, y: 20, distance: 20)],
            members: 2,
            new DimensionReductionPolicy { EnableRepresentativeSelection = false });

    [Fact]
    public void BuildGroups_CanDisableEquivalentSimpleReductionViaPolicy() =>
        AssertOneGroup(
            [CreateHorizontal(1, 0, 100), CreateHorizontal(2, 0, 100)],
            members: 2,
            new DimensionReductionPolicy
            {
                EnableEquivalentSimpleReduction = false,
                EnableRepresentativeSelection = false,
                EnableCoverageReduction = false
            });

    [Fact]
    public void BuildGroups_DoesNotEliminateCoveredItemOnDifferentMeasuredLine()
    {
        var shiftedOverall = CreateHorizontal(2, 0, 220, lineY: -1440, y: 20, distance: 1460);
        shiftedOverall.MeasuredPoints = [Point(0, 20, 0), Point(220, 20, 1)];

        AssertOneGroup(
            [CreateSteppedChain(), shiftedOverall],
            members: 2,
            new DimensionReductionPolicy { EnableRepresentativeSelection = false });
    }

    [Fact]
    public void BuildGroups_SelectsOneRepresentativeFromNearbyPacket() =>
        Assert.Equal(2, AssertOneGroup(CreateRowOfThree(), members: 1).Members[0].DimensionId);

    [Fact]
    public void BuildGroups_KeepsSeparateRepresentativePacketsWhenGapExceedsMaximumDistance() =>
        AssertOneGroup([CreateHorizontal(1, 0, 100), CreateHorizontal(2, 400, 500)], members: 2);

    [Fact]
    public void BuildGroups_CanDisableRepresentativeSelectionViaReductionPolicy() =>
        AssertOneGroup(CreateRowOfThree(), members: 3, new DimensionReductionPolicy { EnableRepresentativeSelection = false });

    [Fact]
    public void BuildGroups_CanChooseFirstRepresentativeViaReductionPolicy()
    {
        var group = AssertOneGroup(
            CreateRowOfThree(),
            members: 1,
            new DimensionReductionPolicy { RepresentativeSelectionMode = DimensionRepresentativeSelectionMode.FirstInPacket });

        Assert.Equal(1, group.Members[0].DimensionId);
    }

    [Fact]
    public void BuildGroups_CanChooseGeometryAwareRepresentativeSelection()
    {
        var dimensions = new[] { 0, 100, 200 }.Select((y, index) =>
        {
            var dimension = CreateDimension(index + 1, 10, "FrontView", "Absolute", "vertical", 40, 0, 1, 1, -1, 0, y, y, 0, y, 40, y + 100, 5);
            dimension.Segments[0].LeadLineMain = Line(0, y, 40, y);
            dimension.Segments[0].LeadLineSecond = Line(0, y + 100, 40, y + 100);
            return dimension;
        }).ToArray();

        var group = AssertOneGroup(
            dimensions,
            members: 1,
            new DimensionReductionPolicy
            {
                UseGeometryAwareRepresentativeSelection = true,
                HorizontalRepresentativeSelectionMode = DimensionRepresentativeSelectionMode.CenterBiased,
                VerticalRepresentativeSelectionMode = DimensionRepresentativeSelectionMode.FirstInPacket
            });

        Assert.Equal(3, group.Members[0].DimensionId);
    }

    private static DimensionGroup AssertOneGroup(
        DrawingDimensionInfo[] dimensions, int members, DimensionReductionPolicy? policy = null)
    {
        var group = Assert.Single(DimensionGroupFactory.BuildGroups(dimensions, reductionPolicy: policy));
        Assert.Equal(members, group.Members.Count);
        return group;
    }

    private static DrawingDimensionInfo[] CreateRowOfThree() =>
        [CreateHorizontal(1, 0, 100), CreateHorizontal(2, 100, 200), CreateHorizontal(3, 200, 300)];

    /// <summary>One set 0-100-220 whose second segment stands on a line a little further out.</summary>
    private static DrawingDimensionInfo CreateSteppedChain()
    {
        var chain = CreateHorizontal(1, 0, 100, lineY: -1440);
        chain.MeasuredPoints = [Point(0, 0, 0), Point(100, 0, 1), Point(220, 0, 2)];
        chain.Segments.Add(HorizontalSegment(1002, 100, 220, lineY: -1500));
        return chain;
    }

    /// <summary>A horizontal set of one segment measured at <paramref name="y"/>, its line at <paramref name="lineY"/>.</summary>
    private static DrawingDimensionInfo CreateHorizontal(
        int id, double startX, double endX, double lineY = 40, double y = 0, double distance = 40)
    {
        var dimension = CreateDimension(
            id, 10, "FrontView", "Relative", "horizontal", distance, 1, 0, -1, 0, -1, y, startX, endX, startX, y, endX, y + 5);
        var segment = HorizontalSegment(0, startX, endX, lineY, y);
        segment.Distance = distance;
        dimension.ReferenceLine = segment.DimensionLine;
        dimension.Segments = [segment];
        return dimension;
    }

    private static DimensionSegmentInfo HorizontalSegment(int id, double startX, double endX, double lineY, double y = 0) => new()
    {
        Id = id,
        StartX = startX,
        StartY = y,
        EndX = endX,
        EndY = y,
        Distance = 40,
        DirectionX = 1,
        DirectionY = 0,
        TopDirection = -1,
        DimensionLine = Line(startX, lineY, endX, lineY),
        LeadLineMain = Line(startX, y, startX, lineY),
        LeadLineSecond = Line(endX, y, endX, lineY),
        Bounds = Bounds(startX, lineY, endX, lineY)
    };

    private static DrawingDimensionInfo CreateDimension(
        int id,
        int? viewId,
        string viewType,
        string dimensionType,
        string orientation,
        double distance,
        double directionX,
        double directionY,
        int topDirection,
        double upX,
        double upY,
        double startY,
        double startX,
        double endX,
        double boundsMinX,
        double boundsMinY,
        double boundsMaxX,
        double boundsMaxY = 0.0,
        DimensionSourceKind sourceKind = DimensionSourceKind.Part)
    {
        var endY = orientation == "vertical" ? 60.0 : startY;
        var offsetStartX = startX + (upX * distance);
        var offsetStartY = startY + (upY * distance);
        var offsetEndX = endX + (upX * distance);
        var offsetEndY = endY + (upY * distance);
        var geometryKind = TeklaDrawingDimensionsApi.ResolveDimensionGeometryKind(orientation);
        var classifiedType = System.Enum.TryParse<DimensionType>(dimensionType, ignoreCase: true, out var explicitDomainType)
            ? explicitDomainType
            : DimensionGroupFactory.MapDomainDimensionType(sourceKind, geometryKind);

        return new DrawingDimensionInfo
        {
            Id = id,
            ViewId = viewId,
            ViewType = viewType,
            DimensionType = dimensionType,
            Orientation = orientation,
            Distance = distance,
            DirectionX = directionX,
            DirectionY = directionY,
            TopDirection = topDirection,
            SourceKind = sourceKind,
            GeometryKind = geometryKind,
            ClassifiedDimensionType = classifiedType,
            Bounds = Bounds(boundsMinX, boundsMinY, boundsMaxX, boundsMaxY),
            ReferenceLine = Line(offsetStartX, offsetStartY, offsetEndX, offsetEndY),
            Segments =
            [
                new DimensionSegmentInfo
                {
                    StartX = startX,
                    StartY = startY,
                    EndX = endX,
                    EndY = endY,
                    Distance = distance,
                    DirectionX = directionX,
                    DirectionY = directionY,
                    TopDirection = topDirection,
                    DimensionLine = Line(offsetStartX, offsetStartY, offsetEndX, offsetEndY),
                    LeadLineMain = Line(startX, startY, offsetStartX, offsetStartY),
                    LeadLineSecond = Line(endX, endY, offsetEndX, offsetEndY)
                }
            ]
        };
    }

    private static DimensionSegmentInfo CreateVerticalSegment(
        int id,
        double startX,
        double startY,
        double endX,
        double endY,
        double referenceX)
    {
        return new DimensionSegmentInfo
        {
            Id = id,
            StartX = startX,
            StartY = startY,
            EndX = endX,
            EndY = endY,
            Distance = 40,
            DirectionX = 0,
            DirectionY = 1,
            TopDirection = 1,
            DimensionLine = Line(referenceX, startY, referenceX, endY),
            LeadLineMain = Line(startX, startY, referenceX, startY),
            LeadLineSecond = Line(endX, endY, referenceX, endY),
            Bounds = Bounds(referenceX, System.Math.Min(startY, endY), referenceX, System.Math.Max(startY, endY))
        };
    }
}
