using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>
/// Exact facts the agent asks while it decides a view's dimensions by the plant rules, so that it
/// never compares numbers itself. Read-only; every answer comes from the stored plan, the context's
/// points and the dimensions on the sheet. Two positions are one within <see cref="Tolerance"/>.
///
/// What each answer guarantees:
/// - contained: every position of `chain` has a position of `in` on the same axis within the tolerance;
/// - near: consecutive positions of `chain` closer than the tolerance;
/// - partSize: the parts both ends of a segment belong to, and each part's extent along the chain
///   axis taken from its own points (for a tilted part that extent is not its width); with the
///   segment's end point ids and the chain's point ids in order;
/// - covers: every position of each dimension on the view stands in one of the given chains on
///   the same axis, or the dimension is listed with the positions it would lose.
/// Anything else is answered with an error naming the supported questions.
/// </summary>
public sealed partial class ViewDimensionContextProvider
{
    private const double Tolerance = 0.5;

    public JsonElement Facts(int viewId, string contextId, string previewPlanId, string questionsJson)
    {
        var context = RequireContext(viewId, contextId);
        var plan = context.PreviewPlans.Find(previewPlanId)
            ?? throw new ArgumentException("Unknown or expired previewPlanId; read chains for this view again");
        var panel = plan.RuleSet == "panel";
        using var questions = JsonDocument.Parse(questionsJson);
        if (questions.RootElement.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("questions must be a JSON array");
        var answers = new List<object>();
        foreach (var question in questions.RootElement.EnumerateArray())
        {
            var ask = Text(question, "ask");
            try
            {
                answers.Add(ask switch {
                    "contained" => Contained(context, plan, panel, question),
                    "near" => Near(context, plan, panel, question),
                    "partSize" => PartSize(context, plan, panel, question),
                    "covers" => Covers(context, plan, panel, viewId, question),
                    _ => new { ask, error = "unknown question; supported: contained, near, partSize, covers" }
                });
            }
            catch (ArgumentException ex) { answers.Add(new { ask, error = ex.Message }); }
        }
        return ViewDimensionContext.Freeze(new { viewId, previewPlanId, tolerance = Tolerance, answers });
    }

    private object Contained(ViewDimensionContext context, DimensionPreviewPlans.Plan plan, bool panel, JsonElement question)
    {
        var chain = Positions(context, plan, panel, Required(question, "chain"));
        var other = Positions(context, plan, panel, Required(question, "in"));
        if (chain.Axis != other.Axis) return new { ask = "contained", contained = false, reason = "different axes" };
        var missing = chain.Points.Where(point => !other.Points.Any(p => Math.Abs(p.At - point.At) <= Tolerance))
            .Select(point => new { pointId = point.Id, at = Math.Round(point.At, 3) }).ToArray();
        return new { ask = "contained", chain = chain.Key, @in = other.Key, contained = missing.Length == 0, missing };
    }

    private object Near(ViewDimensionContext context, DimensionPreviewPlans.Plan plan, bool panel, JsonElement question)
    {
        var chain = Positions(context, plan, panel, Required(question, "chain"));
        var ordered = chain.Points.OrderBy(point => point.At).ToArray();
        var pairs = ordered.Zip(ordered.Skip(1), (a, b) => (a, b)).Where(pair => pair.b.At - pair.a.At < Tolerance)
            .Select(pair => new[] { pair.a.Id, pair.b.Id }).ToArray();
        return new { ask = "near", chain = chain.Key, pairs };
    }

    private object PartSize(ViewDimensionContext context, DimensionPreviewPlans.Plan plan, bool panel, JsonElement question)
    {
        var chain = Positions(context, plan, panel, Required(question, "chain"));
        if (!question.TryGetProperty("segment", out var index) || !index.TryGetInt32(out var segment)
            || segment < 0 || segment >= chain.Points.Length - 1)
            throw new ArgumentException($"segment must be 0..{chain.Points.Length - 2} for {chain.Key}");
        var (start, end) = (chain.Points[segment], chain.Points[segment + 1]);
        var span = Math.Abs(end.At - start.At);
        var all = context.CatalogPoints(panel).ToArray();
        var startParts = PartIds(all, start.Id);
        var parts = startParts.Intersect(PartIds(all, end.Id)).OrderBy(id => id).Select(id => {
            var along = all.Where(point => point.Parents.Any(parent => parent.ModelId == id))
                .Select(point => chain.Axis == 'X' ? point.X : point.Y).ToArray();
            var size = along.Max() - along.Min();
            return new { partId = id, size = Math.Round(size, 3), equalsSpan = Math.Abs(size - span) <= Tolerance };
        }).ToArray();
        // The chain's point ids in order come along, so a position can be removed without another read.
        return new { ask = "partSize", chain = chain.Key, segment, span = Math.Round(span, 3), sameParts = parts,
            from = start.Id, to = end.Id, pointIds = chain.Points.Select(point => point.Id).ToArray() };
    }

    private object Covers(ViewDimensionContext context, DimensionPreviewPlans.Plan plan, bool panel, int viewId, JsonElement question)
    {
        if (!question.TryGetProperty("chains", out var chains) || chains.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("covers needs chains: an array of keys or {key,pointIds,direction}");
        var positions = chains.EnumerateArray().Select(chain => Positions(context, plan, panel, chain)).ToArray();
        var lost = new List<object>();
        foreach (var group in _readDimensions(viewId).Groups)
            foreach (var item in group.Items)
            {
                var type = string.IsNullOrWhiteSpace(item.DimensionType) ? group.DimensionType : item.DimensionType;
                var axis = type == "Horizontal" ? 'X' : type == "Vertical" ? 'Y' : (char?)null;
                var at = item.PointList.Select(point => axis == 'Y' ? point.Y : point.X).ToArray();
                var missing = axis == null ? at : at.Where(value => !positions.Any(chain => chain.Axis == axis
                    && chain.Points.Any(point => Math.Abs(point.At - value) <= Tolerance))).ToArray();
                if (missing.Length > 0)
                    lost.Add(new { dimensionId = item.Id, axis = axis?.ToString() ?? "inclined",
                        lostAt = missing.Select(value => Math.Round(value, 3)).Distinct().ToArray() });
            }
        return new { ask = "covers", covered = lost.Count == 0, lost };
    }

    private sealed class ChainPositions(string key, char axis, (string Id, double At)[] points)
    {
        public string Key { get; } = key;
        public char Axis { get; } = axis;
        public (string Id, double At)[] Points { get; } = points;
    }

    // A chain named by its key in the plan, or given as {key, pointIds, direction}.
    private static ChainPositions Positions(ViewDimensionContext context, DimensionPreviewPlans.Plan plan, bool panel, JsonElement chain)
    {
        string key; string[] ids; string direction;
        if (chain.ValueKind == JsonValueKind.String)
        {
            key = chain.GetString()!;
            var stored = IndexPreviewChains(plan.Rows, [key]);
            if (!stored.TryGetValue(key, out var found)) throw new ArgumentException($"Unknown chain '{key}' in this plan");
            if (!found.TryGetProperty("pointIds", out var pointIds) || pointIds.GetArrayLength() < 2)
                throw new ArgumentException($"Chain '{key}' has no point ids (refused or with its own points)");
            ids = pointIds.EnumerateArray().Select(id => id.GetString()!).ToArray();
            direction = found.GetProperty("direction").GetString()!;
        }
        else
        {
            key = Text(chain, "key") ?? "chain";
            if (!chain.TryGetProperty("pointIds", out var pointIds)) throw new ArgumentException($"Chain '{key}' needs pointIds");
            ids = pointIds.EnumerateArray().Select(id => id.GetString()!).ToArray();
            direction = Text(chain, "direction") ?? throw new ArgumentException($"Chain '{key}' needs a direction");
        }
        var axis = direction.StartsWith("horizontal", StringComparison.Ordinal) ? 'X'
            : direction.StartsWith("vertical", StringComparison.Ordinal) ? 'Y'
            : throw new ArgumentException($"Chain '{key}': only horizontal and vertical chains are supported");
        var coordinates = context.ResolvePointIds(ids, direction, panel);
        return new ChainPositions(key, axis,
            ids.Select((id, i) => (id, axis == 'X' ? coordinates[3 * i] : coordinates[3 * i + 1])).ToArray());
    }

    private static HashSet<int> PartIds(IEnumerable<DimensionPoint> points, string pointId) =>
        points.Where(point => point.Id == pointId)
            .SelectMany(point => point.Parents.Where(parent => parent.ModelId.HasValue).Select(parent => parent.ModelId!.Value))
            .ToHashSet();

    private static JsonElement Required(JsonElement question, string name) =>
        question.TryGetProperty(name, out var value) ? value : throw new ArgumentException($"missing '{name}'");
}
