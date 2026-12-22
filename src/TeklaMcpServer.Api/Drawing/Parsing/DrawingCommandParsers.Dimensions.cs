using System;
using System.Globalization;
using System.Text.Json;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static CommandParseResult<CreateDimensionRequest> ParseCreateDimensionRequest(string[] args)
    {
        if (args.Length < 4 || !int.TryParse(args[1], out var viewId))
        {
            return CommandParseResult<CreateDimensionRequest>.Fail("Usage: create_dimension <viewId> <pointsJson> <direction> <distance> [attributesFile]");
        }

        var pointsJson = args.Length > 2 ? args[2] : "[]";
        var direction = args.Length > 3 ? args[3] : "horizontal";
        var distance = args.Length > 4 && double.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDistance)
            ? parsedDistance
            : 50.0;
        var attributesFile = args.Length > 5 ? args[5] : string.Empty;

        double[] points;
        try
        {
            points = JsonSerializer.Deserialize<double[]>(pointsJson) ?? Array.Empty<double>();
        }
        catch
        {
            return CommandParseResult<CreateDimensionRequest>.Fail("pointsJson must be a JSON array of numbers");
        }

        return CommandParseResult<CreateDimensionRequest>.Success(new CreateDimensionRequest
        {
            ViewId = viewId,
            Points = points,
            Direction = direction,
            Distance = distance,
            AttributesFile = attributesFile
        });
    }

    public static CommandParseResult<PlaceControlDiagonalsRequest> ParsePlaceControlDiagonalsRequest(string[] args)
    {
        if (!TryParseOptionalViewId(args, out var viewId))
            return CommandParseResult<PlaceControlDiagonalsRequest>.Fail("viewId must be an integer");

        var distance = 60.0;
        if (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]))
        {
            if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out distance) || distance <= 0)
                return CommandParseResult<PlaceControlDiagonalsRequest>.Fail("distance must be a positive number");
        }

        var attributesFile = (args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]))
            ? args[3]
            : "standard";

        // args[4] not present → default [1,2,5]; empty string → include all (no filter); otherwise parse list
        int[] includeMaterialTypes;
        if (args.Length <= 4)
        {
            includeMaterialTypes = new int[] { 1, 2, 5 };
        }
        else if (string.IsNullOrWhiteSpace(args[4]))
        {
            includeMaterialTypes = System.Array.Empty<int>();
        }
        else
        {
            var parts = args[4].Split(',');
            var parsed = new System.Collections.Generic.List<int>();
            foreach (var part in parts)
            {
                if (int.TryParse(part.Trim(), out var mt))
                    parsed.Add(mt);
            }
            includeMaterialTypes = parsed.ToArray();
        }

        return CommandParseResult<PlaceControlDiagonalsRequest>.Success(new PlaceControlDiagonalsRequest
        {
            ViewId = viewId,
            Distance = distance,
            AttributesFile = attributesFile,
            IncludeMaterialTypes = includeMaterialTypes
        });
    }

    public static CommandParseResult<PlaceContourAngleDimensionsRequest> ParsePlaceContourAngleDimensionsRequest(string[] args)
    {
        if (!TryParseOptionalViewId(args, out var viewId))
            return CommandParseResult<PlaceContourAngleDimensionsRequest>.Fail("viewId must be an integer");

        var distance = 4.0;
        if (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]))
        {
            if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out distance) || distance < 0)
                return CommandParseResult<PlaceContourAngleDimensionsRequest>.Fail("distance must be a non-negative number");
        }

        var attributesFile = (args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]))
            ? args[3]
            : "standard";

        var skipRightAngles = true;
        if (args.Length > 4 && !string.IsNullOrWhiteSpace(args[4]))
        {
            if (!bool.TryParse(args[4], out skipRightAngles))
                return CommandParseResult<PlaceContourAngleDimensionsRequest>.Fail("skipRightAngles must be true or false");
        }

        return CommandParseResult<PlaceContourAngleDimensionsRequest>.Success(new PlaceContourAngleDimensionsRequest
        {
            ViewId = viewId,
            Distance = distance,
            AttributesFile = attributesFile,
            SkipRightAngles = skipRightAngles
        });
    }

    public static CommandParseResult<PlaceContourRadiusDimensionsRequest> ParsePlaceContourRadiusDimensionsRequest(string[] args)
    {
        if (!TryParseOptionalViewId(args, out var viewId))
            return CommandParseResult<PlaceContourRadiusDimensionsRequest>.Fail("viewId must be an integer");

        var distance = 0.0;
        if (args.Length > 2 && !string.IsNullOrWhiteSpace(args[2]))
        {
            if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out distance) || distance < 0)
                return CommandParseResult<PlaceContourRadiusDimensionsRequest>.Fail("distance must be a non-negative number");
        }

        var attributesFile = (args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]))
            ? args[3]
            : "standard";

        return CommandParseResult<PlaceContourRadiusDimensionsRequest>.Success(new PlaceContourRadiusDimensionsRequest
        {
            ViewId = viewId,
            Distance = distance,
            AttributesFile = attributesFile
        });
    }

    public static CommandParseResult<MoveDimensionRequest> ParseMoveDimensionRequest(string[] args)
    {
        if (args.Length < 3 ||
            !int.TryParse(args[1], out var dimensionId) ||
            !double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var delta))
        {
            return CommandParseResult<MoveDimensionRequest>.Fail("Usage: move_dimension <dimensionId> <delta>");
        }

        return CommandParseResult<MoveDimensionRequest>.Success(new MoveDimensionRequest
        {
            DimensionId = dimensionId,
            Delta = delta
        });
    }

    public static CommandParseResult<DimensionContextsRequest> ParseDimensionContextsRequest(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var viewId))
            return CommandParseResult<DimensionContextsRequest>.Fail("Usage: get_dimension_contexts <viewId>");

        return CommandParseResult<DimensionContextsRequest>.Success(new DimensionContextsRequest
        {
            ViewId = viewId
        });
    }

    public static CommandParseResult<DeleteDimensionRequest> ParseDeleteDimensionRequest(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var dimensionId))
            return CommandParseResult<DeleteDimensionRequest>.Fail("Usage: delete_dimension <dimensionId>");

        return CommandParseResult<DeleteDimensionRequest>.Success(new DeleteDimensionRequest
        {
            DimensionId = dimensionId
        });
    }

    public static CommandParseResult<CombineDimensionsRequest> ParseCombineDimensionsRequest(string[] args)
    {
        if (!TryParseOptionalViewId(args, out var viewId))
            return CommandParseResult<CombineDimensionsRequest>.Fail("viewId must be an integer");

        var dimensionIdsRaw = args.Length > 2 ? args[2] : string.Empty;
        var dimensionIds = ParseIntList(dimensionIdsRaw);
        if (!string.IsNullOrWhiteSpace(dimensionIdsRaw) && dimensionIds.Count == 0)
            return CommandParseResult<CombineDimensionsRequest>.Fail("dimensionIds must be a comma-separated list of integers");

        var previewOnly = false;
        if (args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]) &&
            !bool.TryParse(args[3], out previewOnly))
        {
            return CommandParseResult<CombineDimensionsRequest>.Fail("previewOnly must be true or false");
        }

        return CommandParseResult<CombineDimensionsRequest>.Success(new CombineDimensionsRequest
        {
            ViewId = viewId,
            DimensionIds = dimensionIds,
            PreviewOnly = previewOnly
        });
    }
}
