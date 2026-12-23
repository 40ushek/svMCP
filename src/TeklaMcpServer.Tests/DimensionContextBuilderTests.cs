using System.Collections.Generic;
using TeklaMcpServer.Api.Drawing;
using Xunit;

namespace TeklaMcpServer.Tests;

public sealed class DimensionContextBuilderTests
{
    [Fact]
    public void Build_CreatesExternalContextForPartDimensionOutsideLocalBounds()
    {
        var builder = CreateBuilder(new FakePartPointApi(new Dictionary<int, GetPartPointsResult>
        {
            [101] = CreatePartPointsResult(101, [0, 0], [100, 40])
        }));
        var item = CreatePartItem(1, referenceY: -20);

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.External, context.Role);
        Assert.True(context.HasSourceGeometry);
        Assert.NotNull(context.LocalBounds);
        Assert.Equal(new[] { 5001 }, context.SourceDrawingObjectIds);
        Assert.Equal(new[] { 101 }, context.SourceModelIds);
        Assert.Equal(new[] { 5001 }, context.SnapshotSourceDrawingObjectIds);
        Assert.Equal(new[] { 101 }, context.SnapshotSourceModelIds);
        Assert.Single(context.RelatedSources);
        Assert.Equal(2, context.PointAssociations.Count);
        Assert.All(context.PointAssociations, static association => Assert.Equal(DimensionPointObjectMappingStatus.Matched, association.Status));
    }

    [Fact]
    public void Build_CreatesInternalContextForPartDimensionInsideLocalBounds()
    {
        var builder = CreateBuilder(new FakePartPointApi(new Dictionary<int, GetPartPointsResult>
        {
            [101] = CreatePartPointsResult(101, [0, 0], [100, 40])
        }));
        var item = CreatePartItem(1, referenceY: 10);

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.Internal, context.Role);
        Assert.True(context.HasSourceGeometry);
    }

    [Fact]
    public void Build_ClassifiesFreeDimensionAsControl()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreateBaseItem(1, DimensionType.Free, DimensionSourceKind.Unknown, DimensionGeometryKind.Free, referenceY: -20);

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.Control, context.Role);
        Assert.False(context.HasSourceGeometry);
    }

    [Fact]
    public void Build_ClassifiesGridDimensionWithoutSourceGeometry()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreateBaseItem(1, DimensionType.Horizontal, DimensionSourceKind.Grid, DimensionGeometryKind.Horizontal, referenceY: -20);

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.Grid, context.Role);
        Assert.False(context.HasSourceGeometry);
        Assert.DoesNotContain("source_geometry_unavailable", context.GeometryWarnings);
    }

    [Fact]
    public void Build_ReturnsPartialContextWhenPartGeometryIsUnavailable()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.NoSourceGeometry, context.Role);
        Assert.False(context.HasSourceGeometry);
        Assert.Contains("source_geometry_unavailable", context.GeometryWarnings);
        Assert.Contains("missing", context.AssociationWarnings);
    }

    [Fact]
    public void Build_UsesSnapshotCandidatesForPointAssociations()
    {
        var builder = CreateBuilder(new FakePartPointApi(new Dictionary<int, GetPartPointsResult>
        {
            [101] = CreatePartPointsResult(101, [0, 0], [100, 40])
        }));
        var item = CreatePartItem(1, referenceY: -20);

        var context = builder.Build(item);

        Assert.Equal(2, context.PointAssociations.Count);
        Assert.All(context.PointAssociations, static association => Assert.Equal(DimensionPointObjectMappingStatus.Matched, association.Status));
    }

    [Fact]
    public void Build_PreservesLiveAssociationEvidenceAndPointDetails()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);
        var association = new DimensionSourceAssociationResult
        {
            AssociationSource = DimensionAssociationSource.LiveRelatedObjectsGeometryInference
        };
        association.MeasuredPoints.Add(new DrawingPointInfo { X = 0, Y = 0, Order = 0 });
        association.Candidates.Add(new DimensionSourceCandidateInfo
        {
            Owner = "segment:1",
            DrawingObjectId = 5001,
            ModelId = 101,
            Type = "Part",
            SourceKind = "Part",
            HasGeometry = true
        });
        association.PointMappings.Add(new DimensionPointObjectMapping
        {
            Point = new DrawingPointInfo { X = 0, Y = 0, Order = 0 },
            Status = DimensionPointObjectMappingStatus.Matched,
            MatchedCandidate = association.Candidates[0],
            DistanceToGeometry = 0.125,
            NearestGeometryPoint = new DrawingPointInfo { X = 0, Y = 0, Order = 7 },
            CandidateCount = 1,
            Warning = "point_warning"
        });

        var context = Assert.Single(builder.Build(
            [item],
            new Dictionary<int, DimensionSourceAssociationResult> { [item.DimensionId] = association })
            .Contexts);

        Assert.Equal(DimensionAssociationSource.LiveRelatedObjectsGeometryInference, context.Association.AssociationSource);
        var pointAssociation = Assert.Single(context.PointAssociations);
        Assert.Equal(0, pointAssociation.Point.X);
        Assert.Equal(0, pointAssociation.Point.Y);
        Assert.Equal(0.125, pointAssociation.DistanceToGeometry);
        Assert.Equal(7, pointAssociation.NearestGeometryPoint!.Order);
        Assert.Equal(1, pointAssociation.CandidateCount);
        Assert.Equal(5001, pointAssociation.MatchedDrawingObjectId);
        Assert.Equal("point_warning", pointAssociation.Warning);
        Assert.DoesNotContain("point_warning", context.AssociationWarnings);
    }

    [Fact]
    public void Build_ReportsMissingLiveAssociationAndUsesSnapshotSource()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);

        var result = builder.Build(
            [item],
            new Dictionary<int, DimensionSourceAssociationResult>());

        var context = Assert.Single(result.Contexts);
        Assert.Equal(DimensionAssociationSource.SnapshotSourceReferences, context.Association.AssociationSource);
        Assert.Contains("live_association_missing", context.AssociationWarnings);
        Assert.Contains("live_association_missing", result.Warnings);
    }

    [Fact]
    public void ResolveLiveAssociation_FallsBackWithExceptionDetails()
    {
        var snapshot = new DimensionSourceAssociationResult
        {
            AssociationSource = DimensionAssociationSource.SnapshotSourceReferences
        };

        var result = TeklaDrawingDimensionsApi.ResolveDimensionContextAssociation(
            () => throw new InvalidOperationException("AutoFetch state is invalid"),
            () => snapshot);

        Assert.Same(snapshot, result);
        Assert.Equal(DimensionAssociationSource.SnapshotSourceReferences, result.AssociationSource);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("InvalidOperationException", warning);
        Assert.Contains("AutoFetch state is invalid", warning);
    }

    [Fact]
    public void Build_DoesNotInferModelIdentityFromSnapshotDrawingObjectId()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreateBaseItem(1, DimensionType.Horizontal, DimensionSourceKind.Part, DimensionGeometryKind.Horizontal, referenceY: -20);
        item.SourceReferences.Add(new DimensionSourceReference
        {
            SourceKind = DimensionSourceKind.Part,
            DrawingObjectId = 7001
        });

        var context = builder.Build(item);

        Assert.Equal(DimensionContextRole.NoSourceGeometry, context.Role);
        Assert.Equal(new[] { 7001 }, context.SourceDrawingObjectIds);
        Assert.Empty(context.SourceModelIds);
        Assert.Equal(new[] { 7001 }, context.SnapshotSourceDrawingObjectIds);
        Assert.Empty(context.SnapshotSourceModelIds);
        Assert.Contains("model_id_unavailable", context.AssociationWarnings);
    }

    [Fact]
    public void Build_PopulatesAnnotationGeometryFromSnapshotPath()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);

        var context = builder.Build(item);

        Assert.NotNull(context.AnnotationGeometry.ReferenceLine);
        Assert.NotNull(context.AnnotationLineDirection);
        Assert.NotNull(context.AnnotationNormalDirection);
        Assert.Equal(0, context.AnnotationStartAlong);
        Assert.Equal(100, context.AnnotationEndAlong);
        Assert.Equal(1, context.AnnotationSegmentGeometryCount);
        Assert.True(context.AnnotationHasTextBounds);
        Assert.NotNull(context.AnnotationTextBounds);
        Assert.NotNull(context.AnnotationGeometry.DimensionLineStart);
        Assert.NotNull(context.AnnotationGeometry.DimensionLineEnd);
        Assert.Equal(-20, context.AnnotationGeometry.DimensionLineStart!.Y);
        Assert.Equal(-20, context.AnnotationGeometry.DimensionLineEnd!.Y);
        Assert.NotNull(context.AnnotationGeometry.LocalBand);
        Assert.Equal(-20, context.AnnotationBandMinOffset);
        Assert.Equal(8, context.AnnotationBandMaxOffset);
        Assert.Empty(context.AnnotationGeometryWarnings);
    }

    [Fact]
    public void Build_CreatesPartialAnnotationGeometryWhenReferenceLineIsMissing()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);
        item.ReferenceLine = null;
        item.Segments.Clear();

        var context = builder.Build(item);

        Assert.Null(context.AnnotationGeometry.ReferenceLine);
        Assert.NotNull(context.AnnotationLineDirection);
        Assert.Null(context.AnnotationGeometry.LocalBand);
        Assert.Contains("reference_line_unavailable", context.AnnotationGeometryWarnings);
    }

    [Fact]
    public void Build_UsesSegmentDimensionLineWhenReferenceLineIsMissing()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);
        item.ReferenceLine = null;

        var context = builder.Build(item);

        Assert.Null(context.AnnotationGeometry.ReferenceLine);
        Assert.NotNull(context.AnnotationGeometry.DimensionLineStart);
        Assert.NotNull(context.AnnotationGeometry.DimensionLineEnd);
        Assert.Equal(-20, context.AnnotationGeometry.DimensionLineStart!.Y);
        Assert.Equal(-20, context.AnnotationGeometry.DimensionLineEnd!.Y);
        Assert.Equal(0, context.AnnotationStartAlong);
        Assert.Equal(100, context.AnnotationEndAlong);
        Assert.NotNull(context.AnnotationGeometry.LocalBand);
        Assert.Contains("reference_line_unavailable", context.AnnotationGeometryWarnings);
    }

    [Fact]
    public void Build_AddsWarningWhenTextBoundsAreUnavailable()
    {
        var builder = CreateBuilder(new FakePartPointApi([]));
        var item = CreatePartItem(1, referenceY: -20);
        item.Segments[0].TextBounds = null;

        var context = builder.Build(item);

        Assert.False(context.AnnotationHasTextBounds);
        Assert.Null(context.AnnotationTextBounds);
        Assert.Contains("text_bounds_unavailable", context.AnnotationGeometryWarnings);
    }

    private static DimensionContextBuilder CreateBuilder(IDrawingPartPointApi partPointApi)
    {
        return new DimensionContextBuilder(new DimensionSourceAssociationResolver(null, partPointApi));
    }

    private static DimensionItem CreatePartItem(int dimensionId, double referenceY)
    {
        var item = CreateBaseItem(
            dimensionId,
            DimensionType.Horizontal,
            DimensionSourceKind.Part,
            DimensionGeometryKind.Horizontal,
            referenceY);
        item.SourceReferences.Add(new DimensionSourceReference
        {
            SourceKind = DimensionSourceKind.Part,
            DrawingObjectId = 5001,
            ModelId = 101
        });
        return item;
    }

    private static DimensionItem CreateBaseItem(
        int dimensionId,
        DimensionType domainType,
        DimensionSourceKind sourceKind,
        DimensionGeometryKind geometryKind,
        double referenceY)
    {
        var segment = new DimensionSegmentInfo
        {
            Id = dimensionId,
            StartX = 0,
            StartY = 0,
            EndX = 100,
            EndY = 0,
            Distance = 20,
            DirectionX = 1,
            DirectionY = 0,
            TopDirection = -1,
            TextBounds = new DrawingBoundsInfo
            {
                MinX = 35,
                MinY = -28,
                MaxX = 65,
                MaxY = -18
            },
            DimensionLine = new DrawingLineInfo
            {
                StartX = 0,
                StartY = referenceY,
                EndX = 100,
                EndY = referenceY
            },
            LeadLineMain = new DrawingLineInfo
            {
                StartX = 0,
                StartY = 0,
                EndX = 0,
                EndY = referenceY
            },
            LeadLineSecond = new DrawingLineInfo
            {
                StartX = 100,
                StartY = 0,
                EndX = 100,
                EndY = referenceY
            }
        };

        var item = new DimensionItem
        {
            DimensionId = dimensionId,
            ViewId = 10,
            ViewType = "FrontView",
            ViewScale = 15,
            DomainDimensionType = domainType,
            SourceKind = sourceKind,
            GeometryKind = geometryKind,
            TeklaDimensionType = domainType.ToString(),
            StartX = 0,
            StartY = 0,
            EndX = 100,
            EndY = 0,
            CenterX = 50,
            CenterY = 0,
            StartPointOrder = 0,
            EndPointOrder = 1,
            Distance = 20,
            DirectionX = 1,
            DirectionY = 0,
            TopDirection = -1,
            ReferenceLine = new DrawingLineInfo
            {
                StartX = 0,
                StartY = referenceY,
                EndX = 100,
                EndY = referenceY
            },
            LeadLineMain = new DrawingLineInfo
            {
                StartX = 0,
                StartY = 0,
                EndX = 0,
                EndY = referenceY
            },
            LeadLineSecond = new DrawingLineInfo
            {
                StartX = 100,
                StartY = 0,
                EndX = 100,
                EndY = referenceY
            },
            Orientation = domainType == DimensionType.Free ? "angled" : "horizontal"
        };

        item.PointList.Add(new DrawingPointInfo { X = 0, Y = 0, Order = 0 });
        item.PointList.Add(new DrawingPointInfo { X = 100, Y = 0, Order = 1 });
        item.MeasuredPoints.Add(new DrawingPointInfo { X = 0, Y = 0, Order = 0 });
        item.MeasuredPoints.Add(new DrawingPointInfo { X = 100, Y = 0, Order = 1 });
        item.Segments.Add(segment);
        item.LengthList.Add(100);
        item.RealLengthList.Add(100);
        return item;
    }

    private static GetPartPointsResult CreatePartPointsResult(int modelId, double[] min, double[] max)
    {
        return new GetPartPointsResult
        {
            Success = true,
            ViewId = 10,
            ModelId = modelId,
            Points =
            [
                new DrawingPartPointInfo { Point = [min[0], min[1], 0] },
                new DrawingPartPointInfo { Point = [max[0], min[1], 0] },
                new DrawingPartPointInfo { Point = [max[0], max[1], 0] },
                new DrawingPartPointInfo { Point = [min[0], max[1], 0] }
            ]
        };
    }

    private sealed class FakePartPointApi(Dictionary<int, GetPartPointsResult> results) : IDrawingPartPointApi
    {
        public GetPartPointsResult GetPartPointsInView(int viewId, int modelId)
        {
            return results.TryGetValue(modelId, out var result)
                ? result
                : new GetPartPointsResult
                {
                    Success = false,
                    ViewId = viewId,
                    ModelId = modelId,
                    Error = "missing"
                };
        }

        public List<GetPartPointsResult> GetAllPartPointsInView(int viewId) => [];
    }
}
