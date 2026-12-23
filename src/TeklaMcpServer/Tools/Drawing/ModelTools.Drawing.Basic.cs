using ModelContextProtocol.Server;
using System.ComponentModel;

namespace TeklaMcpServer.Tools;

public static partial class ModelTools
{
    [McpServerTool, Description("List all drawings from the current Tekla model")]
    public static string ListDrawings()
    {
        var json = RunBridge("list_drawings");
        return FormatBridgeResponse(json, emptyArrayMessage: "No drawings found in the current model.");
    }

    [McpServerTool, Description("Get drawings currently selected by the user in Tekla's Document Manager (drawing list dialog). Returns an empty list if no drawings are selected, the Document Manager is not open, or the user has focus elsewhere — these states are indistinguishable via Tekla API.")]
    public static string GetSelectedDrawingsInDocumentManager()
    {
        var json = RunBridge("get_selected_drawings_in_document_manager");
        return FormatBridgeResponse(json);
    }

    [McpServerTool, Description("Find drawings by name and/or mark (case-insensitive contains search)")]
    public static string FindDrawings(
        [Description("Optional drawing name filter (contains match)")] string? nameContains = null,
        [Description("Optional drawing mark filter (contains match)")] string? markContains = null)
    {
        var json = RunBridge("find_drawings", nameContains ?? string.Empty, markContains ?? string.Empty);
        return FormatBridgeResponse(json, emptyArrayMessage: "No drawings match the provided filters.");
    }

    [McpServerTool, Description("Export drawings to PDF by comma-separated drawing GUIDs")]
    public static string ExportDrawingsToPdf(
        [Description("Comma-separated drawing GUIDs")] string drawingGuidsCsv,
        [Description("Optional target folder path for PDFs. If empty: <ModelPath>\\\\PlotFiles")] string? outputDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(drawingGuidsCsv))
            return "Error: 'drawingGuidsCsv' is required and cannot be empty.";

        var json = RunBridge("export_drawings_pdf", drawingGuidsCsv, outputDirectory ?? string.Empty);
        return FormatBridgeResponse(json, root =>
        {
            var exportedCount = root.GetProperty("exportedCount").GetInt32();
            var outputDir = root.GetProperty("outputDirectory").GetString();

            return $"Exported {exportedCount} drawings to PDF. Output directory: {outputDir}\n"
                 + ToIndentedJson(root);
        });
    }

    [McpServerTool, Description("Open (activate) drawing by GUID in Tekla Drawing Editor (visible)")]
    public static string OpenDrawing(
        [Description("Drawing GUID from list_drawings or find_drawings")] string drawingGuid)
        => OpenDrawingCore(drawingGuid, showDrawing: true);

    [McpServerTool, Description("Open drawing by GUID in background (no Drawing Editor redraw) — use for batch automation")]
    public static string OpenDrawingBackground(
        [Description("Drawing GUID from list_drawings or find_drawings")] string drawingGuid)
        => OpenDrawingCore(drawingGuid, showDrawing: false);

    private static string OpenDrawingCore(string drawingGuid, bool showDrawing)
    {
        if (string.IsNullOrWhiteSpace(drawingGuid))
            return "Error: 'drawingGuid' is required and cannot be empty.";

        var json = RunBridge("open_drawing", drawingGuid, showDrawing ? "true" : "false");
        return FormatBridgeResponse(json, root =>
            $"Drawing opened.\n{ToIndentedJson(root)}");
    }

    [McpServerTool, Description("Close the currently active drawing in Tekla Drawing Editor")]
    public static string CloseDrawing()
    {
        var json = RunBridge("close_drawing");
        return FormatBridgeResponse(json, root =>
            $"Drawing closed.\n{ToIndentedJson(root)}");
    }

    [McpServerTool, Description("Update a drawing by GUID through Tekla DrawingHandler.UpdateDrawing")]
    public static string UpdateDrawing(
        [Description("Drawing GUID from list_drawings or find_drawings_by_properties")] string drawingGuid)
    {
        if (string.IsNullOrWhiteSpace(drawingGuid))
            return "Error: 'drawingGuid' is required and cannot be empty.";

        var json = RunBridge("update_drawing", drawingGuid);
        return FormatBridgeResponse(json, root =>
            $"Drawing update command executed.\n{ToIndentedJson(root)}");
    }

    [McpServerTool, Description("Delete a drawing by GUID. Use with care before recreating a drawing from its source model object.")]
    public static string DeleteDrawing(
        [Description("Drawing GUID from list_drawings or find_drawings_by_properties")] string drawingGuid)
    {
        if (string.IsNullOrWhiteSpace(drawingGuid))
            return "Error: 'drawingGuid' is required and cannot be empty.";

        var json = RunBridge("delete_drawing", drawingGuid);
        return FormatBridgeResponse(json, root =>
            $"Drawing delete command executed.\n{ToIndentedJson(root)}");
    }

    [McpServerTool, Description("Find drawings by multiple properties using JSON filters. Supports property/operator/value filters. Properties include name, mark, title1-3, type, drawingType, status, sourceModelObjectId, sourceModelObjectKind, isLocked, isIssued, isIssuedButModified, isFrozen, isReadyForIssue. Operators: equals, not_equals, contains, not_contains, starts_with, ends_with.")]
    public static string FindDrawingsByProperties(
        [Description("JSON array of filters. Example: [{\"property\":\"status\",\"operator\":\"not_equals\",\"value\":\"UpToDate\"},{\"property\":\"type\",\"value\":\"SinglePartDrawing\"}]")] string drawingPropertyFiltersJson)
    {
        if (string.IsNullOrWhiteSpace(drawingPropertyFiltersJson))
            return "Error: 'drawingPropertyFiltersJson' is required and cannot be empty.";

        var json = RunBridge("find_drawings_by_properties", drawingPropertyFiltersJson);
        return FormatBridgeResponse(json, emptyArrayMessage: "No drawings match all provided filters.");
    }
}
