using static TeklaMcpServer.Api.Drawing.OutlineTreeGeometry;
using static TeklaMcpServer.Api.Drawing.BoltChainGeometry;
using static TeklaMcpServer.Api.Drawing.BoltChainPlacement;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>Builds main-part position chains and cross-chain alternatives with their dependencies.
/// Selection decides later whether the position and replacement chains are admitted.</summary>
internal static class BoltMainPartChainBuilder
{
    // Across the main part, the bolts of a secondary part the position chain holds are measured from
    // the main part's edges too, as the plant draws (user, 2026-11-14; M.298: the plate at x 1220
    // gave 54 / 80 / 55 from its own edges where the plate at x 300 gave 60 / 80 / 60 from the beam).
    // One chain per chain of the secondary part across, over all its bolts: only where every one of
    // them lies inside the main part, off its edge, and each end point of the chain stands on a main
    // part edge running straight through it. The new chain needs the position chain created (decided
    // last, with the view frame), and the secondary part's chain is linked to it and left out only
    // once it is created; otherwise that chain stays as it was.
    internal static void AddAcross(List<BoltChainCandidate> result, BoltChainCandidate position, BoltChainGroup[] groups,
        IReadOnlyDictionary<int, IReadOnlyList<OutlineTreeNodeResult>>? contours,
        IReadOnlyDictionary<int, BoltGroupGeometry> geometries, double gap, double tolerance)
    {
        if (position.PartId is not { } mainId || contours == null || !contours.TryGetValue(mainId, out var mainOutline)
            || Bounds(contours, mainId) is not { } box) return;
        var axis = 1 - position.Axis;
        var across = position.Axis;
        var edges = Edges(mainOutline);
        var held = new HashSet<int>(position.GroupIds);
        var byId = groups.ToDictionary(group => group.Id);
        var replaced = result.Where(chain => chain.Kind == BoltChainCandidate.PartKind && !chain.MainPart && chain.Axis == axis
            && chain.BuiltRefusal == null && chain.OverMainPartChain == null && chain.GroupIds.Count > 0
            && chain.GroupIds.All(id => held.Contains(id) && byId.ContainsKey(id))).ToArray();
        var acrossByGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var own in replaced)
        {
            // Several secondary parts may share all the same bolt groups. Reuse their chain by
            // source identity: its projected row points retain only one bolt per row.
            var groupKey = string.Join("-", own.GroupIds.OrderBy(id => id));
            if (acrossByGroups.TryGetValue(groupKey, out var sharedKey))
            {
                result[result.IndexOf(own)] = own.Over(sharedKey);
                continue;
            }
            var bolts = own.GroupIds.SelectMany(id => byId[id].Positions).ToArray();
            if (BoltPartChainPreview.BoltsOnOneContour(mainOutline, bolts, tolerance, out _, out var onEdge) != null || onEdge)
                continue;
            // Bolts standing over the main part's own bolts already have its chain across (bolts over bolts).
            var covering = CoveringMainPart(result, axis, bolts, tolerance, includeDependentChains: true);
            if (covering != null)
            {
                result[result.IndexOf(own)] = own.Over(covering.Key);
                continue;
            }
            var (low, high) = (box.Min[axis], box.Max[axis]);
            var center = bolts.Average(point => point[across]);
            BoltChainSide? best = null;
            var bestReach = double.MaxValue;
            var near = Placement(contours, mainId, axis, center, gap, tolerance);
            foreach (var sign in new[] { near.Sign, -near.Sign })
            {
                // One point per row across, carried by the bolt nearest the line; the main part's edges close it.
                var rows = Representatives(bolts, axis, sign, tolerance);
                var x = rows.Max(point => sign * point[across]) * sign;
                double[] At(double along) => axis == 0 ? new[] { along, x } : new[] { x, along };
                var points = new[] { At(low) }.Concat(rows).Concat([At(high)]).ToArray();
                if (points.Skip(1).Select((point, index) => point[axis] - points[index][axis]).Any(value => value <= tolerance)) continue;
                var placement = Placement(contours, mainId, axis, center, gap, tolerance, sign);
                var key = $"bolt-part-{mainId}-groups-{groupKey}-{placement.Side}";
                var side = Beside(contours, mainId, axis, new BoltChainSide(placement, key, points, null), bolts, gap, tolerance);
                if (side.Placement.Refusal != null || side.Points.Length < 2) continue;
                // The end points as finally placed must stand on the main part's edges.
                if (!EndsOnMainPart(side.Points, edges, axis, tolerance, first: true, last: true)) continue;
                var reach = Math.Abs(side.Points[0][across] + side.Placement.Sign * side.Placement.Offset(side.Points) - center);
                if (reach < bestReach - tolerance) (best, bestReach) = (side, reach);
            }
            if (best is not { } chosen) continue;
            var line = chosen.Placement;
            var chainKey = chosen.Key;
            var chainPoints = chosen.Points;
            result.Add(new BoltChainCandidate(chainKey, BoltChainCandidate.PartKind, own.GroupIds[0], mainId, true, BoltGroupViewClass.Plan,
                axis, RulePoints(chainKey, own.GroupIds[0], chainPoints),
                chainPoints.Skip(1).Select((point, index) => Math.Round(point[axis] - chainPoints[index][axis], 3)), null, true,
                line.Normal, line.Offset(chainPoints), BoltChainSources.Points(chainPoints),
                Holes(own.GroupIds, geometries, mainId), groupIds: own.GroupIds, requiresChain: position.Key, sourcePositions: bolts));
            acrossByGroups.Add(groupKey, chainKey);
            var index = result.IndexOf(own);
            result[index] = own.Over(chainKey);
        }
    }

    // Position bolts to: Main part holds on every view and in every direction (user, 2026-11-14).
    // Where no position chain runs (a section, an end view), the bolts of a secondary part are
    // located from the main part on both axes of the view, each chain of the part replaced by one
    // from the main part:
    // - along an axis where every bolt stands past the main part, the chain ends on the main part's
    //   far edge instead of the part's own edge inside it (M.116 section: the fin plate's
    //   20 / 50 / 124 to its edge on the inner face of the channel's web became 20 / 50 / 130 to
    //   the web's outer face, the end the main part's own chain beside it closes on);
    // - along an axis where every bolt stands within the main part, off its edges, the chain runs
    //   between the main part's two edges across it (the same section: 30 / 30 across the plate's
    //   tongue became 50 / 150 from the channel's flanges, the sum its height).
    // Each new end point stands on a main part edge running across the chain. The part's own chain
    // is linked to the new one and left out only once it is created, as for AddAcross.
    internal static void AddFromMainPart(List<BoltChainCandidate> result, IReadOnlyCollection<int> mainPartIds,
        IReadOnlyDictionary<int, IReadOnlyList<OutlineTreeNodeResult>>? contours,
        IReadOnlyDictionary<int, BoltGroupGeometry> geometries, double gap, double tolerance)
    {
        if (mainPartIds.Count != 1 || contours == null) return;
        var mainId = mainPartIds.First();
        if (!contours.TryGetValue(mainId, out var mainOutline) || Bounds(contours, mainId) is not { } box) return;
        var edges = Edges(mainOutline);
        var own = result.Where(chain => chain.Kind == BoltChainCandidate.PartKind && !chain.MainPart && chain.PartId.HasValue
            && chain.BuiltRefusal == null && chain.OverMainPartChain == null && chain.Points.Count >= 2
            && chain.SourcePositions.Count > 0).ToArray();
        var byGroups = new Dictionary<(int Axis, string Groups), string>();
        foreach (var chain in own)
        {
            var axis = chain.Axis;
            var across = 1 - axis;
            var bolts = chain.SourcePositions.ToArray();
            var sign = (axis == 0 ? chain.OutwardNormal.Y : chain.OutwardNormal.X) > 0 ? 1 : -1;
            // The main part's edges running across the chain at a coordinate along it.
            (double[] A, double[] B)[] EdgesAt(double along) => edges.Where(edge => Math.Abs(edge.A[axis] - along) <= tolerance
                && Math.Abs(edge.B[axis] - along) <= tolerance && Math.Abs(edge.A[across] - edge.B[across]) > tolerance).ToArray();
            double[] At(double along, double acrossAt) => axis == 0 ? new[] { along, acrossAt } : new[] { acrossAt, along };
            if (FromMainPart(chain, bolts) is not { } fromMain) continue;
            var chainPoints = fromMain.Points;
            var groupKey = string.Join("-", chain.GroupIds.OrderBy(id => id));
            if (byGroups.TryGetValue((axis, groupKey), out var shared))
            {
                result[result.IndexOf(chain)] = chain.Over(shared);
                continue;
            }
            // The line stands where the secondary part's own chain stands: on the same side, beside
            // the same part, clearing the parts in the way along the longer span.
            var center = bolts.Average(point => point[across]);
            var placement = Placement(contours, chain.PartId!.Value, axis, center, gap, tolerance, sign);
            var key = $"bolt-part-{mainId}-groups-{groupKey}-{placement.Side}";
            // Beside moves the ends across to the group along the secondary part's edges; an end
            // moved off the main part loses what the chain is for, so the chain keeps its points
            // on the main part and the line past the part.
            var unmoved = new BoltChainSide(placement, key, chainPoints, null);
            var side = Beside(contours, chain.PartId.Value, axis, unmoved, bolts, gap, tolerance);
            bool Located(double[][] points) => EndsOnMainPart(points, edges, axis, tolerance, fromMain.First, fromMain.Last);
            if (!Located(side.Points)) side = unmoved;
            if (side.Placement.Refusal != null || side.Points.Length < 2 || !Located(side.Points)) continue;
            var placed = side.Points;
            result.Add(new BoltChainCandidate(key, BoltChainCandidate.PartKind, chain.GroupIds[0], mainId, true, BoltGroupViewClass.Plan,
                axis, RulePoints(key, chain.GroupIds[0], placed),
                placed.Skip(1).Select((point, index) => Math.Round(point[axis] - placed[index][axis], 3)), null, true,
                side.Placement.Normal, side.Placement.Offset(placed), BoltChainSources.Points(placed),
                Holes(chain.GroupIds, geometries, mainId), groupIds: chain.GroupIds, sourcePositions: bolts));
            byGroups.Add((axis, groupKey), key);
            result[result.IndexOf(chain)] = chain.Over(key);

            // The points of the chain from the main part and which of its ends stand on the main part
            // (past it, only the far one: the other is the part's own edge), or null where the bolts
            // stand neither all past it nor all within it, or an end finds no main part edge.
            (double[][] Points, bool First, bool Last)? FromMainPart(BoltChainCandidate part, double[][] positions)
            {
                var points = part.Points.Select(point => new[] { point.X, point.Y }).ToArray();
                // Past it: +1 when the bolts stand before the main part, so its far edge is its max.
                var toward = positions.All(point => point[axis] < box.Min[axis] - tolerance) ? 1
                    : positions.All(point => point[axis] > box.Max[axis] + tolerance) ? -1 : 0;
                if (toward != 0)
                {
                    var inner = toward > 0 ? points[points.Length - 1] : points[0];
                    if (inner[axis] < box.Min[axis] - tolerance || inner[axis] > box.Max[axis] + tolerance) return null;
                    var farAlong = toward > 0 ? box.Max[axis] : box.Min[axis];
                    var end = At(farAlong, inner[across]);
                    if (!OnMainPartEdge(end, edges, axis, tolerance)) return null;
                    return toward > 0 ? (points.Take(points.Length - 1).Append(end).ToArray(), false, true)
                        : (new[] { end }.Concat(points.Skip(1)).ToArray(), true, false);
                }
                // Within it: between its two edges, each end at the edge's point on the line's side.
                if (!positions.All(point => point[axis] > box.Min[axis] + tolerance && point[axis] < box.Max[axis] - tolerance))
                    return null;
                double? Outer(double along) => EdgesAt(along) is { Length: > 0 } found
                    ? sign > 0 ? found.Max(edge => Math.Max(edge.A[across], edge.B[across]))
                        : found.Min(edge => Math.Min(edge.A[across], edge.B[across]))
                    : null;
                if (Outer(box.Min[axis]) is not { } low || Outer(box.Max[axis]) is not { } high) return null;
                var rows = Representatives(positions, axis, sign, tolerance);
                return (new[] { At(box.Min[axis], low) }.Concat(rows).Concat([At(box.Max[axis], high)]).ToArray(), true, true);
            }
        }
    }

    // A chain from the main part is only that when its ends meant to stand on the main part do,
    // on main part edges running across it, as finally placed.
    private static bool EndsOnMainPart(double[][] points, (double[] A, double[] B)[] edges, int axis, double tolerance,
        bool first, bool last) =>
        points.Length >= 2 && (!first || OnMainPartEdge(points[0], edges, axis, tolerance))
            && (!last || OnMainPartEdge(points[points.Length - 1], edges, axis, tolerance));

    // A point stands on a main part edge that runs across the chain through it.
    private static bool OnMainPartEdge(double[] point, (double[] A, double[] B)[] edges, int axis, double tolerance)
    {
        var across = 1 - axis;
        return edges.Any(edge => Math.Abs(edge.A[axis] - point[axis]) <= tolerance
            && Math.Abs(edge.B[axis] - point[axis]) <= tolerance
            && Math.Min(edge.A[across], edge.B[across]) <= point[across] + tolerance
            && Math.Max(edge.A[across], edge.B[across]) >= point[across] - tolerance);
    }

    // Tekla's Position bolts to: Main part, measured here from the main part's physical start (the
    // plant's practice; Tekla takes the reference line): one chain along the main part through every
    // bolt column in order, closed on the far end (user, 2026-11-14; M.298:
    // 40 / 260 / 760 / 60 / 100 / 660 / 2800 / 40). A far end that is not square leaves the chain open
    // at its last column and says so.
    // The start is the end the part's start point lies at, so a mirrored view or a member drawn the
    // other way starts at the same end; the datum lies on that end's contour, which must be square.
    // Plan groups of the main part take part, and with Secondary part: By bolt or By both the groups
    // of the assembly's secondary parts too, whatever the bolts join them to: a plate welded to the
    // beam is located by its holes even when they join it to a member outside the assembly (M.298,
    // the plate at x 1220). The parts are those of the group's model links included on the view.
    // A group standing past the main part's ends does not lie along it. Null when no group takes part.
    internal static BoltChainCandidate? BuildPosition(BoltChainGroup[] groups, IReadOnlyCollection<int> mainPartIds,
        IReadOnlyDictionary<int, IReadOnlyList<OutlineTreeNodeResult>>? contours, double[] start, double[] end,
        BoltChainSettings settings, IReadOnlyDictionary<int, BoltGroupGeometry> geometries, double gap, double tolerance)
    {
        var bySecondary = settings.SecondaryPart is BoltSecondaryPartPosition.ByBolt or BoltSecondaryPartPosition.ByBoth;
        var main = mainPartIds.Count == 1 ? mainPartIds.First() : (int?)null;
        if (main is not { } id || Bounds(contours, id) is not { } span) return null;
        // Every bolt of a group in one outer contour of one of its parts, by the same check as its
        // part chains: a group whose bolts stand outside its parts, or each in another contour, is
        // left out (a missing usable edge does not matter here).
        // A Plan group with a center on its part's edge is refused by its part chains (provisional);
        // it stays out of the position chain too.
        bool OnOnePart(BoltChainGroup group) => contours != null && group.Parts.Any(part => contours.TryGetValue(part, out var outline)
            && BoltPartChainPreview.BoltsOnOneContour(outline, group.Positions, tolerance, out _, out var onEdge) == null && !onEdge);
        var taking = groups.Where(group => group.ViewClass == BoltGroupViewClass.Plan
            && group.Admitted && group.Positions.Length > 0 && group.Parts.Length > 0
            && (group.Parts.Contains(id) || bySecondary) && OnOnePart(group)).ToArray();
        if (taking.Length == 0) return null;
        var groupIds = taking.Select(group => group.Id).OrderBy(groupId => groupId).ToArray();
        var mainId = id;
        BoltChainCandidate Refused(string reason) => new($"bolt-position-{groupIds[0]}", BoltChainCandidate.PositionKind,
            groupIds[0], mainId, true, BoltGroupViewClass.Plan, 0, [], [], reason, false, new DimensionDirection(0, 1), 0,
            BoltChainSources.Empty, Holes(groupIds, geometries, mainId), groupIds: groupIds);
        var (dx, dy) = (end[0] - start[0], end[1] - start[1]);
        var axis = Math.Abs(dx) >= Math.Abs(dy) ? 0 : 1;
        var across = 1 - axis;
        var run = axis == 0 ? dx : dy;
        if (Math.Abs(run) <= tolerance || Math.Abs(axis == 0 ? dy : dx) > Math.Max(tolerance, Math.Abs(run) * 1e-3))
            return Refused("the main part does not run along a view axis");
        var forward = run > 0 ? 1 : -1;
        var box = span;
        taking = taking.Where(group => group.Positions.All(point => point[axis] >= box.Min[axis] - tolerance
            && point[axis] <= box.Max[axis] + tolerance)).ToArray();
        if (taking.Length == 0) return null;
        groupIds = taking.Select(group => group.Id).OrderBy(groupId => groupId).ToArray();
        var datum = forward > 0 ? box.Min[axis] : box.Max[axis];
        var far = forward > 0 ? box.Max[axis] : box.Min[axis];
        var outline = Edges(contours![mainId]);
        // The square edges of an end of the main part: across it, at that end's coordinate.
        (double[] A, double[] B)[] EndAt(double at) => outline.Where(edge => Math.Abs(edge.A[axis] - at) <= tolerance
            && Math.Abs(edge.B[axis] - at) <= tolerance && Math.Abs(edge.A[across] - edge.B[across]) > tolerance).ToArray();
        var endEdges = EndAt(datum);
        if (endEdges.Length == 0) return Refused("the start end of the main part is not square on this view");
        var bolts = taking.SelectMany(group => group.Positions).ToArray();
        // The line stands on the side of the main part the bolts stand nearer to.
        var sign = bolts.Average(point => point[across]) >= (box.Min[across] + box.Max[across]) / 2 ? 1 : -1;
        double Outer((double[] A, double[] B)[] edges) => sign > 0 ? edges.Max(edge => Math.Max(edge.A[across], edge.B[across]))
            : edges.Min(edge => Math.Min(edge.A[across], edge.B[across]));
        var datumAcross = Outer(endEdges);
        // One point per column; the column's bolt nearest the line carries it.
        var columns = Representatives(bolts, axis, sign, tolerance, forward);
        double[] At(double along, double acrossAt) => axis == 0 ? new[] { along, acrossAt } : new[] { acrossAt, along };
        var points = new[] { At(datum, datumAcross) }.Concat(columns).ToArray();
        if (points.Skip(1).Select((point, index) => Math.Abs(point[axis] - points[index][axis])).Any(value => value <= tolerance))
            return Refused("a bolt column stands on the start end of the main part");
        // Closed on the far end, on the same side as the datum; a column on that end closes it already.
        string? remark = null;
        if (Math.Abs(far - points[points.Length - 1][axis]) > tolerance)
        {
            var farEdges = EndAt(far);
            if (farEdges.Length > 0) points = points.Concat([At(far, Outer(farEdges))]).ToArray();
            else remark = "the far end of the main part is not square on this view: the chain is not closed";
        }
        var segments = points.Skip(1).Select((point, index) => Math.Round(Math.Abs(point[axis] - points[index][axis]), 3)).ToArray();
        var center = bolts.Average(point => point[across]);
        // The line runs the whole main part, end to end: every part standing out of it along the way
        // is in the way, a part reaching back into the main part included (a plate at the far end).
        var placement = Placement(contours, mainId, axis, center, gap, tolerance, sign, skipUnder: false);
        var key = $"bolt-position-{placement.Side}";
        return new BoltChainCandidate(key, BoltChainCandidate.PositionKind, groupIds[0], mainId, true,
            BoltGroupViewClass.Plan, axis, RulePoints(key, groupIds[0], points), segments, placement.Refusal, true,
            placement.Normal, placement.Offset(points),
            BoltChainSources.Points(points.Skip(1)), Holes(groupIds, geometries, mainId),
            groupIds: groupIds, remark: remark, sourcePositions: bolts);
    }

}
