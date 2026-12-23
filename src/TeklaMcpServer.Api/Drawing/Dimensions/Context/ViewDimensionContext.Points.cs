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

// The points a chain may stand on, and the frame that limits them.
public sealed partial class ViewDimensionContext
{
    // Every point of the catalog a chain of this rule set resolves in: the dimension facts read
    // a part's extent from them.
    internal IEnumerable<DimensionPoint> CatalogPoints(bool usePanelReference)
    {
        EnsureChains();
        return (usePanelReference ? GetDimensionPointCatalog() : GetPanelDimensionPointCatalog()).AllPoints;
    }

    internal double[] ResolvePointIds(IEnumerable<string> pointIds, string direction, bool usePanelReference = true)
    {
        EnsureChains();
        return (usePanelReference ? GetDimensionPointCatalog() : GetPanelDimensionPointCatalog()).Resolve(pointIds, ParseSide(direction));
    }

    private (double X, double Y)[] ReferenceVertices()
    {
        if (_referenceVertices != null) return _referenceVertices;
        var reference = UsableReferenceGroup();
        return _referenceVertices = reference == null || _group.Extent == null ? []
            : ReferenceZoneOutline.VerticesForPanel(reference, _group.Extent);
    }

    private GeometryGroupExtent PanelReferenceExtent() =>
        _panelReferenceExtent ??= _group.Extent!.Include(ReferenceVertices());

    internal bool HasScopedReferenceGeometry => ReferenceVertices().Length > 0;

    private GeometryGroup? UsableReferenceGroup() => _referenceGroup is { Extent: not null }
        && _referenceGroup.Completeness.IsComplete ? _referenceGroup : null;

    // The catalog the steel preview reads; exposed so a test can run the rule with other settings.
    internal DimensionPointCatalog SteelCatalogForTests()
    {
        EnsureChains();
        return GetPanelDimensionPointCatalog();
    }

    private DimensionPointCatalog GetPanelDimensionPointCatalog()
    {
        if (_panelDimensionPointCatalog != null) return _panelDimensionPointCatalog;
        const double sameCoordinate = 0.01;
        return _panelDimensionPointCatalog = InFrame(
            DimensionPointCatalog.Build(_group.DimensionChains!).WithPartExtremes(_mainPartIds, sameCoordinate));
    }

    // The captured points as they are; the panel rules read these.
    private DimensionPointCatalog BaseCatalog() =>
        _baseDimensionPointCatalog ??= InFrame(DimensionPointCatalog.Build(_group.DimensionChains!));

    private DimensionPointCatalog InFrame(DimensionPointCatalog catalog) => ViewFrame() is { } frame
        ? catalog.Within(frame.MinX, frame.MaxX, frame.MinY, frame.MaxY) : catalog;

    // The view's frame on the sheet, in the coordinates of the captured points: [minX, minY,
    // maxX, maxY]. It is the drawn frame, annotations included, so it never cuts off a point the
    // view shows. The restriction box is not used for this: its X and Y limits can be narrower
    // than the drawn view (M.81 section H).
    private (double MinX, double MaxX, double MinY, double MaxY)? ViewFrame() => _viewFrame;

    private static (double MinX, double MaxX, double MinY, double MaxY)? ReadViewFrame(JsonElement metadata)
    {
        if (metadata.ValueKind != JsonValueKind.Object
            || !metadata.TryGetProperty("viewFrame", out var frame) || frame.ValueKind != JsonValueKind.Array
            || frame.GetArrayLength() != 4) return null;
        const double tolerance = 0.5;
        return (frame[0].GetDouble() - tolerance, frame[2].GetDouble() + tolerance,
            frame[1].GetDouble() - tolerance, frame[3].GetDouble() + tolerance);
    }

    // A part's thickness: its smallest size along its own axes.
    private IReadOnlyDictionary<int, double> PartThicknesses()
    {
        var result = new Dictionary<int, double>();
        foreach (var id in _includedModelIds)
        {
            var solid = GetPartSolidGeometrySnapshot(id);
            if (solid == null || solid.AxisX.Length < 3 || solid.AxisY.Length < 3) continue;
            double[] Unit(double[] axis)
            {
                var length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
                return length <= 1e-9 ? [] : [axis[0] / length, axis[1] / length, axis[2] / length];
            }
            var x = Unit(solid.AxisX);
            var y = Unit(solid.AxisY);
            if (x.Length == 0 || y.Length == 0) continue;
            double[] z = [x[1] * y[2] - x[2] * y[1], x[2] * y[0] - x[0] * y[2], x[0] * y[1] - x[1] * y[0]];
            var points = solid.Solid.Vertices.Where(vertex => vertex.Point.Length >= 3).Select(vertex => vertex.Point).ToArray();
            if (points.Length == 0) continue;
            double Size(double[] axis)
            {
                var along = points.Select(point => point[0] * axis[0] + point[1] * axis[1] + point[2] * axis[2]).ToArray();
                return along.Max() - along.Min();
            }
            result[id] = new[] { Size(x), Size(y), Size(z) }.Min();
        }
        return result;
    }

    private DimensionPointCatalog GetDimensionPointCatalog()
    {
        if (_dimensionPointCatalog != null) return _dimensionPointCatalog;
        var panel = BaseCatalog();
        var reference = UsableReferenceGroup();
        if (reference == null) return _dimensionPointCatalog = panel;
        if (reference.DimensionChains == null) CalcDimensionChains.Apply(reference);
        return _dimensionPointCatalog = panel.WithReference(DimensionPointCatalog.Build(reference.DimensionChains!), _group.Extent!,
            ReferenceVertices()).WithExtentSupports(PanelReferenceExtent());
    }
}
