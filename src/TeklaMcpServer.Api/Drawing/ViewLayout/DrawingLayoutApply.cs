using System;
using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Drawing;
using Tekla.Structures.Geometry3d;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

internal sealed class DrawingLayoutMove
{
    public int ViewId { get; set; }
    public double TargetOriginX { get; set; }
    public double TargetOriginY { get; set; }
    public double Scale { get; set; }
}

/// <summary>Puts the views of the chosen layout on the drawing.</summary>
internal static class DrawingLayoutApply
{
    internal const double ScaleTolerance = 0.01;

    public static List<DrawingLayoutMove> BuildMoves(DrawingLayoutCandidateEvaluation? selected)
        => selected == null
            ? new List<DrawingLayoutMove>()
            : selected.Candidate.Views
                .Select(static view => new DrawingLayoutMove
                {
                    ViewId = view.Id,
                    TargetOriginX = view.OriginX,
                    TargetOriginY = view.OriginY,
                    Scale = view.Scale
                })
                .ToList();

    /// <summary>
    /// Why the moves must not be applied, or null: a view that is not among the current
    /// ones, or a scale change under a policy that keeps the scales.
    /// </summary>
    public static string? FindObstacle(
        IReadOnlyList<DrawingLayoutMove> moves,
        IReadOnlyDictionary<int, double> currentScalesById,
        bool allowScaleChanges)
    {
        if (moves.Any(move => !currentScalesById.ContainsKey(move.ViewId)))
            return "missing-view";

        return !allowScaleChanges && moves.Any(move => IsScaleChanged(currentScalesById[move.ViewId], move.Scale))
            ? "scale-changed"
            : null;
    }

    /// <summary>
    /// Applies the moves; the caller commits them. Returns null, or why it stopped.
    /// </summary>
    public static string? Execute(
        IReadOnlyList<DrawingLayoutMove> moves,
        IReadOnlyDictionary<int, View> viewsById,
        Tekla.Structures.Drawing.Drawing drawing,
        out int appliedMoves)
    {
        appliedMoves = 0;

        // Every view must exist before anything is changed.
        if (moves.Any(move => !viewsById.ContainsKey(move.ViewId)))
            return "missing-view";

        // Scales are committed before origins, so that Tekla does not recompute an
        // origin as a side effect when both are set in one Modify().
        var anyScaleChanged = false;
        foreach (var move in moves)
        {
            var view = viewsById[move.ViewId];
            if (move.Scale <= 0 || !IsScaleChanged(view.Attributes.Scale, move.Scale))
                continue;

            view.Attributes.Scale = move.Scale;
            if (!view.Modify())
                return "modify-failed";
            anyScaleChanged = true;
        }

        if (anyScaleChanged)
            drawing.CommitChanges();

        foreach (var move in moves)
        {
            var view = viewsById[move.ViewId];
            var origin = view.Origin ?? new Point();
            origin.X = move.TargetOriginX;
            origin.Y = move.TargetOriginY;
            view.Origin = origin;
            if (!view.Modify())
                return "modify-failed";
            appliedMoves++;
        }

        return null;
    }

    private static bool IsScaleChanged(double current, double target)
        => Math.Abs(current - target) >= ScaleTolerance;
}
