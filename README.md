# svMCP — Tekla Structures MCP Server

MCP (Model Context Protocol) сервер для работы с **Tekla Structures 2021 и 2025** через Claude Desktop и другие MCP-клиенты.

## Требования

- Windows 10/11
- .NET 8 SDK
- .NET Framework 4.8 (входит в Windows 10+)
- Tekla Structures **2021** или **2025** (установленная и запущенная)

## Установка и настройка

### 1. Сборка

```bash
dotnet build src/TeklaMcpServer/TeklaMcpServer.csproj -c Release
```

Автоматически собирает `TeklaMcpServer` (net8.0) + `TeklaBridge` (net48) и копирует TeklaBridge.exe в `bin/Release/net8.0-windows/bridge/`.

### 2. Настройка Claude Desktop

`%APPDATA%\Claude\claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "tekla": {
      "command": "D:\\repos\\svMCP\\src\\TeklaMcpServer\\bin\\Release\\net8.0-windows\\TeklaMcpServer.exe"
    }
  }
}
```

### 3. Деплой после изменений

```bash
# 1. Закрыть MCP-клиент (или см. обход ниже)
# 2. Собрать
dotnet build src/TeklaMcpServer/TeklaMcpServer.csproj -c Release
# 3. Открыть клиент заново
```

> **Важно:** `TeklaMcpServer.exe` заблокирован, пока открыта сессия любого MCP-клиента —
> Claude Desktop, расширения VS Code или Claude Code. Сборка падает с `MSB3021` / `MSB3027`
> на `TeklaMcpServer.exe` или `TeklaMcpServer.dll`.
>
> **Обход без закрытия сессии** — перенаправить вывод сборки:
> ```bash
> dotnet test src/TeklaMcpServer.Tests/TeklaMcpServer.Tests.csproj -c Release \
>   -p:BaseOutputPath=E:/repos/svMCP/.codex-build/<имя>/
> ```
> Только прямые слэши: с обратными MSBuild создаёт мусорные папки прямо в `src`.
>
> **TeklaBridge пересобирается горячо, но не потому, что он короткоживущий.**
> `TeklaBridge.exe --loop` запускает и держит всю сессию не сам MCP-сервер, а отдельный
> процесс `TeklaBridge.Controller.exe` (трей-приложение, см. «Дополнительно для Tekla
> Structures 2025» ниже и `.agents/skills/tekla-bridge/SKILL.md`); MCP-сервер обращается
> к нему по named pipe. Сборка проходит потому, что для TS2025 работает копия из папки
> расширений Tekla, а `dotnet build` пишет в `src/TeklaBridge/bin/`; результат
> копируется в `bridge/` целью `BuildAndCopyTeklaBridge`.
>
> А вот **разворачивание в папку расширений упрётся в блокировку файла** — мост надо
> сначала остановить через контроллер (не убивать процесс напрямую). См. следующий
> раздел и `.agents/skills/tekla-bridge/SKILL.md`.

### Дополнительно для Tekla Structures 2025

TeklaBridge должен запускаться из папки расширений Tekla, а не из стандартной `bridge/` директории.
Это необходимо, потому что Tekla генерирует `exe.config` с `<codeBase>` записями, которые
указывают на установленные DLL с правильными версиями (FileVersion `2025.0.52577.0`, а не NuGet `2025.0.0.0`).

Папка расширений: `C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\`

**Деплой TeklaBridge для TS2025:**

Мостом с 2026-09-26 владеет не MCP-сервер, а отдельный процесс
`TeklaBridge.Controller.exe` (трей-приложение, `TeklaMcpServer/bin/<Config>/net8.0-windows/controller/`).
Перед копированием файлов в extensions-папку мост нужно остановить **через контроллер**
(named pipe `svMcpTeklaBridgeController`), а не `Stop-Process` по `TeklaBridge.exe` —
это расходится с внутренним состоянием контроллера и после Stop мост **не** поднимается
сам собой на следующий вызов, нужен явный Resume. Рабочий скрипт для
`status`/`stop`/`resume`/`restart` через pipe и объяснение — в
`.agents/skills/tekla-bridge/SKILL.md`.

```powershell
# Сборка TeklaBridge — сессию MCP-клиента закрывать не нужно.
# Перед копированием: остановить мост через контроллер (см. skill выше), не Stop-Process.
dotnet build src/TeklaBridge/TeklaBridge.csproj -c Release

# Скопировать TeklaBridge.exe, TeklaMcpServer.Api.dll и SolidContacts.Core.dll
$src = "src\TeklaBridge\bin\Release\net48"
$dst = "C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP"
New-Item -ItemType Directory -Force $dst
Copy-Item "$src\TeklaBridge.exe" $dst
Copy-Item "$src\TeklaMcpServer.Api.dll" $dst
Copy-Item "$src\SolidContacts.Core.dll" $dst
# Также скопировать сторонние зависимости (System.Text.Json, Newtonsoft.Json и т.д.)
# На новой машине дополнительно — из C:\TeklaStructures\2025.0\bin\ в ту же папку:
#   Tekla.Structures.GrpcContracts.dll и Microsoft.Win32.Registry.dll
# Без них мост работает, но таблицы чертежа (штамп, спецификация) не читаются,
# и fit_views_to_sheet молча считает лист пустым (tableCount = 0).
# Затем возобновить мост через контроллер (Resume/Restart) — сам он не запустится.
```

Тот же шаг в bash:

```bash
dotnet build src/TeklaBridge/TeklaBridge.csproj -c Release
EXT="C:/TeklaStructures/2025.0/Environments/common/extensions/svMCP"
cp src/TeklaBridge/bin/Release/net48/TeklaBridge.exe \
   src/TeklaBridge/bin/Release/net48/TeklaMcpServer.Api.dll \
   src/TeklaBridge/bin/Release/net48/SolidContacts.Core.dll "$EXT/"
```

> **Копировать обязательно все три файла.** Если изменить что-то в `TeklaMcpServer.Api`
> и обновить только `TeklaBridge.exe`, мост продолжит отвечать из старой `TeklaMcpServer.Api.dll` —
> без ошибки, просто без новых данных. `SolidContacts.Core.dll` попал в этот список позже:
> `TeklaMcpServer.Api` теперь ссылается на него напрямую, и без него мост упадёт на
> `FileNotFoundException` при первом же обращении к геометрии контактов. Цель `DeployToExtensions` в `Host.csproj` копирует
> `@(HostOutput)` и `TeklaBridge.exe` туда не включает, поэтому шаг ручной.

**exe.config:** создаётся вручную один раз и хранится в extensions-папке.
Содержит `<bindingRedirect>` + `<codeBase>` для всех Tekla DLL, указывающие на `C:\TeklaStructures\2025.0\bin\`.
Исходник-генератор: `C:\temp\GenConfig2.ps1`.

**Развёртывание на новой машине (опыт 2026-11-10).**

- Конфиг можно взять с другой машины, но **версии системных сборок в нём нужно сверить** с
  `C:\TeklaStructures\2025.0\bin\`. При том же `FileVersion` Tekla (`2025.0.52577.0`) там оказались
  другие `System.Memory` (4.0.1.2, в чужом конфиге 4.0.5.0), `System.Buffers` (4.0.3.0, было 4.0.5.0) и
  `System.Runtime.CompilerServices.Unsafe` (6.0.0.0, было 6.0.3.0). Несовпадение даёт мост, который
  падает при запуске с `FileLoadException ... System.Memory` и в контроллере виден как
  `TeklaBridge closed stdout before returning a response`. Проверка без контроллера:
  `cd <extensions>\svMCP && TeklaBridge.exe check_connection`.
- Кроме трёх файлов выше положите в папку остальные зависимости из `src/TeklaBridge/bin/Release/net48/`
  (Serilog, `System.Text.Json` и т.д.), **кроме** тех, на которые в `exe.config` есть `<codeBase>`:
  их грузят из установленной Tekla.
- **Контроллер определяет путь к мосту один раз при старте** (`BridgeControllerService`). Если папку
  расширений создали, когда контроллер уже работал, он продолжит запускать мост из `bridge/`
  (симптом: в ошибке канал `...Console:2025.0.0.0`). Нужно перезапустить сам контроллер (пункт «Exit»
  в трее или `Stop-Process -Name TeklaBridge.Controller`) и запустить заново.
- Верный признак успеха: в ошибке подключения имя канала содержит `2025.0.52577.0`, а при
  открытой модели `check_connection` возвращает `status: connected`. Без запущенной Tekla с открытой
  моделью сервис канала не существует, и ответ будет `Not connected`, даже если мост настроен верно.
- В `.mcp.json` путь к `TeklaMcpServer.exe` абсолютный: при другой раскладке дисков (`D:` или `E:`)
  его нужно поправить, иначе MCP-сервер `tekla` не стартует.

TeklaMcpServer автоматически определяет наличие TS2025 и запускает мост из extensions-папки,
если файл существует (`ResolveBridgePath()` в `ModelTools.Shared.cs`).

## Архитектура

```
Claude Desktop
    │  stdio (JSON-RPC / MCP)
    ▼
TeklaMcpServer.exe  (net8.0-windows)
    │  named pipe (svMcpTeklaBridgeController)
    ▼
TeklaBridge.Controller.exe  (net8.0-windows, tray)
    │  Process.Start → stdout pipe, sole owner of the child process
    ▼
TeklaBridge.exe  (net48)
    │  .NET Remoting IPC (TS2021) / Trimble.Remoting MMF (TS2025)
    ▼
Tekla Structures 2021 / 2025
```

С 2026-09-26 (`TeklaBridge.Controller`, см. `src/TeklaBridge/ROADMAP_TRAY_CONTROL.md`)
мостом владеет не MCP-сервер, а этот отдельный трей-процесс; MCP-сервер — тонкий
pipe-клиент и сам его запускает, если pipe недоступен. Управление (`stop`/`resume`/
`restart`) описано в `.agents/skills/tekla-bridge/SKILL.md`, включая сценарий деплоя.

### Почему два процесса Tekla-моста?

Tekla Structures Open API требует **net48**.
MCP SDK требует **net8+**. Совместить в одном процессе невозможно — разные рантаймы, разные CLR.
(Контроллер — третий процесс, но не из-за CLR: он нужен для владения жизненным циклом
моста независимо от MCP-клиента, см. выше.)

| Версия | IPC-механизм | Особенность запуска |
|---|---|---|
| TS2021 | .NET Remoting, named pipes | Reflection-фикс имени канала (суффикс `-Console:`) |
| TS2025 | Trimble.Remoting, Memory Mapped Files | Запуск из extensions-папки с `exe.config` + `<codeBase>` |

TeklaBridge — тонкая net48-обёртка. Сервер запускает её один раз с `--loop` и отправляет команды JSON-строками;
для ручной проверки команду можно передать и аргументом. Ответа сервер ждёт 30 секунд, после чего завершает мост
и запускает его заново на следующем вызове.

## Структура проекта

```
src/
├── TeklaMcpServer.Api/       # Весь Tekla API код (net48) — интерфейсы, DTO, реализации
│   ├── Selection/            # IModelSelectionApi, ModelObjectInfo, TeklaModelSelectionApi
│   │                         # ISelectionCacheManager, SelectionCacheManager
│   │                         # SelectionResult, ToolInputSelectionHandler
│   ├── Drawing/              # Общий drawing-layer: DrawingContext, DrawingViewContext,
│   │                         # MarksViewContext, API/DTO/builder-ы по views/marks/dimensions
│   │                         # DrawingViewInfo, DrawingViewsResult, DrawingMarkInfo, …
│   │                         # План по областям: ROADMAP_*.md рядом с кодом
│   ├── Algorithms/
│   │   ├── Geometry/         # ConvexHull, FarthestPointPair, PolygonGeometry
│   │   ├── Packing/          # MaxRectsBinPacker
│   │   └── Marks/            # MarkLayoutEngine, candidate generation, scoring, overlap resolver
│   └── Filtering/
│       ├── Common/           # FilterExpressionParser, FilterTokenizer, FilterAstBuilder, FilterHelper…
│       ├── Drawing/          # DrawingObjectsFilterHelper
│       └── Model/            # IModelFilteringApi, DTOs, TeklaModelFilteringApi
├── TeklaMcpServer/           # MCP сервер (net8.0-windows)
│   ├── Program.cs            # Точка входа, конфигурация MCP host
│   └── Tools/                # Тонкие MCP-обёртки
│       ├── Shared/           # RunBridge(), общий код
│       ├── Connection/       # check_connection
│       ├── Model/            # Model tools
│       └── Drawing/          # Drawing tools
├── TeklaBridge/              # Bridge процесс (net48) — только диспетчер команд
│   ├── Program.cs            # Точка входа + IPC fix + Console capture
│   └── Commands/
│       ├── ModelCommandHandler.cs
│       └── DrawingCommandHandler*.cs
├── TeklaMcpServer.Host/      # Локальная debug-утилита (net48) для проверки геометрии в открытом чертеже
└── TeklaMcpServer.Tests/     # Тесты (xunit, net8.0-windows)
```

### Разделение ответственности

| Слой | Проект | Роль |
|---|---|---|
| MCP Tools | `TeklaMcpServer/Tools/` | **Только тонкие обёртки** — вызов `RunBridge()`, разбор JSON, возврат строки |
| Bridge dispatcher | `TeklaBridge/Commands/` | Диспетчеризация команд к классам `TeklaMcpServer.Api`, сериализация результата |
| Весь Tekla код | `TeklaMcpServer.Api/` | Интерфейсы, DTO и все реализации Tekla API |

`TeklaMcpServer.Api` — отдельный net48-проект (не shared с net8-сервером), его ценность — в чёткой границе контрактов внутри bridge-процесса: обзорность, тестируемость через mock и готовность к поддержке нескольких версий Tekla.

## Доступные инструменты

### Соединение

| Инструмент | Описание |
|---|---|
| `check_connection` | Проверить соединение с Tekla Structures; вернуть имя и путь модели |

### Модель

| Инструмент | Описание |
|---|---|
| `get_selected_elements_properties` | Свойства выделенных элементов: Part, BoltGroup, Weld, RebarGroup — все типы |
| `get_selected_elements_total_weight` | Суммарный вес выделенных элементов (кг) |
| `select_elements_by_class` | Выделить элементы по номеру класса Tekla |
| `filter_model_objects_by_type` | Найти и выделить объекты модели по типу (beam, plate, bolt, assembly…) |

Синтаксис выражений `filter_model_objects_by_type`:
- правило: `Категория|Свойство|Оператор|Значение`, правила разделяются `;`
- `|AND` или `|OR` в конце правила связывает его со **следующим**: `Part|PROFILE|IS_EQUAL|HEA300|AND;Part|CLASS|IS_EQUAL|3`
- группы в скобках (в том числе вложенные) связываются `|AND;` или `|OR;`; регистр операторов не важен
- неверное правило, неизвестный оператор, свойство или тип возвращают ошибку, а не пустой или неполный результат

### Чертежи

> Требуется открытый Drawing Editor в Tekla Structures

| Инструмент | Описание |
|---|---|
| `list_drawings` | Список всех чертежей модели |
| `find_drawings` | Поиск по имени и/или марке (contains, без учёта регистра) |
| `find_drawings_by_properties` | Поиск по нескольким свойствам (JSON-фильтры) |
| `get_selected_drawings_in_document_manager` | Чертежи, выделенные пользователем в Document Manager |
| `open_drawing` | Открыть (активировать) чертёж по GUID; `showDrawing=false` — в фоне, без показа в редакторе |
| `close_drawing` | Закрыть активный чертёж |
| `update_drawing` | Обновить чертёж по GUID |
| `delete_drawing` | Удалить чертёж по GUID |
| `export_drawings_to_pdf` | Экспорт чертежей в PDF по GUID |
| `create_general_arrangement_drawing` | Legacy workaround: создать GA-чертёж из сохранённого вида модели через макрос |
| `create_single_part_drawing` | Создать Single Part drawing через Tekla Open API |
| `create_assembly_drawing` | Создать Assembly drawing через Tekla Open API |
| `get_drawing_context` | Активный чертёж и выделенные объекты |
| `get_drawing_layout_context` | Coarse `DrawingContext`: drawing/sheet/views/reserved layout |
| `get_drawing_view_context` | Detailed `DrawingViewContext` для одного вида |
| `get_sheet_objects_debug` | Dev/debug: все объекты листа, их bbox и кандидаты reserved areas |
| `select_drawing_objects` | Выделить объекты чертежа по ID модельных объектов |
| `filter_drawing_objects` | Фильтр объектов чертежа по типу (Mark, Part, DimensionBase…) |
| `set_mark_content` | Изменить содержимое и шрифт марок |
| `get_drawing_views` | Все виды активного чертежа: позиция, масштаб, размер, размеры листа |
| `get_drawing_reserved_areas` | Reserved areas листа: таблицы, margins и итоговые blocked zones |
| `get_drawing_section_sides` | Стороны секционных видов относительно базового вида |
| `move_view` | Переместить вид на листе (абсолютно или на смещение) |
| `set_view_scale` | Изменить масштаб одного или нескольких видов |
| `fit_views_to_sheet` | Основной путь авторасстановки видов. На чертежах сборок и деталей работает новый планировщик (стороны видов, проекционная связь, разрезы у своих линий) и сохраняет масштабы; `plannerRescale=true` — подбор масштабов сборки и сечений. На GA по умолчанию работает устаревший планировщик (`planner=Legacy`) с подбором общего стандартного масштаба |
| `arrange_views_only` | Та же расстановка видов без изменения их масштабов |
| `get_drawing_marks` | Прочитать марки: позиция, bbox/OBB, `resolvedGeometry`, перекрытия, leader lines, содержимое PropertyElement; фильтрация по виду |
| `create_part_marks` | Создать марки детали с заданным содержимым и стилем |
| `delete_all_marks` | Удалить все марки на активном чертеже |
| `move_mark` | Переместить одну марку в заданную точку вставки |
| `get_drawing_parts` | Модельные объекты **всего чертежа** (не одного вида): PART_POS, PART_PREFIX, ASSEMBLY_POS, PROFILE, MATERIAL, NAME. `partPrefix` — то, из чего пишется фильтр исключений; `partPrefixKnown=false` означает, что Tekla не отдала свойство, а не что префикса нет. По умолчанию ответ сжатый: записи, совпадающие во всех прочитанных полях (включая префикс и `partPrefixKnown`), объединены в одну со `count` и всеми `modelIds`; `BoltArray`, `EdgeChamfer`, `ReferenceModel`, `Connection` скрыты, но посчитаны в `hiddenByType`. `total` — объектов до фильтра, `returnedObjects` — объектов в `parts`, `returnedGroups` — записей в `parts`. `includeTypes` возвращает скрытые типы (`all` — все), `verbose=true` — полный список по одному объекту |
| `get_drawing_dimensions` | Все `StraightDimensionSet` активного чертежа: id, `dimensionType`, distance, `viewId/viewType`, orientation, `direction`, `topDirection`, `referenceLine`, bbox set/segments, `dimensionLine`, `leadLineMain/Second`, `textBounds` |
| `get_dimension_contexts` | Internal/context read path для размеров по виду |
| `get_dimension_chain_coverage` | Проверка одного размера на конкретный вопрос: попадают ли его точки на реальную геометрию детали (`matched`/`fallbackOnly`/missing); read-only, для точечной проверки в review, не для массового прохода |
| `arrange_dimensions` | Детерминированная раздвижка параллельных стеков размеров через `Distance` |
| `combine_dimensions` | Controlled combine path для совместимых наборов размеров |
| `move_dimension` | Сдвинуть размерную линию на delta (изменяет `StraightDimensionSet.Distance`) |
| `create_dimension` | Создать `StraightDimensionSet` по набору точек |
| `delete_dimension` | Удалить `StraightDimensionSet` по ID |
| `move_angle_dimension` | Сдвинуть `AngleDimension`; типы `AngleAtVertex*` Tekla API визуально не двигает — вернётся `moved=false` с причиной |
| `place_control_diagonals` | Контрольные диагональные размеры по реальной solid-геометрии видимых деталей вида; фильтрация по `MATERIAL_TYPE` (по умолчанию сталь/бетон/дерево, без утеплителя); направление всегда снизу вверх |
| `place_contour_angle_dimensions` | Угловые размеры в вершинах контура единственной ContourPlate; старые угловые размеры вида заменяются |
| `place_contour_radius_dimensions` | Радиусы дуговых участков контура ContourPlate |
| `get_part_geometry_in_view` | Получить геометрию детали (bbox, start/end, оси) в локальной СК вида |
| `get_all_parts_geometry_in_view` | Пакетно получить геометрию всех деталей вида за один вызов |
| `get_part_points_in_view` | Характерные точки детали в локальной СК вида |
| `get_all_part_points_in_view` | То же для всех деталей вида |
| `get_structural_chain_positions` | Четыре предварительные цепочки позиций по конструктивной геометрии; единственный источник координат для постановки размеров, с опорами и признаком полноты. В геометрию входят **все** детали вида; необязательные `excludePrefixes`/`excludeMaterials` убирают лишнее (для деревянной модели — `R,S,M`) и возвращаются в ответе полем `exclusions`. `mainPartModelIds` называет главную деталь сборки, `mainPartUnresolvedModelIds` — детали, у которых сборку не удалось спросить |
| `get_contact_candidate_points` | Точки касания деталей вида как кандидаты для размера; каждая точка называет обе детали; `draw=true` рисует формы и точки в чертеже; `modelIds` ограничивает поиск парами внутри названного набора |
| `get_part_degrees_of_freedom` | Read-only диагностика контактов: для каждой детали показывает оси без наблюдаемого подходящего контакта `FaceToFace`/`Touching`; не выбирает и не создаёт размеры |
| `draw_structural_chain_positions` | Dev/debug: показать одну предварительную сторону (`Top`/`Bottom`/`Left`/`Right`, по умолчанию `Bottom`) линиями по структурному контуру; размеры не создаёт. Принимает те же `excludePrefixes`/`excludeMaterials` и сообщает их на обоих выходах |
| `get_grid_axes` | Получить оси сетки в заданном виде чертежа |
| `resolve_mark_overlaps` | Автоматически разрешить перекрытия текстовых блоков марок внутри каждого вида — минимальные локальные сдвиги |
| `arrange_marks` | Полная автоматическая расстановка марок внутри каждого вида вокруг anchor point |
| `arrange_marks_no_collisions` | Комбинированный проход: `arrange_marks` + повторные `resolve_mark_overlaps` до стабилизации |
| `arrange_marks_force` | Экспериментальный силовой проход: улучшает текущие положения марок |
| `draw_debug_overlay` | Dev/debug: отрисовать временный overlay (line/polygon/text/cross) в чертеже |
| `clear_debug_overlay` | Dev/debug: очистить overlay слой целиком или по группе |
| `draw_selected_mark_part_axis_geometry` | Dev/debug: показать ось детали и геометрию для выбранных марок |
| `draw_selected_mark_text_boxes` | Dev/debug: текстовые рамки выбранных марок |
| `draw_selected_mark_resolved_geometry` | Dev/debug: `resolvedGeometry` выбранных марок |
| `draw_mark_boxes` | Dev/debug: рамки всех марок чертежа или вида |
| `draw_dimension_text_boxes` | Dev/debug: рамки текста размеров |
| `get_angle_dimension_debug` | Dev/debug: данные угловых размеров |
| `draw_angle_dimension_debug_geometry` | Dev/debug: геометрия угловых размеров |

Раскладка марок сейчас устроена так:
- единица обработки — один `View`, а не весь drawing sheet
- factual слой марок теперь оформлен как `MarksViewContext` + `MarksViewContextBuilder`
- `get_drawing_marks` уже строится поверх этого context layer, но сохраняет прежний внешний DTO `DrawingMarkInfo`
- все вычисления layout engine идут в локальной системе координат вида
- Tekla-слой только собирает нейтральные `MarkLayoutItem` и переводит смещения между координатами вида и листа
- перекрытия ищутся только между марками одного вида; зазоры и отступы задаются в мм бумаги и переводятся в координаты вида через его масштаб
- `resolve_mark_overlaps` использует только локальный `MarkOverlapResolver` для минимальных сдвигов внутри вида
- `arrange_marks` использует `MarkLayoutEngine`: candidate generation, scoring, greedy placement и затем локальный overlap resolver
- для leader-line marks якорь берется из `LeaderLinePlacing.StartPoint` в координатах вида; `StartPoint` не меняется, двигается только `InsertionPoint`
- геометрия метки централизована в `MarkGeometryHelper` и зависит от `PlacingType`:
  - `LeaderLinePlacing` — object-aligned geometry самой метки
  - `BaseLinePlacing` / `AlongLinePlacing` — направление от связанной детали в текущем виде
  - fallback path — raw Tekla geometry, но она не считается канонической для collision/layout reasoning

Контексты drawing-слоя сейчас устроены так:
- `DrawingContext` — coarse sheet-level context для layout видов, reserved areas и `before/after` кейсов
- `DrawingViewContext` — detailed per-view geometry context
- `MarksViewContext` — factual mark context одного вида
- dimensions идут в ту же сторону через `get_dimension_contexts`

Раскладка видов сейчас устроена так:
- legacy `PlaceViews()` удалён из MCP/bridge слоя и больше не является поддерживаемым tool
- основной путь авторасстановки видов — `fit_views_to_sheet`
- sheet-level reasoning теперь опирается на `DrawingContext` (`get_drawing_layout_context`)
- post-processing проекционной связи выполняется внутри `DrawingProjectionAlignmentService`
- reserved areas таблиц: `DrawingReservedAreaReader.ReadLayoutTableGeometries()` использует `TableLayout.GetCurrentTables()` → `PresentationConnection.GetObjectPresentation()` → canvas-маркеры (`Segment.Primitives[0/2]`) → точный bbox. Таблицы с `OverlapVithViews=true` пропускаются.
- отступы листа: `TableLayout.GetMarginsAndSpaces()` возвращает реальные margins (обычно 5–10мм), используются как `sheetMargin` в ответе
- канонический источник границ layout-таблиц — именно canvas-маркеры `Segment.Primitives[0/2]`; общая аккумуляция примитивов допускается только как fallback

Размеры сейчас устроены так:
- `get_drawing_dimensions` уже возвращает line-based read model: `dimensionType`, `viewId/viewType`, `orientation`, `direction`, `topDirection`, `referenceLine`, bbox set/segments и `dimensionLine/leadLineMain/leadLineSecond`
- `get_dimension_contexts` даёт отдельный context path поверх того же drawing/view-level слоя
- `arrange_dimensions` уже работает, но это не полный layout engine, а conservative deterministic spacing path для параллельных стеков
- `combine_dimensions` уже работает как controlled combine path и не тождественен обычной группировке
- `TextBounds` пока остаётся `null`, пока Tekla-side text geometry не подтверждена runtime-spike'ом
- блок `Drawing/Dimensions` сейчас перепроектируется по эталону `E:\repos\svMCP\dim`
- `arrange_dimensions` — публичный MCP-инструмент; `get_dimension_arrangement_debug` есть только как команда моста

## Диагностика

| Файл | Содержимое |
|---|---|
| `%LOCALAPPDATA%\svMCP\Logs\operations-*.log` | Вызовы MCP/bridge, тайминги, ошибки подключения и диагностика IPC channel |
| `%LOCALAPPDATA%\svMCP\Logs\dimensions-*.log` | Краткие действия ИИ с размерами: команда, вид/ID, число цепочек или точек, результат |
| `%LOCALAPPDATA%\svMCP\Logs\views-*.log` | Компоновка видов |
| `%LOCALAPPDATA%\svMCP\Logs\marks-*.log` | Марки |
| `%LOCALAPPDATA%\svMCP\Logs\geometry-*.log` | Геометрия и её кэш |

Логи создаются при первом событии. Файлы сменяются ежедневно и при размере
4 MiB; для `dimensions` и `views` хранятся до 32 файлов, для остальных — до
16 файлов, все не старше 14 дней. Пункт `Open log` в tray открывает папку
со всеми потоками. Если логгер не удалось
инициализировать при запуске bridge, минимальный аварийный лог пишется в
`%TEMP%\svmcp-bridge-startup.log`.

### Прямой вызов TeklaBridge без Claude

TeklaBridge поддерживает режим `--loop`: читает JSON-запросы из stdin, возвращает JSON в stdout. Это позволяет тестировать команды напрямую из PowerShell:

```powershell
$bridge = "C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\TeklaBridge.exe"
'{"id":1,"cmd":"fit_views_to_sheet","args":[]}' | & $bridge --loop
```

Формат запроса: `{"id":<int>,"cmd":"<command>","args":[<arg1>,<arg2>,...]}`.
Список команд — см. `TeklaBridge/Commands/DrawingCommandHandler.cs` и `ModelCommandHandler.cs`.

### Производительность открытия чертежей (batch)

Профилирование `open_drawing` по фазам выявило, что узким местом было **не** `SetActiveDrawing`, а **поиск чертежа по GUID**:

| Фаза | Время |
|---|---|
| поиск чертежа (перебор всех чертежей модели, IPC-вызов `GetIdentifier().GUID` на каждый) | **~6.7 с** |
| само `SetActiveDrawing` | ~0.17 с |

**Фикс:** статический кэш `Dictionary<Guid, Drawing>` в `TeklaDrawingQueryApi` (строится за `--loop`-сессию; перечитывается, если GUID не найден, и сбрасывается после удаления чертежа). Поиск O(1) вместо перебора 251 чертежа.

Результат на батче из 100 single-part чертежей (простановка угловых размеров):

| Режим | Время |
|---|---|
| Визуальный, без кэша | ~20 мин |
| Фон (`showDrawing=false`), без кэша | ~12 мин |
| **Фон + кэш GUID** | **~68 с** |

Параметр `showDrawing` в `open_drawing` (`args[2]`, по умолчанию `true`): `false` активирует чертёж в фоне без рендера Drawing Editor. `SetActiveDrawing(drawing, false)` — заметно быстрее для batch (видимый режим ~1 с/чертёж, фон с прогретым кэшем ~0.2 с/чертёж).

`place_contour_angle_dimensions` **идемпотентен**: после успешной простановки удаляет прежние `AngleDimension` целевого вида, поэтому повторный прогон не двоит размеры.

---

## История отладки: как это всё заработало

Документация процесса разработки — что шло не так и как находили решения.

### Этап 1. Начальная архитектура

Изначально проект задумывался как единый MCP-сервер с прямым вызовом Tekla API.
Быстро выяснилось: **это невозможно**.

- MCP SDK (`ModelContextProtocol`) требует .NET 8+
- Tekla Structures 2021 Open API поставляется только для **.NET Framework 4.8**
- Два рантайма в одном процессе не совместимы

**Решение**: разделить на два процесса. `TeklaMcpServer.exe` (net8) запускает `TeklaBridge.exe` (net48) через `Process.Start`, получает JSON из stdout.

---

### Этап 2. Первый критический баг — IPC не работает из-под MCP

После написания TeklaBridge первые тесты показали странную картину:

- `TeklaBridge.exe check_connection` из терминала → `{"status":"connected"}` ✅
- Тот же бинарь, запущенный через MCP сервер → `RemotingException: Failed to connect to an IPC Port` ❌

Поверхностная проверка ничего не давала: процесс запускается под тем же пользователем, в той же сессии, с теми же правами (integrity level не отличался).

#### Что значит "IPC Port"?

Tekla Structures использует **.NET Remoting** — устаревший механизм межпроцессного взаимодействия на базе именованных каналов (named pipes). Клиент подключается к именованному каналу вида:

```
\\.\pipe\Tekla.Structures.Model-Console:2021.0.0.0
```

Соответственно, если имя не совпадает с тем, что создал сервер (сама Tekla Structures), подключение невозможно.

#### Диагностика через reflection

Чтобы понять, какое имя канала вычисляет клиент, добавили диагностику — через reflection читаем статическое поле `ChannelName` из внутренней сборки:

```csharp
var remoterType = AppDomain.CurrentDomain.GetAssemblies()
    .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
    .FirstOrDefault(t => t.Name == "Remoter" && t.Namespace?.Contains("ModelInternal") == true);

var channelField = remoterType?.GetField("ChannelName",
    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

var channelName = channelField?.GetValue(null)?.ToString();
// Результат из-под MCP: "Tekla.Structures.Model-:2021.0.0.0"
// Должно быть:          "Tekla.Structures.Model-Console:2021.0.0.0"
```

**Находка**: слово `Console` в имени канала пропущено. Сервер слушает `...-Console:...`, клиент пытается подключиться к `...-:...`.

#### Причина

Покопавшись в исходниках Tekla (через dotPeek/ILSpy), нашли логику вычисления имени:

```csharp
// Упрощённо — внутри Tekla.Structures.ModelInternal
static Remoter() {
    var stdoutHandle = GetStdHandle(STD_OUTPUT_HANDLE); // WinAPI
    var handleType = GetFileType(stdoutHandle);
    // FILE_TYPE_CHAR (0x0002) = консоль
    // FILE_TYPE_PIPE (0x0003) = pipe
    var suffix = (handleType == FILE_TYPE_CHAR) ? "Console" : "";
    ChannelName = $"Tekla.Structures.Model-{suffix}:{version}";
}
```

То есть Tekla **намеренно** меняет имя канала в зависимости от того, куда смотрит stdout процесса. Когда stdout перенаправлен в pipe (что делает MCP сервер для захвата JSON-вывода), суффикс `-Console` не добавляется. Но **сервер Tekla Structures создаёт канал с суффиксом `-Console` всегда**, потому что у него stdout = консоль.

Результат: клиент ищет несуществующий pipe, соединение падает.

#### Попытка обхода: CreateFile напрямую

Проверили: `CreateFile` на `\\.\pipe\Tekla.Structures.Model-Console:2021.0.0.0` — SUCCESS из обоих контекстов (терминал и MCP). То есть pipe существует и доступен. Проблема исключительно в неправильном имени, которое вычисляет клиентская библиотека.

#### Первый вариант фикса — подмена одного поля

```csharp
// Загружаем ModelInternal вручную (он не грузится автоматически)
var modelInternalPath = Path.Combine(bridgeDir, "Tekla.Structures.ModelInternal.dll");
Assembly.LoadFrom(modelInternalPath);

// Находим класс Remoter и правим ChannelName
var remoter = AppDomain.CurrentDomain.GetAssemblies()
    .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
    .First(t => t.Name == "Remoter" && t.Namespace?.Contains("ModelInternal") == true);

var field = remoter.GetField("ChannelName", BindingFlags.Static | BindingFlags.NonPublic);
field.SetValue(null, "Tekla.Structures.Model-Console:2021.0.0.0");
```

Результат: **Model подключился**. `check_connection` заработал. 🎉

---

### Этап 3. Чертежи не работают — Drawing IPC тоже сломан

После успеха с Model добавили Drawing API инструменты. Тесты показали:

- `check_connection`, `get_selected_elements_properties` — работают ✅
- `list_drawings` → `RemotingException: Failed to connect to an IPC Port` ❌

**Причина**: у Tekla Drawing API — **отдельный IPC канал** в отдельной внутренней сборке.

Каналы у трёх подсистем:
- `ModelInternal.dll` → `Tekla.Structures.Model-Console:2021.0.0.0`
- `DrawingInternal.dll` → `Tekla.Structures.Drawing-Console:2021.0.0.0`
- `TeklaStructuresInternal.dll` → `Tekla.Structures.TeklaStructures-Console:2021.0.0.0`

Первый фикс исправлял только `ModelInternal`. При вызове Drawing API подгружается `DrawingInternal.dll` со своим сломанным каналом.

#### Попытка: явная загрузка DrawingInternal

```csharp
Assembly.LoadFrom(Path.Combine(dir, "Tekla.Structures.DrawingInternal.dll"));
// + повторить поиск-и-замену для Drawing Remoter
```

Сработало для Drawing. Но теперь PDF экспорт (`export_drawings_to_pdf`) всё равно падал — уже через `TeklaStructuresInternal`.

---

### Этап 4. Финальный фикс — сканирование всех Internal сборок по паттерну значения

Вместо явного перечисления каждой `*Internal.dll` сделали универсальный алгоритм:

1. Force-load **всех** `Tekla.Structures.*Internal*.dll` из директории TeklaBridge
2. Просканировать **все** статические string-поля во **всех** загруженных Tekla-сборках
3. Любое значение `Tekla.Structures.*-:*` (т.е. есть `-:` — пустой суффикс) → заменить `-:` на `-Console:`

```csharp
// 1. Touch public assemblies чтобы они загрузились
_ = typeof(Tekla.Structures.Model.Model);
_ = typeof(Tekla.Structures.Drawing.DrawingHandler);

// 2. Force-load Internal сборки — они не грузятся автоматически
var dir = Path.GetDirectoryName(typeof(DrawingHandler).Assembly.Location) ?? "";
foreach (var dll in Directory.GetFiles(dir, "Tekla.Structures.*Internal*.dll"))
    try { Assembly.LoadFrom(dll); } catch { }

// 3. Сканировать все поля, исправить по значению
var bindingFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) {
    if (!asm.GetName().Name.StartsWith("Tekla.Structures")) continue;
    Type[] types; try { types = asm.GetTypes(); } catch { continue; }
    foreach (var t in types)
        foreach (var f in t.GetFields(bindingFlags)) {
            if (f.FieldType != typeof(string)) continue;
            try {
                var val = f.GetValue(null)?.ToString() ?? "";
                if (val.StartsWith("Tekla.Structures.") && val.Contains("-:"))
                    f.SetValue(null, val.Replace("-:", "-Console:"));
            } catch { }
        }
}
```

**Ключевые нюансы:**

- Проверяем **по значению**, а не по имени класса/поля — имена внутренних классов могут меняться между версиями Tekla
- `GetTypes()` оборачиваем в try/catch — некоторые сборки содержат типы, которые не резолвируются без зависимостей
- В .NET Framework 4.8 можно перезаписывать readonly static поля через reflection (в .NET 8 это уже не работает из-за RVA-полей)
- Фикс должен выполняться **до** создания `new Model()` или `new DrawingHandler()` — конструкторы статических классов выполняются один раз при первом обращении

Результат `C:\temp\tekla_channel.txt` после финального фикса:
```
Fixed 3 channel(s):
FIXED Tekla.Structures.ModelInternal.Remoter.ChannelName: Tekla.Structures.Model-:2021.0.0.0 -> Tekla.Structures.Model-Console:2021.0.0.0
FIXED Tekla.Structures.DrawingInternal.Remoter.ChannelName: Tekla.Structures.Drawing-:2021.0.0.0 -> Tekla.Structures.Drawing-Console:2021.0.0.0
FIXED Tekla.Structures.TeklaStructuresInternal.Remoter.ChannelName: Tekla.Structures.TeklaStructures-:2021.0.0.0 -> Tekla.Structures.TeklaStructures-Console:2021.0.0.0
```

---

### Этап 5. Побочная проблема: Tekla пишет в Console.Out

При первых тестах JSON-вывод TeklaBridge был "загрязнён" внутренней диагностикой Tekla:

```
[TeklaDebug] Connecting to IPC...
[TeklaDebug] Channel resolved: ...
{"status":"connected","modelName":"..."}
```

MCP сервер не мог распарсить ответ — JSON был не первой строкой.

**Решение**: перед первым обращением к Tekla API перехватываем `Console.Out`:

```csharp
var realOut = Console.Out;
var teklaLog = new StringWriter();
Console.SetOut(teklaLog); // Tekla пишет сюда

// ... работаем с Tekla API ...

// Весь наш вывод — только через realOut
realOut.WriteLine(JsonSerializer.Serialize(result));

// Диагностика Tekla доступна при ошибках
var diag = teklaLog.ToString().Trim();
```

---

### Этап 6. Проблемы с деплоем

#### EXE заблокирован MCP-клиентом

Клиент держит `TeklaMcpServer.exe` открытым всё время сессии. Изначально это был Claude Desktop,
сейчас так же ведут себя расширение VS Code и Claude Code. При попытке пересобрать:

```
error MSB3021: Unable to copy file ... Access to the path is denied.
```

**Решение**: закрыть сессию клиента перед `dotnet build`, либо перенаправить вывод через
`-p:BaseOutputPath=` — см. [«Деплой после изменений»](#3-деплой-после-изменений).
Если менялся только TeklaBridge — его можно **пересобирать** горячо: сборка пишет в
`src/TeklaBridge/bin/`, а работает копия из папки расширений. Но **разворачивание**
в папку расширений упрётся в блокировку — `--loop`-процессом владеет `TeklaBridge.Controller.exe`,
его надо сначала остановить через контроллер (pipe `stop`, не `Stop-Process` по
`TeklaBridge.exe`) — см. `.agents/skills/tekla-bridge/SKILL.md`.

#### NuGet restore после git rollback

После `git checkout` на более ранний коммит появлялась ошибка:

```
NETSDK1004: Assets file 'project.assets.json' not found.
Run a NuGet restore to generate this file.
```

**Причина**: `obj/` был добавлен в `.gitignore` и удалён из git. После checkout `project.assets.json` отсутствует.

**Решение**:
```bash
dotnet restore src/TeklaBridge/TeklaBridge.csproj
dotnet build ...
```

#### Конфликт файлов после рефакторинга

При переходе от монолитного `ModelTools.cs` к partial-классам в поддиректориях, старый файл остался на диске (не был удалён через git). Компилятор жаловался на дублирование классов.

**Решение**: явно удалить `rm src/TeklaMcpServer/ModelTools.cs` после git restore.

---

### Этап 7. Legacy: создание GA-чертежей через макрос

`create_general_arrangement_drawing` сохранен только как временный legacy workaround. Для дальнейшего развития блока создания чертежей используем Open API, не макросы.

Исторически для GA здесь использовался macro-подход, потому что он повторял штатный UI workflow выбора saved model view. Это не рекомендуемый путь для дальнейшей разработки: он зависит от UI, локализации и внутренних имен элементов диалога.

Алгоритм:
1. Узнать `XS_MACRO_DIRECTORY` через `TeklaStructuresSettings.GetAdvancedOption`
2. Записать временный `.cs` файл с макросом в поддиректорию `modeling/`
3. Вызвать `Operation.RunMacro(macroName)` и ждать завершения через `IsMacroRunning()`
4. Удалить временный файл

Нюансы:
- Имя файла должно быть без пути — только `macroname.cs`, директория определяется автоматически
- Макросы в `modeling/` доступны только в режиме моделирования, в `drawings/` — в редакторе чертежей
- `RunMacro` асинхронен, необходим polling через `IsMacroRunning()` с таймаутом

---

### Этап 9. Поддержка Tekla Structures 2025

После перехода на TS2025 TeklaBridge перестал подключаться с новой ошибкой:

```
RemotingIOException: Cannot connect to remoting service
'Tekla.Structures.Model-TeklaStructures-Console:2025.0.0.0' because it does not exist
```

#### Смена транспорта в TS2025

TS2025 заменил `.NET Remoting` (named pipes) на `Trimble.Remoting` поверх **Memory Mapped Files** (MMF).
Имя MMF-объекта включает не AssemblyVersion, а **FileVersion** установленного DLL.

| | TS2021 | TS2025 |
|---|---|---|
| Транспорт | `System.Runtime.Remoting`, named pipes | `Trimble.Remoting`, MMF |
| Имя канала | `Tekla.Structures.Model-Console:2021.0.0.0` | `Tekla.Structures.Model-TeklaStructures-Console:2025.0.52577.0` |
| NuGet версия | `2021.0.0.0` = FileVersion | `2025.0.0.0` ≠ FileVersion `2025.0.52577.0` |

#### Попытка 1: Runtime-патч через reflection

Прочитать FileVersion установленного DLL через `FileVersionInfo.GetVersionInfo()` и обновить
статические поля `ChannelName` в загруженных NuGet-сборках. **Не сработало** — статические
конструкторы NuGet DLL ещё не выполнились в момент патча; `Remoter.ChannelName` был `null`.

#### Решение: запуск из extensions-папки с exe.config

Правильный подход — загрузить **установленные** Tekla DLL (с правильной FileVersion) вместо NuGet копий.

1. **TeklaBridge.exe** копируется в:
   `C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP\`

   Вместе с ним скопируйте из `src/TeklaBridge/bin/Release/net48/`
   `TeklaMcpServer.Api.dll`, `Serilog.dll`, `Serilog.Sinks.File.dll`,
   `System.Diagnostics.DiagnosticSource.dll`, `System.Threading.Channels.dll`
   и остальные DLL-зависимости сборки. Конфигурацию `TeklaBridge.exe.config`
   из папки extensions сохраните: сборочный вариант не должен её перезаписывать.
   В существующий `<assemblyBinding>` добавьте redirect для Serilog
   (`0.0.0.0-4.3.0.0` → `4.3.0.0`), сохранив Tekla `<bindingRedirect>` и
   `<codeBase>` записи.

2. Рядом кладётся **`TeklaBridge.exe.config`** с `<codeBase>` записями для всех Tekla/Trimble DLL:
   ```xml
   <dependentAssembly>
     <assemblyIdentity name="Tekla.Structures.Model" publicKeyToken="..." culture="neutral"/>
     <bindingRedirect oldVersion="0.0.0.0-2025.0.0.0" newVersion="2025.0.0.0"/>
     <codeBase version="2025.0.0.0" href="file:///C:/TeklaStructures/2025.0/bin/Tekla.Structures.Model.dll"/>
   </dependentAssembly>
   ```

3. Когда TeklaBridge запускается из этой папки, CLR подхватывает `exe.config` и загружает
   DLL из `C:\TeklaStructures\2025.0\bin\` — там FileVersion `2025.0.52577.0`, канал работает.

4. **TeklaMcpServer** автоматически выбирает мост из extensions-папки при наличии:
   ```csharp
   private static string ResolveBridgePath() {
       // Newest TS >= 2025 with TeklaBridge.exe in extensions folder takes priority
       var extensionsBridge = Directory.GetDirectories(@"C:\TeklaStructures")
           .Where(d => Version.TryParse(...) && v.Major >= 2025)
           .OrderByDescending(...)
           .Select(d => Path.Combine(d, "Environments", "common", "extensions", "svMCP", "TeklaBridge.exe"))
           .FirstOrDefault(File.Exists);
       return extensionsBridge ?? localBridgePath;
   }
   ```

#### Дополнительные изменения (TeklaBridge/Program.cs)

- Определение версии API: `typeof(Model).Assembly.GetName().Version?.Major`
- `< 2025` → `ApplyIpcChannelFix()` (старый reflection-фикс `-:` → `-Console:`)
- `>= 2025` → `ApplyTs2025ChannelVersionFix()` (читает FileVersion, патчит если поля инициализированы)
- Определение пути bin: TS2021 — `nt/bin/`, TS2025 — `bin/` напрямую
- `XS_DIR` для TS2025 = корневая папка (`C:\TeklaStructures\2025.0`), без `nt/` подкаталога

#### Итог

| Проблема | Причина | Решение |
|---|---|---|
| MMF канал не найден | NuGet DLL имеет FileVersion `2025.0.0.0`, а не `2025.0.52577.0` | Запуск из extensions-папки, DLL грузятся через `<codeBase>` из installed dir |
| Сборка не находит путь TS2025 | Код проверял только `nt/bin/` | Добавлена проверка `bin/` напрямую |
| `XS_SYSTEM` указывал на TS2021 | Нет — `DetectTeklaRootForMajor` возвращал null | Исправлена проверка директории |

---

### Итог (все версии)

| Проблема | Причина | Решение |
|---|---|---|
| IPC не работает из pipe (TS2021) | Tekla вычисляет имя канала по типу stdout | Reflection-фикс всех `*Internal` каналов до `new Model()` |
| Drawing API не подключается | `DrawingInternal.dll` не грузится автоматически | Force-load всех `*Internal*.dll` |
| PDF экспорт падает | `TeklaStructuresInternal` тоже сломан | Универсальное сканирование по значению `-:` |
| Мусор в JSON выводе | Tekla пишет в Console.Out | Перехват Console.Out до API вызовов |
| EXE заблокирован | Claude Desktop держит файл открытым | Закрывать Claude Desktop перед пересборкой |
| NETSDK1004 после git | `obj/` в .gitignore | `dotnet restore` перед build |
| `filter_model_objects` всегда возвращал 0 | `is Beam` не работает для IPC-прокси + `"count"` vs `"Count"` | `GetType().Name` + обе формы ключа |
| MMF канал не найден (TS2025) | FileVersion mismatch: NuGet `2025.0.0.0` ≠ installed `2025.0.52577.0` | extensions-папка + exe.config с `<codeBase>` на installed DLLs |

---

### Этап 8. filter_model_objects_by_type: два скрытых бага

После реализации фильтрации инструмент возвращал `count: 0` для любого типа, хотя объекты в модели есть.

#### Баг 1: `is Beam` не работает для .NET Remoting прокси

`GetAllObjects()` возвращает объекты через IPC как **transparent proxy**. Оператор `is` проверяет идентичность типа относительно локальной сборки — для прокси это всегда `false`, даже если `GetType().Name == "Beam"`.

```csharp
// Было (всегда false для IPC-объектов):
modelObject is Beam

// Стало:
modelObject.GetType().Name.Equals("Beam", StringComparison.OrdinalIgnoreCase)
```

Диагностика показала: `GetType().Name` возвращает `"Beam"` корректно, значит тип правильный — но оператор `is` его не признаёт. Это специфика .NET Remoting: прокси-объект не является экземпляром локального `Beam`, хотя ведёт себя как он.

#### Баг 2: `"count"` vs `"Count"` — регистр JSON-свойств

`System.Text.Json` сериализует свойства **по имени C#-поля as-is** (PascalCase → `"Count"`).

```csharp
// FilteredModelObjectsResult сериализуется как:
{ "Count": 59, "ObjectIds": [...] }

// Обёртка искала (camelCase):
doc.RootElement.TryGetProperty("count", ...)  // всегда false → count = 0

// Исправлено:
doc.RootElement.TryGetProperty("Count", ...) || doc.RootElement.TryGetProperty("count", ...)
```

Почему раньше не замечали: `select_by_class` и `get_selected_weight` используют анонимные C# объекты (`new { count }`) — их поля сериализуются строчными буквами и совпадают с ожидаемым ключом. `FilteredModelObjectsResult` как именованный класс — нет.

#### Дополнительно: AutoFetch и foreach

`GetObjectsByFilter` возвращает `ModelObjectEnumerator`, который реализует `IEnumerable`, но `foreach` в .NET Remoting контексте работает ненадёжно. Заменено на явный `MoveNext()`. Также добавлен `ModelObjectEnumerator.AutoFetch = false` — без него в контексте внешнего процесса фоновая подкачка объектов может обрываться.
