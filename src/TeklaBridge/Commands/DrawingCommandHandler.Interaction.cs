using System.Collections.Generic;
using System.Linq;
using TeklaMcpServer.Api.Drawing;

namespace TeklaBridge.Commands;

internal sealed partial class DrawingCommandHandler
{
    private bool TryHandleDrawingInteractionCommands(string command, string[] args)
    {
        TeklaDrawingInteractionApi? interactionApi = null;
        TeklaDrawingInteractionApi GetInteractionApi() => interactionApi ??= new TeklaDrawingInteractionApi(_model);

        switch (command)
        {
            case "select_drawing_objects":
                return HandleSelectDrawingObjects(GetInteractionApi(), args);

            case "filter_drawing_objects":
                return HandleFilterDrawingObjects(GetInteractionApi(), args);

            case "get_drawing_context":
                return HandleGetDrawingContext(GetInteractionApi());

            case "get_sheet_objects_debug":
                return HandleGetSheetObjectsDebug(GetInteractionApi());

            default:
                return false;
        }
    }

    private bool HandleSelectDrawingObjects(TeklaDrawingInteractionApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseSelectDrawingObjectsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.SelectObjectsByModelIds(parseResult.Request.TargetModelIds);
        if (result.SelectedDrawingObjectIds.Count == 0)
        {
            WriteRawJson(NoMatchingModelIdsInDrawingErrorJson);
            return true;
        }

        WriteSelectDrawingObjectsResult(result);
        return true;
    }

    private bool HandleFilterDrawingObjects(TeklaDrawingInteractionApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseFilterDrawingObjectsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        if (!EnsureActiveDrawing())
        {
            return true;
        }

        var result = api.FilterObjects(
            parseResult.Request.ObjectType,
            parseResult.Request.SpecificType);
        if (!result.IsKnownType)
        {
            WriteUnknownDrawingTypeError(parseResult.Request.ObjectType);
            return true;
        }

        WriteFilterDrawingObjectsResult(result);
        return true;
    }

    private bool HandleGetDrawingContext(TeklaDrawingInteractionApi api)
    {
        if (!EnsureActiveDrawing())
        {
            return true;
        }

        var result = api.GetDrawingContext();
        WriteDrawingContextResult(result);
        return true;
    }

    private bool HandleGetSheetObjectsDebug(TeklaDrawingInteractionApi api)
    {
        if (!EnsureActiveDrawing())
        {
            return true;
        }

        var result = api.GetSheetObjectsDebug();
        WriteSheetObjectsDebugResult(result);
        return true;
    }

    private void WriteSelectDrawingObjectsResult(SelectDrawingObjectsResult result)
    {
        WriteJson(new
        {
            selectedCount = result.SelectedDrawingObjectIds.Count,
            selectedDrawingObjectIds = result.SelectedDrawingObjectIds,
            selectedModelIds = result.SelectedModelIds
        });
    }

    private void WriteUnknownDrawingTypeError(string objectType)
    {
        WriteJson(new
        {
            error = $"Unknown drawing type: {objectType}",
            hint = "Use Tekla.Structures.Drawing type names, e.g. Mark, Part, DimensionBase, Text."
        });
    }

    private void WriteFilterDrawingObjectsResult(FilterDrawingObjectsResult result)
    {
        WriteJson(MapDrawingObjects(result.Objects));
    }

    private void WriteDrawingContextResult(DrawingContextResult result)
    {
        WriteJson(new
        {
            drawing = new
            {
                guid = result.Drawing.Guid,
                name = result.Drawing.Name,
                mark = result.Drawing.Mark,
                type = result.Drawing.Type,
                status = result.Drawing.Status,
                mainPartMaterial = result.Drawing.MainPartMaterial
            },
            // The timber layer of the drawing (ZONE attribute, else "Zone = N" in Title 3).
            zone = DrawingZone(),
            // The views come with the drawing, so a placement run needs no separate views read.
            views = DrawingViewsBrief(),
            selectedCount = result.SelectedObjects.Count,
            selectedObjects = MapDrawingObjects(result.SelectedObjects)
        });
    }

    private static string? DrawingZone()
    {
        try
        {
            var drawing = new Tekla.Structures.Drawing.DrawingHandler().GetActiveDrawing();
            if (drawing == null) return null;
            var zone = TeklaMcpServer.Api.Drawing.TeklaUserPropertyReader.ReadAsString(drawing, "ZONE");
            return zone.Read && !string.IsNullOrWhiteSpace(zone.Value) ? zone.Value
                : TeklaMcpServer.Api.Drawing.TeklaViewDimensionContextReader.ZoneFromTitle(drawing.Title3);
        }
        catch (System.Exception) { return null; }
    }

    private static object[]? DrawingViewsBrief()
    {
        try
        {
            return new TeklaMcpServer.Api.Drawing.ViewLayout.TeklaDrawingViewApi().GetViews().Views
                .Select(view => (object)new { id = view.Id, viewType = view.ViewType, name = view.Name }).ToArray();
        }
        catch (System.Exception) { return null; }
    }

    private void WriteSheetObjectsDebugResult(SheetObjectsDebugResult result)
    {
        WriteJson(new
        {
            drawing = MapContextDrawing(result.Drawing),
            sheetWidth = result.SheetWidth,
            sheetHeight = result.SheetHeight,
            totalObjectsScanned = result.TotalObjectsScanned,
            allObjectCount = result.AllObjects.Count,
            allObjects = result.AllObjects.Select(x => new
            {
                id = x.Id,
                type = x.Type,
                modelId = x.ModelId,
                isSheetLevel = x.IsSheetLevel,
                ownerViewType = x.OwnerViewType,
                ownerViewName = x.OwnerViewName,
                hasBoundingBox = x.HasBoundingBox,
                bboxMinX = x.BboxMinX,
                bboxMinY = x.BboxMinY,
                bboxMaxX = x.BboxMaxX,
                bboxMaxY = x.BboxMaxY
            }),
            reservedAreaCandidateCount = result.ReservedAreaCandidates.Count,
            reservedAreaCandidates = result.ReservedAreaCandidates.Select(x => new
            {
                minX = x.MinX,
                minY = x.MinY,
                maxX = x.MaxX,
                maxY = x.MaxY,
                width = x.Width,
                height = x.Height
            })
        });
    }

    private static object MapContextDrawing(DrawingContextDrawingInfo drawing) => new
    {
        guid = drawing.Guid,
        name = drawing.Name,
        mark = drawing.Mark,
        type = drawing.Type,
        status = drawing.Status
    };

    private static IEnumerable<object> MapDrawingObjects(
        IEnumerable<DrawingObjectItem> drawingObjects)
    {
        return drawingObjects.Select(x => (object)new
        {
            id = x.Id,
            type = x.Type,
            modelId = x.ModelId
        });
    }
}
