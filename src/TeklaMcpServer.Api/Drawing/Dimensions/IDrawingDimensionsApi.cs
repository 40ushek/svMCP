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

    /// <summary>Deletes each dimension by id and reports the per-id result; one bridge round trip.</summary>
    IReadOnlyList<DeleteDimensionResult> DeleteDimensions(IReadOnlyList<int> dimensionIds);

    /// <summary>
    /// Merges extra points into an existing dimension set. Style and offset carry over and the
    /// chain is not torn down, but Tekla RENUMBERS it — read MergedDimensionId, because the id
    /// passed in stops resolving. Needs at least two points: a set cannot be built from one.
    /// </summary>
    AddDimensionPointsResult AddDimensionPoints(int dimensionId, double[] points, string direction);

    /// <summary>
    /// Rebuilds a dimension set from a new point list, carrying over style and offset.
    /// The set is deleted and recreated, so the id CHANGES — the caller must switch to
    /// NewDimensionId. Needed only when points must be REMOVED; Tekla Open API offers no way
    /// to drop a point from an existing set. To add points, use AddDimensionPoints instead —
    /// it renumbers the chain too, but does not rebuild it.
    /// </summary>
    RecreateDimensionResult RecreateDimension(int dimensionId, double[] points, string direction, double? distance = null);
    CombineDimensionsResult CombineDimensions(int? viewId, IReadOnlyList<int>? dimensionIds, bool previewOnly);
    PlaceControlDiagonalsResult PlaceControlDiagonals(int? viewId, double distance, string attributesFile, int[] includeMaterialTypes);
    PlaceContourAngleDimensionsResult PlaceContourAngleDimensions(int? viewId, double distance, string attributesFile, bool skipRightAngles);
    PlaceContourRadiusDimensionsResult PlaceContourRadiusDimensions(int? viewId, double distance, string attributesFile);
    ArrangeDimensionsResult ArrangeDimensions(int? viewId, double targetGap, bool allowInwardCorrectionFromPartsBounds = false);
}
