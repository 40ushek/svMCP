using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

/// <summary>Grouping of dimension sets as they are read from Tekla (snapshots, not the read model).</summary>
public sealed class DimensionGroupFactorySnapshotTests
{
    [Fact]
    public void BuildGroups_CombinePreviewPointsFollowTheMeasuredDirection()
    {
        // Every set numbers its own points from the far end, so the orders of both sets collide.
        var left = CreateMeasuredDimension(1, 0, 100);
        var right = CreateMeasuredDimension(2, 100, 200);

        var debug = DimensionGroupFactory.BuildGroupsWithReductionDebug([left, right]);

        var candidate = Assert.Single(debug.Groups).CombineCandidates.First(static candidate => candidate.IsCombineCandidate);
        Assert.Equal([200.0, 100.0, 0.0], candidate.CombinePreview!.PointList.Select(static point => point.X));
        Assert.Equal([0, 1, 2], candidate.CombinePreview.PointList.Select(static point => point.Order));
        Assert.Equal([100.0, 200.0], candidate.CombinePreview.LengthList);
    }

    [Fact]
    public void BuildGroups_DoesNotRelateSeparateSetsByTheirLocalPointOrders()
    {
        var first = CreateMeasuredDimension(1, 0, 100);
        var second = CreateMeasuredDimension(2, 5000, 5100);

        // Sets on one line share a group whatever the gap; the way get_drawing_dimensions reads them, both stay listed.
        var debug = DimensionGroupFactory.BuildGroupsWithReductionDebug(
            [first, second],
            reductionPolicy: new DimensionReductionPolicy { EnableRepresentativeSelection = false });

        Assert.Equal([1, 2], debug.ReducedGroups.SelectMany(static group => group.DimensionList).Select(static item => item.DimensionId).OrderBy(static id => id));
        Assert.All(debug.Groups, group => Assert.DoesNotContain(group.CombineCandidates, candidate => candidate.IsCombineCandidate));
    }

    [Fact]
    public void BuildItems_ChainLeadLinesStandAtTheOuterPoints()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, 0, 100, 0, 0, 200, 5);
        dimension.Segments.Add(CreateDimension(1, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 200, 100, 0, 200, 5).Segments[0]);
        dimension.MeasuredPoints.AddRange(
        [
            new DrawingPointInfo { X = 200, Y = 0, Order = 0 },
            new DrawingPointInfo { X = 100, Y = 0, Order = 1 },
            new DrawingPointInfo { X = 0, Y = 0, Order = 2 }
        ]);

        var item = Assert.Single(DimensionGroupFactory.BuildItems([dimension]));

        Assert.Equal(200, item.LeadLineMain!.StartX, 3);
        Assert.Equal(0, item.LeadLineSecond!.StartX, 3);
    }

    private static TeklaDimensionSetSnapshot CreateMeasuredDimension(int id, double startX, double endX)
    {
        var dimension = CreateDimension(id, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, startX, endX, startX, 0, endX, 5);
        dimension.MeasuredPoints.Add(new DrawingPointInfo { X = endX, Y = 0, Order = 0 });
        dimension.MeasuredPoints.Add(new DrawingPointInfo { X = startX, Y = 0, Order = 1 });
        return dimension;
    }

    private static TeklaDimensionSetSnapshot CreateDimension(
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
        double boundsMaxY,
        DimensionSourceKind sourceKind = DimensionSourceKind.Part)
    {
        var endY = orientation switch
        {
            "vertical" => startY + 60.0,
            "angled" => startY + ((endX - startX) * directionY / directionX),
            _ => startY
        };
        var offsetStartX = startX + (upX * distance);
        var offsetStartY = startY + (upY * distance);
        var offsetEndX = endX + (upX * distance);
        var offsetEndY = endY + (upY * distance);
        var geometryKind = TeklaDrawingDimensionsApi.ResolveDimensionGeometryKind(orientation);
        var classifiedType = System.Enum.TryParse<DimensionType>(dimensionType, ignoreCase: true, out var explicitDomainType)
            ? explicitDomainType
            : DimensionGroupFactory.MapDomainDimensionType(sourceKind, geometryKind);

        return new TeklaDimensionSetSnapshot
        {
            Id = id,
            ViewId = viewId,
            ViewType = viewType,
            TeklaDimensionType = dimensionType,
            Orientation = orientation,
            Distance = distance,
            DirectionX = directionX,
            DirectionY = directionY,
            TopDirection = topDirection,
            SourceKind = sourceKind,
            GeometryKind = geometryKind,
            ClassifiedDimensionType = classifiedType,
            Bounds = new DrawingBoundsInfo
            {
                MinX = boundsMinX,
                MinY = boundsMinY,
                MaxX = boundsMaxX,
                MaxY = boundsMaxY
            },
            ReferenceLine = new DrawingLineInfo
            {
                StartX = offsetStartX,
                StartY = offsetStartY,
                EndX = offsetEndX,
                EndY = offsetEndY
            },
            Segments =
            {
                new TeklaDimensionSegmentSnapshot
                {
                    StartX = startX,
                    StartY = startY,
                    EndX = endX,
                    EndY = endY,
                    Distance = distance,
                    DirectionX = directionX,
                    DirectionY = directionY,
                    TopDirection = topDirection,
                    DimensionLine = new DrawingLineInfo
                    {
                        StartX = offsetStartX,
                        StartY = offsetStartY,
                        EndX = offsetEndX,
                        EndY = offsetEndY
                    },
                    LeadLineMain = new DrawingLineInfo
                    {
                        StartX = startX,
                        StartY = startY,
                        EndX = offsetStartX,
                        EndY = offsetStartY
                    },
                    LeadLineSecond = new DrawingLineInfo
                    {
                        StartX = endX,
                        StartY = endY,
                        EndX = offsetEndX,
                        EndY = offsetEndY
                    }
                }
            }
        };
    }
}
