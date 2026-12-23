using System;
using System.Collections.Generic;
using Tekla.Structures.Drawing;
using TeklaMcpServer.Api.Drawing.ViewLayout;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static int? ParseOptionalViewId(string[] args, int index = 1)
    {
        if (args.Length > index && int.TryParse(args[index], out var viewId))
            return viewId;

        return null;
    }

    private static bool TryParseOptionalViewId(string[] args, out int? viewId)
    {
        viewId = null;
        if (args.Length <= 1 || string.IsNullOrWhiteSpace(args[1]))
            return true;

        if (!int.TryParse(args[1], out var parsed))
            return false;

        viewId = parsed;
        return true;
    }

    public static List<int> ParseIntList(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            return new List<int>();

        return csv!
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => int.TryParse(x, out _))
            .Select(int.Parse)
            .Distinct()
            .ToList();
    }

    private static NonNegativeDoubleParseResult ParseOptionalNonNegativeDoubleArg(
        string[] args,
        int index,
        double defaultValue,
        string argumentName)
    {
        var value = defaultValue;
        if (args.Length > index)
        {
            if (!double.TryParse(args[index], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
                return NonNegativeDoubleParseResult.Fail($"{argumentName} must be a number");

            if (value < 0)
                return NonNegativeDoubleParseResult.Fail($"{argumentName} must be >= 0");
        }

        return NonNegativeDoubleParseResult.Success(value);
    }
}

public sealed class FindDrawingsRequest
{
    public string NameContains { get; set; } = string.Empty;
    public string MarkContains { get; set; } = string.Empty;
}

public sealed class OpenDrawingRequest
{
    public Guid RequestedGuid { get; set; }

    // When false, the drawing is activated in the background without rendering the
    // Drawing Editor (DrawingHandler.SetActiveDrawing showDrawing=false) — much faster
    // for batch operations. Defaults to true to preserve interactive open behavior.
    public bool ShowDrawing { get; set; } = true;
}

public sealed class ExportDrawingsPdfRequest
{
    public List<string> RequestedGuids { get; set; } = new();
    public string OutputDirectory { get; set; } = string.Empty;
}

public sealed class FindDrawingsByPropertiesRequest
{
    public List<DrawingPropertyFilter> Filters { get; set; } = new();
}

public sealed class SelectDrawingObjectsRequest
{
    public List<int> TargetModelIds { get; set; } = new();
}

public sealed class FilterDrawingObjectsRequest
{
    public string ObjectType { get; set; } = string.Empty;
    public string SpecificType { get; set; } = string.Empty;
}

public sealed class ModelObjectDrawingCreationRequest
{
    public int ModelObjectId { get; set; }
    public string DrawingProperties { get; set; } = "standard";
    public bool OpenDrawing { get; set; } = true;
}

public sealed class GaDrawingCreationRequest
{
    public string DrawingProperties { get; set; } = "standard";
    public bool OpenDrawing { get; set; } = true;
    public string ViewName { get; set; } = string.Empty;
}

public sealed class MoveViewRequest
{
    public int ViewId { get; set; }
    public double Dx { get; set; }
    public double Dy { get; set; }
    public bool Absolute { get; set; }
}

public sealed class CreateDimensionRequest
{
    public int Row { get; set; } = 1;
    // The batch writer carries the already validated scope here.
    internal bool? UsePanelReference { get; set; }
    public string RuleSet { get; set; } = string.Empty;
    public int ViewId { get; set; }
    public double[] Points { get; set; } = Array.Empty<double>();
    public string ContextId { get; set; } = string.Empty;
    public string[] PointIds { get; set; } = Array.Empty<string>();
    public string Direction { get; set; } = "horizontal";
    public double? Distance { get; set; }
    public string AttributesFile { get; set; } = string.Empty;
    public string? DimensionType { get; set; }
    public double? PaperGapMm { get; set; }
    public string ExcludePrefixes { get; set; } = string.Empty;
    public string ExcludeMaterials { get; set; } = string.Empty;
}

public sealed class PlaceControlDiagonalsRequest
{
    public int? ViewId { get; set; }
    public double Distance { get; set; } = 60.0;
    public string AttributesFile { get; set; } = "standard";
    /// <summary>MATERIAL_TYPE values to include. Default: 1=Steel, 2=Concrete, 5=Timber. Empty = include all.</summary>
    public int[] IncludeMaterialTypes { get; set; } = [1, 2, 5];
}

public sealed class PlaceContourAngleDimensionsRequest
{
    public int? ViewId { get; set; }
    public double Distance { get; set; } = 4.0;
    public string AttributesFile { get; set; } = "standard";
    public bool SkipRightAngles { get; set; } = true;
}

public sealed class PlaceContourRadiusDimensionsRequest
{
    public int? ViewId { get; set; }
    public double Distance { get; set; } = 0.0;
    public string AttributesFile { get; set; } = "standard";
}

/// <summary>Outcome of parsing bridge command arguments into a typed request.</summary>
public sealed class CommandParseResult<TRequest>
    where TRequest : new()
{
    public bool IsValid { get; private set; }
    public string Error { get; private set; } = string.Empty;
    public TRequest Request { get; private set; } = new();

    public static CommandParseResult<TRequest> Success(TRequest request) =>
        new() { IsValid = true, Request = request };

    public static CommandParseResult<TRequest> Fail(string error) =>
        new() { IsValid = false, Error = error };
}

public sealed class NonNegativeDoubleParseResult
{
    public bool IsValid { get; private set; }
    public string Error { get; private set; } = string.Empty;
    public double Value { get; private set; }

    public static NonNegativeDoubleParseResult Success(double value) =>
        new() { IsValid = true, Value = value };

    public static NonNegativeDoubleParseResult Fail(string error) =>
        new() { IsValid = false, Error = error };
}

public sealed class SetViewScaleRequest
{
    public List<int> ViewIds { get; set; } = new();
    public double Scale { get; set; }
}

public sealed class MoveDimensionRequest
{
    public int DimensionId { get; set; }
    public double Delta { get; set; }
}

public sealed class MoveMarkRequest
{
    public int MarkId { get; set; }
    public double InsertionX { get; set; }
    public double InsertionY { get; set; }
}

public sealed class FitViewsToSheetRequest
{
    public double? Margin { get; set; }  // null = auto-read from drawing layout
    public double Gap { get; set; }
    public double TitleBlockHeight { get; set; }
    public DrawingScalePolicy ScalePolicy { get; set; } = DrawingScalePolicy.UniformAllNonDetail;
    public DrawingLayoutApplyMode ApplyMode { get; set; } = DrawingLayoutApplyMode.DebugPreview;
    public SecondaryScalePolicy SecondaryScalePolicy { get; set; } = SecondaryScalePolicy.SameAsMain;
    public DrawingLayoutPlannerMode PlannerMode { get; set; } = DrawingLayoutPlannerMode.ConstraintBalanced;
    public int PlannerVariant { get; set; }

    /// <summary>False when the caller forbade sections on the side opposite their own.</summary>
    public bool PlannerAllowOppositeSide { get; set; } = true;

    /// <summary>True when the caller let main views slide off the base view's axis to make room.</summary>
    public bool PlannerAllowMainViewShift { get; set; }

    /// <summary>True when the caller named a planner; false when the default stands.</summary>
    public bool PlannerGiven { get; set; }

    /// <summary>True when the caller named a scale policy.</summary>
    public bool ScalePolicyGiven { get; set; }

    /// <summary>
    /// For a drawing the constraint planner is not the default on: what the caller
    /// named stays, the rest goes back to the legacy planner and its own default,
    /// one scale for all views.
    /// </summary>
    public void UseLegacyDefaults()
    {
        if (PlannerGiven)
            return;

        PlannerMode = DrawingLayoutPlannerMode.Legacy;
        if (!ScalePolicyGiven)
            ScalePolicy = DrawingScalePolicy.UniformAllNonDetail;
    }
}

public sealed class DeleteDimensionRequest
{
    public int DimensionId { get; set; }
}

public sealed class CombineDimensionsRequest
{
    public int? ViewId { get; set; }
    public List<int> DimensionIds { get; set; } = new();
    public bool PreviewOnly { get; set; }
}

public sealed class DeleteDimensionsBatchRequest
{
    public IReadOnlyList<int> DimensionIds { get; set; } = Array.Empty<int>();
}

public sealed class PartGeometryInViewRequest
{
    public int ViewId { get; set; }
    public int ModelId { get; set; }
}

public sealed class PartPointsInViewRequest
{
    public int ViewId { get; set; }
    public int ModelId { get; set; }
}

public sealed class GridAxesRequest
{
    public int ViewId { get; set; }
}

public sealed class DimensionContextsRequest
{
    public int ViewId { get; set; }
}

public sealed class DrawingViewContextRequest
{
    public int ViewId { get; set; }
}

public sealed class CreatePartMarksRequest
{
    public string ContentAttributesCsv { get; set; } = string.Empty;
    public string MarkAttributesFile { get; set; } = string.Empty;
    public string FrameType { get; set; } = string.Empty;
    public string ArrowheadType { get; set; } = string.Empty;
}
