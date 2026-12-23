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
        if (command == "log_skill_event")
            return HandleLogSkillEvent(args);

        // Each section answers false for a command that is not its own.
        return TryHandleDrawingCatalogCommands(command, args)
            || TryHandleDrawingCreationCommands(command, args)
            || TryHandleDrawingInteractionCommands(command, args)
            || TryHandleMarkCommands(command, args)
            || TryHandleGeometryCommands(command, args)
            || TryHandleViewCommands(command, args)
            || TryHandleDimensionCommands(command, args);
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
