using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using Tekla.Structures.Model;
using TeklaMcpServer.Api.Diagnostics;
using TeklaMcpServer.Api.Drawing.Dimensions;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>One active drawing/view run, with separate snapshots for each exclusion scope.</summary>
public sealed partial class ViewDimensionContextProvider
{
    private readonly Func<string?> _drawingIdentity;
    private readonly Func<int, IReadOnlyList<PartExclusionRule>, IReadOnlyCollection<string>,
        IReadOnlyList<PartExclusionRule>, ViewDimensionContext> _read;
    private readonly Action _invalidateGeometry;
    private readonly Func<CreateDimensionRequest, double, CreateDimensionResult> _write;
    private readonly Func<int, GetDimensionsResult> _readDimensions;
    private readonly Func<IReadOnlyList<DimensionChainRepeats.Placed>> _readSheet;
    private readonly Action<string> _validateAttributes;
    private readonly Func<int, int, PartSolidGeometryInViewResult> _readContactSolid;
    // Deletes dimension sets by id and returns the ids it deleted (a batch that replaces a view).
    private readonly Func<IReadOnlyList<int>, IReadOnlyList<int>> _deleteDimensions;
    private readonly Dictionary<string, ViewDimensionContext> _contexts = new();
    private ViewContactsSnapshot? _contacts;
    private string? _drawing;
    private int? _view;

    public ViewDimensionContextProvider(Model model)
    {
        var reader = new TeklaViewDimensionContextReader(model);
        _drawingIdentity = reader.ActiveIdentity;
        _read = reader.Read;
        _readContactSolid = reader.ReadPartSolidGeometry;
        _invalidateGeometry = DrawingPartGeometryCache.InvalidateAll;
        _write = Write;
        _readDimensions = viewId => new TeklaDrawingDimensionsApi().GetDimensionFacts(viewId);
        _deleteDimensions = DeleteWithTekla;
        _readSheet = ReadSheet;
        _validateAttributes = file => { DimensionCreatePlacementHelper.CreateAttributes(file); };
    }

    internal ViewDimensionContextProvider(Func<string?> drawingIdentity,
        Func<int, IReadOnlyList<PartExclusionRule>, ViewDimensionContext> read, Action invalidateGeometry,
        Func<CreateDimensionRequest, double, CreateDimensionResult>? write = null,
        Func<int, int, PartSolidGeometryInViewResult>? readContactSolid = null,
        Func<int, GetDimensionsResult>? readDimensions = null,
        Action<string>? validateAttributes = null,
        Func<int, IReadOnlyList<PartExclusionRule>, IReadOnlyCollection<string>,
            IReadOnlyList<PartExclusionRule>, ViewDimensionContext>? referenceRead = null,
        Func<IReadOnlyList<DimensionChainRepeats.Placed>>? readSheet = null,
        Func<IReadOnlyList<int>, IReadOnlyList<int>>? deleteDimensions = null)
    {
        _deleteDimensions = deleteDimensions ?? DeleteWithTekla;
        _drawingIdentity = drawingIdentity;
        _read = referenceRead ?? ((id, rules, zones, referenceExclusions) => zones.Count == 0 ? read(id, rules)
            : throw new InvalidOperationException("Reference-zone reader is unavailable"));
        _invalidateGeometry = invalidateGeometry;
        _write = write ?? Write;
        _readDimensions = readDimensions ?? (viewId => new TeklaDrawingDimensionsApi().GetDimensionFacts(viewId));
        _readSheet = readSheet ?? (() => DimensionChainRepeats.FromSheet(_readDimensions(0)));
        _validateAttributes = validateAttributes ?? (file => { DimensionCreatePlacementHelper.CreateAttributes(file); });
        _readContactSolid = readContactSolid ?? ((viewId, modelId) =>
            throw new InvalidOperationException("Contact solid reader is unavailable"));
    }

    public void ObserveActiveDrawing()
    {
        var current = _drawingIdentity();
        if (current == _drawing) return;
        Clear();
        _drawing = current;
        _view = null;
    }

    private static IReadOnlyList<int> DeleteWithTekla(IReadOnlyList<int> ids) =>
        new TeklaDrawingDimensionsApi().DeleteDimensions(ids).Where(result => result.Deleted)
            .Select(result => result.DimensionId).ToArray();

    public ViewDimensionContext Get(int viewId, string? excludePrefixes = null,
        string? excludeMaterials = null, bool refresh = false, IReadOnlyCollection<string>? referenceZones = null,
        string? referenceExcludePrefixes = null, string? referenceExcludeMaterials = null)
    {
        ObserveActiveDrawing();
        if (_drawing == null) throw new InvalidOperationException("No drawing is currently open");
        if (refresh)
        {
            Clear();
        }
        ObserveView(viewId);
        var rules = Normalize(excludePrefixes, excludeMaterials);
        var zones = ReferenceZoneOutline.Normalize(referenceZones);
        // Independent from the panel's own exclusions: a part kept out of the measured layer by
        // `rules` (e.g. the frame, excluded so it is not counted as the cladding's own member) must
        // still be eligible as the reference layer. referenceRules only drops reference candidates
        // that are not real geometry at all (insulation, sealant), never the layer being measured.
        var referenceRules = Normalize(referenceExcludePrefixes, referenceExcludeMaterials);
        var key = JsonSerializer.Serialize(new {
            rules = rules.Select(r => new { r.Kind, r.Value }), zones,
            referenceRules = referenceRules.Select(r => new { r.Kind, r.Value })
        });
        if (_contexts.TryGetValue(key, out var cached))
        {
            PerfTrace.Write("api-geometry", "dimension_context_hit", 0, $"viewId={viewId}");
            AttachContacts(cached);
            return cached;
        }
        // Failed builds never enter the store. A later call can retry reading.
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var context = _read(viewId, rules, zones, referenceRules);
        _contexts.Add(key, context);
        AttachContacts(context);
        PerfTrace.Write("api-geometry", "dimension_context_build", timer.ElapsedMilliseconds, $"viewId={viewId}");
        return context;
    }

    /// <summary>Full details of the exact saved selection; never reads geometry or switches plan variant.</summary>
    public JsonElement GetPreviewPlanDetails(int viewId, string previewPlanId)
    {
        if (viewId <= 0 || string.IsNullOrWhiteSpace(previewPlanId))
            throw new ArgumentException("viewId and previewPlanId are required");
        ObserveActiveDrawing();
        if (_drawing == null || _view != viewId)
            throw new InvalidOperationException("Unknown or expired preview plan; read chains for this view again");
        foreach (var context in _contexts.Values)
            if (context.PreviewPlans.Find(previewPlanId) is { } plan)
            {
                DimensionPreviewPlans.RequireSameSheet(plan, _readSheet);
                return plan.Details();
            }
        throw new InvalidOperationException("Unknown or expired preview plan; read chains for this view again");
    }

    /// <summary>
    /// Every dimension on the sheet, read fresh, for the repeats of a chain read: the view context
    /// marks the chains that repeat one on the same view or a dimension already on the sheet.
    /// </summary>
    public IReadOnlyList<DimensionChainRepeats.Placed> ReadSheet()
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var sheet = DimensionChainRepeats.FromSheet(new TeklaDrawingDimensionsApi().GetDimensionFacts(null));
        PerfTrace.Write("api-dimensions", "chain_repeats_sheet", timer.ElapsedMilliseconds, $"dimensions={sheet.Count}");
        return sheet;
    }

    internal static JsonElement WithRepeats(JsonElement answer, IReadOnlyList<DimensionChainRepeats.Repeat> repeats)
    {
        var result = answer.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
        result["repeats"] = ProjectRepeats(repeats);
        return ViewDimensionContext.Freeze(result);
    }

    internal static object[] ProjectRepeats(IReadOnlyList<DimensionChainRepeats.Repeat> repeats) =>
        repeats.Select(r => {
            var row = new Dictionary<string, object?> { ["key"] = r.Key, ["reason"] = r.Reason };
            if (r.Of != null) row["of"] = r.Of;
            if (r.DimensionId != null) { row["dimensionId"] = r.DimensionId; row["viewId"] = r.ViewId; }
            return (object)row;
        }).ToArray();

    public void ObserveView(int viewId)
    {
        if (_view == viewId) return;
        Clear();
        _view = viewId;
    }

    public CreateDimensionResult Create(CreateDimensionRequest request)
    {
        var prepared = Prepare(request);
        var result = _write(prepared.Request, prepared.Distance);
        result.DistanceUsed = prepared.Distance;
        result.Placement = prepared.Placement;
        return result;
    }

    private PreparedDimensionWrite Prepare(CreateDimensionRequest request)
    {
        var paperGapMm = request.Distance.HasValue ? (double?)null
            : DimensionPlacementSettings.ResolvePaperGapMm(request.Row, request.PaperGapMm);
        var usePanelReference = request.UsePanelReference;
        if (!string.IsNullOrWhiteSpace(request.RuleSet))
            usePanelReference = TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(request.RuleSet) == "panel";
        ViewDimensionContext context;
        if (request.PointIds.Length > 0 || !string.IsNullOrWhiteSpace(request.ContextId))
        {
            if (string.IsNullOrWhiteSpace(request.ContextId) || request.PointIds.Length == 0)
                throw new ArgumentException("contextId and pointIds must be supplied together");
            if (request.Points.Length > 0)
                throw new ArgumentException("Supply either coordinates or contextId with pointIds, not both");
            if (!string.IsNullOrWhiteSpace(request.ExcludePrefixes) || !string.IsNullOrWhiteSpace(request.ExcludeMaterials))
                throw new ArgumentException("Exclusion filters are part of contextId; do not pass filters with point ids");

            context = RequireContext(request.ViewId, request.ContextId);
            if (!usePanelReference.HasValue && context.HasScopedReferenceGeometry)
                throw new ArgumentException("ruleSet (steel or panel) is required with pointIds from a reference-zone context");
            request.Points = context.ResolvePointIds(request.PointIds, request.Direction, usePanelReference == true);
        }
        else
        {
            context = request.Distance.HasValue ? null! : Get(request.ViewId, request.ExcludePrefixes, request.ExcludeMaterials);
        }

        var placement = request.Distance.HasValue ? null
            : context.Calculate(request.Direction, request.Points, paperGapMm,
                usePanelReference == true);
        var distance = request.Distance ?? placement!.Distance;
        return new PreparedDimensionWrite(request, distance, placement);
    }

    private sealed class PreparedDimensionWrite
    {
        public CreateDimensionRequest Request { get; }
        public double Distance { get; }
        public DimensionPlacementCalculation? Placement { get; }

        public PreparedDimensionWrite(CreateDimensionRequest request, double distance,
            DimensionPlacementCalculation? placement)
        {
            Request = request;
            Distance = distance;
            Placement = placement;
        }
    }

    private static CreateDimensionResult Write(CreateDimensionRequest request, double distance) =>
        new TeklaDrawingDimensionsApi().CreateDimension(request.ViewId, request.Points,
            request.Direction, distance, request.AttributesFile, request.DimensionType);

    private ViewDimensionContext RequireContext(int viewId, string contextId)
    {
        ObserveActiveDrawing();
        if (_drawing == null) throw new InvalidOperationException("No drawing is currently open");
        ObserveView(viewId);
        var context = _contexts.Values.FirstOrDefault(candidate =>
            StringComparer.Ordinal.Equals(candidate.ContextId, contextId))
            ?? throw new InvalidOperationException("Unknown or expired contextId; refresh the view context and retry");
        if (!context.IsComplete)
            throw new InvalidOperationException("Cannot create a dimension from pointIds in an incomplete view context; inspect diagnostics and refresh after fixing the source");
        return context;
    }

    private void Clear()
    {
        _contexts.Clear();
        _contacts = null;
        _invalidateGeometry();
    }

    private void AttachContacts(ViewDimensionContext context)
    {
        if (_contacts == null)
            _contacts = new ViewContactsSnapshot(context.ViewId, context.ContactModelIds,
                context.ContactSelectionUnread, modelId => _readContactSolid(context.ViewId, modelId));
        context.AttachContacts(_contacts);
    }

    internal static IReadOnlyList<PartExclusionRule> Normalize(string? prefixes, string? materials) =>
        PartExclusions.Parse(prefixes, materials)
            .Select(r => new { r.Kind, Value = r.Value.ToUpperInvariant() })
            .Distinct().OrderBy(r => r.Kind).ThenBy(r => r.Value, StringComparer.Ordinal)
            .Select(r => r.Kind == PartExclusionKind.Prefix
                ? PartExclusionRule.ByPrefix(r.Value) : PartExclusionRule.ByMaterial(r.Value)).ToArray();
}

internal sealed class TeklaViewDimensionContextReader(Model model)
{
    /// <summary>
    /// A timber layer drawing (drawing UDA ZONE) measures the parts of its own zone from the
    /// layer beneath: parts of any other zone leave the measured layer, and zone N-1 becomes
    /// the reference layer unless the caller named one. Zone 0 (the frame) stands alone.
    /// </summary>
    /// <summary>The plant writes the layer in Title 3 as "Zone = 1" when the drawing has no ZONE attribute.</summary>
    internal static string? ZoneFromTitle(string? title)
    {
        var match = System.Text.RegularExpressions.Regex.Match(title ?? string.Empty, @"\bzone\s*=\s*(\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static (IReadOnlyList<PartExclusionRule> Exclusions, IReadOnlyCollection<string> ReferenceZones) ZoneLayers(
        string? drawingZone, IReadOnlyList<PartExclusionRule> exclusions, IReadOnlyCollection<string> referenceZones)
    {
        var zone = drawingZone?.Trim();
        if (string.IsNullOrEmpty(zone)) return (exclusions, referenceZones);
        var rules = exclusions.Concat([PartExclusionRule.OutsideZone(zone!)]).ToArray();
        var reference = referenceZones.Count == 0 && int.TryParse(zone, System.Globalization.NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var number) && number > 0
            ? new[] { (number - 1).ToString(CultureInfo.InvariantCulture) } : referenceZones;
        return (rules, reference);
    }

    public string? ActiveIdentity()
    {
        var drawing = new DrawingHandler().GetActiveDrawing();
        if (drawing == null) return null;
        var id = drawing.GetIdentifier();
        return model.GetInfo().ModelPath + "|" + id.GUID + "|" + id.ID;
    }

    public ViewDimensionContext Read(int viewId, IReadOnlyList<PartExclusionRule> exclusions,
        IReadOnlyCollection<string> referenceZones, IReadOnlyList<PartExclusionRule> referenceExclusions)
    {
        var drawing = new DrawingHandler().GetActiveDrawing()
            ?? throw new InvalidOperationException("No drawing is currently open");
        var view = DrawingViewParts.FindView(drawing, viewId) ?? throw new ViewNotFoundException(viewId);
        var drawingZone = TeklaUserPropertyReader.ReadAsString(drawing, "ZONE");
        var layerZone = drawingZone.Read && !string.IsNullOrWhiteSpace(drawingZone.Value)
            ? drawingZone.Value : ZoneFromTitle(drawing.Title3);
        (exclusions, referenceZones) = ZoneLayers(layerZone, exclusions, referenceZones);
        if (!view.Select()) throw new InvalidOperationException("Cannot select view to capture dimension context");
        var cs = view.ViewCoordinateSystem;
        var display = view.DisplayCoordinateSystem;
        var scale = view.Attributes.Scale;
        var depth = ViewDepthWindow.Read(model, view);
        var outline = new TeklaDrawingStructuralOutlineApi(
            new TeklaDrawingPartRoleApi(model, new PartRoleClassifier(exclusions)),
            new TeklaDrawingAssemblyOutlineApi(model)).Get(viewId, referenceZones: referenceZones, exclusions: exclusions,
            referenceExclusions: referenceExclusions);
        var identities = outline.Included.Select(p => new { ModelId = p.ModelId, Guid = ObjectGuid(p.ModelId) }).ToArray();
        var assemblyGuid = drawing is AssemblyDrawing assembly && assembly.AssemblyIdentifier != null
            ? ObjectGuid(assembly.AssemblyIdentifier.ID) : null;
        var unresolved = identities.Where(p => p.Guid.Length == 0).Select(p => p.ModelId).ToArray();
        var drawingGuid = drawing.GetIdentifier().GUID;
        var source = new {
            drawingGuid = drawingGuid == Guid.Empty ? "" : drawingGuid.ToString(),
            drawingMark = drawing.Mark, drawingName = drawing.Name,
            drawingModified = drawing.ModificationDate.ToString("O", CultureInfo.InvariantCulture),
            // The plant's UDA on the drawing itself (never a report property/Title3 text).
            // A part whose own ZONE equals this one is this drawing's leading/measured
            // subject; any other read ZONE is context (e.g. the frame beneath an overlay).
            drawingZone = drawingZone.Value, drawingZoneKnown = drawingZone.Read,
            assemblyGuid, fromActiveSheetOnly = false,
            isComplete = drawingGuid != Guid.Empty && unresolved.Length == 0
                && (drawing is not AssemblyDrawing || !string.IsNullOrEmpty(assemblyGuid)),
            partsLabel = "included", parts = identities.Where(p => p.Guid.Length > 0).ToArray(),
            unresolvedPartIds = unresolved
        };
        var metadata = new {
            viewId, viewType = view.ViewType.ToString(), scale,
            viewCoordinates = new[] { cs.Origin.X, cs.Origin.Y, cs.Origin.Z, cs.AxisX.X, cs.AxisX.Y, cs.AxisX.Z, cs.AxisY.X, cs.AxisY.Y, cs.AxisY.Z },
            displayCoordinates = new[] { display.Origin.X, display.Origin.Y, display.Origin.Z, display.AxisX.X, display.AxisX.Y, display.AxisX.Z, display.AxisY.X, display.AxisY.Y, display.AxisY.Z },
            depthWindow = depth.Box, depthError = depth.Error,
            viewFrame = ViewFrame(view, scale),
            shortening = Shortening(view)
        };
        var boltApi = new TeklaDrawingBoltGeometryApi(model);
        var displayToGlobal = new TransformationPlane(display).TransformationMatrixToGlobal;
        var globalToView = new TransformationPlane(cs).TransformationMatrixToLocal;
        var bolts = ViewBoltGeometrySnapshot.Capture(viewId, outline.Included.Select(part => part.ModelId),
            partId => boltApi.GetPartBoltGeometryInView(viewId, partId, includeSolidBbox: false), depth.Box,
            point => {
                var local = globalToView.Transform(displayToGlobal.Transform(
                    new Tekla.Structures.Geometry3d.Point(point[0], point[1], point[2])));
                return new[] { local.X, local.Y, local.Z };
            }, outline.IsComplete, depth.Error);
        // Read once per context: an edited file takes effect on the next context (refresh=true); a
        // broken one is an error here, not other settings in silence.
        var boltSettings = BoltChainSettingsFile.Load(BoltChainSettingsFile.DefaultPath);
        var context = new ViewDimensionContext(viewId, scale, outline, exclusions, source, metadata, bolts, boltSettings);
        SaveCase(context.ToCase);
        return context;
    }

    /// <summary>
    /// Keeps what the context was built from for offline replay of the chain rules. One
    /// file per drawing, view and part selection, overwritten on every read; a failed
    /// write is traced and ignored.
    /// </summary>
    private static void SaveCase(Func<ViewDimensionContextCase> capture)
    {
        try
        {
            var path = ViewDimensionContextCaseStore.Save(ViewDimensionContextCaseStore.DefaultDirectory, capture());
            PerfTrace.Write("api-geometry", "dimension_context_case", 0, $"result=saved path={path}");
        }
        catch (Exception exception)
        {
            PerfTrace.Write("api-geometry", "dimension_context_case", 0,
                $"result=error type={exception.GetType().Name} message={exception.Message}");
        }
    }

    // The drawn frame of the view in its own coordinates: [minX, minY, maxX, maxY]. A sheet point
    // lies at (sheet - view origin) * scale. Null when the frame cannot be read or the view is shortened.
    private static double[]? ViewFrame(View view, double scale)
    {
        try
        {
            if (scale <= 0) return null;
            // A shortened view leaves stretches out, so a point's place on the sheet does not
            // follow from its coordinates: no frame there.
            var shortening = ViewShorteningAttributesReader.Read(view);
            if (shortening.CutParts || shortening.CutSkewParts) return null;
            var box = view.GetAxisAlignedBoundingBox();
            var origin = view.Origin;
            return [(box.MinPoint.X - origin.X) * scale, (box.MinPoint.Y - origin.Y) * scale,
                (box.MaxPoint.X - origin.X) * scale, (box.MaxPoint.Y - origin.Y) * scale];
        }
        catch { return null; }
    }

    // The view's shortening with its visible stretches, captured once with the context: a write
    // converts its distance through it, and a saved case replays the same shortening.
    private static object Shortening(View view)
    {
        try
        {
            var shortening = ViewShorteningAttributesReader.Read(view);
            var boxes = shortening.CutParts && !shortening.CutSkewParts
                ? DimensionTextBoxContextLoader.ReadVisibleAreaRestrictionBoxes(view)
                    .Select(box => new[] { box.MinPoint.X, box.MinPoint.Y, box.MaxPoint.X, box.MaxPoint.Y }).ToArray()
                : null;
            return ViewShortening.Capture(shortening.CutParts, shortening.CutSkewParts,
                shortening.SpaceBetweenCutPartsInViewCoordinates, boxes);
        }
        catch
        {
            return ViewShortening.Capture(true, false, 0, null);
        }
    }

    public PartSolidGeometryInViewResult ReadPartSolidGeometry(int viewId, int modelId) =>
        new TeklaDrawingPartSolidGeometryApi(model).GetPartSolidGeometryInView(viewId, modelId);

    private string ObjectGuid(int modelId)
    {
        try {
            var obj = model.SelectModelObject(new Tekla.Structures.Identifier(modelId));
            var guid = obj?.Identifier.GUID ?? Guid.Empty;
            return guid == Guid.Empty ? "" : guid.ToString();
        }
        catch { return ""; }
    }
}
