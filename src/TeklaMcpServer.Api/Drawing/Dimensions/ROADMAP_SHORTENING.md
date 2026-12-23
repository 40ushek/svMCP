# Shortened Views Roadmap

Created 2026-11-15, revised the same day after review. Status: step 0 done (X on M.55, Y on M.190); write distance
converted to the sheet in the batch; placement decisions still in model coordinates.

This file owns one question: **how dimension lines and witness lines are placed on a view
with shortening (cut parts)**, so that what the code decides matches what the sheet shows.
Which chains are offered belongs to [Dimensions](ROADMAP_DIMENSIONS.md) and
[Bolt Chains](ROADMAP_BOLT_CHAINS.md). How far a line may move past long parts is a separate
task in ROADMAP_DIMENSIONS ("How far a line may move"): it is needed on views without
shortening too and does not wait for this file.

## Why

Long members (columns, binders) are drawn shortened: stretches are cut out and the rest is
drawn closer together. Every placement decision is made in unshortened view coordinates, so
on the sheet a line far from its points has witness lines running across cut-out stretches,
and what the code calls "in the way" or "far" is not what the eye sees.

Cold runs of the dimension agent (2026-11-15), dimensions whose witness lines reach farther
than 400 and 1000 view units from their points (view units, scale 1:10; a paper-mm limit is
the target, see step 4):

| Drawing | Before (user's set) | After the agent | Longest after |
|---|---|---|---|
| M.190 column | — | 80 / 80 chains, witness 1760 and 1850 | 1850 |
| M.355 binder, 9 views | 16 / 2 of 109 | 17 / 3 of 95 | 5194 |
| M.55 binder, 8 views | 5 / 0 of 54 | 16 / 9 of 80 | 5448 |

Removing the shortening on one M.190 view gave the same 24 dimensions at the same places: the
placement logic ignores shortening; the picture does not.

## What exists

- `Geometry/ViewShorteningAttributesReader`: cut parts, cut skew parts, minimum length, offset
  (space between cut parts), view scale.
- `Geometry/ViewShorteningCoordinateMapper`: raw <-> visual per axis, built from
  `View.GetVisibleAreaRestrictionBoxes()` and the space between cut parts
  (`DimensionTextBoxContextLoader.TryBuildShorteningMapper`). Used today for dimension text
  boxes and marks.
- **Known fault in the mapper, review 2026-11-15:** `ConvertAxisToRaw` does not add the kept
  space between cut parts when it moves to the next visible interval. Intervals 0-100,
  300-500, 800-1000 with a space of 10: raw 495 -> visual 305 is right, but visual 305 -> raw
  785, not 495. Fixed in source during step 0; the mapper is not a basis for placement
  writes until the remaining live measurements are complete.
- Switched off on shortened views: the view frame (`ViewDimensionContextProvider.ViewFrame`)
  and rendered-line verification (`DimensionRenderedLineVerification` stops with "View
  shortening is enabled; presentation mapping is not verified"); it cannot be reused as a
  measurement as it stands.
- Not used at all: part bounds, clearing (`BoltChainPlacement`), local chain merging
  (`LocalPartDimensionRule`), outline rows (`DimensionPlacementCalculator`), batch rows.

## Unknowns that decide the design

How Tekla draws a `StraightDimensionSet` on a shortened view is not measured:

- where a point is drawn, and whether a point inside a cut-out stretch is drawn at all;
- whether the distance (offset from the first point) is applied in model units and then
  mapped, or on the sheet from the point's drawn place; when the offset runs along the
  shortened axis the two give different lines;
- how a witness line crossing a cut-out stretch is drawn.

Everything below depends on these answers; guessing them is how the current faults came about.

## Principles

- **Physical geometry decides what is measured; the sheet decides where it is drawn.** Points,
  values and the make-up of a chain (which parts are read together) stay physical: parts far
  apart in the model are not merged because shortening drew them close. The sheet is used only
  for gaps, obstacles, rows and drawn witness length.
- **Points are not moved to make a picture work.** A dimension keeps its physical points and
  values. A point may be replaced only where the replacement is proven equivalent (same edge,
  same measured value); otherwise the chain is refused with its reason.
- **Shortening state is explicit.** Every view context carries one of: off (confirmed),
  read (mapper captured), on but data missing, unsupported (e.g. skewed cuts). Only "off" uses
  the identity mapping; the last two never do so silently.

## Work order

### 0. Measure first, read-only, and make the mapper trustworthy

- A separate diagnostic read of what is drawn: the presentation primitives of placed dimensions
  on a shortened view, without assuming any mapping (not the rendered-line verification, which
  stops on shortening). Record drawn points, line and witness lines.
- Cases on M.190 (front view, shortened along Y) and M.55: offset across the shortened axis,
  offset along it, a point near and inside a cut-out stretch, a witness line crossing one.
- Result: a written rule per case (in which space the distance applies, what happens to a point
  in a cut), with the measured numbers.
- Fix `ConvertAxisToRaw` and cover forward and reverse conversion: several cuts, non-zero
  spaces, interval boundaries, points inside cuts, round trips; and check the mapper against
  the measurements above.
- No placement code changes until both are done.

#### Step 0 evidence and implementation (2026-11-15)

- Roadmap committed as `3a5b140`; unrelated local-chain code and tests were excluded.
- Extended the existing read-only `DimensionPresentationProbe` (removed 2026-12-23, in git history): raw segment endpoints,
  set distance, view scale, shortening flags, kept gap and visible boxes are logged beside
  the unchanged presentation primitives. `DIMENSION_PROBE_ALL=1` reads the active sheet.
  It does not create dimensions, overlays or modify shortening.
- M.55: 80 sets / 270 segments captured. Of 79 sets with an unambiguous directed segment
  start and an identifiable axis-aligned presentation line, all 79 match
  `visual(start) + signed Distance` within 0.006 view units (presentation log precision).
  `visual(start + signed Distance)` matches only 64; the other 15 distinguish the two
  hypotheses. This evidence covers shortened X on views Oben 2810 and Unten 4567;
  it does not establish shortened-Y or hidden-point behaviour.
- A second mapper defect surfaced: Tekla keeps the configured gap even when the raw cut is
  narrower. On Unten 4567, a raw gap 23.871907 becomes 50 view units (5 paper mm at 1:10).
  Clamping removal to zero was wrong: signed removal is needed to expand this gap.
  The fixed forward mapping and inverse reproduce the observed lines; measured sets
  17966, 17828 and 17768 are covered by `M55ObservedLineIsOffsetFromTheVisualPoint`.
- Fixed inverse interval classification and signed gap removal in the shared mapper.
  Tests cover multiple cuts, both axes, non-zero gaps including gaps wider than cuts,
  visible boundaries and outside points. Zero-gap cut boundaries are deliberately ambiguous:
  both raw edges share a visual coordinate and the inverse retains its earlier-edge choice.
  No invertibility or visibility claim is made for a point inside a removed stretch.
- M.190 (2026-11-15, user's 28-dimension set back on the sheet): views Vorne 2167 and Unten
  1743 are shortened along Y (five visible stretches, kept gap 5 paper mm). All 28
  identifiable sets lie where the mapper predicts, but none has its line in another visible
  stretch than its points, so they do not tell the two hypotheses apart; no point lies in a
  removed stretch. With the user's permission one temporary set was placed and deleted:
  view 2167, points (80,1980) (0,1980) (-80,1980), offset down, distance 1760 (the agent's
  80 / 80 chain whose model line is y 220, across the cut 550..1775). Drawn line at visual
  -955 = visual(1980) 805 - 1760: **visual point + distance holds on the shortened Y axis
  too**; mapping the model line (220) would have put it at 220, off by 1175. So the agent's
  line, meant beside the column bottom, is drawn 1760 paper-scaled units below the point on
  the sheet, far below the drawn member: this is the user's screenshot (points at C-C, line
  at the very bottom). Writes must give the distance as measured on the sheet from the
  point's drawn place.
- The attempt to open M.190 by the tool timed out earlier; the user opened it by hand. Remaining gate:
  shortened-Y measurements on M.190, points near/inside a cut and drawn witness lines
  crossing a cut. No placement change is made on the basis of the M.55 result alone.
- Validation: 25 mapper/text-box tests passed; isolated read-only Host build passed.
  Full suite in the build environment: 1788 passed, 1 skipped. A run under the sandbox's
  decimal-comma culture had four unrelated layout diagnostic-string assertion failures;
  the same binaries pass the full suite in the build environment. No bridge deployment.

#### Write distance on the sheet — done in source 2026-11-15

- `ViewShortening` (Context): the view's shortening captured into the context metadata
  (`shortening`: state off / read / missing / unsupported, kept gap, visible boxes), so saved
  cases replay it; a context without it reads as "missing", never as off.
- `create_dimensions_batch` converts at one boundary: a distance read from the sheet (a
  dimension already there) becomes a model distance (`ToModel`), and every write distance is
  converted to the sheet (`ToSheet`: drawn line minus the first point's drawn place). Lines are
  still decided in model coordinates (steps 2-3 open); only "read" converts.
- Tests `ViewShorteningTests`: the measured M.190 case (bolts 1980, model line 220: Tekla is
  given 585, not 1760), unchanged within one stretch and across the shortened axis, states.
- Not converted yet: the single `create_dimension` tool and inclined chains.
- Review fixes (2026-11-15): every distance of a batch is converted and checked before the
  first write; a converted offset that is not finite or not positive refuses the batch with
  the chain's key ("after the shortening conversion the offset is not valid; the line's place
  relative to a cut is ambiguous"), never turned around. A valid offset does not prove the line
  stands outside a cut. State "missing" writes as before and says so: `shortening` in the chain
  answer, `shorteningWarning` in the batch answer, reported by the agent. State "unsupported"
  (skewed cuts) writes nothing, naming the chains: no chain can be shown unaffected. A context
  without a recorded state (saved cases, test contexts) is "unrecorded", never "off"; a live
  read always records one. Tests: `SkewedCutsWriteNothingAndNameTheChains`,
  `AnUnreadShorteningWritesAsBeforeAndSaysTheLinesAreNotChecked`,
  `ALineThatLandsInACutRefusesTheWholeBatchBeforeAnyWrite`; the two refusals fail without their
  checks.

### 1. One coordinate service per view, captured with the context

- Build the mapper once when the view context is captured, keep it with its explicit state in
  the frozen snapshot and in saved context cases, so replay and tests see the same shortening.
  No caller builds its own mapper.

### 2. Sheet distances for drawing decisions, physical geometry for measuring

- On the sheet: what is in the way of a line, row gaps, drawn witness length, the move limit
  of ROADMAP_DIMENSIONS when it exists.
- Physical: points, values, which parts a chain reads together.
- Written in the space Tekla expects (step 0); the chosen sheet line is converted once, at the
  write.

### 3. Points in or across a cut

- Behaviour follows step 0. Where a point is not drawn or is ambiguous, the chain is refused
  with an explicit status; a point is replaced only by a proven equivalent (Principles).

### 4. Checks that work on shortened views

- Drawn witness length measured on the sheet in **paper millimetres** (independent of scale),
  reported over a limit (a setting), in the agent's report and in tests.
- Rendered-line verification and the view frame enabled on shortened views through the
  verified mapper; an unsupported state reports "not verified", not "matched".

### 5. Acceptance

- M.190, M.55, M.355, each with and without shortening, from a recorded sheet state:
  - the same physical points and dimension values as without shortening;
  - measured paper gaps and drawn witness lengths, the long ones at least back to the user's
    sets (table above);
  - no line moved into another visible stretch without a reason;
  - an explicit status for every ambiguous case.
- A timber panel case, chosen with the user.

## Out of scope for now

- Skewed cuts (`CutSkewParts`): state "unsupported" until measured.
- Changing the shortening itself (which stretches are cut): layout, not dimensions.

## Risks

- A part spanning a cut is drawn as two visible pieces: obstacles use the visible pieces, the
  measured part stays one.
- Saved context cases and fixtures captured without a mapper: replayed as "data missing", not as
  unshortened, unless the capture shows the shortening was off.
