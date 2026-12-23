global using static TeklaMcpServer.Tests.DimensionStackTestData;

using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Tests;

/// <summary>Stacks of parallel dimension lines for the arrangement tests.</summary>
internal static class DimensionStackTestData
{
    public static DimensionGroupLineStack Stack(int topDirection, (double X, double Y) direction, params DimensionGroup[] groups)
    {
        var stack = new DimensionGroupLineStack
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = OrientationOf(direction),
            TopDirection = topDirection,
            Direction = direction
        };
        stack.Groups.AddRange(groups);
        return stack;
    }

    /// <summary>One dimension whose line runs along <paramref name="direction"/> at <paramref name="lineOffset"/>.</summary>
    public static DimensionGroup LineGroup(
        int dimensionId, int topDirection, (double X, double Y) direction, double lineOffset, double distance,
        double? leadLineLength = null, double start = 0, double end = 100)
    {
        var horizontal = IsHorizontal(direction);
        var line = horizontal ? Line(start, lineOffset, end, lineOffset) : Line(lineOffset, start, lineOffset, end);
        var orientation = OrientationOf(direction);
        var group = new DimensionGroup
        {
            ViewId = 10,
            ViewType = "FrontView",
            Orientation = orientation,
            TopDirection = topDirection,
            Direction = direction
        };
        group.Members.Add(new DimensionItem
        {
            DimensionId = dimensionId,
            ViewScale = 1,
            Orientation = orientation,
            Distance = distance,
            DirectionX = direction.X,
            DirectionY = direction.Y,
            TopDirection = topDirection,
            ReferenceLine = line,
            LeadLineMain = leadLineLength is not { } lead ? null
                : horizontal ? Line(line.StartX, line.StartY, line.StartX, line.StartY + lead)
                : Line(line.StartX, line.StartY, line.StartX + lead, line.StartY),
            Bounds = TeklaDrawingDimensionsApi.CreateBoundsFromLine(line)
        });
        group.RefreshMetrics();
        return group;
    }

    private static bool IsHorizontal((double X, double Y) direction) =>
        System.Math.Abs(direction.Y) <= System.Math.Abs(direction.X) * 0.01;

    private static string OrientationOf((double X, double Y) direction) =>
        IsHorizontal(direction) ? "horizontal"
        : System.Math.Abs(direction.X) <= System.Math.Abs(direction.Y) * 0.01 ? "vertical"
        : "angled";
}
