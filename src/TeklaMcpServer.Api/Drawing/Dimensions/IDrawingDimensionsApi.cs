namespace TeklaMcpServer.Api.Drawing;

public interface IDrawingDimensionsApi
{
    /// <summary>
    /// Returns the dimension groups of the active drawing (or of one view) after reduction:
    /// a set that only repeats another one is represented by it and is not listed separately.
    /// Each dimension set contains one or more segments with computed distances (mm).
    /// </summary>
    GetDimensionsResult GetDimensions(int? viewId);
    GetDimensionContextsResult GetDimensionContexts(int viewId);
    MoveDimensionResult MoveDimension(int dimensionId, double delta);
    MoveDimensionResult MoveAngleDimension(int dimensionId, double delta);
    DrawDimensionTextBoxesResult DrawDimensionTextBoxes(int? viewId, int? dimensionId, string color, string group);
    DrawAngleDimensionDebugGeometryResult DrawAngleDimensionDebugGeometry(int? viewId, int? dimensionId, string group);
    AngleDimensionDebugResult GetAngleDimensionDebug(int? viewId, int? dimensionId);
    CreateDimensionResult CreateDimension(int viewId, double[] points, string direction, double distance, string attributesFile);
    DeleteDimensionResult  DeleteDimension(int dimensionId);
    CombineDimensionsResult CombineDimensions(int? viewId, IReadOnlyList<int>? dimensionIds, bool previewOnly);
    PlaceControlDiagonalsResult PlaceControlDiagonals(int? viewId, double distance, string attributesFile, int[] includeMaterialTypes);
    PlaceContourAngleDimensionsResult PlaceContourAngleDimensions(int? viewId, double distance, string attributesFile, bool skipRightAngles);
    PlaceContourRadiusDimensionsResult PlaceContourRadiusDimensions(int? viewId, double distance, string attributesFile);
    ArrangeDimensionsResult ArrangeDimensions(int? viewId, double targetGap, bool allowInwardCorrectionFromPartsBounds = false);
}
