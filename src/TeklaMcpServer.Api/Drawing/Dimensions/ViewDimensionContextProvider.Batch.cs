using System;
using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Drawing.Dimensions;

namespace TeklaMcpServer.Api.Drawing;

public sealed class CreateDimensionsBatchRequest
{
    public int ViewId { get; set; }
    public string ContextId { get; set; } = string.Empty;
    // Required (steel or panel) when an entry uses "preview": the same chain key exists in both
    // rule sets with different points, so a forgotten value must not silently resolve to steel.
    public string RuleSet { get; set; } = string.Empty;
    public string ChainView { get; set; } = "chain";
    public string? PreviewPlanId { get; set; }
    public List<BatchDimensionChain> Chains { get; set; } = [];
    /// <summary>Delete every dimension of the view, once every chain is resolved and checked, then
    /// write the chains as on an empty view.</summary>
    public bool Replace { get; set; }
}

public sealed class BatchDimensionChain
{
    // Accepted for older callers; batch placement assigns rows per side, ignoring this input.
    public int Row { get; set; } = 1;
    public string Key { get; set; } = string.Empty;
    public string? Preview { get; set; }
    public string? BoltProposal { get; set; }
    public int? PartId { get; set; }
    private string[]? _pointIds;
    internal bool PointIdsSpecified { get; private set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? PointIds {
        get => _pointIds;
        set { PointIdsSpecified = true; _pointIds = value; }
    }
    public string Direction { get; set; } = string.Empty;
    public double? Distance { get; set; }
    public double? PaperGapMm { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AttributesFile { get; set; }
    public string? DimensionType { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? AttributesFallback { get; set; }
    // Final view coordinates of a preview chain that carries its own points (an inclined chain).
    [System.Text.Json.Serialization.JsonIgnore]
    internal double[]? ResolvedPoints { get; set; }
    // The line the preview planned for a chain with its own points; kept unless the chain stands
    // past the outline, where it takes its row among the side's chains instead.
    [System.Text.Json.Serialization.JsonIgnore]
    internal double? PlannedDistance { get; set; }
    // The preview's chain kind ("overall", "location"...): the overall goes to the outermost row.
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? PreviewKind { get; set; }
    // A chain with its own points that takes a row beyond the outline (decided by the batch).
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool InRow { get; set; }
    internal int PointCount => ResolvedPoints != null ? ResolvedPoints.Length / 3 : PointIds?.Length ?? 0;
    internal bool Overall => string.Equals(PreviewKind, "overall", StringComparison.Ordinal);
}

public sealed class BatchDimensionItemResult
{
    public string Key { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? DimensionId { get; set; }
    public int? MergedIntoDimensionId { get; set; }
    public int? MatchingDimensionId { get; set; }
    public string? ActualDimensionType { get; set; }
    public string? RenderedLineStatus { get; set; }
    // Set only when the preview's default attributes file does not exist in this model and
    // the chain was written with this one instead.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AttributesFileUsed { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BoltGeometryVerification { get; set; }
    public string? Error { get; set; }
}

public sealed class BatchDimensionReadback
{
    public int Id { get; set; }
    public string TeklaDimensionType { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public double? LineAt { get; set; }
    public string LineAtSource { get; set; } = TeklaMcpServer.Shared.DimensionReadbackGeometry.LineAtSource;
    public double? From { get; set; }
    public double? To { get; set; }
    public double[] Segments { get; set; } = [];
}

public sealed class CreateDimensionsBatchResult
{
    public int ViewId { get; set; }
    public List<BatchDimensionItemResult> Chains { get; set; } = [];
    public List<BatchDimensionReadback> FinalDimensions { get; set; } = [];
    public string? FinalReadError { get; set; }
    /// <summary>The dimensions a replacing batch deleted before it wrote.</summary>
    public List<int> ReplacedDimensionIds { get; set; } = [];
    /// <summary>Set when the view's shortening could not be read: written as before, not checked.</summary>
    public string? ShorteningWarning { get; set; }
}

public sealed partial class ViewDimensionContextProvider
{
    public CreateDimensionsBatchResult CreateBatch(CreateDimensionsBatchRequest batch)
    {
        if (batch.ViewId <= 0 || string.IsNullOrWhiteSpace(batch.ContextId))
            throw new ArgumentException("viewId and contextId are required");
        if (batch.Chains is not { Count: > 0 and <= 32 })
            throw new ArgumentException("chains must contain 1 to 32 entries");
        var chains = ResolveBatchChains(batch);
        if (chains.Any(chain => string.IsNullOrWhiteSpace(chain.Key)) ||
            chains.Select(chain => chain.Key).Distinct(StringComparer.Ordinal).Count() != chains.Length)
            throw new ArgumentException("each chain needs a unique non-empty key");

        // Resolve every point and placement before the first drawing mutation.
        var prepared = chains.Select(chain => PrepareBatchChain(batch, chain, 1)).ToArray();
        var before = _readDimensions(batch.ViewId);
        // A replacing batch places its chains as on an empty view; the old ones go after every check.
        var replaced = batch.Replace ? before : null;
        if (replaced != null) before = new GetDimensionsResult();
        // Lines are decided in model coordinates; distances on the sheet are converted at this one
        // boundary: in, for a dimension already there; out, for every write (ROADMAP_SHORTENING).
        var shortening = RequireContext(batch.ViewId, batch.ContextId).Shortening;
        // Skewed cuts do not split into independent X and Y: no chain's line can be shown to be
        // unaffected, so none is written.
        if (shortening.State == ViewShortening.Unsupported)
            throw new ArgumentException("View shortening with skewed cuts is not supported: the line positions of "
                + string.Join(", ", chains.Select(chain => chain.Key)) + " cannot be checked; nothing was written");
        PlaceLines(batch, prepared, before, shortening);
        ConvertToSheet(prepared, shortening);
        var result = new CreateDimensionsBatchResult { ViewId = batch.ViewId, ShorteningWarning = shortening.Warning };
        if (replaced != null) DeleteReplaced(replaced, result);
        WriteChains(prepared, before, result);
        ReadBack(prepared, result);
        return result;
    }

    // Decides the line of every chain, in model coordinates.
    private void PlaceLines(CreateDimensionsBatchRequest batch, PreparedBatchChain[] prepared,
        GetDimensionsResult before, ViewShortening shortening)
    {
        // A chain with its own points already on the sheet keeps the line it stands on, wherever an
        // earlier batch put it: found before its line is decided, so a repeated batch retains it
        // instead of writing it again on its planned line.
        for (var i = 0; i < prepared.Length; i++)
            if (prepared[i].Chain.ResolvedPoints != null && !prepared[i].Chain.Distance.HasValue
                && FindMatching(before, prepared[i].Write, contained: false, ignoreDistance: true, requireUnique: true) is { } onSheet)
            {
                prepared[i].Chain.PlannedDistance = shortening.ToModel(prepared[i].Write.Request.Points,
                    prepared[i].Write.Request.Direction, onSheet.Item.Distance);
                prepared[i] = PrepareBatchChain(batch, prepared[i].Chain, 1);
            }
        foreach (var entry in prepared) entry.Chain.InRow = TakesRow(batch, entry.Chain, before);
        // The lines of the chains that keep their own distance (local, inclined, bolt lines beside
        // their group, given ones) or their own paper gap: a chain in a row never lands on one of them.
        var taken = prepared.Where(entry => KeepsLine(entry.Chain) || entry.Chain.PaperGapMm.HasValue)
            .Select(entry => LineOf(entry.Write, Side(entry.Chain.Direction))).Where(line => line != null)
            .Select(line => line!.Value).ToList();
        var rows = new Dictionary<string, int>();
        // Rows per side by one rule, whatever order the request lists the keys in.
        foreach (var i in DimensionRowOrder.Order(prepared, entry => entry.Chain.PointCount, entry => entry.Chain.Overall))
        {
            var entry = prepared[i];
            var side = Side(entry.Chain.Direction);
            // A chain with its own offset takes no row: its line is among the taken ones.
            if (KeepsLine(entry.Chain) || entry.Chain.PaperGapMm.HasValue) continue;
            rows.TryGetValue(side, out var row);
            rows[side] = ++row;

            var existing = FindMatching(before, entry.Write, contained: false,
                ignoreDistance: true, requireUnique: true);
            if (existing != null)
            {
                entry.Write = new PreparedDimensionWrite(entry.Write.Request,
                    shortening.ToModel(entry.Write.Request.Points, entry.Write.Request.Direction, existing.Value.Item.Distance), null);
                continue;
            }
            if (before.Groups.Any(group => GroupSide(group) == side && group.Items.Count > 0))
                throw new ArgumentException($"Chain '{entry.Chain.Key}': new chains on occupied {side} require paperGapMm or distance");
            prepared[i] = PrepareBatchChain(batch, entry.Chain, row);
            // Out by one row while a line with its own distance lies within one row of it on the
            // same side and their spans overlap; the rows after it follow. One row is one paper gap,
            // not the whole offset of the current row. A taken line blocks at most two rows, so a
            // free row comes within 2 x lines + 1 moves; past that the batch is refused before any
            // write rather than written onto a taken line.
            bool InTheWay(PreparedDimensionWrite write) => write.Placement is { } placement
                && LineOf(write, side) is { } line
                && taken.Any(other => other.Side == side
                    && Math.Abs(other.Line - line.Line) < DimensionPlacementSettings.DefaultPaperGapMm * placement.ViewScale - 1e-6
                    && other.From <= line.To && line.From <= other.To);
            for (var moved = 0; InTheWay(prepared[i].Write); moved++)
            {
                if (moved > 2 * taken.Count)
                    throw new ArgumentException($"Chain '{entry.Chain.Key}': no free row on {side} clear of the chains with their own distance");
                rows[side] = ++row;
                prepared[i] = PrepareBatchChain(batch, entry.Chain, row);
            }
        }
    }

    // The one conversion of the decided lines to sheet distances; refuses the batch when one is not valid.
    private static void ConvertToSheet(PreparedBatchChain[] prepared, ViewShortening shortening)
    {
        // Tekla draws the line at the first point's drawn place plus the distance, on the sheet.
        // Every distance is converted and checked before the first write: a line chosen in model
        // coordinates may land in or beyond a cut, and a distance that is no longer a valid offset
        // (its sign changed, or nothing is left of it) is refused, never turned around. A valid one
        // still does not prove the line stands outside a cut.
        foreach (var entry in prepared)
            entry.Write = new PreparedDimensionWrite(entry.Write.Request,
                shortening.ToSheet(entry.Write.Request.Points, entry.Write.Request.Direction, entry.Write.Distance),
                entry.Write.Placement);
        var invalid = prepared.Where(entry => !DimensionWriteProtocol.Finite(entry.Write.Distance)
            || entry.Write.Distance <= DimensionPlacementSettings.MinimumDistanceViewUnits).ToArray();
        if (invalid.Length > 0)
            throw new ArgumentException(string.Join("; ", invalid.Select(entry =>
                $"Chain '{entry.Chain.Key}': after the shortening conversion the offset is not valid "
                + $"({entry.Write.Distance.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}); "
                + "the line's place relative to a cut is ambiguous")) + "; nothing was written");
    }

    private void DeleteReplaced(GetDimensionsResult replaced, CreateDimensionsBatchResult result)
    {
        var ids = replaced.Groups.SelectMany(group => group.Items).Select(item => item.Id).Distinct().ToArray();
        result.ReplacedDimensionIds = ids.Length == 0 ? [] : _deleteDimensions(ids).ToList();
        var kept = ids.Except(result.ReplacedDimensionIds).ToArray();
        if (kept.Length > 0)
            throw new InvalidOperationException("Could not delete dimensions " + string.Join(",", kept)
                + "; deleted " + string.Join(",", result.ReplacedDimensionIds) + "; nothing was written");
    }

    // Writes the chains in the request order; after a failure the rest are skipped.
    private void WriteChains(PreparedBatchChain[] prepared, GetDimensionsResult before, CreateDimensionsBatchResult result)
    {
        var stopped = false;

        foreach (var entry in prepared)
        {
            var item = new BatchDimensionItemResult { Key = entry.Chain.Key,
                AttributesFileUsed = entry.Chain.AttributesFallback,
                BoltGeometryVerification = entry.Chain.BoltProposal == null ? null
                    : "explicitly selected provisional proposal; bolt-plane orientation, visibility and section clipping are unverified" };
            result.Chains.Add(item);
            if (stopped)
            {
                item.Status = "skipped";
                item.Error = "An earlier chain failed; inspect the drawing before retrying";
                continue;
            }

            var existing = FindMatching(before, entry.Write, contained: false);
            if (existing != null)
            {
                item.Status = "retained";
                item.DimensionId = existing.Value.Item.Id;
                continue;
            }

            try
            {
                var write = _write(entry.Write.Request, entry.Write.Distance);
                item.DimensionId = write.DimensionId > 0 ? write.DimensionId : null;
                item.RenderedLineStatus = write.WriteState?.RenderedLine?.Status;
                if (!write.Created)
                {
                    item.Status = "failed";
                    item.Error = write.Error ?? "Dimension creation did not complete";
                    stopped = true;
                }
                else item.Status = "pendingReadback";
            }
            catch (Exception ex)
            {
                item.Status = "failed";
                item.Error = ex.Message;
                stopped = true;
            }
        }
    }

    // What really stands on the sheet after the write decides the status of every chain.
    private void ReadBack(PreparedBatchChain[] prepared, CreateDimensionsBatchResult result)
    {
        try
        {
            var after = _readDimensions(result.ViewId);
            result.FinalDimensions = ProjectReadback(after);
            var finalItems = after.Groups.SelectMany(group => group.Items).ToList();
            for (var i = 0; i < prepared.Length; i++)
            {
                var item = result.Chains[i];
                if (item.Status is not ("pendingReadback" or "retained")) continue;
                ResolveStatus(item, prepared[i].Write, after, finalItems);
            }
        }
        catch (Exception ex)
        {
            result.FinalReadError = ex.Message;
            foreach (var item in result.Chains.Where(item => item.Status == "pendingReadback"))
            {
                item.Status = "uncertain";
                item.Error = "Final drawing read-back failed; inspect the view before retrying";
            }
        }
    }

    private static void ResolveStatus(BatchDimensionItemResult item, PreparedDimensionWrite write,
        GetDimensionsResult after, List<DimensionItemInfo> finalItems)
    {
        var survivingItem = item.DimensionId.HasValue
            ? finalItems.FirstOrDefault(final => final.Id == item.DimensionId.Value) : null;
        if (survivingItem != null)
        {
            item.ActualDimensionType = survivingItem.TeklaDimensionType;
            var requestedType = DimensionCreatePlacementHelper
                .ParseDimensionType(write.Request.DimensionType)?.ToString();
            if (requestedType != null && !string.Equals(requestedType,
                survivingItem.TeklaDimensionType, StringComparison.OrdinalIgnoreCase))
            {
                item.Status = "uncertain";
                item.Error = "Dimension remains, but its Tekla dimension type differs from the requested type";
            }
            else if (item.Status == "pendingReadback") item.Status = "created";
            return;
        }
        var merged = FindMatching(after, write, contained: true);
        if (merged != null)
        {
            item.Status = "merged";
            item.MergedIntoDimensionId = merged.Value.Item.Id;
            item.ActualDimensionType = merged.Value.Item.TeklaDimensionType;
            item.Error = "No separate dimension remains after Tekla merged this chain";
        }
        else
        {
            var otherType = FindMatching(after, write, contained: true,
                requireRequestedType: false);
            if (otherType != null)
            {
                item.Status = "uncertain";
                item.MatchingDimensionId = otherType.Value.Item.Id;
                item.ActualDimensionType = otherType.Value.Item.TeklaDimensionType;
                item.Error = "No separate dimension remains; matching geometry has a different " +
                    "Tekla dimension type. Inspect the view to confirm whether Tekla merged this chain";
            }
            else
            {
                item.Status = Axis(write.Request.Direction) == null
                    ? "uncertain" : "failed";
                item.Error = item.Status == "uncertain"
                    ? "Inclined dimension has no separate ID in the final read-back; inspect the view before retrying"
                    : "Dimension is absent from the final drawing read-back";
            }
        }
    }

    // A chain keeps its own line when the caller gave a distance, or when it carries its own points
    // and does not stand past the outline (a local or inclined chain, bolt lines beside their group).
    private static bool KeepsLine(BatchDimensionChain chain) =>
        chain.Distance.HasValue || chain.ResolvedPoints != null && !chain.InRow;

    // A chain with its own points takes a row beyond the outline where the preview planned its line
    // there already: on an axis side, at least as far out as the first row, and on a side the sheet
    // has no dimensions on yet (there the planned line stays, as before).
    private bool TakesRow(CreateDimensionsBatchRequest batch, BatchDimensionChain chain, GetDimensionsResult before)
    {
        if (chain.ResolvedPoints == null || chain.Distance.HasValue || chain.PlannedDistance is not { } planned
            || Axis(chain.Direction) == null) return false;
        var side = Side(chain.Direction);
        if (before.Groups.Any(group => GroupSide(group) == side && group.Items.Count > 0)) return false;
        return planned >= FromFirstPoint(RowPlacement(batch, chain, 1), chain) - DimensionPlacementSettings.VerificationToleranceViewUnits;
    }

    // The outline placement measures from the point with the smallest coordinate along the chain;
    // Tekla offsets the line from the first point written, which for a chain with its own points
    // may be the other end (a position chain of a member drawn the other way). Same line, offset
    // from the first point.
    internal static double FromFirstPoint(DimensionPlacementCalculation placement, BatchDimensionChain chain)
    {
        var side = Side(chain.Direction);
        var across = side is "Top" or "Bottom" ? chain.ResolvedPoints![1] : chain.ResolvedPoints![0];
        return side is "Top" or "Right" ? placement.TargetLineCoordinate - across : across - placement.TargetLineCoordinate;
    }

    // A preview chain with its own points names its side as a vector; the outline placement takes
    // the side's name.
    private DimensionPlacementCalculation RowPlacement(CreateDimensionsBatchRequest batch, BatchDimensionChain chain, int row) =>
        RequireContext(batch.ViewId, batch.ContextId).Calculate(Side(chain.Direction) switch {
                "Top" => "horizontal", "Bottom" => "horizontal-down", "Left" => "vertical-left", _ => "vertical" },
            chain.ResolvedPoints!,
            DimensionPlacementSettings.ResolvePaperGapMm(row, chain.PaperGapMm),
            !string.IsNullOrWhiteSpace(batch.RuleSet)
                && TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(batch.RuleSet) == "panel");

    private BatchDimensionChain[] ResolveBatchChains(CreateDimensionsBatchRequest batch)
    {
        var references = batch.Chains.Where(chain => chain?.Preview != null).ToArray();
        if (references.Length > 0 && string.IsNullOrWhiteSpace(batch.RuleSet))
            throw new ArgumentException("ruleSet (steel or panel) is required when an entry uses preview; pass the one used to read the preview");
        var ruleSet = TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(
            string.IsNullOrWhiteSpace(batch.RuleSet) ? "steel" : batch.RuleSet);
        var chainView = TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeChainView(batch.ChainView);
        if (batch.Chains.Any(chain => chain == null))
            throw new ArgumentException("chains cannot contain null entries");
        if (references.Any(chain => string.IsNullOrWhiteSpace(chain.Preview) || chain.PointIdsSpecified ||
                !string.IsNullOrEmpty(chain.Direction)))
            throw new ArgumentException("A preview reference cannot include pointIds or direction and needs a non-empty preview key");
        if (references.Select(chain => chain.Preview).Distinct(StringComparer.Ordinal).Count() != references.Length)
            throw new ArgumentException("Each preview chain may only be referenced once");
        ValidateBoltReferences(batch.Chains);
        if (references.Length == 0) return batch.Chains.Select(WithBoltKey).ToArray();

        var context = RequireContext(batch.ViewId, batch.ContextId);
        var plan = context.PreviewPlans.Require(batch.PreviewPlanId, ruleSet, chainView);
        var preview = IndexPreviewChains(plan.Rows, references.Select(chain => chain.Preview!));
        var resolved = batch.Chains.Select(chain => {
            if (chain.Preview == null) return WithBoltKey(chain);
            if (!preview.TryGetValue(chain.Preview, out var selected))
                throw new ArgumentException($"Unknown preview chain '{chain.Preview}' for ruleSet={ruleSet}, chainView={chainView}");
            // A chain marked not to be created (a refused bolt chain, a repeat whose row is already
            // given to the bolt lines) refuses the whole batch before any write, whatever its points.
            if (selected.TryGetProperty("incomplete", out var incomplete) && incomplete.ValueKind == System.Text.Json.JsonValueKind.True)
                throw new ArgumentException($"Preview chain '{chain.Preview}' is not to be created" +
                    (selected.TryGetProperty("incompleteReason", out var why) && why.ValueKind == System.Text.Json.JsonValueKind.String
                        ? ": " + why.GetString() : ""));
            // An inclined or a local chain carries its own points, offset vector and distance.
            if (selected.TryGetProperty("points", out _) && selected.TryGetProperty("distance", out _))
            {
                if (chain.PaperGapMm.HasValue)
                    throw new ArgumentException($"Preview chain '{chain.Preview}' carries its own offset: give distance, not paperGapMm");
                return new BatchDimensionChain {
                    Key = string.IsNullOrWhiteSpace(chain.Key) ? chain.Preview : chain.Key,
                    Direction = selected.GetProperty("direction").GetString()!,
                    AttributesFile = chain.AttributesFile ?? selected.GetProperty("attributesFile").GetString()!,
                    Distance = chain.Distance, PlannedDistance = selected.GetProperty("distance").GetDouble(),
                    PreviewKind = Kind(selected), DimensionType = chain.DimensionType,
                    ResolvedPoints = selected.GetProperty("points").EnumerateArray()
                        .SelectMany(point => new[] { point[0].GetDouble(), point[1].GetDouble(), 0d }).ToArray()
                };
            }
            var ids = selected.GetProperty("pointIds").EnumerateArray().Select(id => id.GetString()!).ToArray();
            if (ids.Length < 2)
                throw new ArgumentException($"Preview chain '{chain.Preview}' needs at least two pointIds" +
                    (selected.TryGetProperty("incompleteReason", out var reason) ? ": " + reason.GetString() : ""));
            var defaultAttributes = PreviewAttributes(selected, out var fallback);
            return new BatchDimensionChain {
                Key = string.IsNullOrWhiteSpace(chain.Key) ? chain.Preview : chain.Key,
                PointIds = ids, Direction = selected.GetProperty("direction").GetString()!,
                AttributesFile = chain.AttributesFile ?? defaultAttributes,
                AttributesFallback = chain.AttributesFile == null ? fallback : null,
                Distance = chain.Distance, PaperGapMm = chain.PaperGapMm, DimensionType = chain.DimensionType,
                PreviewKind = Kind(selected)
            };
        }).ToArray();
        DimensionPreviewPlans.RequireSameSheet(plan, _readSheet);
        return resolved;
    }

    private static string? Kind(System.Text.Json.JsonElement chain) =>
        chain.TryGetProperty("kind", out var kind) && kind.ValueKind == System.Text.Json.JsonValueKind.String ? kind.GetString() : null;

    // The preview names a default attributes file per chain kind ("overall" for an overall).
    // A model without that file gets the standard one instead of a refused batch; a file the
    // caller named explicitly is never replaced.
    private string PreviewAttributes(System.Text.Json.JsonElement chain, out string? fallback)
    {
        var file = chain.GetProperty("attributesFile").GetString()!;
        fallback = null;
        if (StringComparer.OrdinalIgnoreCase.Equals(file, "standard")) return file;
        try { _validateAttributes(file); return file; }
        catch (InvalidOperationException) { return fallback = "standard"; }
    }

    // Legacy keys address one chain. Multiple proposals per key are valid in a diagnostic
    // plan, but cannot be resolved by this reference form and must fail before any write.
    internal static IReadOnlyDictionary<string, System.Text.Json.JsonElement> IndexPreviewChains(
        System.Text.Json.JsonElement rows, IEnumerable<string> requestedKeys)
    {
        var requested = new HashSet<string>(requestedKeys, StringComparer.Ordinal);
        if (requested.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Requested preview keys must be non-empty");
        var groups = rows.EnumerateArray().SelectMany(row => row.GetProperty("chains").EnumerateArray())
            .Where(chain => requested.Contains(chain.GetProperty("key").GetString()!))
            .GroupBy(chain => chain.GetProperty("key").GetString(), StringComparer.Ordinal).ToArray();
        var ambiguous = groups.Where(group => group.Count() > 1).Select(group => group.Key)
            .OrderBy(key => key, StringComparer.Ordinal).ToArray();
        if (ambiguous.Length > 0)
            throw new ArgumentException("Ambiguous preview keys: " + string.Join(",", ambiguous)
                + ". Legacy preview references require exactly one chain per key.");
        return groups.ToDictionary(group => group.Key!, group => group.Single(), StringComparer.Ordinal);
    }

    private static void ValidateBoltReferences(IEnumerable<BatchDimensionChain> chains)
    {
        var bolts = chains.Where(chain => chain.BoltProposal != null).ToArray();
        if (bolts.Any(chain => string.IsNullOrWhiteSpace(chain.BoltProposal) || chain.Preview != null
            || chain.PointIdsSpecified || chain.PartId is not > 0 || string.IsNullOrWhiteSpace(chain.Direction)))
            throw new ArgumentException("boltProposal requires partId and direction, and cannot include preview or pointIds");
        if (bolts.Select(chain => chain.BoltProposal).Distinct(StringComparer.Ordinal).Count() != bolts.Length)
            throw new ArgumentException("Each bolt proposal may only be referenced once in a batch");
        if (chains.Any(chain => chain.BoltProposal == null && chain.PartId.HasValue))
            throw new ArgumentException("partId is only supported with boltProposal");
    }

    private static BatchDimensionChain WithBoltKey(BatchDimensionChain chain) =>
        chain.BoltProposal == null ? chain : new BatchDimensionChain {
            Key = string.IsNullOrWhiteSpace(chain.Key) ? chain.BoltProposal : chain.Key,
            BoltProposal = chain.BoltProposal, PartId = chain.PartId, Direction = chain.Direction,
            Distance = chain.Distance, PaperGapMm = chain.PaperGapMm,
            AttributesFile = chain.AttributesFile, DimensionType = chain.DimensionType
        };

    private PreparedBatchChain PrepareBatchChain(CreateDimensionsBatchRequest batch, BatchDimensionChain chain, int row)
    {
        if (chain.BoltProposal == null && chain.ResolvedPoints == null && (chain.PointIds is not { Length: >= 2 } || chain.PointIds.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException($"Chain '{chain.Key}' needs at least two pointIds");
        if (string.IsNullOrWhiteSpace(chain.Direction))
            throw new ArgumentException($"Chain '{chain.Key}' needs a direction");
        if (chain.Distance.HasValue && chain.PaperGapMm.HasValue)
            throw new ArgumentException($"Chain '{chain.Key}' must use distance or paperGapMm, not both");
        if (chain.PaperGapMm.HasValue &&
            (!DimensionWriteProtocol.Finite(chain.PaperGapMm.Value) || chain.PaperGapMm.Value < 0))
            throw new ArgumentException($"Chain '{chain.Key}' has an invalid paperGapMm");

        DimensionCreatePlacementHelper.ResolveDirection(chain.Direction);
        _ = DimensionCreatePlacementHelper.ParseDimensionType(chain.DimensionType);
        _validateAttributes(chain.AttributesFile ?? "standard");
        var request = new CreateDimensionRequest {
            ViewId = batch.ViewId, ContextId = batch.ContextId,
            PointIds = chain.PointIds ?? [], Direction = chain.Direction,
            Distance = chain.Distance, PaperGapMm = chain.PaperGapMm,
            AttributesFile = chain.AttributesFile ?? "standard", DimensionType = chain.DimensionType, Row = row,
            UsePanelReference = chain.BoltProposal != null ? false : string.IsNullOrWhiteSpace(batch.RuleSet) ? null
                : TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(batch.RuleSet) == "panel"
        };
        PreparedDimensionWrite write;
        if (chain.BoltProposal != null)
        {
            var context = RequireContext(batch.ViewId, batch.ContextId);
#pragma warning disable CS0618 // The obsolete boltProposal entry stays working until its removal is decided.
            request.Points = context.ResolveBoltProposal(chain.BoltProposal, chain.PartId!.Value, chain.Direction);
#pragma warning restore CS0618
            var placement = chain.Distance.HasValue ? null : context.Calculate(chain.Direction, request.Points,
                DimensionPlacementSettings.ResolvePaperGapMm(row, chain.PaperGapMm));
            write = new PreparedDimensionWrite(request, chain.Distance ?? placement!.Distance, placement);
        }
        else if (chain.ResolvedPoints != null)
        {
            request.ContextId = string.Empty;
            request.Points = chain.ResolvedPoints;
            // In a row it is placed as every chain of its side is; otherwise on its own line.
            var placement = chain.InRow ? RowPlacement(batch, chain, row) : null;
            write = new PreparedDimensionWrite(request,
                chain.Distance ?? (placement != null ? FromFirstPoint(placement, chain) : chain.PlannedDistance!.Value), placement);
        }
        else write = Prepare(request);
        var error = DimensionWriteProtocol.Validate(request.Points, write.Distance);
        if (error != null) throw new ArgumentException($"Chain '{chain.Key}': {error}");
        return new PreparedBatchChain(chain, write);
    }

    private sealed class PreparedBatchChain
    {
        public BatchDimensionChain Chain { get; }
        public PreparedDimensionWrite Write { get; set; }

        public PreparedBatchChain(BatchDimensionChain chain, PreparedDimensionWrite write)
        {
            Chain = chain;
            Write = write;
        }
    }

    private static (DimensionGroupInfo Group, DimensionItemInfo Item)? FindMatching(
        GetDimensionsResult snapshot, PreparedDimensionWrite write, bool contained,
        bool requireRequestedType = true, bool ignoreDistance = false, bool requireUnique = false)
    {
        (DimensionGroupInfo Group, DimensionItemInfo Item)? match = null;
        var axis = Axis(write.Request.Direction);
        // An inclined chain is matched by all of its points only: what a merged one looks like is unknown.
        if (axis == null && contained) return null;
        var requestedTeklaType = DimensionCreatePlacementHelper.ParseDimensionType(write.Request.DimensionType)?.ToString();
        foreach (var group in snapshot.Groups)
        {
            if (axis == null ? !SameInclination(write.Request.Direction, group)
                : !string.Equals(group.DimensionType, axis, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var item in group.Items)
            {
                if (!SamePoints(write.Request.Points, item.PointList, contained)) continue;
                if (axis != null && !SameSide(write, item, axis)) continue;
                if (requireRequestedType && requestedTeklaType != null && !string.Equals(item.TeklaDimensionType,
                    requestedTeklaType, StringComparison.OrdinalIgnoreCase)) continue;
                if (!contained && !ignoreDistance && Math.Abs(item.Distance - write.Distance) > 1) continue;
                if (requireUnique && match != null)
                    throw new ArgumentException("Several existing dimensions match this chain; specify paperGapMm or distance");
                match = (group, item);
                if (!requireUnique) return match;
            }
        }
        return match;
    }

    // An inclined dimension on the sheet that measures along the chain's own line. Its side cannot be
    // told: no reference line is calculated for an inclined dimension.
    private static bool SameInclination(string direction, DimensionGroupInfo group)
    {
        if (group.DimensionType is "Horizontal" or "Vertical") return false;
        if (group.Direction is not { } line) return true;
        var offset = DimensionCreatePlacementHelper.ResolveDirection(direction);
        var lengths = Math.Sqrt((offset.X * offset.X + offset.Y * offset.Y) * (line.X * line.X + line.Y * line.Y));
        return lengths > 1e-9 && Math.Abs(offset.X * line.X + offset.Y * line.Y) / lengths <= 0.01;
    }

    private static string Side(string direction)
    {
        var vector = DimensionCreatePlacementHelper.ResolveDirection(direction);
        return Axis(direction) == "Horizontal" ? (vector.Y > 0 ? "Top" : "Bottom")
            : Axis(direction) == "Vertical" ? (vector.X > 0 ? "Right" : "Left") : "Unknown";
    }

    // Where a chain's dimension line stands: Tekla measures the distance from the first point
    // written, outward on the side, as the bolt rows do (a position chain of a member drawn the
    // other way starts at its far end, not at its smallest coordinate); and the span the line
    // covers along the chain.
    private static (string Side, double Line, double From, double To)? LineOf(PreparedDimensionWrite write, string side)
    {
        var points = write.Request.Points;
        if (points == null || points.Length < 6 || side is not ("Top" or "Bottom" or "Left" or "Right")) return null;
        var horizontal = side is "Top" or "Bottom";
        var (along, across) = horizontal ? (0, 1) : (1, 0);
        var count = points.Length / 3;
        var outward = side is "Top" or "Right" ? 1 : -1;
        var values = Enumerable.Range(0, count).Select(index => points[index * 3 + along]).ToArray();
        return (side, points[across] + outward * write.Distance, values.Min(), values.Max());
    }

    private static string GroupSide(DimensionGroupInfo group) =>
        group.DimensionType == "Horizontal" ? (group.TopDirection >= 0 ? "Top" : "Bottom")
        : group.DimensionType == "Vertical" ? (group.TopDirection >= 0 ? "Left" : "Right") : "Unknown";

    private static string? Axis(string direction)
    {
        var vector = DimensionCreatePlacementHelper.ResolveDirection(direction);
        if (Math.Abs(vector.X) < 1e-9 && Math.Abs(vector.Y) > 1e-9) return "Horizontal";
        if (Math.Abs(vector.Y) < 1e-9 && Math.Abs(vector.X) > 1e-9) return "Vertical";
        return null;
    }

    private static bool SamePoints(double[] requested, IReadOnlyList<DrawingPointInfo> actual, bool contained)
    {
        var count = requested.Length / 3;
        if (actual.Count < count || (!contained && actual.Count != count)) return false;
        var used = new bool[actual.Count];
        for (var i = 0; i < requested.Length; i += 3)
        {
            var match = -1;
            for (var j = 0; j < actual.Count; j++)
                if (!used[j] && Math.Abs(requested[i] - actual[j].X) <= 0.5 &&
                    Math.Abs(requested[i + 1] - actual[j].Y) <= 0.5) { match = j; break; }
            if (match < 0) return false;
            used[match] = true;
        }
        return true;
    }

    private static bool SameSide(PreparedDimensionWrite write, DimensionItemInfo item, string axis)
    {
        if (item.ReferenceLine == null) return false;
        var vector = DimensionCreatePlacementHelper.ResolveDirection(write.Request.Direction);
        var line = axis == "Horizontal" ? item.ReferenceLine.StartY : item.ReferenceLine.StartX;
        var source = Enumerable.Range(0, write.Request.Points.Length / 3)
            .Average(i => write.Request.Points[3 * i + (axis == "Horizontal" ? 1 : 0)]);
        var sign = axis == "Horizontal" ? Math.Sign(vector.Y) : Math.Sign(vector.X);
        return sign * (line - source) > 0;
    }

    internal static List<BatchDimensionReadback> ProjectReadback(GetDimensionsResult snapshot)
    {
        return snapshot.Groups.SelectMany(group => group.Items.Select(item => {
            var geometry = TeklaMcpServer.Shared.DimensionReadbackGeometry.Read(string.IsNullOrWhiteSpace(item.DimensionType) ? group.DimensionType : item.DimensionType,
                group.TopDirection, item.PointList.Select(point => (point.X, point.Y)).ToArray(),
                item.ReferenceLine?.StartX, item.ReferenceLine?.StartY, item.LengthList.ToArray());
            return new BatchDimensionReadback {
                Id = item.Id, TeklaDimensionType = item.TeklaDimensionType, Side = geometry.Side,
                LineAt = geometry.LineAt, From = geometry.From, To = geometry.To, Segments = geometry.Segments
            };
        })).ToList();
    }
}
