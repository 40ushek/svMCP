using static TeklaMcpServer.Api.Drawing.DimensionContextQuery;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TeklaMcpServer.Api.Drawing.Dimensions;

namespace TeklaMcpServer.Api.Drawing;

// Bolt rows, their lines and the bolt preview.
public sealed partial class ViewDimensionContext
{
    internal const string BoltEdgeless = "no part edge is confirmed on this view";

    internal const string BoltSide = "Bolt";
    private readonly Dictionary<string, IReadOnlyList<BoltRowChain>> _boltChains = new(StringComparer.Ordinal);

    private DimensionPreviewRow[] BoltRow(DimensionCoordinateSettings? coordinateSettings, DimensionPreviewRow[] sideRows,
        IEnumerable<SectionDimensionChainPreview.SideResult>? sectionPlans)
    {
        var chains = BoltChains(coordinateSettings, sideRows, sectionPlans);
        var readRefusal = BoltReadRefusal();
        // An incomplete read stays visible even when no group was read: no chains is not "no bolts".
        return chains.Count == 0 && readRefusal == null ? [] : [new DimensionPreviewRow(BoltSide,
            chains.Select(DimensionPreviewChain.Bolt), readRefusal)];
    }

    // Bolt chains by Tekla-like settings. Part edges count as confirmed only off sections: a
    // section contour is not read yet, so there an edge counts only where a part chain uses it.
    internal IReadOnlyList<BoltRowChain> BoltChains(DimensionCoordinateSettings? coordinateSettings = null,
        DimensionPreviewRow[]? sideRows = null, IEnumerable<SectionDimensionChainPreview.SideResult>? sectionPlans = null,
        BoltChainSettings? boltSettings = null)
    {
        var tolerance = (coordinateSettings ?? new DimensionCoordinateSettings()).ToleranceMm;
        var sideRowCounts = sideRows == null ? null : SideRowCounts(sideRows);
        var cacheKey = tolerance.ToString("R", CultureInfo.InvariantCulture) + ":" + (sideRows == null ? ""
            : JsonSerializer.SerializeToElement(sideRows).GetRawText());
        // Settings given by the caller are not the context's own: their answer is not kept.
        if (boltSettings == null && _boltChains.TryGetValue(cacheKey, out var cached)) return cached;
        var settings = boltSettings ?? _boltSettings;
        var viewType = ViewType;
        var section = viewType is "SectionView" or "EndView";
        // The position chain runs along the main part; a section shows its profile, not its length.
        var mainSolid = !section && _mainPartIds.Length == 1 ? GetPartSolidGeometrySnapshot(_mainPartIds[0]) : null;
        var candidates = BoltChainCandidates.Build(_boltInput, _includedModelIds, _mainPartIds,
            _partContours,
            edgeConfirmed: !section ? (_, _, _) => true : SectionEdgeCheck(sectionPlans ?? []),
            settings, coordinateSettings, DimensionPlacementSettings.DefaultPaperGapMm * Scale,
            mainSolid?.StartPoint, mainSolid?.EndPoint, section);
        var evaluated = new BoltChainRule(settings).Evaluate(candidates);
        var frame = ViewFrame();
        var decisions = BoltChainSelectionPlanner.Select(evaluated, BoltReadRefusal(), point => frame is { } f
            && (point.X < f.MinX || point.X > f.MaxX || point.Y < f.MinY || point.Y > f.MaxY));
        var gap = DimensionPlacementSettings.DefaultPaperGapMm * Scale;
        var chains = BoltChainRowPlanner.Place(decisions, OccupiedLines(sideRowCounts, gap), gap);
        if (boltSettings == null) _boltChains.Add(cacheKey, chains);
        return chains;
    }

    // Use the unmerged section supports, never the formatted answer. Both ends must be
    // supported by the same part on this axis; a matching coordinate on another part proves nothing.
    private Func<int, int, double[], bool> SectionEdgeCheck(
        IEnumerable<SectionDimensionChainPreview.SideResult> sectionPlans)
    {
        var supports = sectionPlans.SelectMany(plan => plan.EdgePoints.SelectMany(point => point.Parents
            .Where(parent => parent.ModelId.HasValue && !parent.IsHole)
            .Select(parent => (PartId: parent.ModelId!.Value, Axis: plan.Side.RunsAlongX() ? 0 : 1,
                Along: plan.Side.RunsAlongX() ? point.X : point.Y)))).ToArray();
        // A part seen flat on the section is drawn whole, as on an ordinary view: its outline is true.
        var flat = new HashSet<int>(FaceOnPartIds());
        var tolerance = CalcDimensionChains.PartSpanMatchToleranceMm;
        // A support counts only from a chain of the same axis: a vertical chain's point says nothing of an X edge.
        return (partId, axis, end) => flat.Contains(partId) || supports.Any(support =>
            support.PartId == partId && support.Axis == axis && Math.Abs(support.Along - end[axis]) <= tolerance);
    }

    // How many chains each side row offers for placing; each takes one row beyond the outline.
    private static IReadOnlyDictionary<DimensionChainSide, int> SideRowCounts(DimensionPreviewRow[] sideRows) =>
        sideRows.Where(row => Enum.TryParse<DimensionChainSide>(row.Side, out _))
            .GroupBy(row => (DimensionChainSide)Enum.Parse(typeof(DimensionChainSide), row.Side))
            .ToDictionary(side => side.Key, side => side.Sum(row => row.Chains.Count(chain => !chain.Incomplete)));

    // The lines bolt chains must not fall on: the rows of the side chains beyond the outline, and
    // the lines of the local and inclined chains, which carry their own offset.
    private List<(double Nx, double Ny, double Line, double From, double To)> OccupiedLines(
        IReadOnlyDictionary<DimensionChainSide, int>? sideRows, double gap)
    {
        var rows = new List<(double Nx, double Ny, double Line, double From, double To)>();
        if (sideRows != null && _group.Extent is { } extent)
            foreach (var side in sideRows)
                for (var row = 1; row <= side.Value; row++)
                {
                    var (nx, ny, bound) = side.Key switch {
                        DimensionChainSide.Top => (0d, 1d, extent.MaxY),
                        DimensionChainSide.Bottom => (0d, -1d, -extent.MinY),
                        DimensionChainSide.Left => (-1d, 0d, -extent.MinX),
                        _ => (1d, 0d, extent.MaxX)
                    };
                    rows.Add((nx, ny, bound + row * gap, double.NegativeInfinity, double.PositiveInfinity));
                }
        // Sections and end views offer no local or inclined row.
        var viewType = ViewType;
        var ownOffset = viewType is "SectionView" or "EndView" ? [] : InclinedChains().Concat(LocalChains());
        foreach (var chain in ownOffset)
        {
            var normal = chain.Direction.Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            var length = Math.Sqrt(normal[0] * normal[0] + normal[1] * normal[1]);
            if (length <= 1e-9 || chain.Points.Length < 6) continue;
            var (nx, ny) = (normal[0] / length, normal[1] / length);
            var along = Enumerable.Range(0, chain.Points.Length / 3)
                .Select(i => chain.Points[i * 3] * -ny + chain.Points[i * 3 + 1] * nx).ToArray();
            rows.Add((nx, ny, chain.Points[0] * nx + chain.Points[1] * ny + chain.Distance, along.Min(), along.Max()));
        }
        return rows;
    }

    // An incomplete bolt read can hide groups: no bolt chain is created from it.
    private string? BoltReadRefusal()
    {
        if (_bolts.TryGetProperty("isComplete", out var complete) && complete.ValueKind == JsonValueKind.True) return null;
        // A context built without a bolt snapshot has nothing to report; a captured one always lists its groups.
        if (!_bolts.TryGetProperty("boltGroups", out _)) return null;
        var unread = _bolts.TryGetProperty("unread", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Where(item => item.TryGetProperty("partId", out _))
                .Select(item => item.GetProperty("partId").GetInt32().ToString(CultureInfo.InvariantCulture)).ToArray()
            : [];
        var error = _bolts.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        return "bolt geometry was read incompletely" + (unread.Length > 0 ? " (unread parts " + string.Join(",", unread) + ")" : "")
            + (error != null ? " (" + error + ")" : "") + "; no bolt chain is created";
    }

    // Parts lying in the view plane, or nearly: the part's own X and Y axes both lie in it.
    // Without readable axes, a part thinner along the view depth than along either view axis.
    private int[] FaceOnPartIds() => _includedModelIds.Where(id => {
        var solid = GetPartSolidGeometrySnapshot(id);
        static double? OutOfPlane(double[] axis)
        {
            if (axis.Length < 3) return null;
            var length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
            return length <= 1e-9 ? null : Math.Abs(axis[2]) / length;
        }
        if (solid != null && OutOfPlane(solid.AxisX) is { } x && OutOfPlane(solid.AxisY) is { } y)
            return x <= DimensionPlacementSettings.FaceOnAxisOutOfPlaneTolerance
                && y <= DimensionPlacementSettings.FaceOnAxisOutOfPlaneTolerance;
        var points = solid?.Solid.Vertices
            .Where(vertex => vertex.Point.Length >= 3).Select(vertex => vertex.Point).ToArray();
        if (points is not { Length: > 0 }) return false;
        double Extent(int axis) => points.Max(point => point[axis]) - points.Min(point => point[axis]);
        var depth = Extent(2);
        return depth > 0 && depth < Extent(0) && depth < Extent(1);
    }).ToArray();

    // Parts reaching past the main part's end along the view depth (an end plate, a cap).
    // Unread depth says nothing, so such a part is not treated as an end part.
    private int[] EndPartIds(int mainId)
    {
        static (double Min, double Max)? Depth(PartSolidGeometryInViewResult? solid)
        {
            var depths = solid?.Solid.Vertices.Where(vertex => vertex.Point.Length >= 3)
                .Select(vertex => vertex.Point[2]).ToArray();
            return depths is { Length: > 0 } ? (depths.Min(), depths.Max()) : null;
        }
        if (Depth(GetPartSolidGeometrySnapshot(mainId)) is not { } main) return [];
        return _includedModelIds.Where(id => id != mainId
            && Depth(GetPartSolidGeometrySnapshot(id)) is { } part
            && (part.Min < main.Min - DimensionPlacementSettings.EndPartDepthToleranceViewUnits
                || part.Max > main.Max + DimensionPlacementSettings.EndPartDepthToleranceViewUnits)).ToArray();
    }

    /// <summary>The obsolete boltChains answer; the Bolt row of the chain preview replaces it.</summary>
    internal JsonElement BuildBoltPreview(IReadOnlyCollection<DimensionChainSide> sides, DimensionCoordinateSettings? coordinateSettings = null)
    {
        var settings = coordinateSettings ?? new DimensionCoordinateSettings();
        var selected = sides.Distinct().OrderBy(side => side).ToArray();
        var key = string.Join(",", selected) + ":" + settings.ToleranceMm.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        if (!_boltPreviews.TryGetValue(key, out var preview))
        {
            preview = Freeze(BoltDimensionChainPreview.Build(_bolts, _includedModelIds, selected,
                _partContours, settings));
            _boltPreviews.Add(key, preview);
        }
        return preview;
    }

    [Obsolete("Use a key from the Bolt row of the chain preview; boltProposal is kept only for placing one chosen bolt chain.")]
    internal double[] ResolveBoltProposal(string proposalId, int partId, string direction)
    {
        var side = ParseSide(direction);
        var axis = side.RunsAlongX() ? "X" : "Y";
        var preview = BuildBoltPreview((DimensionChainSide[])Enum.GetValues(typeof(DimensionChainSide)));
        foreach (var chain in preview.GetProperty("partChains").EnumerateArray())
        {
            if (chain.GetProperty("proposalId").GetString() != proposalId) continue;
            if (chain.GetProperty("state").GetString() != "Candidate")
                throw new ArgumentException("Bolt proposal is blocked: " + chain.GetProperty("reason").GetString());
            if (chain.GetProperty("partId").GetInt32() != partId)
                throw new ArgumentException("Bolt proposal does not belong to the selected included related part");
            if (chain.GetProperty("placementSide").GetString() != side.ToString())
                throw new ArgumentException("Bolt proposal placement side does not match the requested direction");
            return chain.GetProperty("points").EnumerateArray().SelectMany(point =>
                point.EnumerateArray().Select(coordinate => coordinate.GetDouble())).ToArray();
        }
        foreach (var group in preview.GetProperty("groups").EnumerateArray())
        {
            foreach (var chain in group.GetProperty("chains").EnumerateArray()
                .Concat(group.GetProperty("edgeChains").EnumerateArray()))
            {
                if (chain.GetProperty("proposalId").GetString() != proposalId) continue;
                if (chain.GetProperty("state").GetString() != "Candidate")
                    throw new ArgumentException("Bolt proposal is blocked: " + chain.GetProperty("reason").GetString());
                if (chain.GetProperty("axis").GetString() != axis)
                    throw new ArgumentException("Bolt proposal axis does not match the requested placement direction");
                if (!group.GetProperty("partCandidates").EnumerateArray().Any(id => id.GetInt32() == partId)
                    || (chain.TryGetProperty("partId", out var owner) && owner.GetInt32() != partId))
                    throw new ArgumentException("Bolt proposal does not belong to the selected included related part");
                var points = chain.GetProperty("points").EnumerateArray().SelectMany(point =>
                    (point.ValueKind == JsonValueKind.Array ? point : point.GetProperty("point"))
                    .EnumerateArray().Select(coordinate => coordinate.GetDouble())).ToArray();
                if (points.Length < 6) throw new ArgumentException("Bolt proposal needs at least two points");
                return points;
            }
        }
        throw new ArgumentException("Unknown boltProposal in this context; query boltChains again");
    }
}
