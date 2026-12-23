using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

internal static class DrawingLayoutCandidateBuilder
{
    /// <summary>
    /// The layout as planned: views where <paramref name="arranged"/> puts them, or
    /// where they stand when it does not name them.
    /// </summary>
    public static DrawingLayoutCandidate FromArranged(
        string name,
        DrawingLayoutWorkspace workspace,
        IReadOnlyList<View> views,
        IReadOnlyList<ArrangedView> arranged)
        => Build(name, workspace, views, arranged, (view, arrangedView) =>
        {
            var id = view.GetIdentifier().ID;
            var originX = arrangedView?.OriginX ?? view.Origin?.X ?? 0.0;
            var originY = arrangedView?.OriginY ?? view.Origin?.Y ?? 0.0;
            var frame = workspace.GetSelectedFrameSize(id, view.Width, view.Height);
            return (originX, originY, ViewPlacementGeometryService.CreateRectFromOrigin(
                workspace, view, originX, originY, frame.Width, frame.Height));
        });

    /// <summary>The layout as it stands on the drawing, by the real frames.</summary>
    public static DrawingLayoutCandidate FromDrawing(
        string name,
        DrawingLayoutWorkspace workspace,
        IReadOnlyList<View> views,
        IReadOnlyList<ArrangedView> arranged,
        IReadOnlyDictionary<int, ReservedRect> actualRects)
        => Build(name, workspace, views, arranged, (view, _) => (
            view.Origin?.X ?? 0.0,
            view.Origin?.Y ?? 0.0,
            actualRects.TryGetValue(view.GetIdentifier().ID, out var rect) ? rect : null));

    private static DrawingLayoutCandidate Build(
        string name,
        DrawingLayoutWorkspace workspace,
        IReadOnlyList<View> views,
        IReadOnlyList<ArrangedView> arranged,
        System.Func<View, ArrangedView?, (double OriginX, double OriginY, ReservedRect? Rect)> locate)
    {
        var arrangedById = new Dictionary<int, ArrangedView>(arranged.Count);
        foreach (var arrangedView in arranged)
            arrangedById[arrangedView.Id] = arrangedView;

        var candidate = new DrawingLayoutCandidate
        {
            Name = name,
            Drawing = workspace.Source.Drawing,
            Sheet = workspace.Source.Sheet,
            ReservedLayout = workspace.Source.ReservedLayout
        };

        foreach (var view in views)
        {
            var id = view.GetIdentifier().ID;
            arrangedById.TryGetValue(id, out var arrangedView);
            var (originX, originY, rect) = locate(view, arrangedView);
            var frame = workspace.GetSelectedFrameSize(id, view.Width, view.Height);
            var kind = workspace.GetSemanticKind(id);
            candidate.Views.Add(new DrawingLayoutCandidateView
            {
                Id = id,
                ViewType = view.ViewType.ToString(),
                SemanticKind = kind.ToString(),
                LayoutViewKind = workspace.GetLayoutViewKind(id).ToString(),
                Name = view.Name ?? string.Empty,
                OriginX = originX,
                OriginY = originY,
                Scale = workspace.GetSelectedScale(id, view.Attributes.Scale > 0 ? view.Attributes.Scale : 1.0),
                Width = rect?.Width ?? frame.Width,
                Height = rect?.Height ?? frame.Height,
                LayoutRect = rect,
                PreferredPlacementSide = arrangedView?.PreferredPlacementSide ?? string.Empty,
                ActualPlacementSide = arrangedView?.ActualPlacementSide ?? string.Empty,
                PlacementFallbackUsed = arrangedView?.PlacementFallbackUsed ?? false,
                ProjectionStrength = workspace.GetProjectionStrength(id).ToString(),
                ScaleFlexibility = workspace.GetScaleFlexibility(id).ToString(),
                ProjectionRole = ResolveProjectionRole(kind, arrangedView?.ActualPlacementSide, view.ViewType.ToString())
            });
        }

        AttachFallbackStackOrderGroups(candidate, views);
        return candidate;
    }

    private static string ResolveProjectionRole(ViewSemanticKind kind, string? actualPlacementSide, string? viewType = null)
    {
        if (kind == ViewSemanticKind.Section)
            return "section";
        if (kind == ViewSemanticKind.Detail)
            return "detail";
        if (kind == ViewSemanticKind.Model3D || kind == ViewSemanticKind.Other)
            return "other";

        if (!string.IsNullOrEmpty(actualPlacementSide))
            return actualPlacementSide switch
            {
                "Top" => "top",
                "Bottom" => "bottom",
                "Left" => "left",
                "Right" => "right",
                _ => "front"
            };

        // Fallback: infer from ViewType when placement side is not set (stacked views)
        return viewType switch
        {
            "TopView" => "top",
            "BottomView" => "bottom",
            "BackView" => "bottom",
            "EndView" => "right",
            _ => "front"
        };
    }

    private static void AttachFallbackStackOrderGroups(
        DrawingLayoutCandidate candidate,
        IReadOnlyList<View> views)
    {
        if (candidate.Views.Count == 0 || views.Count == 0)
            return;

        var sectionTargetIds = candidate.Views
            .Where(static view => view.PlacementFallbackUsed)
            .Where(static view => string.Equals(view.ViewType, "SectionView", System.StringComparison.OrdinalIgnoreCase))
            .Select(static view => view.Id)
            .ToHashSet();
        if (sectionTargetIds.Count == 0)
            return;

        var sectionTargets = views
            .Where(view => sectionTargetIds.Contains(view.GetIdentifier().ID))
            .ToList();
        var sectionRelations = DetailRelationResolver.BuildSectionMarkRelations(views, sectionTargets);
        if (sectionRelations.Count == 0)
            return;

        var groups = candidate.Views
            .Where(static view => view.PlacementFallbackUsed)
            .Where(static view => view.LayoutRect != null)
            .Where(static view => !string.IsNullOrWhiteSpace(view.PreferredPlacementSide))
            .Where(static view => !string.IsNullOrWhiteSpace(view.ActualPlacementSide))
            .GroupBy(static view => new
            {
                view.PreferredPlacementSide,
                view.ActualPlacementSide,
                view.ViewType
            })
            .Where(static group => group.Count() >= 2);

        foreach (var group in groups)
        {
            if (!System.Enum.TryParse<SectionPlacementSide>(group.Key.ActualPlacementSide, ignoreCase: true, out var actualSide))
                continue;

            var related = group
                .Select(view =>
                {
                    var hasSourceKey = TryGetSectionSourceOrderKey(view.Id, sectionRelations, actualSide, out var sourceKey);
                    return new
                    {
                        View = view,
                        HasSourceKey = hasSourceKey,
                        SourceKey = sourceKey,
                        ActualKey = GetCandidateStackOrderKey(view, actualSide)
                    };
                })
                .Where(static item => item.HasSourceKey)
                .ToList();
            if (related.Count < 2)
                continue;

            candidate.StackOrderGroups.Add(new DrawingLayoutCandidateStackOrderGroup
            {
                PreferredPlacementSide = group.Key.PreferredPlacementSide,
                ActualPlacementSide = group.Key.ActualPlacementSide,
                ViewType = group.Key.ViewType,
                ExpectedViewIds = related
                    .OrderBy(static item => item.SourceKey)
                    .ThenBy(static item => item.View.Id)
                    .Select(static item => item.View.Id)
                    .ToList(),
                ActualViewIds = related
                    .OrderBy(static item => item.ActualKey)
                    .ThenBy(static item => item.View.Id)
                    .Select(static item => item.View.Id)
                    .ToList()
            });
        }
    }

    private static bool TryGetSectionSourceOrderKey(
        int viewId,
        DetailRelationSet sectionRelations,
        SectionPlacementSide actualSide,
        out double orderKey)
    {
        orderKey = 0;
        if (!sectionRelations.TryGet(viewId, out var relation))
            return false;

        if (actualSide is SectionPlacementSide.Left or SectionPlacementSide.Right)
        {
            if (!relation.AnchorY.HasValue)
                return false;

            orderKey = -relation.AnchorY.Value;
            return true;
        }

        if (actualSide is SectionPlacementSide.Top or SectionPlacementSide.Bottom)
        {
            if (!relation.AnchorX.HasValue)
                return false;

            orderKey = relation.AnchorX.Value;
            return true;
        }

        return false;
    }

    private static double GetCandidateStackOrderKey(
        DrawingLayoutCandidateView view,
        SectionPlacementSide actualSide)
    {
        var rect = view.LayoutRect!;
        return actualSide switch
        {
            SectionPlacementSide.Left or SectionPlacementSide.Right => -rect.MaxY,
            SectionPlacementSide.Top or SectionPlacementSide.Bottom => rect.MinX,
            _ => -rect.MaxY
        };
    }
}
