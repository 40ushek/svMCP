using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

public sealed partial class TeklaDrawingViewApi
{
    public DrawingViewsResult GetViews()
    {
        var activeDrawing = new DrawingHandler().GetActiveDrawing();
        if (activeDrawing == null)
            throw new DrawingNotOpenException();

        var views = DrawingViewLookup.Enumerate(activeDrawing).ToList();
        var actualRects = DrawingViewFrameGeometry.BuildActualViewRects(activeDrawing);
        return BuildViewsResult(activeDrawing, views, actualRects);
    }

    public DrawingReservedAreasResult GetReservedAreas(double? margin = null)
    {
        var drawing = new DrawingHandler().GetActiveDrawing()
            ?? throw new DrawingNotOpenException();

        var (sheetMargin, tables) = DrawingReservedAreaReader.ReadLayoutInfo();
        var effectiveMargin = margin ?? sheetMargin ?? 10.0;
        var merged = DrawingReservedAreaReader.Read(
            drawing,
            effectiveMargin,
            0.0,
            null,
            tables);

        return new DrawingReservedAreasResult
        {
            SheetWidth  = drawing.Layout.SheetSize.Width,
            SheetHeight = drawing.Layout.SheetSize.Height,
            Margin      = effectiveMargin,
            SheetMargin = sheetMargin,
            Tables      = tables,
            MergedAreas = merged,
            TablesWarning = DrawingReservedAreaReader.LastReadError
        };
    }

    public DrawingDetailMarksResult GetDetailMarks()
    {
        var drawing = new DrawingHandler().GetActiveDrawing();
        if (drawing == null)
            throw new DrawingNotOpenException();

        double sheetW = 0;
        double sheetH = 0;
        try
        {
            var ss = drawing.Layout.SheetSize;
            sheetW = ss.Width;
            sheetH = ss.Height;
        }
        catch
        {
        }

        var result = new DrawingDetailMarksResult
        {
            SheetWidth = sheetW,
            SheetHeight = sheetH
        };
        var detailViewsByName = DrawingViewLookup.Enumerate(drawing)
            .Where(view => ViewSemanticClassifier.Classify(view.ViewType) == ViewSemanticKind.Detail)
            .GroupBy(view => view.Name ?? string.Empty)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var view in DrawingViewLookup.Enumerate(drawing))
        {
            var detailMarks = view.GetAllObjects(typeof(DetailMark));
            while (detailMarks.MoveNext())
            {
                if (detailMarks.Current is not DetailMark detailMark)
                    continue;

                var markName = detailMark.Attributes?.MarkName ?? string.Empty;
                detailViewsByName.TryGetValue(markName, out var detailView);
                var relatedObjects = ReadRelatedObjects(detailMark.GetRelatedObjects());

                result.DetailMarks.Add(new DetailMarkInfo
                {
                    Id = detailMark.GetIdentifier().ID,
                    OwnerViewId = view.GetIdentifier().ID,
                    OwnerViewType = view.ViewType.ToString(),
                    OwnerViewName = view.Name ?? string.Empty,
                    MarkName = markName,
                    DetailViewId = detailView?.GetIdentifier().ID,
                    DetailViewType = detailView?.ViewType.ToString() ?? string.Empty,
                    DetailViewName = detailView?.Name ?? string.Empty,
                    DetailViewScale = detailView?.Attributes.Scale,
                    RelatedObjects = relatedObjects,
                    CenterPoint = ToArray(detailMark.CenterPoint),
                    BoundaryPoint = ToArray(detailMark.BoundaryPoint),
                    LabelPoint = ToArray(detailMark.LabelPoint)
                });
            }
        }

        return result;
    }

    public DrawingSectionMarksResult GetSectionMarks()
    {
        var drawing = new DrawingHandler().GetActiveDrawing();
        if (drawing == null)
            throw new DrawingNotOpenException();

        double sheetW = 0;
        double sheetH = 0;
        try
        {
            var ss = drawing.Layout.SheetSize;
            sheetW = ss.Width;
            sheetH = ss.Height;
        }
        catch
        {
        }

        var result = new DrawingSectionMarksResult
        {
            SheetWidth = sheetW,
            SheetHeight = sheetH
        };

        foreach (var view in DrawingViewLookup.Enumerate(drawing))
        {
            var sectionMarks = view.GetAllObjects(typeof(SectionMark));
            while (sectionMarks.MoveNext())
            {
                if (sectionMarks.Current is not SectionMark sectionMark)
                    continue;

                result.SectionMarks.Add(new SectionMarkInfo
                {
                    Id = sectionMark.GetIdentifier().ID,
                    OwnerViewId = view.GetIdentifier().ID,
                    OwnerViewType = view.ViewType.ToString(),
                    OwnerViewName = view.Name ?? string.Empty,
                    RelatedObjects = ReadRelatedObjects(sectionMark.GetRelatedObjects())
                });
            }
        }

        return result;
    }

    public DrawingSectionPlacementSidesResult GetSectionPlacementSides()
    {
        var drawing = new DrawingHandler().GetActiveDrawing();
        if (drawing == null)
            throw new DrawingNotOpenException();

        double sheetW = 0;
        double sheetH = 0;
        try
        {
            var ss = drawing.Layout.SheetSize;
            sheetW = ss.Width;
            sheetH = ss.Height;
        }
        catch
        {
        }

        var views = DrawingViewLookup.Enumerate(drawing).ToList();
        var baseViewSelection = BaseViewSelection.Select(views);
        var baseView = baseViewSelection.View;
        var result = new DrawingSectionPlacementSidesResult
        {
            SheetWidth = sheetW,
            SheetHeight = sheetH,
            BaseViewId = baseView?.GetIdentifier().ID,
            BaseViewType = baseView?.ViewType.ToString() ?? string.Empty,
            BaseViewSelectionKind = baseViewSelection.SelectionKind.ToString(),
            BaseViewReason = baseViewSelection.Reason,
            BaseViewIsFallback = baseViewSelection.IsFallback
        };

        if (baseView == null)
            return result;

        // Build owner map: sectionId → ownerView (for sections cut from another section,
        // not from the base view directly).
        var sectionViews = views.Where(v => v.ViewType == View.ViewTypes.SectionView).ToList();
        var sectionRelations = DetailRelationResolver.BuildSectionMarkRelations(views, sectionViews);

        var resolver = new SectionPlacementSideResolver(new Model());
        foreach (var view in sectionViews)
        {
            var id = view.GetIdentifier().ID;
            // Use owner view as reference when this section was cut from another section.
            var referenceView = sectionRelations.TryGet(id, out var rel)
                && rel.OwnerView.ViewType == View.ViewTypes.SectionView
                ? rel.OwnerView
                : baseView;

            var placementSide = resolver.Resolve(drawing, referenceView, view);
            var hasCoordinateSystems = resolver.TryGetDebugCoordinateSystems(
                drawing,
                referenceView,
                view,
                out var referenceCoordinateSystem,
                out var viewCoordinateSystem,
                out _,
                out _);
            result.Sections.Add(new SectionPlacementSideInfo
            {
                Id = view.GetIdentifier().ID,
                Name = view.Name ?? string.Empty,
                PlacementSide = placementSide.PlacementSide.ToString(),
                Reason = placementSide.Reason,
                IsFallback = placementSide.IsFallback,
                Scale = view.Attributes.Scale,
                Width = view.Width,
                Height = view.Height,
                ReferenceAxisX = hasCoordinateSystems ? ToArray(referenceCoordinateSystem.AxisX) : [],
                ReferenceAxisY = hasCoordinateSystems ? ToArray(referenceCoordinateSystem.AxisY) : [],
                ViewAxisX = hasCoordinateSystems ? ToArray(viewCoordinateSystem.AxisX) : [],
                ViewAxisY = hasCoordinateSystems ? ToArray(viewCoordinateSystem.AxisY) : [],
                ViewNormal = hasCoordinateSystems ? ToArray(TryGetNormal(viewCoordinateSystem)) : []
            });
        }

        return result;
    }

    private static double[] ToArray(Vector? vector)
        => vector == null ? [] : [vector.X, vector.Y, vector.Z];

    private static double[] ToArray(Point? point)
        => point == null ? [] : [point.X, point.Y, point.Z];

    private static List<RelatedDrawingObjectInfo> ReadRelatedObjects(DrawingObjectEnumerator? relatedEnumerator)
    {
        var relatedObjects = new List<RelatedDrawingObjectInfo>();
        if (relatedEnumerator == null)
            return relatedObjects;

        while (relatedEnumerator.MoveNext())
        {
            if (relatedEnumerator.Current is not DrawingObject relatedObject)
                continue;

            relatedObjects.Add(new RelatedDrawingObjectInfo
            {
                Id = relatedObject.GetIdentifier().ID,
                ObjectType = relatedObject.GetType().Name,
                ViewType = relatedObject is View relatedView ? relatedView.ViewType.ToString() : string.Empty,
                ViewName = relatedObject is View namedView ? namedView.Name ?? string.Empty : string.Empty
            });
        }

        return relatedObjects;
    }

    private static Vector? TryGetNormal(CoordinateSystem coordinateSystem)
    {
        if (coordinateSystem?.AxisX == null || coordinateSystem.AxisY == null)
            return null;

        return coordinateSystem.AxisX.Cross(coordinateSystem.AxisY);
    }
}

