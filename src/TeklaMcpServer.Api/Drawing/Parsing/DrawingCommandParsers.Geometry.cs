using System;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static CommandParseResult<PartGeometryInViewRequest> ParsePartGeometryInViewRequest(string[] args)
    {
        if (args.Length < 3
            || !int.TryParse(args[1], out var viewId)
            || !int.TryParse(args[2], out var modelId))
        {
            return CommandParseResult<PartGeometryInViewRequest>.Fail("Usage: get_part_geometry_in_view <viewId> <modelId>");
        }

        return CommandParseResult<PartGeometryInViewRequest>.Success(new PartGeometryInViewRequest
        {
            ViewId = viewId,
            ModelId = modelId
        });
    }

    public static CommandParseResult<PartPointsInViewRequest> ParsePartPointsInViewRequest(string[] args)
    {
        if (args.Length < 3
            || !int.TryParse(args[1], out var viewId)
            || !int.TryParse(args[2], out var modelId))
        {
            return CommandParseResult<PartPointsInViewRequest>.Fail("Usage: get_part_points_in_view <viewId> <modelId>");
        }

        return CommandParseResult<PartPointsInViewRequest>.Success(new PartPointsInViewRequest
        {
            ViewId = viewId,
            ModelId = modelId
        });
    }

    public static CommandParseResult<GridAxesRequest> ParseGridAxesRequest(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var viewId))
            return CommandParseResult<GridAxesRequest>.Fail("Usage: get_grid_axes <viewId>");

        return CommandParseResult<GridAxesRequest>.Success(new GridAxesRequest
        {
            ViewId = viewId
        });
    }

    public static CommandParseResult<DrawingViewContextRequest> ParseDrawingViewContextRequest(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var viewId))
            return CommandParseResult<DrawingViewContextRequest>.Fail("Usage: get_drawing_view_context <viewId>");

        return CommandParseResult<DrawingViewContextRequest>.Success(new DrawingViewContextRequest
        {
            ViewId = viewId
        });
    }
}
