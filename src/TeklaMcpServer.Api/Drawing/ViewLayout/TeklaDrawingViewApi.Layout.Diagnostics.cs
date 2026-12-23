using System;
using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Diagnostics;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

public sealed partial class TeklaDrawingViewApi
{
    private static void TraceLayout(string operation, FormattableString message, long elapsedMs = 0)
        => PerfTrace.Write("api-view", operation, elapsedMs, FormattableString.Invariant(message));

    private static void TraceScaleInputs(
        DrawingLayoutWorkspace workspace,
        IReadOnlyList<View> scaleDriverViews,
        IReadOnlyList<double> candidates,
        double gap,
        double currentScale,
        double minDenom)
        => TraceLayout(
            "fit_scale_inputs",
            $"sheet={workspace.SheetWidth:F1}x{workspace.SheetHeight:F1} margin={workspace.Margin:F1} gap={gap:F1} reserved={workspace.ReservedAreas.Count} currentScale={currentScale:F2} minDenom={minDenom:F3} drivers=[{string.Join(",", scaleDriverViews.Select(static view => view.GetIdentifier().ID))}] candidates=[{FormatScales(candidates)}]");

    private static void TraceScaleCandidate(
        double scale,
        string result,
        IReadOnlyList<DrawingFitConflict>? conflicts = null)
        => TraceLayout(
            "fit_scale_candidate",
            $"candidate=1:{scale:0.###} result={result}{FormatFitConflicts(conflicts)}");

    private static void TraceScaleDecision(
        DrawingScalePolicy scalePolicy,
        DrawingLayoutApplyMode applyMode,
        IReadOnlyList<double> candidates,
        double? selectedScale,
        int attempts)
        => TraceLayout(
            "fit_scale_decision",
            $"policy={scalePolicy} applyMode={applyMode} selectedScale={(selectedScale.HasValue ? FormatScales([selectedScale.Value]) : "none")} attempts={attempts} candidates=[{FormatScales(candidates)}]");

    private static void TraceLayoutScore(DrawingLayoutCandidateEvaluation evaluation)
    {
        var validation = evaluation.Validation;
        TraceLayout(
            "fit_layout_score",
            $"candidate={evaluation.Candidate.Name} feasible={(evaluation.IsFeasible ? 1 : 0)} total={evaluation.Score.TotalScore:0.###} fill={evaluation.Score.Breakdown.FillRatioRaw:0.###} missingRects={validation.MissingRectCount} outOfBounds={validation.OutOfBoundsCount} viewOverlaps={validation.ViewOverlapCount} reservedOverlaps={validation.ReservedOverlapCount} diagnostics=[{string.Join(";", validation.Diagnostics.Take(3))}]");
    }

    private static void TraceLayoutMoves(IReadOnlyList<DrawingLayoutMove> moves, DrawingLayoutWorkspace workspace)
    {
        foreach (var move in moves)
        {
            var view = workspace.TryGetRuntimeView(move.ViewId);
            TraceLayout(
                "fit_layout_apply_delta",
                $"view={move.ViewId} from={view?.Origin?.X ?? 0:F2},{view?.Origin?.Y ?? 0:F2} to={move.TargetOriginX:F2},{move.TargetOriginY:F2} scale={view?.Attributes.Scale ?? 0:F2}->{move.Scale:F2}");
        }
    }

    private static string FormatScales(IEnumerable<double> scales)
        => string.Join(",", scales.Select(static scale => FormattableString.Invariant($"1:{scale:0.###}")));

    internal static string FormatFitConflicts(IReadOnlyList<DrawingFitConflict>? conflicts)
        => string.Concat((conflicts ?? []).Select(static conflict =>
            $" | view={conflict.ViewId}:{conflict.ViewType} zone={conflict.AttemptedZone}"
            + string.Concat(conflict.Conflicts.Select(static item =>
                $" conflict={item.Type}:other={item.OtherViewId?.ToString() ?? "n/a"}:target={item.Target}"))));
}
