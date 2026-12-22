using System;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static CommandParseResult<SelectDrawingObjectsRequest> ParseSelectDrawingObjectsRequest(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            return CommandParseResult<SelectDrawingObjectsRequest>.Fail(
                "Missing model object IDs. Use comma-separated IDs.");
        }

        var targetModelIds = ParseIntList(args[1]).ToHashSet();
        if (targetModelIds.Count == 0)
            return CommandParseResult<SelectDrawingObjectsRequest>.Fail("No valid model object IDs provided");

        return CommandParseResult<SelectDrawingObjectsRequest>.Success(new SelectDrawingObjectsRequest
        {
            TargetModelIds = targetModelIds.ToList()
        });
    }

    public static CommandParseResult<FilterDrawingObjectsRequest> ParseFilterDrawingObjectsRequest(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            return CommandParseResult<FilterDrawingObjectsRequest>.Fail(
                "Missing objectType. Example: Mark, Part, DimensionBase");
        }

        return CommandParseResult<FilterDrawingObjectsRequest>.Success(new FilterDrawingObjectsRequest
        {
            ObjectType = args[1],
            SpecificType = args.Length > 2 ? args[2] : string.Empty
        });
    }
}
