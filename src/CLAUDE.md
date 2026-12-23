# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

**svMCP** is a Windows-only MCP (Model Context Protocol) server that bridges Claude and other MCP clients to **Tekla Structures 2021 / 2025** (a structural BIM design application). It exposes Tekla model and drawing operations as MCP tools over stdio transport.

## Build & Run

```bash
# MCP server + bridge (bridge is copied to TeklaMcpServer/bin/<cfg>/net8.0-windows/bridge/)
dotnet build src/TeklaMcpServer/TeklaMcpServer.csproj -c Release

# Bridge-only rebuild
dotnet build src/TeklaBridge/TeklaBridge.csproj -c Release

# Tests
dotnet test src/TeklaMcpServer.Tests/TeklaMcpServer.Tests.csproj
```

- Requires .NET 8 SDK, .NET Framework 4.8, and Tekla Structures 2025 (Windows only)
- The server communicates via **stdio** — launched by an MCP client, not run interactively
- **Claude Desktop is NOT used** — but TeklaMcpServer.exe can still be locked: an MCP client (VS Code extension, Claude Code) keeps the server process alive while a session is open, so `dotnet build`/`dotnet test` may fail with MSB3021/MSB3027 on `TeklaMcpServer.exe` or `TeklaMcpServer.dll`.
  - A bridge-only rebuild still works while a session is open — but **not** because the bridge is short-lived. `PersistentBridge` starts `TeklaBridge.exe --loop` and keeps it alive for the whole session. It works because the running bridge for TS2025 is the copy in the Tekla extensions folder, while `dotnet build` writes to `src/TeklaBridge/bin/`. Deploying over the extensions copy **does** fail with a file lock — stop the bridge process first.
  - To build or test without stopping the session, redirect output:
    `dotnet test src/TeklaMcpServer.Tests/TeklaMcpServer.Tests.csproj -c Release -p:BaseOutputPath=E:/repos/svMCP/.codex-build/<name>/`
    (use forward slashes — backslashes get mangled and MSBuild creates junk directories)
- Deployment to `C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\` is **not** fully automatic:
  - the `DeployToExtensions` target in Host .csproj copies `@(HostOutput)` — this covers `TeklaMcpServer.Api.dll` but **not** `TeklaBridge.exe`
  - `TeklaBridge.exe` must be copied by hand after a bridge rebuild — see [README.md](../README.md) "Деплой TeklaBridge для TS2025"
  - the manual step is deliberate: `TeklaBridge.exe.config` (with `<codeBase>` entries) lives in that folder and is created once by hand
  - after changing anything in `TeklaMcpServer.Api` that the bridge returns, copy **all three** of `TeklaBridge.exe`, `TeklaMcpServer.Api.dll` and `SolidContacts.Core.dll`, or the bridge keeps answering from the stale DLL with no error
  - `SolidContacts.Core.dll` joined that list when `TeklaMcpServer.Api` took a direct reference on it; missing, it is not a stale answer but a `FileNotFoundException` on the first contact call
  - reading layout tables (title block, parts list) needs two more files beside `TeklaBridge.exe`, copied by hand from `C:\TeklaStructures\2025.0\bin\`: `Tekla.Structures.GrpcContracts.dll` and `Microsoft.Win32.Registry.dll`. Missing, nothing fails loudly: `fit_views_to_sheet` and `get_drawing_reserved_areas` report `tableCount: 0` and lay views out as if the sheet had no tables. The views log then has `reserved_tables_skip reason=presentation_model_failed` with the missing assembly named in `inner=`. Found on a newly set-up machine on 2026-11-11, where restarting the bridge, Tekla and the computer did not help
  - logging also requires `Serilog.dll`, `Serilog.Sinks.File.dll`, `System.Diagnostics.DiagnosticSource.dll` and `System.Threading.Channels.dll` beside `TeklaBridge.exe`; preserve the extensions copy of `TeklaBridge.exe.config` and merge the Serilog 4.3.0 binding redirect into it without removing Tekla entries

## Architecture

### Two-process design

```
MCP client
    │  stdio (JSON-RPC / MCP)
    ▼
TeklaMcpServer.exe  (net8.0-windows)
    │  PersistentBridge: one long-lived process, JSON lines over stdin/stdout
    ▼
TeklaBridge.exe  (net48)
    │  .NET Remoting IPC (TS2021) / Trimble.Remoting MMF (TS2025)
    ▼
Tekla Structures 2021 / 2025
```

**Why two processes?** MCP SDK requires .NET 8+; Tekla Open API requires .NET Framework 4.8. Two different CLRs cannot run in the same process.

**TS2025 deployment:** For TS2025, TeklaBridge.exe must run from the Tekla extensions folder so that the installed DLLs (FileVersion `2025.0.52577.0`) are loaded instead of NuGet copies (`2025.0.0.0`). The extensions folder and the channel name format differ.

| Version | IPC transport | TeklaBridge location |
|---|---|---|
| TS2021 | .NET Remoting, named pipes | `bridge/` next to TeklaMcpServer |
| TS2025 | Trimble.Remoting, MMF | `C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\` |

The server starts TeklaBridge once with `--loop` and sends it commands as JSON lines (30 s response timeout; the process is restarted after a failure). For manual checks a command can also be passed as the first CLI argument.

### Projects

- **TeklaMcpServer/** — MCP server (net8.0-windows). Entry point: [Program.cs](TeklaMcpServer/Program.cs)
- **TeklaBridge/** — Bridge subprocess (net48). Entry point: [TeklaBridge/Program.cs](TeklaBridge/Program.cs)
- **TeklaMcpServer.Api/** — All Tekla API logic (net48): interfaces, DTOs, and implementations. The single place for all Tekla interaction code.
- **TeklaBridge.Controller/** — Tray app (net8.0-windows) that owns the `TeklaBridge.exe --loop` process; the MCP server reaches it over a named pipe. See [TeklaBridge/ROADMAP_TRAY_CONTROL.md](TeklaBridge/ROADMAP_TRAY_CONTROL.md)
- **Shared/** — Code shared by the server, bridge and controller (protocol, paths, logging)

There is no `svMCP` project under `src/` any more (it is not in `svMCP.sln`); `svMCP` is the repository name.

### Responsibility split

| Layer | Project | Role |
|---|---|---|
| MCP Tools | `TeklaMcpServer/Tools/` | **Thin wrappers only** — call `RunBridge()`, parse JSON, return string |
| Bridge dispatcher | `TeklaBridge/Commands/` | Route command to the right `TeklaMcpServer.Api` class, serialize result |
| All Tekla logic | `TeklaMcpServer.Api/` | Interfaces, DTOs, and all Tekla API implementations |

New Tekla logic goes entirely into `TeklaMcpServer.Api/`. TeklaBridge stays as a thin command dispatcher. MCP tools stay as thin wrappers.

### MCP Tool Registration

`Program.cs` calls `.WithToolsFromAssembly()`, which auto-discovers all classes annotated with `[McpServerToolType]` and methods annotated with `[McpServerTool]`.

**To add a new tool:**
1. Define interface + DTOs + implementation in `TeklaMcpServer.Api/`
2. Wire command in `TeklaBridge/Commands/ModelCommandHandler.cs` or `DrawingCommandHandler.cs`
3. Add thin `[McpServerTool]` wrapper in `TeklaMcpServer/Tools/` calling `RunBridge("command_name", ...args)`

### File Structure

```
src/
├── TeklaMcpServer.Api/       # ALL Tekla API code (net48) — interfaces, DTOs, implementations
│   ├── Selection/            # IModelSelectionApi, ModelObjectInfo, TeklaModelSelectionApi
│   │                         # ISelectionCacheManager, SelectionCacheManager
│   │                         # SelectionResult, ToolInputSelectionHandler
│   ├── Drawing/              # Views, marks, dimensions, geometry, contexts, command parsers
│   ├── Algorithms/           # Geometry, mark layout, bin packing (no Tekla drawing calls)
│   └── Filtering/
│       ├── Common/           # FilterExpressionParser, FilterTokenizer, FilterAstBuilder, FilterHelper
│       │                     # FilterNode, GroupNode, SimpleExpressionNode, Token, TokenType, exceptions
│       ├── Drawing/          # DrawingObjectsFilterHelper
│       └── Model/            # IModelFilteringApi, ModelObjectFilter, FilteredModelObjectsResult
│                             # TeklaModelFilteringApi
├── TeklaMcpServer/           # MCP server (net8.0-windows)
│   ├── Program.cs            # Entry point — MCP host config
│   └── Tools/                # Thin MCP tool wrappers
│       ├── Shared/           # RunBridge() helper
│       ├── Connection/       # check_connection
│       ├── Model/            # Model tools
│       └── Drawing/          # Drawing tools
├── TeklaBridge/              # Bridge process (net48) — command dispatcher only
│   ├── Program.cs            # Entry point + IPC fix + Console capture
│   └── Commands/
│       ├── ModelCommandHandler.cs
│       └── DrawingCommandHandler*.cs
├── TeklaBridge.Controller/   # Tray app, owns the bridge process
└── Shared/                   # Protocol, paths, logging shared by the processes
```

## Available Tools

Полный и актуальный список инструментов поддерживается в `README.md` и `ROADMAP.md`.
Ниже — краткий перечень основных групп.

### Connection

| Tool | Description |
|------|-------------|
| `check_connection` | Verify connection to Tekla Structures; return model name/path |

### Model

| Tool | Description |
|------|-------------|
| `get_selected_elements_properties` | Properties of selected elements: Part, BoltGroup, Weld, RebarGroup — all types |
| `get_selected_elements_total_weight` | Total weight of selected elements (kg) |
| `select_elements_by_class` | Select model elements by Tekla class number |
| `filter_model_objects_by_type` | Filter / select model objects by type (beam, plate, bolt, assembly…) |

### Drawing

| Tool | Description |
|------|-------------|
| `list_drawings` | List all drawings in the model |
| `find_drawings` | Search by name / mark (case-insensitive contains) |
| `find_drawings_by_properties` | Search by multiple JSON filters (name, mark, type, status) |
| `export_drawings_to_pdf` | Export drawings to PDF by GUID |
| `create_general_arrangement_drawing` | Create GA drawing from a saved model view via macro |
| `open_drawing` | Open (activate) drawing by GUID |
| `close_drawing` | Close active drawing |
| `get_drawing_context` | Active drawing and currently selected objects |
| `select_drawing_objects` | Select drawing objects by model object IDs |
| `filter_drawing_objects` | Filter drawing objects by type (Mark, Part, DimensionBase…) |
| `set_mark_content` | Modify mark content and font settings |
| `get_drawing_views` | Read drawing views and sheet/layout data |
| `move_view` | Move a drawing view |
| `set_view_scale` | Set one or many view scales |
| `fit_views_to_sheet` | Auto-fit and arrange views on sheet |
| `get_drawing_marks` | Read marks and text bounding boxes |
| `create_part_marks` | Create part marks with configured content/style |
| `delete_all_marks` | Delete all marks in active drawing |
| `resolve_mark_overlaps` | Resolve mark text overlaps per view |
| `arrange_marks` | Full mark auto-layout per view |
| `arrange_marks_no_collisions` | Run arrange + repeated overlap cleanup until stable |
| `get_drawing_dimensions` | Read drawing dimensions with `dimensionType`, `viewId/viewType`, orientation, `direction`, `topDirection`, `referenceLine`, set/segment bounds and nullable `textBounds` |
| `get_dimension_chain_coverage` | Check one dimension against a specific anchor question: whether its points land on real part geometry, per point `matched`/`fallbackOnly`/missing; read-only, for a targeted review check, not a mandatory pre-placement scan |
| `move_dimension` | Move a dimension by delta |
| `create_dimension` | Create a `StraightDimensionSet` |
| `delete_dimension` | Delete a `StraightDimensionSet` |
| `get_part_geometry_in_view` | Read part geometry in view coordinates |
| `get_contact_candidate_points` | Candidate dimension points where the parts of a view touch; names both parts; `draw=true` paints them into the drawing; optional `modelIds` searches pairs only within that named set |
| `get_structural_chain_positions` | Four preliminary structural dimension chains with supported coordinates and completeness; the only coordinate source for dimension placement. Every part the view draws takes part unless the caller excludes it (`excludePrefixes`/`excludeMaterials`, echoed back as `exclusions`); the code ships no exclusions, since prefixes and material names are each plant’s own convention in its own language. `mainPartModelIds` names the assembly’s main part and `mainPartUnresolvedModelIds` keeps “could not ask the assembly” apart from “not the main part” |
| `get_part_degrees_of_freedom` | Read-only contact diagnostic per part: axes without an observed qualifying `FaceToFace`/`Touching` contact; never selects or creates dimensions |
| `draw_structural_chain_positions` | Dev/debug: draw one preliminary structural chain side (`Top`/`Bottom`/`Left`/`Right`; default `Bottom`) as lines; takes the same exclusions and echoes them on both exits; it never creates dimensions |
| `get_grid_axes` | Read drawing grid axes for a specific view |

### Контрольные диагональные размеры

Используйте команду `place_control_diagonals` — она делает всё автоматически.
Ручной подход (ниже) нужен только если команда недоступна.

**Текст двух диагоналей:** обе диагонали пересекаются вблизи центра ассемблеи,
поэтому их тексты накладываются. Решение в коде: если диагонали пересекаются
(`SegmentsProperlyIntersect`), вторая размерная линия ставится на `distance * 2`
— тогда тексты расходятся. Если диагонали не пересекаются — оба `distance` одинаковые.

**Ручной алгоритм:**
1. `get_drawing_dimensions viewId` — получить все snap-точки
2. Собрать уникальные точки: все `startX/Y` и `endX/Y` из всех сегментов
3. Построить convex hull — угловые точки это и есть внешние corners
4. Создать `create_dimension` для каждой диагонали hull

**Вектор направления** для диагонали `(dx, dy)`:
direction = `"-dy,dx,0"` (перпендикуляр к диагонали)

**Важно:** snap-точки размеров не всегда покрывают всю внешнюю геометрию.
Если hull даёт неверный угол — использовать `get_part_geometry_in_view`
для получения реального контура детали.

### Текущее состояние dimensions API

- `Drawing/Dimensions` уже разнесён на `Query / Commands / Arrangement`
- `get_drawing_dimensions` сейчас отдаёт line-based read model:
  - set-level: `dimensionType`, `viewId`, `viewType`, `viewScale`, `orientation`, `direction`, `topDirection`, `referenceLine`, `bounds`
  - segment-level: `bounds`, `textBounds`, `dimensionLine`, `leadLineMain`, `leadLineSecond`
- `textBounds` — оценка по полигону текста; `null`, если построить его не удалось
- measured value пока не торчит в публичный JSON; compile-spike подтверждён через `StraightDimension.Value.GetUnformattedString()`
- dimensions arrangement сейчас перепроектируется по эталону `E:\repos\svMCP\dim`
- `arrange_dimensions` — публичный MCP-инструмент; `get_dimension_arrangement_debug` есть только как команда моста
- контракт для будущего arrange:
  - входной gap задаётся в бумажных единицах
  - внутри он переводится в drawing units как `paperGap * viewScale`
  - `move_dimension` по-прежнему двигает `StraightDimensionSet.Distance` в drawing/sheet units

## Critical Tekla API Patterns

### IPC / Remoting Connection (version-dependent)

TeklaBridge selects the fix strategy based on the compiled API version:

```csharp
var apiVersion = typeof(Model).Assembly.GetName().Version;
if (apiVersion == null || apiVersion.Major < 2025)
    ApplyIpcChannelFix();      // TS2021: reflection patch of named-pipe channel names
else
    ApplyTs2025ChannelVersionFix(teklaRoot); // TS2025: patch FileVersion suffix if fields are initialized
```

#### TS2021 — IPC Channel Fix (named pipes)

When TeklaBridge stdout is a pipe (redirected by MCP server), Tekla computes IPC channel names without the `-Console` suffix, causing `RemotingException: Failed to connect to an IPC Port`. The fix scans all static string fields across all Tekla assemblies and corrects the channel names:

```csharp
// Touch public assemblies so they load
_ = typeof(Tekla.Structures.Model.Model);
_ = typeof(Tekla.Structures.Drawing.DrawingHandler);

// Force-load Internal assemblies — NOT auto-loaded
var dir = Path.GetDirectoryName(typeof(DrawingHandler).Assembly.Location) ?? "";
foreach (var dll in Directory.GetFiles(dir, "Tekla.Structures.*Internal*.dll"))
    try { Assembly.LoadFrom(dll); } catch { }

// Fix all broken channel names (pattern: "Tekla.Structures.*-:*")
var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) {
    if (!asm.GetName().Name.StartsWith("Tekla.Structures")) continue;
    Type[] types; try { types = asm.GetTypes(); } catch { continue; }
    foreach (var t in types)
        foreach (var f in t.GetFields(flags)) {
            if (f.FieldType != typeof(string)) continue;
            try {
                var val = f.GetValue(null)?.ToString() ?? "";
                if (val.StartsWith("Tekla.Structures.") && val.Contains("-:"))
                    f.SetValue(null, val.Replace("-:", "-Console:"));
            } catch { }
        }
}
```

This must execute **before** `new Model()` or `new DrawingHandler()`. Affects three channels:
- `Tekla.Structures.Model-Console:2021.0.0.0`
- `Tekla.Structures.Drawing-Console:2021.0.0.0`
- `Tekla.Structures.TeklaStructures-Console:2021.0.0.0`

#### TS2025 — Extensions folder deployment (MMF / Trimble.Remoting)

TS2025 uses `Trimble.Remoting` over Memory Mapped Files. Channel name includes the installed **FileVersion** (`2025.0.52577.0`), not the NuGet AssemblyVersion (`2025.0.0.0`).

**The only working solution:** run TeklaBridge from the Tekla extensions folder with an `exe.config` that has `<codeBase>` entries pointing to installed DLLs. CLR then loads the installed DLLs which have the correct FileVersion baked into their static channel name fields.

```
C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\
    TeklaBridge.exe          ← copy of built bridge
    TeklaBridge.exe.config   ← custom config with <codeBase> entries for all Tekla DLLs
    TeklaMcpServer.Api.dll
    System.Text.Json.dll     ← non-Tekla runtime deps
    Newtonsoft.Json.dll
    ...
```

`TeklaMcpServer` prefers this path automatically via `ResolveBridgePath()` in `ModelTools.Shared.cs`.

### Console.Out Capture

Tekla writes internal diagnostics to `Console.Out` during API calls — this would corrupt the JSON output. Capture before any Tekla API call:

```csharp
var realOut = Console.Out;
var teklaLog = new StringWriter();
Console.SetOut(teklaLog); // Tekla writes here

// All JSON output goes via realOut
realOut.WriteLine(JsonSerializer.Serialize(result));
```

### Common API Patterns

```csharp
// Connection
var model = new Model();
bool connected = model.GetConnectionStatus();

// Model selection
var enumerator = new ModelObjectSelector().GetSelectedObjects(); // ModelObjectEnumerator

// Report properties
double weight = 0;
modelObject.GetReportProperty("WEIGHT", ref weight);

// Drawing list
var drawings = new DrawingHandler().GetDrawings(); // DrawingEnumerator
```

### Layout Table Bounds Contract

Tekla layout table bounds are read from the Presentation Model (`DrawingPresentationModelInterface.Connection`) via `GetObjectPresentation(tableId)` → `Segment`.

**Fallback chain** (in `DrawingReservedAreaReader.TryGetSegmentBounds`):

1. **Canvas markers** (`TryGetCanvasBounds`): `Primitives[0]` = min-corner `LinePrimitive`, `Primitives[2]` = max-corner `LinePrimitive`. Works for simple fixed-width tables (e.g. `MPD_rev`). Confirmed by `MpdQR.Core.Presentation.QRpresentation` which uses the identical contract.

2. **Line-only accumulation** (`AccumulateLinePrimitiveBounds`): recursively collects only `LinePrimitive` endpoints (ignoring `TextPrimitive`). Required for multi-column dynamic tables (e.g. `_assemblyMultiLayerPartList`) whose top-level primitives are `TextPrimitive` + `PrimitiveGroup`s. Without this step, column-header text pushes `maxX` far beyond the visible frame (200.875 vs correct 165 for a 160mm table).

3. **Full accumulation** (`AccumulatePrimitiveBounds`): all primitive types including `TextPrimitive`. Last resort only — may over-extend bounds.

**Do not** replace step 1 with step 2 for templates that emit canvas markers — markers give exact frame corners in O(1).

**Cache lifetime**: `ReadLayoutInfo()` caches by `drawingId` in a static field on `DrawingReservedAreaReader`. TeklaBridge is a persistent process (`--loop`), not one launched per MCP call, so the cache survives between calls. It is invalidated explicitly on `open_drawing` and `close_drawing`; whether other changes to the drawing invalidate it has not been verified — treat a stale table bound as possible after editing the layout table outside those two commands.

## Key Dependencies

| Package | Version | Purpose |
|---------|---------|---------|
| `ModelContextProtocol` | 1.0.0 | MCP server SDK |
| `Microsoft.Extensions.Hosting` | 8.0.0 | DI / hosting |
| `Tekla.Structures` | 2025.0.0 | Core Tekla API |
| `Tekla.Structures.Model` | 2025.0.0 | Model manipulation |
| `Tekla.Structures.Drawing` | 2025.0.0 | Drawing API |

## Diagnostics

| File | Content |
|------|---------|
| `%LOCALAPPDATA%\svMCP\Logs\operations-*.log` | MCP/bridge timings, connection errors, and channel fix diagnostics |
| `%LOCALAPPDATA%\svMCP\Logs\dimensions-*.log` | Dimension tracing and context reads |
| `%LOCALAPPDATA%\svMCP\Logs\views-*.log` | View layout tracing |
| `%LOCALAPPDATA%\svMCP\LayoutCases\<drawing guid>.json` | Input of the last `fit_views_to_sheet` run per drawing, for offline replay of the constraint layout planner; overwritten on every run, never cleaned up |
| `%LOCALAPPDATA%\svMCP\DimensionContextCases\<drawing guid>_<view id>_<hash>.json` | Input of the last view dimension context read per drawing, view and part selection, for offline replay of the chain rules (copy to `cases/dimension_context_cases`); overwritten on every read, never cleaned up |
| `%LOCALAPPDATA%\svMCP\Logs\marks-*.log` | Mark operations |
| `%LOCALAPPDATA%\svMCP\Logs\geometry-*.log` | Geometry and cache tracing |

Each stream rolls daily and at 4 MiB. Dimensions and views retain up to 32
files; the others retain up to 16. All use a 14-day age limit. The tray
`Open log` menu opens this directory. Bridge logger
initialization failures fall back to `%TEMP%\svmcp-bridge-startup.log`.
