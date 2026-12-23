using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Tekla.Structures;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Drawing.Dimensions;

namespace TeklaMcpServer.Api.Drawing;

public sealed partial class TeklaDrawingDimensionsApi
{
    public ArrangeDimensionsResult ArrangeDimensions(
        int? viewId,
        double targetGap,
        bool allowInwardCorrectionFromPartsBounds = false)
    {
        if (targetGap < 0)
            throw new System.ArgumentOutOfRangeException(nameof(targetGap), "targetGap must be >= 0.");

        using var trace = DimensionContextTrace.StartArrange(viewId, targetGap, allowInwardCorrectionFromPartsBounds);
        try
        {
            IReadOnlyList<DimensionDistanceAdjustmentPlan> plans;
            using (trace.Stage("plan", $"viewId={(viewId.HasValue ? viewId.Value.ToString() : "all")}"))
                plans = PlanDimensionDistanceAdjustments(viewId, targetGap, allowInwardCorrectionFromPartsBounds, trace);

            trace.Event(
                "plan_summary",
                $"planCount={plans.Count} proposalCount={plans.Sum(static plan => plan.Proposals.Count)}");

            ArrangeDimensionsResult result;
            using (trace.Stage("apply", $"planCount={plans.Count}"))
                result = ApplyDimensionDistanceAdjustments(
                    trace,
                    plans);

            trace.Event(
                "result_summary",
                $"applied={result.AppliedCount} skipped={result.SkippedCount} skipReasons={result.SkipReasons.Count}");
            return result;
        }
        catch (Exception ex)
        {
            trace.Event("error", $"type={ex.GetType().Name} message={ex.Message}");
            throw;
        }
    }

    internal List<DimensionDistanceAdjustmentPlan> PlanDimensionDistanceAdjustments(
        int? viewId,
        double targetGap,
        bool allowInwardCorrectionFromPartsBounds = false,
        DimensionContextTrace? trace = null)
    {
        List<DimensionGroup> groups;
        using (trace?.Stage("collect_groups", $"viewId={(viewId.HasValue ? viewId.Value.ToString() : "all")}"))
            groups = GetArrangeGroupsDeduped(viewId, trace);

        DimensionDecisionContext decisionContext;
        using (trace?.Stage("build_decision_context", $"groupCount={groups.Count}"))
            decisionContext = BuildArrangeDecisionContext(groups, viewId);

        List<DimensionDistanceAdjustmentPlan> result;
        using (trace?.Stage("build_adjustment_plans", $"groupCount={groups.Count}"))
        {
            result = DimensionGroupSpacingAnalyzer.BuildStacks(groups)
                .Select(stack =>
                {
                    var axisPlan = DimensionGroupArrangementPlanner.BuildPlan(stack, targetGap, decisionContext, allowInwardCorrectionFromPartsBounds);
                    return DimensionDistanceAdjustmentTranslator.BuildPlan(stack, axisPlan);
                })
                .ToList();
        }

        return result;
    }

    private List<DimensionGroup> GetArrangeGroups(int? viewId, DimensionContextTrace? trace = null)
    {
        var snapshots = trace != null ? GetDimensionSnapshots(viewId, trace) : GetDimensionSnapshots(viewId);
        return DimensionGroupFactory.BuildGroups(snapshots, reductionPolicy: DimensionReductionPolicy.None);
    }

    private List<DimensionGroup> GetArrangeGroupsDeduped(int? viewId, DimensionContextTrace? trace = null)
        => DimensionArrangementDedup.Reduce(GetArrangeGroups(viewId, trace));

    private ArrangeDimensionsResult ApplyDimensionDistanceAdjustments(
        DimensionContextTrace trace,
        IReadOnlyList<DimensionDistanceAdjustmentPlan> plans)
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        return ApplyDimensionDistanceAdjustments(
            activeDrawing,
            plans,
            "(MCP) ArrangeDimensions",
            "(MCP) RollbackArrangeDimensions",
            trace);
    }

    private DimensionDecisionContext BuildArrangeDecisionContext(
        IReadOnlyList<DimensionGroup> groups,
        int? requestedViewId)
    {
        var items = groups
            .SelectMany(static group => group.DimensionList)
            .Distinct()
            .ToList();
        return BuildDecisionContext(items, requestedViewId);
    }

    private static ArrangeDimensionsResult ApplyDimensionDistanceAdjustments(
        Tekla.Structures.Drawing.Drawing activeDrawing,
        IReadOnlyList<DimensionDistanceAdjustmentPlan> plans,
        string commitMessage,
        string rollbackCommitMessage,
        DimensionContextTrace? trace = null)
    {
        var result = new ArrangeDimensionsResult();

        var deltas = new Dictionary<int, double>();
        foreach (var plan in plans)
        {
            foreach (var proposal in plan.Proposals)
            {
                if (!proposal.CanApply)
                {
                    result.SkippedCount++;
                    if (!string.IsNullOrEmpty(proposal.Reason))
                        result.SkipReasons.Add($"dim {proposal.DimensionId}: {proposal.Reason}");
                    continue;
                }

                if (System.Math.Abs(proposal.DistanceDelta) < 1e-9)
                {
                    result.SkippedCount++;
                    continue;
                }

                if (deltas.TryGetValue(proposal.DimensionId, out var existing))
                    deltas[proposal.DimensionId] = existing + proposal.DistanceDelta;
                else
                    deltas[proposal.DimensionId] = proposal.DistanceDelta;
            }
        }

        trace?.Event(
            "proposal_summary",
            $"plans={plans.Count} deltas={deltas.Count} skipped={result.SkippedCount}");

        if (deltas.Count == 0)
            return result;

        var previousAutoFetch = DrawingEnumeratorBase.AutoFetch;
        DrawingEnumeratorBase.AutoFetch = false;
        try
        {
            var targetsTimer = Stopwatch.StartNew();
            var targets = FindDimensionSetsById(activeDrawing, deltas.Keys.ToList());

            trace?.Event(
                "target_scan",
                $"elapsedMs={targetsTimer.ElapsedMilliseconds} targets={targets.Count}");

            foreach (var id in deltas.Keys)
            {
                if (!targets.ContainsKey(id))
                {
                    result.SkippedCount++;
                    result.SkipReasons.Add($"dim {id}: not found on sheet");
                }
            }

            if (targets.Count == 0)
                return result;

            var originalDistances = new Dictionary<int, double>();
            var modifiedIds = new List<int>();
            var failedIds = new List<int>();

            try
            {
                foreach (var pair in targets)
                {
                    var id = pair.Key;
                    var ds = pair.Value;
                    var delta = deltas[id];

                    var modifyTimer = Stopwatch.StartNew();
                    originalDistances[id] = ds.Distance;
                    ds.Distance += delta;
                    if (!ds.Modify())
                    {
                        // Not applied: keep the rest of the batch and report this one.
                        failedIds.Add(id);
                        continue;
                    }

                    modifiedIds.Add(id);
                    trace?.Event(
                        "modify_dimension",
                        $"dimensionId={id} elapsedMs={modifyTimer.ElapsedMilliseconds} delta={delta.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
                }

                var commitTimer = Stopwatch.StartNew();
                activeDrawing.CommitChanges(commitMessage);
                trace?.Event(
                    "commit",
                    $"elapsedMs={commitTimer.ElapsedMilliseconds} modified={modifiedIds.Count}");
            }
            catch
            {
                foreach (var id in modifiedIds)
                {
                    if (!targets.TryGetValue(id, out var ds) || !originalDistances.TryGetValue(id, out var original))
                        continue;

                    ds.Distance = original;
                    ds.Modify();
                }

                if (modifiedIds.Count > 0)
                {
                    try
                    {
                        activeDrawing.CommitChanges(rollbackCommitMessage);
                    }
                    catch
                    {
                    }
                }

                throw;
            }

            foreach (var id in failedIds)
            {
                result.SkippedCount++;
                result.SkipReasons.Add($"dim {id}: Modify returned false");
            }

            foreach (var id in modifiedIds)
            {
                result.Applied.Add(new ArrangeDimensionApplied
                {
                    DimensionId = id,
                    DistanceDelta = deltas[id],
                    NewDistance = targets[id].Distance
                });
            }

            result.AppliedCount = result.Applied.Count;
            return result;
        }
        finally
        {
            DrawingEnumeratorBase.AutoFetch = previousAutoFetch;
        }
    }

    private static Dictionary<int, StraightDimensionSet> FindDimensionSetsById(
        Tekla.Structures.Drawing.Drawing activeDrawing,
        IReadOnlyCollection<int> dimensionIds)
    {
        var result = new Dictionary<int, StraightDimensionSet>();
        if (dimensionIds.Count == 0)
            return result;

        var idSet = new HashSet<int>(dimensionIds);
        var allDims = activeDrawing.GetSheet().GetAllObjects(typeof(StraightDimensionSet));
        while (allDims.MoveNext())
        {
            if (allDims.Current is not StraightDimensionSet ds)
                continue;

            var id = ds.GetIdentifier().ID;
            if (!idSet.Contains(id))
                continue;

            result[id] = ds;
        }

        return result;
    }
}
