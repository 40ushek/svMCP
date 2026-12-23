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

// Chains along tilted parts and short chains across the main part.
public sealed partial class ViewDimensionContext
{
    internal const string InclinedSide = "Inclined";
    private IReadOnlyList<InclinedChain>? _inclinedChains;

    /// <summary>A chain along a tilted part, ready to be written: points and offset are final.</summary>
    internal sealed class InclinedChain(int partId, double[] points, double[] segments, string direction, double distance,
        string side = InclinedSide, string kind = InclinedPartDimensionRule.Kind, int[]? attachedPartIds = null)
    {
        public int PartId { get; } = partId;
        /// <summary>Parts standing on this one that the chain locates as well.</summary>
        public int[] AttachedPartIds { get; } = attachedPartIds ?? [];
        /// <summary>Every part this chain locates: no other chain needs to.</summary>
        public IEnumerable<int> LocatedPartIds => new[] { PartId }.Concat(AttachedPartIds);
        public string Key => side + "-" + PartId.ToString(CultureInfo.InvariantCulture);
        /// <summary>Flat view coordinates [x0,y0,0, x1,y1,0, ...], ordered along the part.</summary>
        public double[] Points { get; } = points;
        public double[] Segments { get; } = segments;
        /// <summary>The offset direction as a 'dx,dy,dz' vector: from the points toward the line.</summary>
        public string Direction { get; } = direction;
        public double Distance { get; } = distance;

        public DimensionPreviewChain AsPreview() => new(Key, kind, Direction, "standard", [], Segments, false, null, Project());

        public object Project() => new {
            key = Key, direction = Direction, attributesFile = "standard", kind,
            partId = PartId, segments = Segments, distance = Distance,
            points = Enumerable.Range(0, Points.Length / 3).Select(i => new[] { Points[i * 3], Points[i * 3 + 1] }).ToArray(),
            incomplete = false
        };
    }

    // On a view with one resolved main part: the chains along its tilted parts. The offset puts the
    // line the default paper gap beyond the chain point farthest toward it.
    internal IReadOnlyList<InclinedChain> InclinedChains()
    {
        if (_inclinedChains != null) return _inclinedChains;
        if (!_complete || _mainPartIds.Length != 1 || _mainPartUnresolvedIds.Length > 0) return _inclinedChains = [];
        var evaluation = new DimensionRuleSet(new InclinedPartDimensionRule(new InclinedPartDimensionSettings(
                minimumSegmentViewUnits: DimensionPlacementSettings.MinimumChainSegmentViewUnits)))
            .Calculate(new DimensionRuleContext([], null, InclinedPartDimensionInput.FromGroup(_group, _mainPartIds[0])));
        return _inclinedChains = evaluation.Results.Select(result => {
            var normal = ((OutsideOutlineDimensionPlacement)result.Placement).OutwardNormal;
            return new InclinedChain(result.RequireDetails<InclinedPartDetails>().PartId,
                result.Points.SelectMany(point => new[] { point.X, point.Y, 0d }).ToArray(),
                result.Segments.ToArray(),
                string.Join(",", new[] { normal.X, normal.Y, 0d }.Select(value => value.ToString("R", CultureInfo.InvariantCulture))),
                DimensionPlacementSettings.DefaultPaperGapMm * Scale + result.RequireDetails<InclinedPartDetails>().AcrossSpan,
                attachedPartIds: result.RequireDetails<InclinedPartDetails>().AttachedPartIds);
        }).Where(InsideViewFrame).ToArray();
    }

    // These chains are built from the whole part, not from the point catalog the frame has cut:
    // one with a point the view does not show is not offered.
    private bool InsideViewFrame(InclinedChain chain) => ViewFrame() is not { } frame
        || Enumerable.Range(0, chain.Points.Length / 3).All(i =>
            chain.Points[i * 3] >= frame.MinX && chain.Points[i * 3] <= frame.MaxX
            && chain.Points[i * 3 + 1] >= frame.MinY && chain.Points[i * 3 + 1] <= frame.MaxY);

    internal const string LocalSide = "Local";
    private IReadOnlyList<InclinedChain>? _localChains;

    // Short chains across the main part next to single parts. A tilted part has its own chain; a
    // part with a slanted edge (a fin plate cut at an angle) is measured to its real corner across
    // the main part. The line stands the default paper gap past the part, toward its far end.
    internal IReadOnlyList<InclinedChain> LocalChains()
    {
        if (_localChains != null) return _localChains;
        if (!_complete || _mainPartIds.Length != 1 || _mainPartUnresolvedIds.Length > 0) return _localChains = [];
        var mainId = _mainPartIds[0];
        var inclined = InclinedChains().SelectMany(chain => chain.LocatedPartIds).ToArray();
        (double MinX, double MaxX, double MinY, double MaxY)? Box(int id, bool straightOnly)
        {
            var shapes = _group.Shapes.Where(shape => shape.ModelId == id && !shape.IsHole
                && shape.Shape.Kind == SolidContacts.PlanarShapeKind.Polygon).ToArray();
            if (shapes.Length == 0) return null;
            var points = shapes.SelectMany(shape => shape.Shape.Points).ToArray();
            if (straightOnly && shapes.Any(shape => Enumerable.Range(0, shape.Shape.Points.Count).Any(i => {
                    var a = shape.Shape.Points[i];
                    var b = shape.Shape.Points[(i + 1) % shape.Shape.Points.Count];
                    return Math.Abs(a.X - b.X) > 0.01 && Math.Abs(a.Y - b.Y) > 0.01;
                }))) return null;
            return (points.Min(p => p.X), points.Max(p => p.X), points.Min(p => p.Y), points.Max(p => p.Y));
        }
        var solid = GetPartSolidGeometrySnapshot(mainId);
        if (Box(mainId, straightOnly: false) is not { } main || solid == null) return _localChains = [];
        double[] Levels(int axis) => solid.Solid.Vertices.Where(vertex => vertex.Point.Length >= 3)
            .Select(vertex => Math.Round(vertex.Point[axis], 2)).Distinct().OrderBy(value => value).ToArray();
        var others = _includedModelIds.Where(id => id != mainId && !inclined.Contains(id)).ToArray();
        var parts = others.Select(id => (Id: id, Box: Box(id, straightOnly: false))).Where(part => part.Box.HasValue)
            .ToDictionary(part => part.Id, part => part.Box!.Value);
        // A part with a slanted edge: where along the main part its lowest and highest corners
        // across it stand; of several at one level, the one toward the part's far end, where the line is.
        var alongX = main.MaxX - main.MinX >= main.MaxY - main.MinY;
        var corners = parts.Keys.Where(id => Box(id, straightOnly: true) == null).ToDictionary(id => id, id => {
            var points = _group.Shapes.Where(shape => shape.ModelId == id && !shape.IsHole
                    && shape.Shape.Kind == SolidContacts.PlanarShapeKind.Polygon)
                .SelectMany(shape => shape.Shape.Points).Select(p => alongX ? (Along: p.X, Across: p.Y) : (Along: p.Y, Across: p.X)).ToArray();
            var (low, high) = (points.Min(p => p.Across), points.Max(p => p.Across));
            double At(double level) => points.Where(p => Math.Abs(p.Across - level) <= 0.01).Max(p => p.Along);
            return (LowAlong: At(low), HighAlong: At(high));
        });
        var evaluation = new DimensionRuleSet(new LocalPartDimensionRule(new LocalPartDimensionSettings(
                repeatGapViewUnits: DimensionPlacementSettings.LocalChainRepeatGapPaperMm * Scale)))
            .Calculate(new DimensionRuleContext([], null, new LocalPartDimensionInput(main, Levels(0), Levels(1), parts, corners)));
        var gap = DimensionPlacementSettings.DefaultPaperGapMm * Scale;
        var lines = new List<(double Nx, double Ny, double Line, double From, double To)>();
        return _localChains = evaluation.Results.Select(result => {
            var normal = ((OutsideOutlineDimensionPlacement)result.Placement).OutwardNormal;
            var distance = gap + result.RequireDetails<LocalPartDetails>().BaseOffset;
            return (Result: result, Normal: normal, Distance: distance,
                Line: result.Points[0].X * normal.X + result.Points[0].Y * normal.Y + distance);
        }).OrderBy(item => item.Line).Select(item => {
            // A line within one gap of a line already taken, whose span overlaps it, stands one gap
            // beyond that line: two parts at one place whose chains could not merge, or a
            // neighbour's chain, never share a line.
            var (normal, first) = (item.Normal, item.Result.Points[0]);
            var start = first.X * normal.X + first.Y * normal.Y;
            var along = item.Result.Points.Select(point => point.X * -normal.Y + point.Y * normal.X).ToArray();
            var (from, to) = (along.Min(), along.Max());
            var distance = item.Distance;
            while (lines.Where(line => Math.Abs(line.Nx - normal.X) < 1e-9 && Math.Abs(line.Ny - normal.Y) < 1e-9
                       && Math.Abs(line.Line - (start + distance)) < gap - DimensionPlacementSettings.VerificationToleranceViewUnits
                       && line.From <= to && from <= line.To)
                   .Select(line => (double?)line.Line).Max() is { } inTheWay)
                distance = inTheWay + gap - start;
            lines.Add((normal.X, normal.Y, start + distance, from, to));
            return new InclinedChain(item.Result.RequireDetails<LocalPartDetails>().PartId,
                item.Result.Points.SelectMany(point => new[] { point.X, point.Y, 0d }).ToArray(), item.Result.Segments.ToArray(),
                string.Join(",", new[] { normal.X, normal.Y, 0d }.Select(value => value.ToString("R", CultureInfo.InvariantCulture))),
                distance, LocalSide, LocalPartDimensionRule.Kind);
        }).Where(InsideViewFrame).ToArray();
    }
}
