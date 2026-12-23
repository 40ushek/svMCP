using System.Collections.Generic;
using System.Linq;
namespace TeklaMcpServer.Api.Drawing;

internal sealed class DimensionContextBuilder
{
    private const double InternalBandTolerance = 1.0;

    private readonly DimensionSourceAssociationResolver _associationResolver;
    private readonly DimensionGeometryContextBuilder _geometryContextBuilder = new();

    public DimensionContextBuilder(DimensionSourceAssociationResolver associationResolver)
    {
        _associationResolver = associationResolver;
    }

    public DimensionContextBuildResult Build(IEnumerable<DimensionItem> items)
        => Build(items, null);

    public DimensionContextBuildResult Build(
        IEnumerable<DimensionItem> items,
        IReadOnlyDictionary<int, DimensionSourceAssociationResult>? associationsByDimensionId)
    {
        var result = new DimensionContextBuildResult();
        foreach (var item in items.Where(static item => item != null).Distinct())
        {
            if (associationsByDimensionId == null)
            {
                result.Contexts.Add(Build(item));
                continue;
            }

            if (associationsByDimensionId.TryGetValue(item.DimensionId, out var association))
            {
                result.Contexts.Add(Build(item, association));
            }
            else
            {
                var fallback = _associationResolver.Resolve(item);
                fallback.Warnings.Add("live_association_missing");
                result.Contexts.Add(Build(item, fallback));
                result.Warnings.Add("live_association_missing");
            }
        }

        return result;
    }

    public DimensionContext Build(DimensionItem item)
    {
        var association = _associationResolver.Resolve(item);
        return Build(item, association);
    }

    private DimensionContext Build(DimensionItem item, DimensionSourceAssociationResult association)
    {
        var context = new DimensionContext
        {
            DimensionId = item.DimensionId,
            Item = item,
            ViewId = item.ViewId,
            ViewType = item.ViewType,
            ViewScale = item.ViewScale,
            SourceKind = item.SourceKind,
            Source = BuildSourceSummary(item, association),
            Geometry = BuildGeometry(item, association),
            AnnotationGeometry = _geometryContextBuilder.Build(item),
            Association = BuildAssociation(association)
        };

        context.Role = ClassifyRole(context);
        return context;
    }

    private static DimensionContextSourceSummary BuildSourceSummary(DimensionItem item, DimensionSourceAssociationResult association)
    {
        var source = new DimensionContextSourceSummary
        {
            SourceKind = item.SourceKind
        };

        foreach (var drawingObjectId in item.SourceReferences
                     .Where(static source => source.DrawingObjectId.HasValue)
                     .Select(static source => source.DrawingObjectId!.Value)
                     .Distinct()
                     .OrderBy(static id => id))
        {
            source.SnapshotSourceDrawingObjectIds.Add(drawingObjectId);
        }

        foreach (var modelId in item.SourceReferences
                     .Where(static source => source.ModelId.HasValue)
                     .Select(static source => source.ModelId!.Value)
                     .Distinct()
                     .OrderBy(static id => id))
        {
            source.SnapshotSourceModelIds.Add(modelId);
        }

        foreach (var drawingObjectId in association.Candidates
                     .Where(static candidate => candidate.DrawingObjectId.HasValue)
                     .Select(static candidate => candidate.DrawingObjectId!.Value)
                     .Distinct()
                     .OrderBy(static id => id))
        {
            source.SourceDrawingObjectIds.Add(drawingObjectId);
        }

        foreach (var modelId in association.Candidates
                     .Where(static candidate => candidate.ModelId.HasValue)
                     .Select(static candidate => candidate.ModelId!.Value)
                     .Distinct()
                     .OrderBy(static id => id))
        {
            source.SourceModelIds.Add(modelId);
        }

        return source;
    }

    private DimensionContextGeometry BuildGeometry(DimensionItem item, DimensionSourceAssociationResult association)
    {
        var geometry = new DimensionContextGeometry
        {
            ReferenceLine = TeklaDrawingDimensionsApi.CopyLine(item.ReferenceLine),
            LeadLineMain = TeklaDrawingDimensionsApi.CopyLine(item.LeadLineMain),
            LeadLineSecond = TeklaDrawingDimensionsApi.CopyLine(item.LeadLineSecond),
            Distance = item.Distance
        };

        geometry.PointList.AddRange(item.PointList.Select(static point => new DrawingPointInfo
        {
            X = point.X,
            Y = point.Y,
            Order = point.Order
        }));
        geometry.LengthList.AddRange(item.LengthList);
        geometry.RealLengthList.AddRange(item.RealLengthList);
        geometry.LocalBounds = TryResolveLocalBounds(item.SourceKind, association, geometry.Warnings);
        return geometry;
    }

    private static DimensionContextSourceAssociation BuildAssociation(DimensionSourceAssociationResult association)
    {
        var result = new DimensionContextSourceAssociation
        {
            AssociationSource = association.AssociationSource
        };
        result.MeasuredPoints.AddRange(association.MeasuredPoints.Select(static point => new DrawingPointInfo
        {
            X = point.X,
            Y = point.Y,
            Order = point.Order
        }));
        result.RelatedSources.AddRange(association.Candidates.Select(static candidate => new DimensionContextRelatedSource
        {
            Owner = candidate.Owner,
            DrawingObjectId = candidate.DrawingObjectId,
            ModelId = candidate.ModelId,
            Type = candidate.Type,
            SourceKind = candidate.SourceKind,
            HasGeometry = candidate.HasGeometry,
            GeometryBounds = candidate.GeometryBounds == null
                ? null
                : TeklaDrawingDimensionsApi.CreateBoundsInfo(
                    candidate.GeometryBounds.MinX,
                    candidate.GeometryBounds.MinY,
                    candidate.GeometryBounds.MaxX,
                    candidate.GeometryBounds.MaxY)
        }));
        result.PointAssociations.AddRange(association.PointMappings.Select(static mapping => new DimensionContextPointAssociation
        {
            Point = new DrawingPointInfo
            {
                X = mapping.Point.X,
                Y = mapping.Point.Y,
                Order = mapping.Point.Order
            },
            Status = mapping.Status,
            MatchedOwner = mapping.MatchedCandidate?.Owner ?? string.Empty,
            MatchedDrawingObjectId = mapping.MatchedCandidate?.DrawingObjectId,
            MatchedModelId = mapping.MatchedCandidate?.ModelId,
            MatchedType = mapping.MatchedCandidate?.Type ?? string.Empty,
            MatchedSourceKind = mapping.MatchedCandidate?.SourceKind ?? string.Empty,
            DistanceToGeometry = mapping.DistanceToGeometry,
            NearestGeometryPoint = mapping.NearestGeometryPoint == null
                ? null
                : new DrawingPointInfo
                {
                    X = mapping.NearestGeometryPoint.X,
                    Y = mapping.NearestGeometryPoint.Y,
                    Order = mapping.NearestGeometryPoint.Order
                },
            CandidateCount = mapping.CandidateCount,
            Warning = mapping.Warning
        }));

        foreach (var warning in association.Warnings.Distinct())
            result.Warnings.Add(warning);

        foreach (var warning in association.Candidates
                     .SelectMany(static candidate => candidate.GeometryWarnings)
                     .Where(static warning => !string.IsNullOrWhiteSpace(warning))
                     .Distinct())
        {
            result.Warnings.Add(warning);
        }

        return result;
    }

    private static DrawingBoundsInfo? TryResolveLocalBounds(
        DimensionSourceKind sourceKind,
        DimensionSourceAssociationResult association,
        List<string> warnings)
    {
        var candidateGroups = association.Candidates
            .Where(static candidate => candidate.HasGeometry && candidate.GeometryBounds != null)
            .GroupBy(static candidate => new
            {
                candidate.Owner,
                candidate.DrawingObjectId,
                candidate.ModelId,
                candidate.Type,
                candidate.SourceKind
            })
            .Select(static group => group.First().GeometryBounds!)
            .ToList();

        if (candidateGroups.Count == 0)
        {
            // Grid dimensions have no part geometry to resolve, so its absence is not a problem.
            if (warnings.Count == 0 && sourceKind != DimensionSourceKind.Grid)
                warnings.Add("source_geometry_unavailable");
            return null;
        }

        if (association.Candidates.Any(static candidate => !candidate.HasGeometry))
            warnings.Add("source_geometry_partial");

        return TeklaDrawingDimensionsApi.CombineBounds(candidateGroups);
    }

    private static DimensionContextRole ClassifyRole(DimensionContext context)
    {
        if (context.Item.DomainDimensionType == DimensionType.Free ||
            context.Item.GeometryKind == DimensionGeometryKind.Free)
        {
            return DimensionContextRole.Control;
        }

        if (context.SourceKind == DimensionSourceKind.Grid)
            return DimensionContextRole.Grid;

        if (context.SourceKind == DimensionSourceKind.Part && !context.HasSourceGeometry)
            return DimensionContextRole.NoSourceGeometry;

        if (context.SourceKind != DimensionSourceKind.Part ||
            context.ReferenceLine == null ||
            context.LocalBounds == null ||
            !context.Item.Direction.HasValue ||
            context.Item.TopDirection == 0)
        {
            return DimensionContextRole.Unknown;
        }

        var direction = context.Item.Direction.Value;
        var sideNormalX = -direction.Y * context.Item.TopDirection;
        var sideNormalY = direction.X * context.Item.TopDirection;
        var referenceOffset = DimensionProjectionHelper.Project(context.ReferenceLine.StartX, context.ReferenceLine.StartY, sideNormalX, sideNormalY);
        var boundsExtents = ProjectBounds(context.LocalBounds, sideNormalX, sideNormalY);

        if (referenceOffset < boundsExtents.Min - InternalBandTolerance ||
            referenceOffset > boundsExtents.Max + InternalBandTolerance)
        {
            return DimensionContextRole.External;
        }

        return DimensionContextRole.Internal;
    }

    private static (double Min, double Max) ProjectBounds(DrawingBoundsInfo bounds, double axisX, double axisY)
    {
        var values = new[]
        {
            DimensionProjectionHelper.Project(bounds.MinX, bounds.MinY, axisX, axisY),
            DimensionProjectionHelper.Project(bounds.MinX, bounds.MaxY, axisX, axisY),
            DimensionProjectionHelper.Project(bounds.MaxX, bounds.MinY, axisX, axisY),
            DimensionProjectionHelper.Project(bounds.MaxX, bounds.MaxY, axisX, axisY)
        };

        return (values.Min(), values.Max());
    }
}
