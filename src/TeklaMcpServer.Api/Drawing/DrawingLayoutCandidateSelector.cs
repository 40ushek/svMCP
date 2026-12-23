using System;
using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

internal sealed class DrawingLayoutCandidateSelection
{
    public DrawingLayoutCandidateSelection(params DrawingLayoutCandidateEvaluation[] evaluations)
        : this(evaluations, 0)
    {
    }

    public DrawingLayoutCandidateSelection(IReadOnlyList<DrawingLayoutCandidateEvaluation> evaluations, int selectedIndex)
    {
        Evaluations = evaluations;
        SelectedIndex = selectedIndex;
    }

    public IReadOnlyList<DrawingLayoutCandidateEvaluation> Evaluations { get; }

    /// <summary>Position of the selected candidate in the input.</summary>
    public int SelectedIndex { get; }

    public DrawingLayoutCandidateEvaluation? Selected
        => Evaluations.Count == 0 ? null : Evaluations[SelectedIndex];
}

internal static class DrawingLayoutCandidateSelector
{
    private const double ScoreTieEpsilon = 1e-6;

    /// <summary>
    /// A layout that fits goes before one that does not, then the higher score, then
    /// the final variant, then the input order.
    /// </summary>
    public static DrawingLayoutCandidateSelection SelectBest(IEnumerable<DrawingLayoutCandidate> candidates)
    {
        var scorer = new DrawingLayoutScorer();
        var evaluations = candidates.Select(candidate => scorer.Evaluate(candidate)).ToList();
        var selectedIndex = Enumerable.Range(0, evaluations.Count)
            .OrderByDescending(index => evaluations[index].IsFeasible)
            .ThenByDescending(index => (long)Math.Round(
                evaluations[index].Score.TotalScore / ScoreTieEpsilon, MidpointRounding.AwayFromZero))
            .ThenByDescending(index => evaluations[index].Candidate.Name == "fit_views_to_sheet:planned-final")
            .FirstOrDefault();
        return new DrawingLayoutCandidateSelection(evaluations, selectedIndex);
    }
}
