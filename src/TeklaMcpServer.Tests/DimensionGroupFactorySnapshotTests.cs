using System.Linq;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

/// <summary>Grouping of dimension sets as they are read from Tekla (snapshots, not the read model).</summary>
public sealed class DimensionGroupFactorySnapshotTests
{

    [Fact]
    public void BuildGroups_DoesNotDropSeparateSetsOnOneLine()
    {
        var first = CreateMeasuredDimension(1, 0, 100);
        var second = CreateMeasuredDimension(2, 5000, 5100);

        // Sets on one line share a group whatever the gap; the way get_drawing_dimensions reads them, both stay listed.
        var groups = DimensionGroupFactory.BuildGroups(
            [first, second],
            reductionPolicy: new DimensionReductionPolicy { EnableRepresentativeSelection = false });

        Assert.Equal([1, 2], groups.SelectMany(static group => group.DimensionList).Select(static item => item.DimensionId).OrderBy(static id => id));
    }

    [Fact]
    public void BuildItems_ChainLeadLinesStandAtTheOuterPoints()
    {
        var dimension = CreateDimension(1, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, 0, 100, 0, 0, 200, 5);
        dimension.Segments.Add(CreateDimension(1, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, 100, 200, 100, 0, 200, 5).Segments[0]);
        dimension.MeasuredPoints.AddRange(
        [
            Point(200, 0, 0),
            Point(100, 0, 1),
            Point(0, 0, 2)
        ]);

        var item = Assert.Single(DimensionGroupFactory.BuildItems([dimension]));

        Assert.Equal(200, item.LeadLineMain!.StartX, 3);
        Assert.Equal(0, item.LeadLineSecond!.StartX, 3);
    }

    private static TeklaDimensionSetSnapshot CreateMeasuredDimension(int id, double startX, double endX)
    {
        var dimension = CreateDimension(id, 10, "FrontView", "Relative", "horizontal", 40, 1, 0, -1, 0, -1, 0, startX, endX, startX, 0, endX, 5);
        dimension.MeasuredPoints.Add(Point(endX, 0, 0));
        dimension.MeasuredPoints.Add(Point(startX, 0, 1));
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
            Bounds = Bounds(boundsMinX, boundsMinY, boundsMaxX, boundsMaxY),
            ReferenceLine = Line(offsetStartX, offsetStartY, offsetEndX, offsetEndY),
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
                    DimensionLine = Line(offsetStartX, offsetStartY, offsetEndX, offsetEndY),
                    LeadLineMain = Line(startX, startY, offsetStartX, offsetStartY),
                    LeadLineSecond = Line(endX, endY, offsetEndX, offsetEndY)
                }
            }
        };
    }
}
