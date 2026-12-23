using System;
using System.Globalization;
using TeklaMcpServer.Api.Drawing.ViewLayout;

namespace TeklaMcpServer.Api.Drawing;

public static partial class DrawingCommandParsers
{
    public static CommandParseResult<MoveViewRequest> ParseMoveViewRequest(string[] args)
    {
        if (args.Length < 4)
            return CommandParseResult<MoveViewRequest>.Fail("Usage: move_view <viewId> <dx> <dy> [abs]");

        if (!int.TryParse(args[1], out var viewId))
            return CommandParseResult<MoveViewRequest>.Fail("viewId must be an integer");

        if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var dx) ||
            !double.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var dy))
        {
            return CommandParseResult<MoveViewRequest>.Fail("dx and dy must be numbers");
        }

        var absolute = args.Length > 4 && string.Equals(args[4], "abs", StringComparison.OrdinalIgnoreCase);
        return CommandParseResult<MoveViewRequest>.Success(new MoveViewRequest
        {
            ViewId = viewId,
            Dx = dx,
            Dy = dy,
            Absolute = absolute
        });
    }

    public static CommandParseResult<SetViewScaleRequest> ParseSetViewScaleRequest(string[] args)
    {
        if (args.Length < 3)
            return CommandParseResult<SetViewScaleRequest>.Fail("Usage: set_view_scale <viewIdsCsv> <scale>");

        var ids = ParseIntList(args[1]);
        if (ids.Count == 0)
            return CommandParseResult<SetViewScaleRequest>.Fail("No valid view IDs provided");

        if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) || scale <= 0)
            return CommandParseResult<SetViewScaleRequest>.Fail("scale must be a positive number");

        return CommandParseResult<SetViewScaleRequest>.Success(new SetViewScaleRequest
        {
            ViewIds = ids,
            Scale = scale
        });
    }

    public static FitViewsToSheetRequest ParseFitViewsToSheetRequest(string[] args)
    {
        var request = new FitViewsToSheetRequest { Margin = null, Gap = 4.0, TitleBlockHeight = 0.0, ApplyMode = DrawingLayoutApplyMode.FinalOnly };

        if (args.Length > 1 &&
            double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var margin))
            request.Margin = margin;

        if (args.Length > 2 &&
            double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var gap))
            request.Gap = gap;

        if (args.Length > 3 &&
            double.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var titleBlockHeight))
            request.TitleBlockHeight = titleBlockHeight;

        // Scale-policy tokens can appear at any position (positional args are numeric, so no ambiguity)
        for (int i = 1; i < args.Length; i++)
        {
            if (string.Equals(args[i], "debugpreview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "debug", StringComparison.OrdinalIgnoreCase))
            {
                request.ApplyMode = DrawingLayoutApplyMode.DebugPreview;
                continue;
            }

            if (string.Equals(args[i], "finalonly", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "production", StringComparison.OrdinalIgnoreCase))
            {
                request.ApplyMode = DrawingLayoutApplyMode.FinalOnly;
                continue;
            }

            if (string.Equals(args[i], "preserveexistingscales", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "preservemixedscales", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "keepscale", StringComparison.OrdinalIgnoreCase))
            {
                request.ScalePolicy = DrawingScalePolicy.PreserveExistingScales;
                request.ScalePolicyGiven = true;
                continue;
            }

            if (string.Equals(args[i], "uniformallnondetail", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "strictuniformscale", StringComparison.OrdinalIgnoreCase))
            {
                request.ScalePolicy = DrawingScalePolicy.UniformAllNonDetail;
                request.ScalePolicyGiven = true;
                continue;
            }

            if (string.Equals(args[i], "planner:keepprojection", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerMode = DrawingLayoutPlannerMode.ConstraintKeepProjection;
                request.PlannerGiven = true;
                continue;
            }

            const string variantPrefix = "planner-variant:";
            if (args[i].StartsWith(variantPrefix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(args[i].Substring(variantPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var plannerVariant)
                && plannerVariant >= 0)
            {
                request.PlannerVariant = plannerVariant;
                continue;
            }

            if (string.Equals(args[i], "planner:balanced", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerMode = DrawingLayoutPlannerMode.ConstraintBalanced;
                request.PlannerGiven = true;
                continue;
            }

            if (string.Equals(args[i], "planner:preferscale", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerMode = DrawingLayoutPlannerMode.ConstraintPreferScale;
                request.PlannerGiven = true;
                continue;
            }

            if (string.Equals(args[i], "no-opposite-side", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerAllowOppositeSide = false;
                continue;
            }

            if (string.Equals(args[i], "allow-main-view-shift", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerAllowMainViewShift = true;
                continue;
            }

            // The deprecated planner, by name; "current" is what it was called before.
            if (string.Equals(args[i], "planner:legacy", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "planner:current", StringComparison.OrdinalIgnoreCase))
            {
                request.PlannerMode = DrawingLayoutPlannerMode.Legacy;
                request.PlannerGiven = true;
                continue;
            }

            if (string.Equals(args[i], "uniformmainwithsectionexceptions", StringComparison.OrdinalIgnoreCase))
            {
                request.ScalePolicy = DrawingScalePolicy.UniformMainWithSectionExceptions;
                request.ScalePolicyGiven = true;
                continue;
            }

            if (Enum.TryParse<SecondaryScalePolicy>(args[i], ignoreCase: true, out var secondaryPolicy)
                && Enum.IsDefined(typeof(SecondaryScalePolicy), secondaryPolicy))
            {
                request.SecondaryScalePolicy = secondaryPolicy;
                continue;
            }
        }

        // The constraint planner keeps the views' scales unless a scale policy is asked
        // for by name. Bringing every view to one scale shrinks small views that were
        // drawn larger than the assembly, and the drawing reads worse for it.
        if (request.PlannerMode != DrawingLayoutPlannerMode.Legacy && !request.ScalePolicyGiven)
            request.ScalePolicy = DrawingScalePolicy.PreserveExistingScales;

        return request;
    }
}
