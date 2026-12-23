# svMCP — Roadmap

## Границы работ

Размеры: согласован порядок исправлений от 2026-11-14 в
[ROADMAP_DIMENSIONS.md](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_DIMENSIONS.md#correctness-and-architecture-work-order-2026-11-14).
Сначала неизменяемый план пакетной записи, затем чтение без побочных эффектов
и подтверждение изменений, чистка, общий контракт чтения и типизация контекста.
Согласованный объём реализован. Мост и API обновлены, MCP-сервер с новой схемой
ещё не пересобран. Запись проверена холодными прогонами Haiku на M.298, M.187,
M.116 и M.394.

Сокращение ответов: [ROADMAP_ANSWER_SIZE.md](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_ANSWER_SIZE.md).
Стандартный скилл сокращён до 4547 знаков, ответ модели отделён от полного плана;
детали доступны по его ID. Текущее округление сохранено, шаг 0,1 мм отложен.
Тесты: 1756 пройдено, 1 пропущен. Мост и API обновлены, MCP-сервер ещё не пересобран.
На M.394 ответы по видам уменьшились с 25 100 до 9 260 знаков. Следующее — меньше
шагов агента и короче ответы записи и списка видов (шаг 7 в том же файле).
Открыто: в том же прогоне Haiku сам пропустил допустимую `Top-location` на виде снизу.
Отдельный агент `.claude/agents/tekla-dimensions.md` (Haiku, только нужные инструменты
tekla): на M.394 удалил 18 и поставил 19 размеров, окружение 7 700 токенов вместо
39 600, прогон примерно в 2,4 раза дешевле.

- Активная разработка только в `src/` (`src/svMCP.sln`).
- `Assistant/` и `WebBridge/` — только справочные, не редактируем.

---

## Реализовано ✅

**Модель**
| Инструмент | Описание |
|---|---|
| `check_connection` | Соединение с Tekla |
| `get_selected_elements_properties` | Свойства Part, BoltGroup, Weld, RebarGroup |
| `get_selected_elements_total_weight` | Суммарный вес (кг) |
| `select_elements_by_class` | Выделить по классу |
| `filter_model_objects_by_type` | Фильтр по типу / Tekla filter expression |

**Чертежи**
| Инструмент | Описание |
|---|---|
| `list_drawings` / `find_drawings` / `find_drawings_by_properties` | Поиск чертежей |
| `get_selected_drawings_in_document_manager` | Выделенное в Document Manager |
| `open_drawing` / `close_drawing` / `update_drawing` / `delete_drawing` | Открыть / закрыть / обновить / удалить |
| `export_drawings_to_pdf` | Экспорт в PDF |
| `create_general_arrangement_drawing` / `create_single_part_drawing` / `create_assembly_drawing` | Создать чертёж |
| `get_drawing_context` / `get_drawing_layout_context` / `get_drawing_view_context` / `get_sheet_objects_debug` / `select_drawing_objects` / `filter_drawing_objects` | Контекст, диагностика и выделение |
| `get_drawing_views` / `get_drawing_reserved_areas` / `get_drawing_section_sides` | Виды, reserved areas и стороны секций |
| `move_view` / `set_view_scale` / `fit_views_to_sheet` | Управление видами |
| `get_drawing_marks` / `create_part_marks` / `set_mark_content` / `delete_all_marks` | Марки, их bbox/OBB/resolvedGeometry, content, arrowhead и leader line данные |
| `resolve_mark_overlaps` / `arrange_marks` / `arrange_marks_no_collisions` | Расстановка марок |
| `get_drawing_dimensions` / `get_dimension_contexts` / `arrange_dimensions` / `combine_dimensions` / `create_dimension` / `move_dimension` / `delete_dimension` / `place_control_diagonals` | Размеры: rich line-based read API, context layer, arrange/combine, создание/сдвиг/удаление, контрольные диагонали |
| `get_dimension_chain_coverage` | Точечная проверка одного размера: попадают ли его точки на реальную геометрию детали, per-point `matched`/`fallbackOnly`/missing; для review, не для массового прохода |
| `get_part_geometry_in_view` / `get_all_parts_geometry_in_view` | Геометрия деталей в виде |
| `get_assembly_outline` | Реальный 2D-контур сборки в виде: внешние кольца, отверстия, компоненты, плюс контур каждой детали |
| `get_structural_outline` | То же, но за вычетом того, что исключил вызывающий: `excludePrefixes`/`excludeMaterials` (для деревянной модели — `R,S,M`: утеплитель, обшивка, крепёж). В коде исключений нет — префиксы и названия материалов у каждого завода свои и на своём языке. Ответ называет исключённые детали и то, чего не удалось прочитать |
| `get_structural_chain_positions` | Четыре предварительные цепочки позиций по структурной геометрии; позиции несут опоры, а результат — признак полноты, эхо `exclusions` и главную деталь сборки (`mainPartModelIds`, отдельно `mainPartUnresolvedModelIds` — «сборку спросить не удалось», а не «не главная») |
| `draw_structural_chain_positions` | Dev-only просмотр одной предварительной стороны цепочки линиями по структурному габариту; принимает те же исключения и сообщает их; выбор/создание размеров не выполняет |
| `get_contact_candidate_points` | Точки, где детали вида касаются друг друга, как кандидаты для размера: обе детали у каждой точки, контакт «с ребра» приходит отрезком с двумя концами, а не пятном с четырьмя углами. `draw=true` рисует результат в чертеже; `modelIds` ограничивает поиск парами внутри названного набора |
| `get_part_degrees_of_freedom` | Read-only диагностика: оси деталей без наблюдаемого подходящего контакта `FaceToFace`/`Touching`; не является политикой выбора или постановки размеров |
| `get_drawing_parts` / `get_grid_axes` | Объекты и сетка. `get_drawing_parts` отдаёт `partPrefix` с признаком `partPrefixKnown` — по этой колонке и пишется фильтр исключений |
| `draw_debug_overlay` / `clear_debug_overlay` / `draw_selected_mark_part_axis_geometry` | Dev-only overlay слой и debug-геометрия марок |

**Архитектура**
- Персистентный TeklaBridge (`--loop`): существенно снижает latency повторных вызовов, bridge живёт всю сессию
- TS2021 + TS2025 поддержка
- `DrawingContext` = coarse sheet-level context; `DrawingViewContext` = detailed per-view context
- `MarksViewContext` + `MarksViewContextBuilder`: внутренний factual/context layer для марок
- `MarkGeometryHelper`: канонический geometry path для layout/collision по меткам; raw Tekla bbox/obb остаются diagnostic/fallback path
- Legacy `place_views` удалён; основной путь расстановки видов — `fit_views_to_sheet`
- `ViewPlacementSearchArea`: единый параметр границ поиска вместо отдельных freeMinX/freeMaxX/freeMinY/freeMaxY — все overload-ы в `BaseProjectedDrawingArrangeStrategy` принимают searchArea
- `ViewPlacementGeometryService`: централизованный helper для создания кандидатных прямоугольников (`TryGetBoundingRectAtOrigin` + centered fallback)
- `ViewPlacementValidator`: централизованная 3-шаговая валидация placement (out-of-bounds → reserved-overlap → view-overlap), возвращает `ViewPlacementValidationResult` с `Fits`, `Reason`, `Blockers`
- `HorizontalSectionProbeResult` / `VerticalSectionProbeResult` + `ProbeHorizontalSectionCandidate` / `ProbeVerticalSectionCandidate` — internal static методы для unit-тестов секций (Top/Bottom, Left/Right)
- `EstimateFitFailureDecision` — struct для трассировки отклонённых масштабных кандидатов в `fit_views_to_sheet`
- `ProjectionMoveRejectDecision` — struct для трассировки отклонённых проекционных сдвигов; `ProjectionAlignmentResult` расширен счётчиками reject по типу

**Геометрические утилиты**
- `ConvexHull` — Graham scan по 2D точкам (`Tekla.Structures.Geometry3d.Point`, Z игнорируется).
  Годится для габаритных оценок и подбора крайних точек, но **не как источник размерных
  точек**: оболочка перекидывает через вырезы и проёмы, и её углы оказываются в пустоте.
  Для размеров нужен реальный контур — `get_assembly_outline`.
- `FarthestPointPair` — диаметр множества точек (две самые удалённые)
- `SolidContacts` (отдельный репозиторий, `SolidContacts.Core`) — поиск контактов солидов
  и объединение проекций в контур. Без ссылки на Tekla, netstandard2.0; подключён к
  `TeklaMcpServer.Api` напрямую, поэтому `SolidContacts.Core.dll` входит в ручной деплой

---

## К реализации

### Размеры

Подробный план: [`src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_DIMENSIONS.md`](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_DIMENSIONS.md)
Архитектура цепочек и композиция: [отдельный roadmap](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_CHAIN_COMPOSITION.md).
Архитектурный рефакторинг болтовых размеров: [состояние и пошаговый план](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_BOLT_CHAINS.md#architectural-refactor-status-and-plan-2026-11-14).
Рефакторинг исходников завершён: добавлен воспроизводимый корпус, выделены контракты
геометрии/источников и типизированы перенос/повторы конструктивных цепочек. Финальный
этап ещё не собран и не проверен тестами; запуск — по команде, live-приёмка отдельно.
Общий drawing-level план: [`src/TeklaMcpServer.Api/Drawing/ROADMAP_DRAWING.md`](src/TeklaMcpServer.Api/Drawing/ROADMAP_DRAWING.md)

Краткое состояние:
- `get_drawing_dimensions` — rich line-based read API, группировка геометрически (Phase 3 done)
- `get_dimension_contexts` — отдельный внутренний/context read path уже введён
- `arrange_dimensions` — реализован, но **не является полноценным layout-движком**: сейчас это базовая раздвижка параллельных стеков через `Distance`, без нормализации distance и без полного учёта текста/меток
- `combine_dimensions` — реализован как controlled combine path поверх grouping/reduction logic
- Состояние болтовых цепочек и проверки: [roadmap размеров](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_DIMENSIONS.md#bolt-chains-and-composition-current-work-order-2026-10-02).
- Автоматический выбор цепочек по болтам (классы «в плане / сбоку / под углом», настройки как в Tekla): [roadmap цепочек болтов](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_BOLT_CHAINS.md). Первый выпуск реализован (коммит `8c71946`) и поставлен на M.502 холодным прогоном Haiku; уточнённое правило краёв реализовано, открыты его приёмка новой расстановкой и разрезы M.81.
- Контракт предложений, read-only план композиции и дальнейшее расширение:
  [roadmap композиции](src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_CHAIN_COMPOSITION.md).
- Следующий этап layout-размещения размеров, отдельный от незакрытой live-приёмки в
  подробном плане: нормализация (убрать дубли, выровнять близкие линии) → умная
  раздвижка → учёт текста и меток (Phase 4 in progress)
- `add_dimension_point` — Workaround: `delete` + `create` с новым набором точек
- Размеры как препятствия для марок: `StraightDimension.GetObjectAlignedBoundingBox()` → `CanMove=false`

### Компоновка чертежа / views

Активный план: [`src/TeklaMcpServer.Api/Drawing/ViewLayout/ROADMAP_DRAWING_LAYOUT.md`](src/TeklaMcpServer.Api/Drawing/ViewLayout/ROADMAP_DRAWING_LAYOUT.md)

Краткое состояние:
- `fit_views_to_sheet` — основной поддерживаемый путь компоновки видов
- `ROADMAP_VIEWS.md` сохранён как исторический документ по уже реализованной
  base/projected/section/detail логике
- следующий этап — не переписывание layout policy, а миграция на единый лёгкий
  контекст компоновки:
  - `DrawingContext` как sheet-level source
  - `DrawingLayoutWorkspace` как временная рабочая область компоновки
  - `DrawingLayoutViewItem` как лёгкая обёртка над видом
  - ленивый `DrawingProjectionContext` для grid/anchor signals
- полный `DrawingViewContext` остаётся для dimensions/marks и не должен
  строиться для обычной компоновки листа

### Марки
Подробный план: [`src/TeklaMcpServer.Api/Drawing/Marks/ROADMAP_MARKS.md`](src/TeklaMcpServer.Api/Drawing/Marks/ROADMAP_MARKS.md)

Краткое состояние:
- `MarksViewContext` и `MarksViewContextBuilder` уже введены как internal factual layer
- `get_drawing_marks` уже строится поверх `MarksViewContextBuilder`, внешний контракт не менялся
- каноническая geometry path для marks зависит от `PlacingType`:
  - `LeaderLinePlacing` → object-aligned geometry mark itself
  - `BaseLinePlacing` / `AlongLinePlacing` → ось связанной детали в текущем виде, затем width/height из mark geometry
- raw Tekla bbox/obb нельзя считать каноническим collision source для всех типов marks; это known API limitation
- следующий шаг: стабилизировать geometry/workaround layer вокруг известных API багов, потом evaluator/snapshot pipeline

### Геометрические утилиты (`TeklaMcpServer.Api/Algorithms/Geometry/`)
- Применение: контрольные размеры по диагонали, улучшение `BaseProjectedDrawingArrangeStrategy`, obstacle detection для марок

### Прочее
- `tidy_drawing` — комплексная команда (analyze / preview / apply)
- Трей-приложение + SSE/HTTP транспорт для продакшн деплоя
- `delete_dimensions_batch(dimensionIds[])` — по аналогии с `create_dimensions_batch`: тонкая
  обёртка, цикл удаления по списку ID с отчётом по каждому. Сейчас массовая чистка требует
  одного вызова `delete_dimension` на каждый ID — каждый вызов отдельный MCP round-trip через
  bridge; один batch-вызов вместо N должен быть заметно быстрее на больших списках, как и
  остальные batch-команды в проекте (ср. персистентный bridge и batch-команды для серий чертежей
  выше).

### Batch-команды для снижения токен-расхода

При обработке серий чертежей через MCP каждый вызов `open_drawing` + `fit_views_to_sheet`
возвращает большой JSON (виды, reserved areas, координаты) — ~1500 токенов на чертёж.
36 чертежей = ~53k токенов и 72 MCP-вызова.

**Идея:** добавить батч-команды, которые принимают список GUID и выполняют операцию
целиком внутри одного bridge-вызова, возвращая только краткий итог (марка, масштаб, статус).

Примеры:
- `fit_views_batch(guids[])` → `[{mark, scale, arranged, status}]`
- `arrange_marks_batch(guids[])` → `[{mark, resolved, remaining, status}]`

Выгода: 36 чертежей = 1 MCP-вызов вместо 72, токены снижаются на порядок.
Реализация: новый bridge-command + цикл open/fit/close внутри бриджа без сериализации промежуточных данных.

---

## Стратегия размеров

- Тики на **края рёбер** (bboxMin/bboxMax), не в центры — быстрее рулеткой
- **Вариант B** (одна грань): `0, 400, 800, ... 2500` — одна риска на ребро, монтажные схемы
- **Вариант A** (обе грани): `100, 300, 100, 300...` — КМД/деталировка
- **Общий (габаритный) размер ставить всегда** — складывать сегменты в уме ошибочно
- `GetProjectedShape.GetShape(partId, cs)` — реальный контур из `FaceEnumerator` для сложных профилей

---

## Известные ограничения

- **IPC-прокси**: объекты из `GetAllObjects()` — transparent proxies. `is Beam` всегда `false`. Использовать `GetType().Name`
- **BoltGrade**: не доступен через свойства, нужен `GetReportProperty("BOLT_GRADE")`
- **GetAllObjects()**: только верхний уровень; для компонентов нужен `component.GetChildren()` рекурсивно
- **Шаблонные объекты (штамп, таблицы) — ✅ РАБОТАЕТ через `PresentationConnection`:**

  `sheet.GetAllObjects()` не возвращает элементы `.tpl`-шаблона, но через internal API работает следующая цепочка в `DrawingReservedAreaReader.ReadLayoutInfo()` (с 2026-11-12 — всё внутри одного подключения, `TryReadLayoutInfoInOneSession`):
  1. `new PresentationConnection()` → подключение к presentation model
  2. `TableLayout.GetMarginsAndSpaces()` → реальные отступы листа
  3. `TableLayout.GetCurrentTables()` → список `tableId` на текущем чертеже
  4. `connection.Service.GetObjectPresentation(tableId)` → `Segment` с примитивами рендеринга → `TryGetSegmentBounds()` → точный bbox таблицы включая динамическую высоту (parts list)
  5. `LayoutManager.CloseEditor()` в `finally`

  **Результат**: `fit_views_to_sheet` получает реальные reserved areas таблиц и не размещает виды поверх штампа/списка деталей.

  **Какие таблицы отбрасываются (с 2026-11-12):** таблица во всю ширину или высоту рабочей области — только если её рамка выходит за лист (рамка шаблона A0 на меньшем листе) или закрывает всю рабочую область. Полоса во всю ширину, лежащая на листе (`Part_list` на A4, 5–205 × 43–52 мм), — препятствие; раньше она отбрасывалась.

  **Скорость (замер 2026-11-12):** первое чтение чертежа 0,3–0,4 с (M.50, 5 таблиц; P.1004, 2 таблицы), из них 0,22–0,32 с — само подключение. Прежнее чтение в два шага занимало 1,1–2,0 с: время уходило на `LayoutManager.OpenEditor()` / `CloseEditor()` (по 0,5 с) и на `GetMarginsAndSpaces()` через открытый редактор (0,6–0,8 с против 0,01 с внутри подключения). Результат читается один раз на чертёж и кэшируется по `drawingId`.

  **Запасной путь: чтение в два шага**

  Если список таблиц внутри подключения не прочитался, `ReadLayoutInfo()` читает по-старому. Здесь порядок важен: `LayoutManager.OpenEditor()` и `new PresentationConnection()` **не могут** работать в одном блоке в этом порядке — если редактор уже открыт нашим кодом, `PresentationConnection` бросает `"Unable to connect to TeklaStructures process"`.

  ```
  // Фаза 1: метаданные (редактор открыт/закрыт явно)
  LayoutManager.OpenEditor()
  try { GetMarginsAndSpaces() + GetCurrentTables() }
  finally { LayoutManager.CloseEditor() }   // ← закрыть ДО фазы 2!

  // Фаза 2: геометрия
  try { new PresentationConnection() → GetObjectPresentation() }
  finally { LayoutManager.CloseEditor() }
  ```

  **⚠️ Деплой: зависимость `Tekla.Structures.GrpcContracts.dll`**

  `PresentationConnection` (из `DrawingPresentationModelInterface.dll`) требует `Tekla.Structures.GrpcContracts.dll` во время загрузки. Эта DLL **не входит** в стандартные зависимости Tekla NuGet-пакетов и не копируется автоматически.

  - Источник: `C:\TeklaStructures\2025.0\bin\Tekla.Structures.GrpcContracts.dll`
  - Должна лежать рядом с `TeklaBridge.exe` в папке расширений
  - Симптом отсутствия: `FileNotFoundException: Tekla.Structures.GrpcContracts` при первом вызове `PresentationConnection`
  - При обновлении TeklaBridge — проверить что этот файл присутствует в деплое

  **Ключевые находки по API таблиц:**
  - `LayoutTable.OverlapVithViews` — если `true`, таблица не создаёт reserved area (виды могут перекрывать декоративные элементы углов и зон)
  - Размеры таблицы **не хранятся** в `LayoutTable` — нужно читать из `Segment.Primitives[0/2]` (canvas-маркеры, паттерн из `QRpresentation.cs`): `Primitives[0]` = `LinePrimitive` с min-corner, `Primitives[2]` = `LinePrimitive` с max-corner. Это даёт точные boundaries без накопления всех примитивов.
  - Marker-based path (`Segment.Primitives[0/2]`) считается каноническим контрактом svMCP для table bounds и не должен подменяться общей аккумуляцией примитивов по умолчанию.
  - `TableLayout.GetMarginsAndSpaces(out top, out bottom, out left, out right)` — реальные отступы листа (на A3 = 10мм по умолчанию). Использовать `Math.Min` — метод возвращает и отступы краёв, и spacing между таблицами (spacing может быть 100+ мм), `Math.Max` дал бы неверно большой отступ.
  - `LayoutManager.GetDrawingFrames()` — фреймы листа для складок/рамки, не прямоугольники таблиц
  - Примитивы шаблона (`GetObjectPresentation`) возвращаются в полных координатах шаблона (до 722мм для A0-шаблона). На A3 canvas-маркеры дают правильные границы видимой части.
  - `GetCurrentTables()` возвращает IDs таблиц текущего чертежа; новый чертёж → другие IDs (переменные, не константы)
  - `tableId` из `GetCurrentTables()` — это не ID объекта в модели, а runtime ID шаблонного объекта для текущего сеанса Layout Editor

---

## Плагины svTower через ИИ

Создание и редактирование компонентов плагинов svTower (ARM и другие) через MCP, под Tekla 2021 и 2025. План и идеи из чужих серверов: [`docs/ROADMAP_PLUGINS_AI.md`](docs/ROADMAP_PLUGINS_AI.md). Статус: план.

---

## Поддержка версий

| Версия | IPC | Особенности |
|---|---|---|
| **TS2021** | .NET Remoting, named pipes | Reflection-фикс `-:` → `-Console:` до `new Model()` |
| **TS2025** | Trimble.Remoting, MMF | TeklaBridge в `extensions\svMCP\` + `exe.config` с `<codeBase>` |

TS2025: NuGet `2025.0.0.0` vs FileVersion `2025.0.52577.0` → channel mismatch → деплой в extensions-папку обязателен. Генератор конфига: `C:\temp\GenConfig2.ps1`. TeklaMcpServer автовыбирает путь через `ResolveBridgePath()`.

---

## Персистентный TeklaBridge ✅ (2026-03-08)

`--loop` режим: bridge стартует один раз, команды идут через stdin/stdout JSON. Даёт заметный выигрыш на повторных коротких вызовах; по текущим локальным замерам около ~7× на серии `check_connection`.

**stdout-дисциплина:** только протокольные JSON-строки, одна на запрос. `Console.SetOut(teklaLog)` — **до** `ApplyTeklaChannelFixes()`. Автовосстановление: IPC-ошибка → `KillProcess()` → рестарт на следующем вызове.

**Кэш чертежей ✅ (2026-06-01):** `open_drawing` искал чертёж перебором всех чертежей модели с IPC-вызовом `GetIdentifier().GUID` на каждый (~6.7 с при 251 чертеже); само `SetActiveDrawing` — ~0.17 с. Добавлен статический `Dictionary<Guid, Drawing>` в `TeklaDrawingQueryApi` (строится раз за сессию, `InvalidateDrawingCache()` для сброса). Batch из 100 чертежей: ~12 мин → **~68 с**. Параметр `showDrawing` в `open_drawing` (фоновое открытие без рендера). `place_contour_angle_dimensions` сделан идемпотентным (заменяет старые `AngleDimension` вида новыми).

**Замер 2026-11-12 (фоновая расстановка видов):** первое `open_drawing` в процессе моста — 18,8 с (вероятно, построение этого кэша; по шагам не разбиралось), повторное открытие того же чертежа — 0,9 с, другого — 0,2 с. Расстановка видов с подбором масштабов на M.50 в фоне — 4,0 с, сохранение и закрытие — 0,3 с. Запуск `TeklaBridge.exe <команда>` отдельным процессом теряет кэш: каждое открытие снова 19–25 с. Пакетную обработку вести только через постоянный мост. Подробности — `src/TeklaMcpServer.Api/Drawing/ViewLayout/ROADMAP_CONSTRAINT_LAYOUT.md`.

---

## Архитектурный долг

- Довести текущий `DrawingCommandHandler` от partial-декомпозиции до отдельных доменных handler-классов, если это даст практическую пользу
- Расширить текущие smoke/transport tests до более строгих contract/snapshot-тестов на ключевые bridge-команды
- Selection cache (`SelectionCacheManager`) написан но не подключён к bridge handlers
- Плавающий тест `PersistentBridgeTests.SendRestartsProcessAfterMalformedProtocolResponse`
  — падает примерно в одном прогоне из трёх, остальные зелёные. Имя подтверждено trx-логгером,
  а не выведено по догадке; причина не искалась

---

## In-Process Plugin (идея)

`PluginBase` DLL загружается **внутрь Tekla.exe** → `new Model()` = прямой вызов в памяти, нуль IPC.

```csharp
[Plugin("svMcpServer")]
public class McpServerPlugin : PluginBase
{
    private static HttpListener _server; // статика живёт пока жива Tekla
    public override bool Run(List<InputDefinition> input)
    {
        if (_server == null) StartServer();
        return true;
    }
}
```

TeklaBridge читает `C:\temp\tekla_mcp_port.txt` → HTTP → плагин. Fallback: нет файла → Remoting.
Регистрация: `.inp` в `applications/`. Пример: `E:\repos\MpdEdit\MpdEdit.Core\Plugins\` (CutPlugin, SvPluginBase).
Объём: ~250 строк + `.inp`.

Bolt-refactor review follow-up (source only, execution pending): corrected the
`4e926bb` fixture provenance, encapsulated captured source access, added a live
repeat-planner exclusion regression and a reviewed full-length-fin carry contract
through context/cache/batch resolution. Path-dependent precision flags remain
explicit debt in `src/TeklaMcpServer.Api/Drawing/Dimensions/ROADMAP_BOLT_CHAINS.md`;
structural producers still have a JSON adapter. Build/tests require a separate command.
