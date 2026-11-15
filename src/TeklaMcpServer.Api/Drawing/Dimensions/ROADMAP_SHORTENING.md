# Shortened Views Roadmap

Created 2026-11-15, revised the same day after review. Status: proposed, not started.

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
  785, not 495. The mapper is not a basis for writing until this is fixed and covered (step 0).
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
