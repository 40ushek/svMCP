global using static TeklaMcpServer.Tests.MarkTestData;

using TeklaMcpServer.Api.Algorithms.Marks;
using TeklaMcpServer.Api.Drawing;

namespace TeklaMcpServer.Tests;

/// <summary>Marks for the layout tests; a mark is anchored at its own position unless told otherwise.</summary>
internal static class MarkTestData
{
    public static MarkLayoutPlacement Placement(
        int id, double x, double y, double width, double height,
        (double X, double Y)? anchor = null, (double Dx, double Dy)? axis = null,
        bool leader = false, bool canMove = true, bool withCorners = false) => new()
    {
        Id = id,
        X = x,
        Y = y,
        Width = width,
        Height = height,
        AnchorX = anchor?.X ?? x,
        AnchorY = anchor?.Y ?? y,
        HasLeaderLine = leader,
        HasAxis = axis.HasValue,
        AxisDx = axis?.Dx ?? 0,
        AxisDy = axis?.Dy ?? 0,
        CanMove = canMove,
        LocalCorners = withCorners ? CenteredRectangle(width, height) : []
    };

    public static MarkLayoutItem Item(
        double x, double y, double width, double height,
        (double X, double Y)? anchor = null, (double Dx, double Dy)? axis = null,
        (double X, double Y)? sourceCenter = null, int? sourcePartId = null,
        bool leader = false, bool withCorners = false) => new()
    {
        Id = 1,
        CurrentX = x,
        CurrentY = y,
        Width = width,
        Height = height,
        AnchorX = anchor?.X ?? x,
        AnchorY = anchor?.Y ?? y,
        HasLeaderLine = leader,
        HasAxis = axis.HasValue,
        AxisDx = axis?.Dx ?? 0,
        AxisDy = axis?.Dy ?? 0,
        SourceCenterX = sourceCenter?.X,
        SourceCenterY = sourceCenter?.Y,
        SourceKind = sourcePartId.HasValue ? MarkLayoutSourceKind.Part : MarkLayoutSourceKind.Unknown,
        SourceModelId = sourcePartId,
        LocalCorners = withCorners ? CenteredRectangle(width, height) : []
    };

    private static List<double[]> CenteredRectangle(double width, double height) =>
        Rectangle(-width / 2, -height / 2, width / 2, height / 2);
}
