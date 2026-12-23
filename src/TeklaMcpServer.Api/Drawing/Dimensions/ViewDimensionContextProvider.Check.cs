using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>A chain the check names: missing, or an open item with its reason.</summary>
public sealed class DimensionCheckItem
{
    public string Key { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? DimensionId { get; set; }
}

/// <summary>
/// One view against the chains the code allows on it. <c>fail</c>: an allowed chain is not on the
/// sheet. <c>open</c>: something the code could not settle (a refused chain other than a repeat, a
/// chain Tekla merged, a chain or view it could not check). <c>pass</c>: every allowed chain stands.
/// </summary>
public sealed class DimensionViewCheck
{
    public int ViewId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ViewType { get; set; }
    public string Status { get; set; } = "pass";
    public int Placed { get; set; }
    public int Repeats { get; set; }
    /// <summary>Overalls left out because the location chain already spans them.</summary>
    public int Covered { get; set; }
    public List<DimensionCheckItem> Missing { get; set; } = [];
    public List<DimensionCheckItem> Open { get; set; } = [];
    /// <summary>Facts to report that do not stop a pass (provisional section chains).</summary>
    public List<string> Notes { get; set; } = [];

    internal void Settle() => Status = Missing.Count > 0 ? "fail" : Open.Count > 0 ? "open" : "pass";
}

public sealed class DimensionDrawingCheck
{
    public const string Pass = "PASS";
    public const string PassWithOpenItems = "PASS WITH OPEN ITEMS";
    public const string Fail = "FAIL";

    public string Verdict { get; set; } = Pass;
    /// <summary>The rule set the views were read with, and the material it was chosen by (null when given).</summary>
    public string RuleSet { get; set; } = "steel";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Material { get; set; }
    public List<DimensionViewCheck> Views { get; set; } = [];

    /// <summary>
    /// The rule set a placement run uses for the main part's material (as SKILL.md routes it):
    /// steel by steel rules, timber by panel rules. Any other material has none.
    /// </summary>
    public static string RuleSetFor(string? material) => material switch {
        "steel" => "steel",
        "timber" => "panel",
        null => throw new ArgumentException("The active drawing is not an assembly drawing: no dimension rule set"),
        _ => throw new ArgumentException($"No dimension rule set for main part material '{material}'; give ruleSet explicitly")
    };
}

public sealed partial class ViewDimensionContextProvider
{
    /// <summary>
    /// Read-only check of "done" for the given views: each allowed chain of the code's own preview
    /// must stand on the sheet. It writes nothing; reading each view replaces the previous view's
    /// context, so a placement run must read its view again after this check.
    /// </summary>
    public DimensionDrawingCheck CheckDrawing(IEnumerable<(int Id, string? Type)> views, string ruleSet = "steel",
        string? material = null, string? excludePrefixes = null, string? excludeMaterials = null)
    {
        var result = new DimensionDrawingCheck {
            RuleSet = TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(ruleSet), Material = material
        };
        foreach (var (id, type) in views)
        {
            DimensionViewCheck view;
            try { view = CheckView(id, result.RuleSet, excludePrefixes, excludeMaterials); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                view = new DimensionViewCheck { ViewId = id };
                view.Open.Add(new DimensionCheckItem { Key = "view", Reason = "notChecked", Note = ex.Message });
                view.Settle();
            }
            view.ViewType = type;
            result.Views.Add(view);
        }
        result.Verdict = result.Views.Any(view => view.Status == "fail") ? DimensionDrawingCheck.Fail
            : result.Views.Any(view => view.Status == "open") ? DimensionDrawingCheck.PassWithOpenItems
            : DimensionDrawingCheck.Pass;
        return result;
    }

    /// <summary>
    /// One view: reads the chains as a placement run does (chain, repeats) and looks for each allowed
    /// chain on the sheet by the same match the batch uses to retain a chain (points and side, line
    /// position ignored).
    /// </summary>
    // The exclusions must be the ones the placement read its chains with: other parts give other chains.
    public DimensionViewCheck CheckView(int viewId, string ruleSet = "steel",
        string? excludePrefixes = null, string? excludeMaterials = null)
    {
        var normalized = TeklaMcpServer.Shared.DimensionPreviewQuestions.NormalizeRuleSet(ruleSet);
        var context = Get(viewId, excludePrefixes, excludeMaterials);
        var answer = DimensionAnswerProjection.Compact(context.Query("chain,repeats", ruleSet: normalized, readSheet: _readSheet));
        var view = new DimensionViewCheck { ViewId = viewId };

        if (answer.TryGetProperty("isComplete", out var complete) && complete.ValueKind == JsonValueKind.False)
            return Refused(view, "the view's geometry read is incomplete");
        if (Text(answer, "sectionPreviewStatus") is { } section)
        {
            if (section == "refused") return Refused(view, "the section preview is refused");
            view.Notes.Add("section/end chains are provisional; line positions were not checked by eye");
        }
        if (!answer.TryGetProperty("chainPreview", out var rows)) return Refused(view, "no chain preview for this view");

        var keys = new List<string>();
        foreach (var row in rows.EnumerateArray())
        {
            foreach (var chain in row.GetProperty("chains").EnumerateArray())
                keys.Add(chain.GetProperty("key").GetString()!);
            if (!row.TryGetProperty("refused", out var refused)) continue;
            foreach (var chain in refused.EnumerateArray())
            {
                var reason = Text(chain, "reason");
                if (reason == "repeat") { view.Repeats++; continue; }
                // Left out by rule, not for want of data: the overall that the location chain spans.
                if (Text(chain, "note") is { } note && note.Contains(CoveredOverall)) { view.Covered++; continue; }
                view.Open.Add(new DimensionCheckItem { Key = Text(chain, "key") ?? string.Empty, Reason = reason, Note = Text(chain, "note") });
            }
        }
        if (keys.Count > 0) CheckPlaced(view, context, normalized, Text(answer, "previewPlanId"), keys);
        view.Settle();
        return view;
    }

    private void CheckPlaced(DimensionViewCheck view, ViewDimensionContext context, string ruleSet, string? planId,
        IReadOnlyList<string> keys)
    {
        var batch = new CreateDimensionsBatchRequest {
            ViewId = view.ViewId, ContextId = context.ContextId, RuleSet = ruleSet, ChainView = "chain",
            PreviewPlanId = planId, Chains = keys.Select(key => new BatchDimensionChain { Preview = key }).ToList()
        };
        var chains = ResolveBatchChains(batch);
        var sheet = _readDimensions(view.ViewId);
        foreach (var chain in chains)
        {
            PreparedDimensionWrite write;
            try { write = PrepareBatchChain(batch, chain, 1).Write; }
            catch (ArgumentException ex)
            {
                view.Open.Add(new DimensionCheckItem { Key = chain.Key, Reason = "notChecked", Note = ex.Message });
                continue;
            }
            if (FindMatching(sheet, write, contained: false, ignoreDistance: true) is { } placed)
            {
                view.Placed++;
                continue;
            }
            // An inclined chain has no axis: one that is not found may still stand merged into another.
            if (Axis(write.Request.Direction) == null)
            {
                view.Open.Add(new DimensionCheckItem { Key = chain.Key, Reason = "notChecked", Note = "inclined chain: not found by code" });
                continue;
            }
            if (FindMatching(sheet, write, contained: true) is { } merged)
            {
                view.Open.Add(new DimensionCheckItem { Key = chain.Key, Reason = "merged", DimensionId = merged.Item.Id,
                    Note = "its points stand inside another dimension" });
                continue;
            }
            view.Missing.Add(new DimensionCheckItem { Key = chain.Key });
        }
    }

    // The common part of the elevation and section texts for an overall the location chain spans
    // (DimensionChainPreview.OverallSpanned, SectionDimensionChainPreview).
    private const string CoveredOverall = "location chain already spans the overall";

    private static DimensionViewCheck Refused(DimensionViewCheck view, string note)
    {
        view.Open.Add(new DimensionCheckItem { Key = "view", Reason = "viewRefused", Note = note });
        view.Settle();
        return view;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text : null;
}
