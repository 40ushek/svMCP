using System.Text;
using System.Diagnostics;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Diagnostics;

namespace TeklaMcpServer.Api.Drawing;

public sealed partial class TeklaDrawingDimensionsApi
{
    internal List<TeklaDimensionSetSnapshot> GetDimensionSnapshots(int? viewId, bool includeTextBounds = true)
        => DimensionStableReadHelper.ReadStable(
            () => ReadDimensionSnapshotsCore(viewId, includeTextBounds),
            BuildDimensionSnapshotFingerprint);

    private List<TeklaDimensionSetSnapshot> GetDimensionSnapshots(
        int? viewId,
        DimensionContextTrace trace)
        => DimensionStableReadHelper.ReadStable(
            () => ReadDimensionSnapshotsCore(viewId),
            BuildDimensionSnapshotFingerprint,
            readCompleted: (readIndex, elapsedMs) => trace.Event(
                "snapshot_read",
                $"readIndex={readIndex} elapsedMs={elapsedMs}"));

    private List<TeklaDimensionSetSnapshot> ReadDimensionSnapshotsCore(int? viewId, bool includeTextBounds = true)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var dimObjects = GetDimensionSetEnumerator(activeDrawing, viewId);

            var dimensions = new List<TeklaDimensionSetSnapshot>();
            var total = Stopwatch.StartNew();
            Array.Clear(SnapshotPhases, 0, SnapshotPhases.Length);
            while (dimObjects.MoveNext())
            {
                if (dimObjects.Current is not StraightDimensionSet dimSet)
                    continue;

                dimensions.Add(BuildDimensionSnapshot(dimSet, includeTextBounds));
            }

            PerfTrace.Write("api-dimensions", "snapshot_read_phases", total.ElapsedMilliseconds,
                $"viewId={viewId} count={dimensions.Count} ownerViewMs={SnapshotPhases[0]} segmentsEnumMs={SnapshotPhases[1]} segmentSnapshotsMs={SnapshotPhases[2]} (segmentBoundsMs={SnapshotPhases[4]} textBoundsMs={SnapshotPhases[5]}) sourceSummaryMs={SnapshotPhases[3]}");
            return dimensions;
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private DrawingObjectEnumerator GetDimensionSetEnumerator(
        Tekla.Structures.Drawing.Drawing activeDrawing,
        int? viewId)
    {
        if (viewId.HasValue)
        {
            var view = DrawingViewLookup.Enumerate(activeDrawing).FirstOrDefault(v => v.GetIdentifier().ID == viewId.Value)
                ?? throw new ViewNotFoundException(viewId.Value);
            return view.GetAllObjects(typeof(StraightDimensionSet));
        }

        return activeDrawing.GetSheet().GetAllObjects(typeof(StraightDimensionSet));
    }

    internal List<DimensionGroup> GetDimensionGroups(int? viewId)
        => DimensionGroupFactory.BuildGroups(GetDimensionSnapshots(viewId));

    internal DimensionReductionDebugResult GetDimensionGroupReductionDebug(int? viewId)
    {
        var debug = DimensionGroupFactory.BuildGroupsWithReductionDebug(GetDimensionSnapshots(viewId));
        AttachDimensionContexts(debug, viewId);
        return debug;
    }

    internal DimensionOrchestrationDebugResult GetDimensionOrchestrationDebug(int? viewId)
    {
        var debug = GetDimensionGroupReductionDebug(viewId);
        return new DimensionOrchestrationEngine().BuildDebug(debug, viewId);
    }

    internal DimensionActionPlanResult GetDimensionActionPlan(int? viewId)
    {
        var debug = GetDimensionGroupReductionDebug(viewId);
        return new DimensionOrchestrationEngine().BuildPlan(debug, viewId);
    }

    public GetDimensionsResult GetDimensions(int? viewId) => GetDimensions(viewId, includeTextBounds: true);

    /// <summary>Batch/repeat facts do not depend on legacy grouping or reduction decisions.</summary>
    internal GetDimensionsResult GetDimensionFacts(int? viewId)
    {
        var snapshots = GetDimensionSnapshots(viewId, includeTextBounds: false);
        var result = BuildGetDimensionsResult(snapshots.Count, DimensionGroupFactory.BuildFactGroups(snapshots));
        result.TextBoundsPolicy = "notRequested";
        return result;
    }

    /// <summary>Text bounds cost most of a read (about 78% on five dimensions); callers that
    /// only need points, sides and offsets (batch read-back, compact read) skip them.</summary>
    public GetDimensionsResult GetDimensions(int? viewId, bool includeTextBounds)
    {
        var snapshots = GetDimensionSnapshots(viewId, includeTextBounds);
        // A plain read reports every dimension: reduction hid a created overall behind a chain
        // with the same extent, so the batch read-back declared it merged.
        var groups = DimensionGroupFactory.BuildGroups(snapshots, reductionPolicy: new DimensionReductionPolicy
        {
            EnableEquivalentSimpleReduction = false,
            EnableCoverageReduction = false,
            EnableRepresentativeSelection = false
        });
        var result = BuildGetDimensionsResult(snapshots.Count, groups);
        result.TextBoundsPolicy = includeTextBounds ? "runtimeOnly; missing bounds are unavailable" : "notRequested";
        return result;
    }

    public GetDimensionContextsResult GetDimensionContexts(int viewId)
    {
        var total = Stopwatch.StartNew();
        using var trace = DimensionContextTrace.Start(viewId);
        try
        {
            List<TeklaDimensionSetSnapshot> snapshots;
            using (trace.Stage("snapshots", $"viewId={viewId}"))
                snapshots = GetDimensionSnapshots(viewId, trace);

            List<DimensionItem> items;
            using (trace.Stage("group_items", $"snapshotCount={snapshots.Count}"))
            {
                items = DimensionGroupFactory.BuildGroups(snapshots)
                .SelectMany(static group => group.DimensionList)
                .Distinct()
                .OrderBy(static item => item.DimensionId)
                .ToList();
            }

            trace.Event("input_summary", $"snapshotCount={snapshots.Count} itemCount={items.Count}");
            if (items.Count == 0)
                return new GetDimensionContextsResult { ViewId = viewId };

            Dictionary<int, DimensionSourceAssociationResult> liveAssociations;
            using (trace.Stage("live_associations", $"itemCount={items.Count}"))
            {
                var associationResolver = new DimensionSourceAssociationResolver(
                    _model,
                    new TeklaDrawingPartPointApi(_model),
                    trace);
                liveAssociations = ReadLiveDimensionAssociations(
                    viewId,
                    snapshots.ToDictionary(static snapshot => snapshot.Id),
                    associationResolver,
                    trace);
            }

            IReadOnlyList<DimensionContext> contexts;
            IReadOnlyList<string> warnings;
            using (trace.Stage("build_contexts", $"associationCount={liveAssociations.Count}"))
                contexts = BuildDimensionContexts(items, liveAssociations, out warnings);

            GetDimensionContextsResult result;
            using (trace.Stage("map_result", $"contextCount={contexts.Count}"))
                result = DimensionContextReadModelMapper.ToResult(viewId, contexts, warnings);

            using (trace.Stage("read_links", $"dimensionCount={result.Dimensions.Count}"))
            {
                result.DimensionLinks.AddRange(ReadDimensionLinks(
                    result.Dimensions.Select(static dimension => dimension.DimensionId).ToHashSet(),
                    result.Warnings));
            }

            trace.Event(
                "result_summary",
                $"dimensions={result.Dimensions.Count} links={result.DimensionLinks.Count} warnings={result.Warnings.Count}");
            return result;
        }
        catch (Exception ex)
        {
            trace.Event("error", $"type={ex.GetType().Name} message={ex.Message}");
            throw;
        }
        finally
        {
            PerfTrace.Write(
                "api-dimensions",
                "get_dimension_contexts_total",
                total.ElapsedMilliseconds,
                $"viewId={viewId}");
        }
    }

    private static List<DimensionLinkInfo> ReadDimensionLinks(
        IReadOnlyCollection<int> dimensionIds,
        ICollection<string> warnings)
    {
        var result = new List<DimensionLinkInfo>();
        if (dimensionIds.Count == 0)
            return result;

        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            return result;

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var links = activeDrawing.GetSheet().GetAllObjects(typeof(DimensionLink));
            var seen = new HashSet<(int Dimension1Id, int Dimension2Id)>();
            while (links.MoveNext())
            {
                if (links.Current is not DimensionLink link)
                    continue;

                var dimension1 = link.GetDimension1();
                var dimension2 = link.GetDimension2();
                var dimension1Id = dimension1?.GetIdentifier().ID ?? 0;
                var dimension2Id = dimension2?.GetIdentifier().ID ?? 0;
                if (dimension1Id <= 0 || dimension2Id <= 0)
                    continue;

                if (!dimensionIds.Contains(dimension1Id) && !dimensionIds.Contains(dimension2Id))
                    continue;

                if (seen.Add((dimension1Id, dimension2Id)))
                {
                    result.Add(new DimensionLinkInfo
                    {
                        Dimension1Id = dimension1Id,
                        Dimension2Id = dimension2Id
                    });
                }
            }

            return result;
        }
        catch (Exception ex)
        {
            warnings.Add($"dimension_links_unavailable:{ex.GetType().Name}:{ex.Message}");
            return result;
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private Dictionary<int, DimensionSourceAssociationResult> ReadLiveDimensionAssociations(
        int viewId,
        IReadOnlyDictionary<int, TeklaDimensionSetSnapshot> snapshotsById,
        DimensionSourceAssociationResolver resolver,
        DimensionContextTrace trace)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var result = new Dictionary<int, DimensionSourceAssociationResult>();
        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var dimObjects = GetDimensionSetEnumerator(activeDrawing, viewId);
            while (dimObjects.MoveNext())
            {
                if (dimObjects.Current is not StraightDimensionSet dimSet ||
                    !snapshotsById.TryGetValue(dimSet.GetIdentifier().ID, out var snapshot))
                {
                    continue;
                }

                // The live Tekla handle is valid only during this read. Store only
                // the resolved association result; never let the handle escape.
                using (trace.Stage("dimension_association", $"dimensionId={snapshot.Id}"))
                    result[snapshot.Id] = ResolveDimensionContextAssociation(resolver, dimSet, snapshot);

                var association = result[snapshot.Id];
                trace.Event(
                    "dimension_association_summary",
                    $"dimensionId={snapshot.Id} candidates={association.Candidates.Count} points={association.MeasuredPoints.Count} mappings={association.PointMappings.Count} warnings={association.Warnings.Count}");
            }

            return result;
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private static DimensionSourceAssociationResult ResolveDimensionContextAssociation(
        DimensionSourceAssociationResolver resolver,
        StraightDimensionSet dimensionSet,
        TeklaDimensionSetSnapshot snapshot)
        => ResolveDimensionContextAssociation(
            () => resolver.Resolve(dimensionSet, snapshot),
            () => resolver.Resolve(ProjectDimensionSnapshotToReadModel(snapshot)));

    internal static DimensionSourceAssociationResult ResolveDimensionContextAssociation(
        Func<DimensionSourceAssociationResult> resolveLive,
        Func<DimensionSourceAssociationResult> resolveSnapshot)
    {
        try
        {
            return resolveLive();
        }
        catch (Exception ex)
        {
            var fallback = resolveSnapshot();
            fallback.Warnings.Add(
                $"live_related_objects_unavailable:{ex.GetType().Name}:{ex.Message}");
            return fallback;
        }
    }

    private static GetDimensionsResult BuildGetDimensionsResult(
        int drawingDimensionCount,
        IReadOnlyList<DimensionGroup> groups)
    {
        var result = new GetDimensionsResult
        {
            Total = groups.Sum(static group => group.DimensionList.Count),
            DrawingDimensionCount = drawingDimensionCount,
            RawItemCount = groups.Sum(static group => group.RawItemCount),
            ReducedItemCount = groups.Sum(static group => group.ReducedItemCount),
            GroupCount = groups.Count
        };

        foreach (var group in groups)
        {
            var info = new DimensionGroupInfo
            {
                ViewId = group.ViewId,
                ViewType = group.ViewType,
                DimensionType = group.DimensionType,
                TeklaDimensionType = group.TeklaDimensionType,
                Direction = group.Direction.HasValue
                    ? new DrawingVectorInfo
                    {
                        X = group.Direction.Value.X,
                        Y = group.Direction.Value.Y
                    }
                    : null,
                TopDirection = group.TopDirection,
                ReferenceLine = CopyLine(group.ReferenceLine),
                LeadLineMain = CopyLine(group.LeadLineMain),
                LeadLineSecond = CopyLine(group.LeadLineSecond),
                MaximumDistance = System.Math.Round(group.MaximumDistance, 3),
                RawItemCount = group.RawItemCount,
                ReducedItemCount = group.ReducedItemCount
            };

            foreach (var item in group.DimensionList)
            {
                info.Items.Add(new DimensionItemInfo
                {
                    Id = item.DimensionId,
                    SegmentIds = item.SegmentIds.ToList(),
                    ViewId = item.ViewId,
                    DimensionType = item.DimensionType,
                    TeklaDimensionType = item.TeklaDimensionType,
                    ReferenceLine = CopyLine(item.ReferenceLine),
                    StartPoint = new DrawingPointInfo { X = item.StartX, Y = item.StartY, Order = item.StartPointOrder },
                    EndPoint = new DrawingPointInfo { X = item.EndX, Y = item.EndY, Order = item.EndPointOrder },
                    CenterPoint = new DrawingPointInfo { X = item.CenterX, Y = item.CenterY, Order = -1 },
                    PointList = item.PointList.Select(static point => new DrawingPointInfo
                    {
                        X = point.X,
                        Y = point.Y,
                        Order = point.Order
                    }).ToList(),
                    LengthList = item.LengthList.ToList(),
                    RealLengthList = item.RealLengthList.ToList(),
                    Distance = System.Math.Round(item.Distance, 3)
                });
            }

            result.Groups.Add(info);
        }

        return result;
    }

    internal static DrawingDimensionInfo ProjectDimensionSnapshotToReadModel(TeklaDimensionSetSnapshot snapshot)
    {
        var info = new DrawingDimensionInfo
        {
            Id = snapshot.Id,
            Type = snapshot.Type,
            DimensionType = snapshot.TeklaDimensionType,
            ViewId = snapshot.ViewId,
            ViewType = snapshot.ViewType,
            ViewScale = snapshot.ViewScale,
            Orientation = snapshot.Orientation,
            Distance = snapshot.Distance,
            DirectionX = snapshot.DirectionX,
            DirectionY = snapshot.DirectionY,
            TopDirection = snapshot.TopDirection,
            Bounds = snapshot.Bounds == null ? null : CreateBoundsInfo(
                snapshot.Bounds.MinX,
                snapshot.Bounds.MinY,
                snapshot.Bounds.MaxX,
                snapshot.Bounds.MaxY),
            ReferenceLine = CopyLine(snapshot.ReferenceLine),
            SourceKind = snapshot.SourceKind,
            GeometryKind = snapshot.GeometryKind,
            ClassifiedDimensionType = snapshot.ClassifiedDimensionType
        };

        info.MeasuredPoints.AddRange(snapshot.MeasuredPoints.Select(static point => new DrawingPointInfo
        {
            X = point.X,
            Y = point.Y,
            Order = point.Order
        }));

        info.Segments.AddRange(snapshot.Segments.Select(ProjectDimensionSegmentSnapshotToReadModel));
        info.SourceReferences.AddRange(snapshot.SourceReferences.Select(static source => new DimensionSourceReference
        {
            SourceKind = source.SourceKind,
            DrawingObjectId = source.DrawingObjectId,
            ModelId = source.ModelId
        }));
        return info;
    }

    internal static string BuildDimensionSnapshotFingerprint(IReadOnlyList<TeklaDimensionSetSnapshot> snapshots)
    {
        var builder = new StringBuilder();
        foreach (var snapshot in snapshots.OrderBy(static item => item.Id))
        {
            builder.Append(snapshot.Id).Append('|');
            builder.Append(snapshot.Segments.Count).Append('|');
            foreach (var segment in snapshot.Segments.OrderBy(static segment => segment.Id))
                builder.Append(segment.Id).Append(',');

            builder.Append('|');
            builder.Append(System.Math.Round(snapshot.Distance, 3)).Append('|');

            if (snapshot.ReferenceLine != null)
            {
                builder.Append(System.Math.Round(snapshot.ReferenceLine.StartX, 3)).Append(',');
                builder.Append(System.Math.Round(snapshot.ReferenceLine.StartY, 3)).Append(',');
                builder.Append(System.Math.Round(snapshot.ReferenceLine.EndX, 3)).Append(',');
                builder.Append(System.Math.Round(snapshot.ReferenceLine.EndY, 3));
            }

            builder.Append(';');
        }

        return builder.ToString();
    }

    [ThreadStatic] private static long[]? _snapshotPhaseMs;

    private static long[] SnapshotPhases => _snapshotPhaseMs ??= new long[6];

    private TeklaDimensionSetSnapshot BuildDimensionSnapshot(StraightDimensionSet dimSet, bool includeTextBounds = true)
    {
        var phase = Stopwatch.StartNew();
        var (ownerViewId, ownerViewType, ownerViewScale) = GetOwnerViewInfo(dimSet);
        SnapshotPhases[0] += phase.ElapsedMilliseconds; phase.Restart();
        var segments = EnumerateSegments(dimSet);
        SnapshotPhases[1] += phase.ElapsedMilliseconds; phase.Restart();
        var lineContext = TryCreateDimensionLineContext(segments, dimSet.Distance);
        var snapshot = new TeklaDimensionSetSnapshot
        {
            Id = dimSet.GetIdentifier().ID,
            Type = dimSet.GetType().Name,
            TeklaDimensionType = TryGetDimensionType(dimSet),
            ViewId = ownerViewId,
            ViewType = ownerViewType,
            ViewScale = ownerViewScale,
            Distance = dimSet.Distance,
            Bounds = TryGetBounds(dimSet)
        };

        foreach (var segment in segments)
            snapshot.Segments.Add(BuildDimensionSegmentSnapshot(segment, dimSet, dimSet.Distance, lineContext, includeTextBounds));
        SnapshotPhases[2] += phase.ElapsedMilliseconds; phase.Restart();

        snapshot.Bounds ??= CombineBounds(snapshot.Segments.Select(static s => s.Bounds));
        if (lineContext.HasValue)
        {
            snapshot.DirectionX = lineContext.Value.Direction.X;
            snapshot.DirectionY = lineContext.Value.Direction.Y;
            snapshot.TopDirection = lineContext.Value.TopDirection;
            snapshot.ReferenceLine = lineContext.Value.ReferenceLine;
        }
        else
        {
            var representative = snapshot.Segments
                .Where(static s => s.DimensionLine != null)
                .OrderByDescending(static s => s.DimensionLine!.Length)
                .FirstOrDefault()
                ?? snapshot.Segments.OrderByDescending(static s => (s.EndX - s.StartX) * (s.EndX - s.StartX) + (s.EndY - s.StartY) * (s.EndY - s.StartY)).FirstOrDefault();
            if (representative != null)
            {
                snapshot.DirectionX = representative.DirectionX;
                snapshot.DirectionY = representative.DirectionY;
                snapshot.TopDirection = representative.TopDirection;
                snapshot.ReferenceLine = CopyLine(representative.DimensionLine);
            }
        }

        snapshot.MeasuredPoints.AddRange(BuildMeasuredPointListFromSnapshots(snapshot.Segments, snapshot.DirectionX, snapshot.DirectionY));

        snapshot.Orientation = DetermineDimensionOrientationFromSnapshots(
            snapshot.DirectionX,
            snapshot.DirectionY,
            snapshot.ReferenceLine,
            snapshot.Segments);
        snapshot.GeometryKind = ResolveDimensionGeometryKind(snapshot.Orientation);
        phase.Restart();
        var sourceSummary = ResolveDimensionSourceSummary(dimSet, segments);
        SnapshotPhases[3] += phase.ElapsedMilliseconds;
        snapshot.SourceKind = sourceSummary.SourceKind;
        snapshot.SourceReferences.AddRange(sourceSummary.SourceReferences.Select(static source => new DimensionSourceReference
        {
            SourceKind = source.SourceKind,
            DrawingObjectId = source.DrawingObjectId,
            ModelId = source.ModelId
        }));
        snapshot.ClassifiedDimensionType = DimensionGroupFactory.MapDomainDimensionType(snapshot.SourceKind, snapshot.GeometryKind);

        return snapshot;
    }

    private (DimensionSourceKind SourceKind, List<DimensionSourceReference> SourceReferences) ResolveDimensionSourceSummary(
        StraightDimensionSet dimSet,
        IReadOnlyList<StraightDimension> segments)
    {
        var hasPart = false;
        var hasGrid = false;
        var sourceReferences = new Dictionary<(DimensionSourceKind SourceKind, int? DrawingObjectId, int? ModelId), DimensionSourceReference>();

        CollectDimensionSourceSummary(dimSet.GetRelatedObjects(), ref hasPart, ref hasGrid, sourceReferences);

        foreach (var segment in segments)
            CollectDimensionSourceSummary(segment.GetRelatedObjects(), ref hasPart, ref hasGrid, sourceReferences);

        var sourceKind = (hasPart, hasGrid) switch
        {
            (true, false) => DimensionSourceKind.Part,
            (false, true) => DimensionSourceKind.Grid,
            _ => DimensionSourceKind.Unknown
        };

        return (
            sourceKind,
            sourceReferences.Values
                .OrderBy(static source => source.SourceKind)
                .ThenBy(static source => source.ModelId)
                .ThenBy(static source => source.DrawingObjectId)
                .ToList());
    }

    private void CollectDimensionSourceSummary(
        DrawingObjectEnumerator? relatedObjects,
        ref bool hasPart,
        ref bool hasGrid,
        IDictionary<(DimensionSourceKind SourceKind, int? DrawingObjectId, int? ModelId), DimensionSourceReference> sourceReferences)
    {
        if (relatedObjects == null)
            return;

        while (relatedObjects.MoveNext())
        {
            var relatedObject = relatedObjects.Current;
            var sourceKind = ResolveRelatedObjectSourceKind(relatedObject);
            if (sourceKind == DimensionSourceKind.Part)
                hasPart = true;
            else if (sourceKind == DimensionSourceKind.Grid)
                hasGrid = true;

            if (TryCreateSourceReference(relatedObject, sourceKind, out var sourceReference))
            {
                sourceReferences[(sourceReference.SourceKind, sourceReference.DrawingObjectId, sourceReference.ModelId)] = sourceReference;
            }
        }
    }

    private static bool TryCreateSourceReference(
        object? relatedObject,
        DimensionSourceKind sourceKind,
        out DimensionSourceReference sourceReference)
    {
        int? drawingObjectId = null;
        int? modelId = null;

        if (DimensionRelatedObjectHelper.TryGetRelatedObjectId(relatedObject, out var sourceObjectId))
            drawingObjectId = sourceObjectId;

        if (relatedObject is Tekla.Structures.Drawing.ModelObject drawingModelObject)
        {
            var candidateModelId = drawingModelObject.ModelIdentifier.ID;
            if (candidateModelId > 0)
                modelId = candidateModelId;
        }

        if (!drawingObjectId.HasValue && !modelId.HasValue)
        {
            sourceReference = new DimensionSourceReference();
            return false;
        }

        sourceReference = new DimensionSourceReference
        {
            SourceKind = sourceKind,
            DrawingObjectId = drawingObjectId,
            ModelId = modelId
        };
        return true;
    }

    private DimensionSourceKind ResolveRelatedObjectSourceKind(object? relatedObject)
    {
        if (relatedObject == null)
            return DimensionSourceKind.Unknown;

        if (relatedObject is GridLine)
            return DimensionSourceKind.Grid;

        if (relatedObject is Tekla.Structures.Drawing.Part)
            return DimensionSourceKind.Part;

        if (relatedObject is Tekla.Structures.Drawing.ModelObject drawingModelObject)
        {
            var modelObject = TrySelectRelatedModelObject(drawingModelObject);
            if (modelObject is Tekla.Structures.Model.Part)
                return DimensionSourceKind.Part;

            if (modelObject != null && modelObject.GetType().Name.IndexOf("Grid", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return DimensionSourceKind.Grid;
        }

        var typeName = relatedObject.GetType().Name;
        if (typeName.IndexOf("Grid", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return DimensionSourceKind.Grid;
        if (typeName.IndexOf("Part", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return DimensionSourceKind.Part;

        return DimensionSourceKind.Unknown;
    }

    private Tekla.Structures.Model.ModelObject? TrySelectRelatedModelObject(Tekla.Structures.Drawing.ModelObject drawingModelObject)
    {
        try
        {
            return _model.SelectModelObject(drawingModelObject.ModelIdentifier);
        }
        catch
        {
            return null;
        }
    }

    internal static DimensionGeometryKind ResolveDimensionGeometryKind(string orientation)
    {
        return orientation switch
        {
            "horizontal" => DimensionGeometryKind.Horizontal,
            "vertical" => DimensionGeometryKind.Vertical,
            "angled" => DimensionGeometryKind.Free,
            _ => DimensionGeometryKind.Unknown
        };
    }

    private static DimensionSegmentInfo ProjectDimensionSegmentSnapshotToReadModel(TeklaDimensionSegmentSnapshot snapshot)
    {
        return new DimensionSegmentInfo
        {
            Id = snapshot.Id,
            StartX = snapshot.StartX,
            StartY = snapshot.StartY,
            EndX = snapshot.EndX,
            EndY = snapshot.EndY,
            Distance = snapshot.Distance,
            DirectionX = snapshot.DirectionX,
            DirectionY = snapshot.DirectionY,
            TopDirection = snapshot.TopDirection,
            Bounds = snapshot.Bounds == null ? null : CreateBoundsInfo(
                snapshot.Bounds.MinX,
                snapshot.Bounds.MinY,
                snapshot.Bounds.MaxX,
                snapshot.Bounds.MaxY),
            TextBounds = snapshot.TextBounds == null ? null : CreateBoundsInfo(
                snapshot.TextBounds.MinX,
                snapshot.TextBounds.MinY,
                snapshot.TextBounds.MaxX,
                snapshot.TextBounds.MaxY),
            DimensionLine = CopyLine(snapshot.DimensionLine),
            LeadLineMain = CopyLine(snapshot.LeadLineMain),
            LeadLineSecond = CopyLine(snapshot.LeadLineSecond)
        };
    }

    private static TeklaDimensionSegmentSnapshot BuildDimensionSegmentSnapshot(
        StraightDimension segment,
        StraightDimensionSet dimSet,
        double distance,
        DimensionLineContext? lineContext = null, bool includeTextBounds = true)
    {
        var start = segment.StartPoint;
        var end = segment.EndPoint;
        var segmentDirection = default((double X, double Y));
        var upDirection = lineContext?.UpDirection ?? default;
        var hasUpDirection = lineContext.HasValue || TryGetUpDirection(segment, out upDirection);

        DrawingLineInfo? dimensionLine = null;
        DrawingLineInfo? leadLineMain = null;
        DrawingLineInfo? leadLineSecond = null;
        var topDirection = 0;
        if (hasUpDirection)
        {
            segmentDirection = lineContext?.Direction ?? CanonicalizeDirection(-upDirection.Y, upDirection.X);
            var referenceStart = lineContext?.ReferenceLine != null
                ? ProjectPointToReferenceLine(
                    start.X,
                    start.Y,
                    lineContext.Value.ReferenceLine.StartX,
                    lineContext.Value.ReferenceLine.StartY,
                    segmentDirection.X,
                    segmentDirection.Y)
                : CreateReferencePoint(start.X, start.Y, upDirection, distance);
            var referenceEnd = ProjectPointToReferenceLine(
                end.X,
                end.Y,
                referenceStart.X,
                referenceStart.Y,
                segmentDirection.X,
                segmentDirection.Y);

            dimensionLine = CreateLineInfo(referenceStart.X, referenceStart.Y, referenceEnd.X, referenceEnd.Y);
            leadLineMain = CreateLineInfo(start.X, start.Y, referenceStart.X, referenceStart.Y);
            leadLineSecond = CreateLineInfo(end.X, end.Y, referenceEnd.X, referenceEnd.Y);
            topDirection = lineContext?.TopDirection ?? GetTopDirection(upDirection.X, upDirection.Y);
        }
        else
        {
            TryNormalizeDirection(end.X - start.X, end.Y - start.Y, out segmentDirection);
        }

        var boundsTimer = Stopwatch.StartNew();
        var segmentBounds = TryGetBounds(segment);
        SnapshotPhases[4] += boundsTimer.ElapsedMilliseconds; boundsTimer.Restart();
        var segmentTextBounds = includeTextBounds ? TryGetTextBounds(segment, dimSet, dimensionLine) : null;
        SnapshotPhases[5] += boundsTimer.ElapsedMilliseconds;
        return new TeklaDimensionSegmentSnapshot
        {
            Id = segment.GetIdentifier().ID,
            StartX = System.Math.Round(start.X, 3),
            StartY = System.Math.Round(start.Y, 3),
            EndX = System.Math.Round(end.X, 3),
            EndY = System.Math.Round(end.Y, 3),
            Distance = System.Math.Round(distance, 3),
            DirectionX = segmentDirection.X,
            DirectionY = segmentDirection.Y,
            TopDirection = topDirection,
            Bounds = segmentBounds
                ?? (dimensionLine != null ? CreateBoundsFromLine(dimensionLine) : CreateBoundsFromSegmentPoints(start, end)),
            TextBounds = segmentTextBounds,
            DimensionLine = dimensionLine,
            LeadLineMain = leadLineMain,
            LeadLineSecond = leadLineSecond
        };
    }

    private static List<StraightDimension> EnumerateSegments(StraightDimensionSet dimSet)
    {
        var segments = new List<StraightDimension>();
        var segEnum = dimSet.GetObjects();
        while (segEnum.MoveNext())
        {
            if (segEnum.Current is StraightDimension segment)
                segments.Add(segment);
        }

        return segments;
    }

    internal static List<DimensionTextBoxCandidate> CollectFallbackTextPolygons(StraightDimensionSet dimSet)
    {
        var results = new List<DimensionTextBoxCandidate>();
        var segments = EnumerateSegments(dimSet);
        var lineContext = TryCreateDimensionLineContext(segments, dimSet.Distance);

        foreach (var segment in segments)
        {
            var snapshot = BuildDimensionSegmentSnapshot(segment, dimSet, dimSet.Distance, lineContext);
            var polygon = TryCreateTextPolygon(segment, dimSet, snapshot.DimensionLine);
            if (polygon == null || polygon.Count < 4)
                continue;

            var text = string.Empty;
            try
            {
                if (segment.GetView() is View view)
                    text = TryGetMeasuredValueText(segment, dimSet, view) ?? string.Empty;
            }
            catch
            {
                text = string.Empty;
            }

            results.Add(new DimensionTextBoxCandidate
            {
                Owner = "dimensionSet.analyticalFallback",
                Type = "analyticalFallback",
                Text = text,
                Polygon = polygon
            });
        }

        return results;
    }

    private static DimensionLineContext? TryCreateDimensionLineContext(
        IReadOnlyList<StraightDimension> segments,
        double distance)
    {
        if (segments.Count == 0)
            return null;

        if (!TryGetUpDirection(segments[0], out var upDirection))
            return null;

        var points = new List<(double X, double Y)>(segments.Count * 2);
        foreach (var segment in segments)
        {
            points.Add((segment.StartPoint.X, segment.StartPoint.Y));
            points.Add((segment.EndPoint.X, segment.EndPoint.Y));
        }

        var referenceLine = TryCreateCommonReferenceLine(points, upDirection, distance, out var direction);
        if (referenceLine == null)
            return null;

        return new DimensionLineContext(
            upDirection,
            direction,
            GetTopDirection(upDirection.X, upDirection.Y),
            referenceLine);
    }

    private void AttachDimensionContexts(DimensionReductionDebugResult debug, int? requestedViewId)
    {
        var items = debug.Groups
            .SelectMany(static group => group.Items)
            .Select(static item => item.Item)
            .Distinct()
            .ToList();
        if (items.Count == 0)
        {
            debug.DecisionContext = new DimensionDecisionContext();
            return;
        }

        var decisionContext = BuildDecisionContext(items, requestedViewId, out var contexts);
        debug.DecisionContext = decisionContext;

        foreach (var group in debug.Groups)
        {
            foreach (var item in group.Items)
            {
                if (contexts.TryGetValue(item.Item, out var context))
                    item.Context = context;
            }
        }

        AttachLayoutPolicyDecisions(debug, contexts);
    }

    private DimensionDecisionContext BuildDecisionContext(
        IReadOnlyList<DimensionItem> items,
        int? requestedViewId)
    {
        return BuildDecisionContext(items, requestedViewId, out _);
    }

    private DimensionDecisionContext BuildDecisionContext(
        IReadOnlyList<DimensionItem> items,
        int? requestedViewId,
        out IReadOnlyDictionary<DimensionItem, DimensionContext> contexts)
    {
        if (items.Count == 0)
        {
            contexts = new Dictionary<DimensionItem, DimensionContext>();
            return new DimensionDecisionContext();
        }

        var associationResolver = new DimensionSourceAssociationResolver(_model, new TeklaDrawingPartPointApi(_model));
        var builder = new DimensionContextBuilder(associationResolver);
        contexts = builder.Build(items)
            .Contexts
            .Where(static context => context.Item != null)
            .ToDictionary(static context => context.Item);

        var decisionContext = new DimensionDecisionContext();
        decisionContext.Dimensions.AddRange(
            contexts.Values
                .OrderBy(static context => context.ViewId)
                .ThenBy(static context => context.DimensionId));
        decisionContext.View = BuildDrawingViewContext(items, requestedViewId, decisionContext.Warnings);
        return decisionContext;
    }

    private IReadOnlyList<DimensionContext> BuildDimensionContexts(
        IReadOnlyList<DimensionItem> items,
        out IReadOnlyList<string> warnings)
        => BuildDimensionContexts(items, null, out warnings);

    private IReadOnlyList<DimensionContext> BuildDimensionContexts(
        IReadOnlyList<DimensionItem> items,
        IReadOnlyDictionary<int, DimensionSourceAssociationResult>? associationsByDimensionId,
        out IReadOnlyList<string> warnings)
    {
        if (items.Count == 0)
        {
            warnings = [];
            return [];
        }

        var associationResolver = new DimensionSourceAssociationResolver(_model, new TeklaDrawingPartPointApi(_model));
        var builder = new DimensionContextBuilder(associationResolver);
        var result = builder.Build(items, associationsByDimensionId);
        warnings = result.Warnings;
        return result.Contexts
            .OrderBy(static context => context.ViewId)
            .ThenBy(static context => context.DimensionId)
            .ToList();
    }

    private DrawingViewContext BuildDrawingViewContext(
        IReadOnlyList<DimensionItem> items,
        int? requestedViewId,
        List<string> warnings)
    {
        var effectiveViewId = requestedViewId;
        if (!effectiveViewId.HasValue)
        {
            var distinctViewIds = items
                .Where(static item => item.ViewId.HasValue)
                .Select(static item => item.ViewId!.Value)
                .Distinct()
                .OrderBy(static id => id)
                .ToList();

            if (distinctViewIds.Count == 1)
            {
                effectiveViewId = distinctViewIds[0];
            }
            else
            {
                warnings.Add("single_view_required");
                return new DrawingViewContext();
            }
        }

        var viewScales = items
            .Where(item => item.ViewId == effectiveViewId)
            .Select(static item => item.ViewScale)
            .Distinct()
            .ToList();
        var viewScale = viewScales.Count > 0 ? viewScales[0] : 0.0;
        if (viewScales.Count > 1)
            warnings.Add("view_scale_inconsistent");

        var viewType = ResolveContextViewType(
            items.Where(item => item.ViewId == effectiveViewId).Select(static item => item.ViewType),
            warnings);

        var builder = new DrawingViewContextBuilder(
            new TeklaDrawingPartGeometryApi(_model),
            new TeklaDrawingBoltGeometryApi(_model),
            new TeklaDrawingGridApi());
        return builder.Build(effectiveViewId.Value, viewScale, viewType);
    }

    /// <summary>
    /// View type for a whole context, taken from the items rather than re-read from Tekla — it
    /// already travels with each of them.
    ///
    /// When the items disagree the answer is EMPTY, not the first value. Picking one would let a
    /// stale item decide the type of the entire context, and consumers branch on this: the rules
    /// for a section differ from those for a front view. An empty value is honestly unknown, a
    /// wrong one is acted upon. Either way a warning says which case occurred.
    /// </summary>
    internal static string ResolveContextViewType(IEnumerable<string> itemViewTypes, ICollection<string> warnings)
    {
        var distinct = itemViewTypes
            .Where(static type => !string.IsNullOrWhiteSpace(type))
            .Distinct()
            .ToList();

        if (distinct.Count == 1)
            return distinct[0];

        warnings.Add(distinct.Count == 0 ? "view_type_unavailable" : "view_type_inconsistent");
        return string.Empty;
    }

    private static void AttachLayoutPolicyDecisions(
        DimensionReductionDebugResult debug,
        IReadOnlyDictionary<DimensionItem, DimensionContext> contexts)
    {
        var reducedItems = debug.Groups
            .SelectMany(static group => group.ReducedGroup.DimensionList)
            .Distinct()
            .Where(contexts.ContainsKey)
            .ToList();
        if (reducedItems.Count <= 1)
            return;

        var decisions = DimensionLayoutPolicyEvaluator.Evaluate(debug.DecisionContext, reducedItems);
        var itemsByDimensionId = reducedItems.ToDictionary(static item => item.DimensionId);
        foreach (var group in debug.Groups)
        {
            DimensionLayoutPolicyEvaluator.AttachCombineCandidates(itemsByDimensionId, decisions, group.CombineCandidates);
        }

        DimensionLayoutPolicyEvaluator.AttachRecommendedActions(decisions);

        foreach (var group in debug.Groups)
        {
            foreach (var item in group.Items)
            {
                if (decisions.TryGetValue(item.Item, out var decision))
                    item.LayoutPolicy = decision;
            }
        }
    }
}
