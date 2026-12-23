using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Tekla.Structures;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Diagnostics;
using TeklaMcpServer.Api.Drawing.ViewLayout.Constraints;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

public sealed partial class TeklaDrawingViewApi
{
    /// <summary>
    /// Whether the constraint planner is the default on the active drawing: on every
    /// kind but GA, whose views have no base view to stand around and are packed.
    /// </summary>
    public bool IsConstraintPlannerDefault()
        => new DrawingHandler().GetActiveDrawing() is not GADrawing;

    /// <param name="margin">Margin from sheet edges in mm. Pass <c>null</c> to auto-read from drawing layout. Pass 0 for a true zero margin.</param>
    /// <param name="scalePolicy">Controls whether scales are unified, partially unified, or preserved as-is.</param>
    public FitViewsResult FitViewsToSheet(
        double? margin,
        double gap,
        double titleBlockHeight,
        DrawingScalePolicy scalePolicy = DrawingScalePolicy.UniformAllNonDetail,
        DrawingLayoutApplyMode applyMode = DrawingLayoutApplyMode.DebugPreview,
        SecondaryScalePolicy secondaryScalePolicy = SecondaryScalePolicy.SameAsMain,
        DrawingLayoutPlannerMode plannerMode = DrawingLayoutPlannerMode.ConstraintBalanced,
        int plannerVariant = 0)
    {
        // The tries below change scales and move views; when none of them holds, the
        // drawing goes back to this.
        var placementBefore = applyMode == DrawingLayoutApplyMode.FinalOnly
            && plannerMode != DrawingLayoutPlannerMode.Packing
            ? ReadViewPlacement()
            : null;

        // The constraint planner picking the scales goes its own way; when it
        // cannot (no base view, a view larger than the sheet as it stands), the
        // scale loop of the core does the job as before.
        if (plannerMode != DrawingLayoutPlannerMode.Packing
            && scalePolicy == DrawingScalePolicy.UniformAllNonDetail
            && plannerVariant == 0)
        {
            var planned = TryFitWithScaleVariants(margin, gap, titleBlockHeight, applyMode, plannerMode);
            // A dry run only names the scales: the present ones need not have a layout.
            if (planned != null && (applyMode != DrawingLayoutApplyMode.FinalOnly || planned.PlannerNoLayoutReason == null))
                return planned;
            if (planned != null)
                throw NoLayout(planned, placementBefore);
        }

        var result = FitViewsToSheetCore(
            margin, gap, titleBlockHeight, scalePolicy, applyMode, secondaryScalePolicy, plannerMode, plannerVariant);
        return result.PlannerNoLayoutReason == null ? result : throw NoLayout(result, placementBefore);
    }

    private DrawingFitFailedException NoLayout(
        FitViewsResult result,
        IReadOnlyDictionary<int, (double Scale, double X, double Y)>? placementBefore)
    {
        if (placementBefore != null)
            RestoreViewPlacement(placementBefore);
        return new DrawingFitFailedException(
            $"The planner found no layout that fits the sheet; the views were left as they were. {result.PlannerNoLayoutReason}");
    }

    private static IReadOnlyDictionary<int, (double Scale, double X, double Y)> ReadViewPlacement()
    {
        var drawing = new DrawingHandler().GetActiveDrawing() ?? throw new DrawingNotOpenException();
        return DrawingViewLookup.Enumerate(drawing)
            .Where(static view => view.Origin != null)
            .ToDictionary(
                static view => view.GetIdentifier().ID,
                static view => (view.Attributes.Scale, view.Origin.X, view.Origin.Y));
    }

    /// <summary>Puts back the scales, then the places: a new scale may move a view's origin.</summary>
    private void RestoreViewPlacement(IReadOnlyDictionary<int, (double Scale, double X, double Y)> placement)
    {
        SetViewScales(placement.ToDictionary(static item => item.Key, static item => item.Value.Scale));

        var drawing = new DrawingHandler().GetActiveDrawing() ?? throw new DrawingNotOpenException();
        var moved = false;
        foreach (var view in DrawingViewLookup.Enumerate(drawing).ToList())
        {
            if (view.Origin == null || !placement.TryGetValue(view.GetIdentifier().ID, out var before))
                continue;
            if (System.Math.Abs(view.Origin.X - before.X) <= 1e-6 && System.Math.Abs(view.Origin.Y - before.Y) <= 1e-6)
                continue;

            var origin = view.Origin;
            origin.X = before.X;
            origin.Y = before.Y;
            view.Origin = origin;
            moved |= view.Modify();
        }

        if (moved)
            drawing.CommitChanges();
    }

    /// <summary>
    /// Two passes. Dry: the planner lays the drawing out at several combinations of
    /// assembly scale and section scale, with frame sizes estimated, and the
    /// combinations are ordered -- fits the sheet, then fill ratio, then the price
    /// of deviations. On the drawing: the best one is set in Tekla, laid out with
    /// the real frames and the views moved there at once -- the try is the apply,
    /// so a drawing whose first try holds costs one pass after the measurement.
    /// A try also measures the frames. When it came out as estimated, the other
    /// estimates stand; otherwise they are corrected and the rest ordered again.
    /// The next one is tried when this one did not fit, or when the figures
    /// promise a clearly fuller sheet than the one in hand. Null when the planner
    /// has nothing to offer here.
    /// </summary>
    private FitViewsResult? TryFitWithScaleVariants(
        double? margin,
        double gap,
        double titleBlockHeight,
        DrawingLayoutApplyMode applyMode,
        DrawingLayoutPlannerMode plannerMode)
    {
        var stopwatch = Stopwatch.StartNew();

        FitViewsResult? AtPresentScales(DrawingLayoutApplyMode mode)
        {
            try
            {
                return FitViewsToSheetCore(
                    margin,
                    gap,
                    titleBlockHeight,
                    DrawingScalePolicy.PreserveExistingScales,
                    mode,
                    SecondaryScalePolicy.SameAsMain,
                    plannerMode,
                    plannerVariant: 0);
            }
            catch (DrawingFitFailedException)
            {
                return null;
            }
        }

        var measured = AtPresentScales(DrawingLayoutApplyMode.DebugPreview);
        var layoutCase = measured?.PlannerCase;
        if (layoutCase == null)
            return null;

        // On a drawing of sections only, the one the layout is built around stands
        // in for the assembly: it takes the main scale, the others follow as sections.
        var assemblyViewIds = measured!.PlannerAssemblyViewIds.Count > 0
            ? measured.PlannerAssemblyViewIds
            : new[] { layoutCase.BaseViewId };
        var sectionViewIds = measured.PlannerSectionViewIds.Where(id => !assemblyViewIds.Contains(id)).ToList();

        var policy = ResolveConstraintLayoutPolicy(plannerMode);
        var estimator = new ConstraintFrameSizeEstimator();
        RecordFrameSizes(estimator, layoutCase);
        var originalScales = layoutCase.Reference.Views
            .Where(static view => view.Scale > 0)
            .ToDictionary(static view => view.Id, static view => view.Scale);

        List<ConstraintScaleVariant> Rank()
            => ConstraintScaleVariants.Rank(
                layoutCase, assemblyViewIds, sectionViewIds, policy, estimator);

        var variants = Rank();
        TraceScaleVariants("dry", variants, stopwatch.ElapsedMilliseconds);
        if (variants.Count == 0)
            return null;

        if (applyMode != DrawingLayoutApplyMode.FinalOnly)
        {
            // A dry run changes no scale, so it can only name the choice; the views
            // it reports stand as the planner would put them at the present scales.
            measured.OptimalScale = variants[0].MainScale;
            return measured;
        }

        // The scales the drawing has now and the planner's layout at them. A variant
        // that asks for just these scales is already measured: no pass on the drawing.
        var scalesOnDrawing = new Dictionary<int, double>(originalScales);
        var layoutOnDrawing = measured;

        var tried = new HashSet<string>();
        ConstraintScaleVariant? best = null;

        // The result of the pass that moved the views to the best layout, while the
        // drawing still stands as that pass left it; null once it has moved on.
        FitViewsResult? bestOnDrawing = null;
        while (variants.Count > 0 && tried.Count < policy.MaxScaleProbes)
        {
            var variant = variants[0];
            tried.Add(variant.Key);

            var alreadyMeasured = variant.ScalesById.All(pair =>
                scalesOnDrawing.TryGetValue(pair.Key, out var present) && System.Math.Abs(present - pair.Value) <= 1e-6);
            if (!alreadyMeasured)
            {
                SetViewScales(variant.ScalesById);
                foreach (var pair in variant.ScalesById)
                    scalesOnDrawing[pair.Key] = pair.Value;

                layoutOnDrawing = AtPresentScales(DrawingLayoutApplyMode.FinalOnly);
                if (layoutOnDrawing?.PlannerCase != null)
                    RecordFrameSizes(estimator, layoutOnDrawing.PlannerCase);
                bestOnDrawing = null;
            }

            var probe = layoutOnDrawing;

            // A layout whose moves failed, or whose real frames overlap once moved, is
            // not a layout that fits, whatever the planner worked out.
            var fits = probe?.HoldsPlannerLayout == true;
            var measuredVariant = fits
                ? new ConstraintScaleVariant
                {
                    MainScale = variant.MainScale,
                    SectionScale = variant.SectionScale,
                    ScalesById = variant.ScalesById,
                    Fill = probe!.PlannerFill,
                    Cost = probe.PlannerCost!.Value
                }
                : null;
            if (measuredVariant != null
                && (best == null || ConstraintScaleVariants.Order(new[] { best, measuredVariant }, policy.ScaleFillTie)[0] == measuredVariant))
            {
                best = measuredVariant;
                bestOnDrawing = alreadyMeasured ? null : probe;
            }
            PerfTrace.Write(
                "api-view",
                "constraint_layout_scale_variant",
                stopwatch.ElapsedMilliseconds,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "attempt={0} probe={8} main=1:{1:0.###} sections=1:{2:0.###} estimatedFill={3:0.###} estimatedCost={4:0.##} result={5} fill={6:0.###} cost={7}",
                    tried.Count,
                    variant.MainScale,
                    variant.SectionScale,
                    variant.Fill,
                    variant.Cost,
                    fits ? "fits" : probe?.PlannerLayoutHeld == false ? "not-held-on-drawing" : "no-fit",
                    measuredVariant?.Fill ?? 0.0,
                    probe?.PlannerCost?.ToString("0.##", CultureInfo.InvariantCulture) ?? "none",
                    alreadyMeasured ? "reused" : "applied"));

            // Nothing new was measured, or the try came out as estimated: the other
            // estimates stand as they are. Otherwise they are worked out again.
            var asEstimated = alreadyMeasured
                || (measuredVariant != null
                    && System.Math.Abs(measuredVariant.Fill - variant.Fill) <= policy.ScaleFillTie);
            variants = (asEstimated ? variants : Rank()).Where(next => !tried.Contains(next.Key)).ToList();
            TraceScaleVariants(asEstimated ? "as-estimated" : "after-measure", variants, stopwatch.ElapsedMilliseconds);

            // With a layout in hand, another is worth a try on the drawing only when
            // the corrected estimate promises a clearly fuller sheet.
            if (best != null && (variants.Count == 0 || variants[0].Fill <= best.Fill + policy.ScaleFillTie))
                break;
        }

        if (best != null)
        {
            // The views already stand as the best try put them, unless a later try
            // moved the drawing on or the best was read off the first measurement.
            var applied = bestOnDrawing;
            if (applied == null)
            {
                SetViewScales(best.ScalesById);
                applied = AtPresentScales(DrawingLayoutApplyMode.FinalOnly);
            }

            // The last pass is checked like every try: moves that failed or frames
            // that overlap on the drawing are not the best layout, and the scales go
            // back to what they were.
            if (applied?.PlannerLayoutHeld == false)
            {
                PerfTrace.Write("api-view", "constraint_layout_scale_variant", stopwatch.ElapsedMilliseconds,
                    string.Format(CultureInfo.InvariantCulture, "result=best-not-held-on-drawing main=1:{0:0.###} sections=1:{1:0.###}", best.MainScale, best.SectionScale));
            }
            else if (applied != null)
            {
                applied.OptimalScale = best.MainScale;
                applied.ScalePreserved = false;
                applied.ScalePolicy = DrawingScalePolicy.UniformAllNonDetail.ToString();
                applied.TotalMs = stopwatch.ElapsedMilliseconds;
                return applied;
            }
        }

        // Nothing held on the drawing: the scales go back to what they were and the
        // views are laid out at those.
        return RestoreAndApplyLayout(
            () =>
            {
                SetViewScales(originalScales);
                PerfTrace.Write("api-view", "constraint_layout_scale_variant", stopwatch.ElapsedMilliseconds, "result=restored-original-scales");
            },
            () => AtPresentScales(DrawingLayoutApplyMode.FinalOnly));
    }

    // The fallback is still a drawing write: restoring scales does not guarantee
    // that its moves succeed or its real frames fit.
    internal static FitViewsResult? RestoreAndApplyLayout(System.Action restoreScales, System.Func<FitViewsResult?> applyLayout)
    {
        restoreScales();
        var restored = applyLayout();
        if (restored?.PlannerLayoutHeld == false)
            throw new DrawingFitFailedException(
                "Layout failed after restoring the original view scales: view moves failed or the actual frames overlap or lie outside the sheet. Inspect the drawing before retrying.");
        return restored;
    }

    private static void RecordFrameSizes(ConstraintFrameSizeEstimator estimator, ConstraintLayoutCase layoutCase)
    {
        foreach (var extent in layoutCase.ModelExtents)
            estimator.RecordModelExtent(extent.ViewId, extent.Width, extent.Height);

        foreach (var view in layoutCase.Reference.Views)
        {
            if (view.LayoutRect != null)
                estimator.Record(view.Id, view.Scale, view.LayoutRect.Width, view.LayoutRect.Height);
        }
    }

    private static void TraceScaleVariants(string pass, IReadOnlyList<ConstraintScaleVariant> variants, long elapsedMs)
        => PerfTrace.Write(
            "api-view",
            "constraint_layout_scale_variants",
            elapsedMs,
            string.Format(
                CultureInfo.InvariantCulture,
                "pass={0} count={1} order={2}",
                pass,
                variants.Count,
                string.Join(
                    " ",
                    variants.Select(static variant => string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:0.###}/{1:0.###}:fill={2:0.###}:cost={3:0.##}",
                        variant.MainScale,
                        variant.SectionScale,
                        variant.Fill,
                        variant.Cost)))));

    /// <summary>Sets the scales that differ from what the views have now, one commit per scale value.</summary>
    private void SetViewScales(IReadOnlyDictionary<int, double> scalesById)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var changes = DrawingViewLookup.Enumerate(activeDrawing)
            .Select(view => (Id: view.GetIdentifier().ID, Current: view.Attributes.Scale))
            .Where(view => scalesById.TryGetValue(view.Id, out var target) && System.Math.Abs(target - view.Current) > 1e-6)
            .GroupBy(view => scalesById[view.Id]);
        foreach (var group in changes.ToList())
            SetViewScale(group.Select(static view => view.Id), group.Key);
    }
}
