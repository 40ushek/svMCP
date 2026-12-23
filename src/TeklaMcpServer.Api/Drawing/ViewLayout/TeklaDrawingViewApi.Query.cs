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

    private static Vector? TryGetNormal(CoordinateSystem coordinateSystem)
    {
        if (coordinateSystem?.AxisX == null || coordinateSystem.AxisY == null)
            return null;

        return coordinateSystem.AxisX.Cross(coordinateSystem.AxisY);
    }
}

