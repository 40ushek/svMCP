using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;

namespace TeklaMcpServer.Api.Drawing;

internal static class DimensionRelatedObjectHelper
{
    /// <summary>Drawing object id (not the id of the model object behind it).</summary>
    public static bool TryGetRelatedObjectId(object? relatedObject, out int id)
    {
        id = 0;
        if (relatedObject == null)
            return false;

        if (relatedObject is DrawingObject drawingObject)
        {
            try
            {
                var drawingId = drawingObject.GetIdentifier().ID;
                if (drawingId > 0)
                {
                    id = drawingId;
                    return true;
                }
            }
            catch
            {
            }
        }

        return false;
    }
}
