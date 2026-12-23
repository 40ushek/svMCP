namespace TeklaMcpServer.Api.Drawing;

internal static class DrawingPointMath
{
    /// <summary>Midpoint of one coordinate; a coordinate missing in one point is taken from the other.</summary>
    internal static double GetMidpointCoordinate(double[] first, double[] second, int index)
    {
        var firstValue = first.Length > index ? first[index] : 0.0;
        var secondValue = second.Length > index ? second[index] : firstValue;
        return (firstValue + secondValue) / 2.0;
    }

    /// <summary>Centre of two points, or an empty array when either has no X/Y.</summary>
    internal static double[] CreateCenterPoint(double[] first, double[] second)
        => first.Length < 2 || second.Length < 2
            ? []
            :
            [
                GetMidpointCoordinate(first, second, 0),
                GetMidpointCoordinate(first, second, 1),
                GetMidpointCoordinate(first, second, 2)
            ];
}
