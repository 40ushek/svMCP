using System;
using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static string NormalizePreviewQuestions(string? questions) =>
        TeklaMcpServer.Shared.DimensionPreviewQuestions.Normalize(questions);

    public static CommandParseResult<FindDrawingsRequest> ParseFindDrawingsRequest(string[] args)
    {
        var nameContains = args.Length > 1 ? args[1] : string.Empty;
        var markContains = args.Length > 2 ? args[2] : string.Empty;

        if (string.IsNullOrWhiteSpace(nameContains) && string.IsNullOrWhiteSpace(markContains))
            return CommandParseResult<FindDrawingsRequest>.Fail("Provide at least one filter: nameContains or markContains");

        return CommandParseResult<FindDrawingsRequest>.Success(new FindDrawingsRequest
        {
            NameContains = nameContains,
            MarkContains = markContains
        });
    }

    public static CommandParseResult<OpenDrawingRequest> ParseOpenDrawingRequest(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
            return CommandParseResult<OpenDrawingRequest>.Fail("Missing drawing GUID");

        if (!Guid.TryParse(args[1], out var requestedGuid))
            return CommandParseResult<OpenDrawingRequest>.Fail("Invalid drawing GUID format");

        // Optional args[2]: showDrawing (true/false). Defaults to true (interactive open).
        var showDrawing = true;
        if (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]))
        {
            if (!bool.TryParse(args[2], out showDrawing))
                return CommandParseResult<OpenDrawingRequest>.Fail("showDrawing must be true or false");
        }

        return CommandParseResult<OpenDrawingRequest>.Success(new OpenDrawingRequest
        {
            RequestedGuid = requestedGuid,
            ShowDrawing = showDrawing
        });
    }

    public static CommandParseResult<ExportDrawingsPdfRequest> ParseExportDrawingsPdfRequest(
        string[] args,
        string defaultOutputDirectory)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            return CommandParseResult<ExportDrawingsPdfRequest>.Fail(
                "Missing drawing GUID list (comma-separated)");
        }

        var requestedGuids = args[1]
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (requestedGuids.Count == 0)
            return CommandParseResult<ExportDrawingsPdfRequest>.Fail("No valid drawing GUIDs provided");

        var outputDirectory = (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]))
            ? args[2]
            : defaultOutputDirectory;

        return CommandParseResult<ExportDrawingsPdfRequest>.Success(new ExportDrawingsPdfRequest
        {
            RequestedGuids = requestedGuids.ToList(),
            OutputDirectory = outputDirectory
        });
    }

    public static CommandParseResult<FindDrawingsByPropertiesRequest> ParseFindDrawingsByPropertiesRequest(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
            return CommandParseResult<FindDrawingsByPropertiesRequest>.Fail("Missing filters JSON");

        var filters = DrawingPropertyFilterParser.Parse(args[1]);
        if (filters.Count == 0)
        {
            return CommandParseResult<FindDrawingsByPropertiesRequest>.Fail(
                "filtersJson must be a JSON array like [{\"property\":\"Name\",\"operator\":\"contains\",\"value\":\"GA\"}]");
        }

        return CommandParseResult<FindDrawingsByPropertiesRequest>.Success(new FindDrawingsByPropertiesRequest
        {
            Filters = filters
        });
    }
}
