using Tekla.Structures.Geometry3d;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

/// <summary>Axis arithmetic of view coordinate systems; null in or a zero vector gives null.</summary>
internal static class ViewAxes
{
    public static Vector? Cross(Vector? axisX, Vector? axisY)
        => axisX == null || axisY == null ? null : axisX.Cross(axisY);

    public static Vector? Normalize(Vector? vector)
    {
        if (vector == null)
            return null;

        var lengthSquared = (vector.X * vector.X) + (vector.Y * vector.Y) + (vector.Z * vector.Z);
        return lengthSquared <= 1e-12 ? null : vector.GetNormal();
    }
}
