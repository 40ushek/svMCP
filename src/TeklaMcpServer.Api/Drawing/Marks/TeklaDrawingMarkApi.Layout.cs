using System.Diagnostics;
using System.Globalization;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Algorithms.Marks;
using TeklaMcpServer.Api.Diagnostics;

namespace TeklaMcpServer.Api.Drawing;

public sealed partial class TeklaDrawingMarkApi
{
    public ResolveMarksResult ResolveMarkOverlaps(double margin)
    {
        var total = Stopwatch.StartNew();
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var movedIds = new List<int>();
            var totalIterations = 0;
            var totalRemainingOverlaps = 0;

            foreach (var view in DrawingViewLookup.Enumerate(activeDrawing))
            {
                var viewTotal = Stopwatch.StartNew();
                var collect = Stopwatch.StartNew();
                var viewContext = DrawingViewContextBuilder.BuildWithDimensionTextBoxes(_model, view);
                var marksViewContext = new MarksViewContextBuilder().Build(view, _model);
                var markEntries = TeklaDrawingMarkLayoutAdapter.CollectEntries(view, marksViewContext, viewContext);
                collect.Stop();

                if (markEntries.Count == 0)
                {
                    PerfTrace.Write("api-mark", "resolve_mark_overlaps_view", viewTotal.ElapsedMilliseconds, $"viewId={view.GetIdentifier().ID} scale={marksViewContext.ViewScale} marks=0 collectMs={collect.ElapsedMilliseconds}");
                    continue;
                }

                var placements = markEntries.Select(static e => e.CreatePlacement(e.CenterX, e.CenterY)).ToList();

                var fixedBlockers = MarkLayoutFixedBlockerBuilder.BuildDimensionTextBoxPolygons(viewContext);
                WriteBlockerTrace("resolve_mark_overlaps", view.GetIdentifier().ID, viewContext, fixedBlockers.Count, markEntries.Count);

                var resolver = new MarkOverlapResolver();
                var resolve = Stopwatch.StartNew();
                var resolved = resolver.ResolvePlacedMarks(
                    placements,
                    new MarkLayoutOptions
                    {
                        // Input and limits are paper mm; layout works in view units (paper mm * scale).
                        Gap = margin * marksViewContext.ViewScale,
                        MaxResolverIterations = 24,
                        MaxDistanceFromAnchor = 40.0 * marksViewContext.ViewScale,
                        FixedTextBoxPolygons = fixedBlockers
                    },
                    out var iterations);
                resolve.Stop();
                var resolvedById = resolved.ToDictionary(x => x.Id);

                var apply = Stopwatch.StartNew();
                movedIds.AddRange(TeklaDrawingMarkLayoutAdapter.ApplyPlacements(markEntries, resolvedById, _model));
                apply.Stop();
                totalIterations += iterations;

                var finalViewOverlaps = GetMarks(view.GetIdentifier().ID).Overlaps.Count;
                totalRemainingOverlaps += finalViewOverlaps;
                PerfTrace.Write("api-mark", "resolve_mark_overlaps_view", viewTotal.ElapsedMilliseconds, $"viewId={view.GetIdentifier().ID} scale={marksViewContext.ViewScale} marks={markEntries.Count} collectMs={collect.ElapsedMilliseconds} resolveMs={resolve.ElapsedMilliseconds} applyMs={apply.ElapsedMilliseconds} iterations={iterations} finalOverlaps={finalViewOverlaps}");
            }

            movedIds = movedIds.Distinct().ToList();

            if (movedIds.Count > 0)
                activeDrawing.CommitChanges();

            return new ResolveMarksResult
            {
                MarksMovedCount = movedIds.Count,
                MovedIds = movedIds,
                Iterations = totalIterations,
                RemainingOverlaps = totalRemainingOverlaps
            };
        }
        finally
        {
            PerfTrace.Write("api-mark", "resolve_mark_overlaps_total", total.ElapsedMilliseconds, $"margin={margin.ToString(CultureInfo.InvariantCulture)}");
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    public ResolveMarksResult ArrangeMarks(double gap)
    {
        var total = Stopwatch.StartNew();
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var engine = new MarkLayoutEngine();
            var movedIds = new List<int>();
            var totalIterations = 0;
            var totalRemainingOverlaps = 0;

            foreach (var view in DrawingViewLookup.Enumerate(activeDrawing))
            {
                var viewTotal = Stopwatch.StartNew();
                var collect = Stopwatch.StartNew();
                var viewContext = DrawingViewContextBuilder.BuildWithDimensionTextBoxes(_model, view);
                var marksViewContext = new MarksViewContextBuilder().Build(view, _model);
                var markEntries = TeklaDrawingMarkLayoutAdapter.CollectEntries(view, marksViewContext, viewContext);
                var partPolygonsByModelId = MarkSourceResolver.BuildPartPolygons(viewContext.Parts);
                collect.Stop();
                if (markEntries.Count == 0)
                {
                    PerfTrace.Write("api-mark", "arrange_marks_view", viewTotal.ElapsedMilliseconds, $"viewId={view.GetIdentifier().ID} scale={viewContext.ViewScale} marks=0 collectMs={collect.ElapsedMilliseconds}");
                    continue;
                }

                var fixedBlockers = MarkLayoutFixedBlockerBuilder.BuildDimensionTextBoxPolygons(viewContext);
                WriteBlockerTrace("arrange_marks", view.GetIdentifier().ID, viewContext, fixedBlockers.Count, markEntries.Count);

                var arrange = Stopwatch.StartNew();
                var layoutResult = engine.Arrange(
                    markEntries.Select(x => x.Item),
                    new MarkLayoutOptions
                    {
                        // Gap and offset are paper mm; layout works in view units (paper mm * scale).
                        Gap = gap * marksViewContext.ViewScale,
                        CandidateOffset = 4.0 * marksViewContext.ViewScale,
                        CurrentPositionWeight = 1.2,
                        AnchorDistanceWeight = 2.5,
                        SourceDistanceWeight = 1.25,
                        SourceOutsideOwnPartPenalty = 150.0,
                        ForeignPartOverlapPenalty = 250.0,
                        // The gap and candidate offsets grow with the view scale, so the limit has to as well.
                        MaxDistanceFromAnchor = Math.Max(600.0, 40.0 * marksViewContext.ViewScale),
                        CandidateDistanceMultipliers = new[] { 1.0, 2.0, 4.0, 8.0, 16.0 },
                        LeaderLengthWeight = 15.0,
                        LeaderCrossingPenalty = 500.0,
                        PartPolygonsByModelId = partPolygonsByModelId,
                        FixedTextBoxPolygons = fixedBlockers
                    });
                arrange.Stop();

                var placementById = layoutResult.Placements.ToDictionary(x => x.Id);
                var apply = Stopwatch.StartNew();
                var appliedIds = TeklaDrawingMarkLayoutAdapter.ApplyPlacements(markEntries, placementById, _model);
                movedIds.AddRange(appliedIds);
                apply.Stop();
                var leaderAnchor = Stopwatch.StartNew();
                if (appliedIds.Count > 0)
                    activeDrawing.CommitChanges("(MCP) ArrangeMarks body");

                var refreshedMarksViewContext = new MarksViewContextBuilder().Build(view, _model);
                var refreshedMarkEntries = TeklaDrawingMarkLayoutAdapter.CollectEntries(view, refreshedMarksViewContext, viewContext);
                var leaderAnchorResult = TeklaDrawingMarkLayoutAdapter.OptimizeLeaderAnchors(
                    refreshedMarkEntries,
                    partPolygonsByModelId,
                    _model,
                    activeDrawing);
                movedIds.AddRange(leaderAnchorResult.AcceptedIds);
                leaderAnchor.Stop();
                totalIterations += layoutResult.Iterations;
                totalRemainingOverlaps += layoutResult.RemainingOverlaps;
                PerfTrace.Write("api-mark", "arrange_marks_view", viewTotal.ElapsedMilliseconds, $"viewId={view.GetIdentifier().ID} scale={viewContext.ViewScale} marks={markEntries.Count} collectMs={collect.ElapsedMilliseconds} arrangeMs={arrange.ElapsedMilliseconds} applyMs={apply.ElapsedMilliseconds} anchorMs={leaderAnchor.ElapsedMilliseconds} anchorAccepted={leaderAnchorResult.AcceptedIds.Count} anchorRejected={leaderAnchorResult.RejectedIds.Count} iterations={layoutResult.Iterations}");
            }

            movedIds = movedIds.Distinct().ToList();

            if (movedIds.Count > 0)
                activeDrawing.CommitChanges();

            return new ResolveMarksResult
            {
                MarksMovedCount = movedIds.Count,
                MovedIds = movedIds,
                Iterations = totalIterations,
                RemainingOverlaps = totalRemainingOverlaps
            };
        }
        finally
        {
            PerfTrace.Write("api-mark", "arrange_marks_total", total.ElapsedMilliseconds, $"gap={gap.ToString(CultureInfo.InvariantCulture)}");
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    public ResolveMarksResult ArrangeMarksForce(double gap)
    {
        var total = Stopwatch.StartNew();
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var views = DrawingViewLookup.Enumerate(activeDrawing).ToList();
            var orchestrator = new ForceMarkLayoutOrchestrator(_model);
            return orchestrator.Arrange(activeDrawing, views);
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
            PerfTrace.Write("api-mark", "arrange_marks_force_total", total.ElapsedMilliseconds, $"gap={gap.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private static void WriteBlockerTrace(
        string operation,
        int viewId,
        DrawingViewContext viewContext,
        int blockerCount,
        int markCount)
    {
        PerfTrace.Write(
            "api-mark",
            $"{operation}_dimension_blockers",
            0,
            $"viewId={viewId} dimensionTextBoxes={viewContext.DimensionTextBoxes.Count} fixedBlockers={blockerCount} marks={markCount} shorteningMode={viewContext.AppliedDimensionTextBoxShorteningMode} sources={DrawingTextBoxDiagnostics.FormatSources(viewContext.DimensionTextBoxes)}");
    }
}
