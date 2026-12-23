using System.Collections.Generic;
using System.IO;
using System.Linq;
using TeklaMcpServer.Api.Drawing;

namespace TeklaBridge.Commands;

internal sealed partial class DrawingCommandHandler
{
    private bool TryHandleDrawingCatalogCommands(string command, string[] args)
    {
        TeklaDrawingQueryApi? sectionApi = null;
        TeklaDrawingQueryApi GetApi() => sectionApi ??= new TeklaDrawingQueryApi();

        switch (command)
        {
            case "list_drawings":
                return HandleListDrawings(GetApi());

            case "find_drawings":
                return HandleFindDrawings(GetApi(), args);

            case "open_drawing":
                return HandleOpenDrawing(GetApi(), args);

            case "close_drawing":
                return HandleCloseDrawing(GetApi());

            case "update_drawing":
                return HandleUpdateDrawing(GetApi(), args);

            case "delete_drawing":
                return HandleDeleteDrawing(GetApi(), args);

            case "export_drawings_pdf":
                return HandleExportDrawingsPdf(GetApi(), args);

            case "find_drawings_by_properties":
                return HandleFindDrawingsByProperties(GetApi(), args);

            case "get_selected_drawings_in_document_manager":
                return HandleGetSelectedDrawingsInDocumentManager(GetApi());

            default:
                return false;
        }
    }

    private bool HandleListDrawings(TeklaDrawingQueryApi api)
    {
        var drawings = MapBasicDrawings(api.ListDrawings());
        WriteDrawingsList(drawings);
        return true;
    }

    private bool HandleGetSelectedDrawingsInDocumentManager(TeklaDrawingQueryApi api)
    {
        var result = api.GetSelectedDrawingsInDocumentManager();
        if (!result.Success)
        {
            WriteError(result.Error);
            return true;
        }

        var drawings = MapBasicDrawings(result.Drawings).ToList();
        WriteJson(new
        {
            success = true,
            count = drawings.Count,
            drawings = drawings
        });
        return true;
    }

    private bool HandleFindDrawings(TeklaDrawingQueryApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseFindDrawingsRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var drawings = MapBasicDrawings(
            api.FindDrawings(parseResult.Request.NameContains, parseResult.Request.MarkContains));
        WriteDrawingsList(drawings);
        return true;
    }

    private bool HandleOpenDrawing(TeklaDrawingQueryApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseOpenDrawingRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.OpenDrawing(parseResult.Request.RequestedGuid, parseResult.Request.ShowDrawing);
        if (!result.Found)
        {
            WriteDrawingFailure("Drawing not found", result.RequestedGuid);
            return true;
        }

        if (!result.Opened)
        {
            if (result.RequiresModelNumbering)
            {
                WriteJson(new
                {
                    error = result.Error,
                    requiresModelNumbering = true,
                    guid = result.RequestedGuid,
                    name = result.Drawing.Name,
                    mark = result.Drawing.Mark,
                    type = result.Drawing.Type,
                    status = result.Drawing.Status
                });
                return true;
            }

            WriteDrawingFailure("Failed to open drawing", result.RequestedGuid);
            return true;
        }

        WriteOpenedDrawing(result.RequestedGuid, result.Drawing);
        return true;
    }

    private bool HandleCloseDrawing(TeklaDrawingQueryApi api)
    {
        var result = api.CloseActiveDrawing();
        if (!result.HasActiveDrawing)
        {
            WriteRawJson(NoActiveDrawingErrorJson);
            return true;
        }

        if (!result.Closed)
        {
            WriteCloseDrawingFailure(result.Drawing);
            return true;
        }

        WriteClosedDrawing(result.Drawing);
        return true;
    }

    private bool HandleUpdateDrawing(TeklaDrawingQueryApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseOpenDrawingRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.UpdateDrawing(parseResult.Request.RequestedGuid);
        WriteDrawingOperationResult("updated", result);
        return true;
    }

    private bool HandleDeleteDrawing(TeklaDrawingQueryApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseOpenDrawingRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.DeleteDrawing(parseResult.Request.RequestedGuid);
        WriteDrawingOperationResult("deleted", result);
        return true;
    }

    private bool HandleExportDrawingsPdf(TeklaDrawingQueryApi api, string[] args)
    {
        var modelInfo = _model.GetInfo();
        var defaultOutputDirectory = Path.Combine(modelInfo.ModelPath, "PlotFiles");
        var parseResult = DrawingCommandParsers.ParseExportDrawingsPdfRequest(args, defaultOutputDirectory);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var result = api.ExportDrawingsPdf(
            parseResult.Request.RequestedGuids,
            parseResult.Request.OutputDirectory);
        WriteExportDrawingsPdfResult(result);
        return true;
    }

    private bool HandleFindDrawingsByProperties(TeklaDrawingQueryApi api, string[] args)
    {
        var parseResult = DrawingCommandParsers.ParseFindDrawingsByPropertiesRequest(args);
        if (!parseResult.IsValid)
        {
            WriteError(parseResult.Error);
            return true;
        }

        var drawings = MapBasicDrawings(
            api.FindDrawingsByProperties(parseResult.Request.Filters),
            includeStatus: true);
        WriteDrawingsList(drawings);
        return true;
    }

    private void WriteDrawingsList(IEnumerable<object> drawings)
    {
        WriteJson(drawings);
    }

    private void WriteDrawingFailure(string error, string? guid)
    {
        WriteJson(new
        {
            error,
            guid
        });
    }

    private void WriteCloseDrawingFailure(DrawingInfo drawing)
    {
        WriteJson(new
        {
            error = "Failed to close active drawing",
            guid = drawing.Guid,
            name = drawing.Name,
            mark = drawing.Mark,
            type = drawing.Type,
            title1 = drawing.Title1,
            title2 = drawing.Title2,
            title3 = drawing.Title3
        });
    }

    private void WriteOpenedDrawing(string? guid, DrawingInfo drawing)
    {
        WriteJson(new
        {
            opened = true,
            guid,
            name = drawing.Name,
            mark = drawing.Mark,
            type = drawing.Type,
            title1 = drawing.Title1,
            title2 = drawing.Title2,
            title3 = drawing.Title3
        });
    }

    private void WriteClosedDrawing(DrawingInfo drawing)
    {
        WriteJson(new
        {
            closed = true,
            guid = drawing.Guid,
            name = drawing.Name,
            mark = drawing.Mark,
            type = drawing.Type,
            title1 = drawing.Title1,
            title2 = drawing.Title2,
            title3 = drawing.Title3
        });
    }

    private void WriteExportDrawingsPdfResult(ExportDrawingsPdfResult result)
    {
        WriteJson(new
        {
            exportedCount = result.ExportedFiles.Count,
            exportedFiles = result.ExportedFiles,
            failedToExport = result.FailedToExport,
            missingGuids = result.MissingGuids,
            outputDirectory = result.OutputDirectory
        });
    }

    private void WriteDrawingOperationResult(string operation, DrawingOperationResult result)
    {
        if (!result.Found)
        {
            WriteJson(new
            {
                error = "Drawing not found",
                guid = result.RequestedGuid,
                operation
            });
            return;
        }

        WriteJson(new
        {
            operation,
            succeeded = result.Succeeded,
            guid = result.Drawing.Guid,
            name = result.Drawing.Name,
            mark = result.Drawing.Mark,
            type = result.Drawing.Type,
            drawingType = result.Drawing.DrawingType,
            status = result.Drawing.Status,
            sourceModelObjectId = result.Drawing.SourceModelObjectId,
            sourceModelObjectKind = result.Drawing.SourceModelObjectKind
        });
    }

    private static IEnumerable<object> MapBasicDrawings(
        IEnumerable<DrawingInfo> drawings,
        bool includeStatus = false)
    {
        if (!includeStatus)
        {
            return drawings.Select(d => (object)new
            {
                guid = d.Guid,
                name = d.Name,
                mark = d.Mark,
                title1 = d.Title1,
                title2 = d.Title2,
                title3 = d.Title3,
                type = d.Type
            });
        }

        return drawings.Select(d => (object)new
        {
            guid = d.Guid,
            name = d.Name,
            mark = d.Mark,
            title1 = d.Title1,
            title2 = d.Title2,
            title3 = d.Title3,
            type = d.Type,
            drawingType = d.DrawingType,
            status = d.Status,
            sourceModelObjectId = d.SourceModelObjectId,
            sourceModelObjectGuid = d.SourceModelObjectGuid,
            sourceModelObjectKind = d.SourceModelObjectKind,
            isLocked = d.IsLocked,
            isIssued = d.IsIssued,
            isIssuedButModified = d.IsIssuedButModified,
            isFrozen = d.IsFrozen,
            isReadyForIssue = d.IsReadyForIssue,
            isLockedBy = d.IsLockedBy,
            isReadyForIssueBy = d.IsReadyForIssueBy,
            creationDate = d.CreationDate,
            modificationDate = d.ModificationDate,
            issuingDate = d.IssuingDate,
            outputDate = d.OutputDate
        });
    }
}
