using System;
using Tekla.Structures.Model;

namespace TeklaBridge.Commands;

internal sealed partial class DrawingCommandHandler : ICommandHandler
{
    private const string NoActiveDrawingErrorJson = "{\"error\":\"No drawing is currently open\"}";
    private const string NoMatchingModelIdsInDrawingErrorJson = "{\"error\":\"None of the specified model IDs were found in the active drawing\"}";

    private readonly Model _model;
    private readonly TextWriter _output;

    private readonly TeklaMcpServer.Api.Drawing.ViewDimensionContextProvider _dimensionContexts;

    public DrawingCommandHandler(Model model, TextWriter output,
        TeklaMcpServer.Api.Drawing.ViewDimensionContextProvider dimensionContexts)
    {
        _model = model;
        _output = output;
        _dimensionContexts = dimensionContexts;
    }

    public bool TryHandle(string command, string[] args)
    {
        switch (command)
        {
            case "list_drawings":
            case "find_drawings":
            case "open_drawing":
            case "close_drawing":
            case "update_drawing":
            case "delete_drawing":
            case "export_drawings_pdf":
            case "find_drawings_by_properties":
            case "get_selected_drawings_in_document_manager":
                return TryHandleDrawingCatalogCommands(command, args);

            case "create_ga_drawing":
            case "create_single_part_drawing":
            case "create_assembly_drawing":
                return TryHandleDrawingCreationCommands(command, args);

            case "select_drawing_objects":
            case "filter_drawing_objects":
            case "get_drawing_context":
            case "get_sheet_objects_debug":
                return TryHandleDrawingInteractionCommands(command, args);

            case "get_drawing_views":
            case "get_drawing_layout_context":
            case "get_drawing_section_sides":
            case "get_drawing_detail_marks":
            case "get_drawing_section_marks":
            case "move_view":
            case "set_view_scale":
            case "fit_views_to_sheet":
            case "arrange_views_only":
            case "get_drawing_reserved_areas":
                return TryHandleViewCommands(command, args);

            case "get_drawing_dimensions":
            case "get_dimension_contexts":
            case "capture_dimension_observation":
            case "draw_dimension_text_boxes":
            case "draw_angle_dimension_debug_geometry":
            case "get_angle_dimension_debug":
            case "get_dimension_text_placement_debug":
            case "get_dimension_source_debug":
            case "get_dimension_groups_debug":
            case "get_dimension_orchestration_debug":
            case "get_dimension_action_plan":
            case "get_dimension_ai_orchestration_plan":
            case "get_dimension_chain_coverage":
            case "get_dimension_arrangement_debug":
            case "arrange_dimensions":
            case "combine_dimensions":
            case "move_dimension":
            case "move_angle_dimension":
            case "create_dimension":
            case "create_dimensions_batch":
            case "add_dimension_points":
            case "recreate_dimension":
            case "delete_dimension":
            case "delete_dimensions_batch":
            case "check_dimensions":
            case "dimension_facts":
            case "place_control_diagonals":
            case "place_contour_angle_dimensions":
            case "place_contour_radius_dimensions":
                return TryHandleDimensionCommands(command, args);

            case "get_part_geometry_in_view":
            case "get_all_parts_geometry_in_view":
            case "get_part_solid_geometry_in_view":
            case "get_part_candidate_points_in_view":
            case "get_part_points_in_view":
            case "get_all_part_points_in_view":
            case "get_assembly_outline":
            case "get_structural_outline":
            case "get_structural_chain_positions":
            case "get_view_dimension_context":
            case "draw_structural_chain_positions":
            case "get_contact_candidate_points":
            case "get_part_degrees_of_freedom":
            case "get_grid_axes":
            case "get_drawing_view_context":
            case "get_drawing_parts":
            case "draw_debug_overlay":
            case "draw_mark_boxes":
            case "draw_selected_mark_text_boxes":
            case "draw_selected_mark_resolved_geometry":
            case "draw_selected_mark_object_aligned_box":
            case "draw_selected_mark_part_axis_geometry":
            case "clear_debug_overlay":
                return TryHandleGeometryCommands(command, args);

            case "arrange_marks":
            case "arrange_marks_force":
            case "arrange_marks_no_collisions":
            case "move_mark":
            case "create_part_marks":
            case "set_mark_content":
            case "delete_all_marks":
            case "resolve_mark_overlaps":
            case "get_drawing_marks":
                return TryHandleMarkCommands(command, args);

            case "log_skill_event":
                return HandleLogSkillEvent(args);

            default:
                return false;
        }
    }

    // ── Private helpers ────────────────────────────────────────────────────

    private bool HandleLogSkillEvent(string[] args)
    {
        if (args.Length < 4)
        {
            WriteError("log_skill_event requires: eventType (start|task|finish), skillName, runId, [detail]");
            return true;
        }

        var eventType = args[1];
        if (eventType != "start" && eventType != "task" && eventType != "finish")
        {
            WriteError("eventType must be one of: start, task, finish");
            return true;
        }

        var skillName = args[2];
        var runId = args[3];
        var detail = args.Length > 4 ? args[4] : string.Empty;

        TeklaMcpServer.Api.Diagnostics.PerfTrace.Write(
            "skill-progress",
            eventType,
            0,
            $"runId={runId} skill={skillName} {detail}".Trim());

        WriteJson(new { logged = true, eventType, skillName, runId });
        return true;
    }
}
