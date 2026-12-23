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

    /// <summary>What a dimension is attached to; the caller supplies its own way to read the model object.</summary>
    public static DimensionSourceKind ResolveSourceKind(
        object? relatedObject,
        System.Func<Tekla.Structures.Drawing.ModelObject, Tekla.Structures.Model.ModelObject?> selectModelObject)
    {
        if (relatedObject == null)
            return DimensionSourceKind.Unknown;

        if (relatedObject is GridLine)
            return DimensionSourceKind.Grid;

        if (relatedObject is Tekla.Structures.Drawing.Part)
            return DimensionSourceKind.Part;

        if (relatedObject is Tekla.Structures.Drawing.ModelObject drawingModelObject)
        {
            var modelObject = selectModelObject(drawingModelObject);
            if (modelObject is Tekla.Structures.Model.Part)
                return DimensionSourceKind.Part;

            if (modelObject != null && modelObject.GetType().Name.IndexOf("Grid", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return DimensionSourceKind.Grid;
        }

        var typeName = relatedObject.GetType().Name;
        if (typeName.IndexOf("Grid", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return DimensionSourceKind.Grid;
        if (typeName.IndexOf("Part", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return DimensionSourceKind.Part;

        return DimensionSourceKind.Unknown;
    }
}
