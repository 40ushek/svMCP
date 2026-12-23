namespace TeklaMcpServer.Api.Drawing.ViewLayout;

/// <summary>
/// Which planner lays out the views in fit_views_to_sheet. The constraint planner
/// (ROADMAP_CONSTRAINT_LAYOUT.md) is the main one: a caller that names no planner
/// gets <see cref="ConstraintBalanced"/> on every drawing but a GA. When it finds no layout,
/// the drawing is left as it was and the caller is told so.
/// </summary>
public enum DrawingLayoutPlannerMode
{
    /// <summary>
    /// Plain packing of the views on the sheet, followed by projection alignment. For GA
    /// drawings, whose views have no base view to stand around, and for a drawing with
    /// nothing the constraint planner could build a layout around.
    /// </summary>
    Packing,

    /// <summary>Constraint planner; no view leaves its side or the base view's axis.</summary>
    ConstraintKeepProjection,

    /// <summary>
    /// Constraint planner, the default; a section may change sides to keep the scale, but leaves
    /// the base view's axis only when the drawing would otherwise lose two scale steps.
    /// </summary>
    ConstraintBalanced,

    /// <summary>Constraint planner; a section leaves its side or axis whenever that keeps a larger scale.</summary>
    ConstraintPreferScale
}
