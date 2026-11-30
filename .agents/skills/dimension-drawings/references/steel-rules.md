# Steel rules for AssemblyDrawing dimensions

For a steel assembly: one main member with plates, gussets and stiffeners fixed to it.
Read this instead of `plant-rules.md`, never both.

This is **one** coherent logic, not the only correct one. Neither a drawing nor a
draftsman is ground truth - both vary, both err. What the skill owes is one logic held to
the end, the same on every drawing, plus the checks below.

## The logic

The main part lies on the welding table and everything is welded to it. So:

- **the reference body is the main part** - `mainPartModelIds`, read from the assembly.
  Closure and datum follow the shared rule in `workflows.md`, "Plan before writing"
  ("Reference is not closure", "Datum");
- one chain runs **along** it, carrying a point where each welded part lands, whichever
  face of the member it sits on;
- the assembly's **overall** is its own chain, two positions only;
- the **ends of the main part** are dimensioned where they are cut or raked;
- a secondary part's **own size is printed when it is the base for the next measurement** -
  e.g. `615.5 · 390 · 1005.5 · 69 · 1074.5`: without the plate's 390 the 69 to the next
  part cannot be measured.

## The tape test, and what a part is measured from

Worked out with the user on four drawings (M.505, M.81, M.53, M.46) on 2026-11-12.
The prepared chains already follow these; use them to judge a chain you are asked
about, and to explain a chain that is missing.

**The tape test.** A dimension is worth placing only if a fitter can lay a tape on
it: both ends on real edges, along a direction the part itself gives. The user's
question about a doubtful dimension is always the same: *how would you measure
this with a tape?* A dimension that fails it is removed, however correct the
number. What fails:

- **A projection of a tilted part onto a view axis.** A head plate on a sloped cut
  gave `1.6 / 83 / 153.6 / 6.4` horizontally; none of those lengths exists on the
  part. The part is measured along itself instead: `238 / 8`.
- **A length between corners of two different tilted parts.** `8` between the
  corner of a small plate and the corner of a tilted end plate, read on a
  horizontal chain: neither point lies on a square edge.
- **A point beyond what the view shows:** past the section's depth or outside the
  view's frame. A section cut square to a tilted end offered `948` to the far end
  of a 9 m girder.

**A part is measured from the part it is welded to, in that part's direction.**
Not always from the main part:

- a part **on the main part** is located along the main part by the chain that runs
  along it, and across it by a short chain placed next to the part;
- a part **welded onto a tilted part** (a small plate lying on a tilted end plate,
  or one standing on it with its end) is located along that tilted part, between
  its ends, in the same chain: `25 / 339 / 150 / 315 / 25`. A vertical dimension
  from the girder's flanges to such a part is nearly useless: the fitter holds the
  small plate against the end plate, not against the flange;
- a plate that merely **ends at a tilted part at another angle** is not measured
  along it: that would be a projection again.

**Which edges of a part are taken.**

- A **rib** standing across the chain shows only its thickness there: one face.
- A part **lying along** the chain (a cover plate, a gusset seen edge-on, longer
  than one and a half thicknesses) or **seen face-on** (its plane parallel to the
  view): both ends. One end does not place it.
- An **end plate** on an end view is located by both edges even when an edge
  happens to fall near a flange face; a rib between the flanges abuts them and
  gets nothing.

**Short chains next to a part, across the main part** (the `Local` row):

- a part standing on a face of the main part is measured from that face: a rib
  `199.3` from the flange, a cover plate `30` from the edge it lies on;
- a part touching no face (a gusset on the web) is closed on both outer edges:
  `400 / 15 / 385`;
- parts at one place share one chain (`400 / 15 / 200.2 / 184.8`); the same chain
  is not repeated at the next rib of a pair;
- a part fitted between two faces gets nothing.

**Once per drawing, where it reads best.** A section cut square to a tilted plate
shows the same numbers straight (`25 / 339 / 150 / 315 / 25` upright) that the front
view shows along the plate. The user keeps both when the chain on the front view is
not in the way. A part that is hidden and tilted on a view, and located well on
another, need not be located there (user's observation on M.53; not yet a rule).

**What a dimension on an assembly drawing is for.** Standard drafting practice splits every
dimension into a **size dimension** ("how big is this feature") or a **location dimension**
("where is it relative to something else") - an assembly drawing's job is the second, not
the first. A part's own size already lives on its own single-part drawing; repeating it here
with nothing tying it to another part is a size dimension standing where a location
dimension belongs, however correct the number is on its own.

**On an `EndView`** (looking down the main part's own length, at a plate or cap welded to
its end): the same principle applies across the profile instead of along it. Dimension where
a secondary part's edge sits relative to the main part's own profile edge - the overhang past
it, or the inset short of it - never the secondary part's own bare width/height. Worked out on
`M.505`: view `1709` (base plate `260×340` on a `HEA160`) needs a 4-point chain per side,
`50 / 160 / 50` and `94 / 152 / 94` - the plate's overhang past the flange on each side, with
the beam's own known profile width folded in between rather than stated on its own. View
`1599` (a narrower `160×136` cap plate on the same beam) needs only one chain, `8 / 136 / 8`
- the plate sits flush with the beam in the other axis, so nothing gets dimensioned there.
**This was analysis, not a placement record** - as of 2026-08-23 neither view has these
dimensions on the sheet (both read empty); re-derive from `get_structural_chain_positions`
before placing rather than trusting these numbers as already-placed.

**A raked secondary part dimensioned at both ends** (a stiffener cut at an angle, one point in
the top chain and one in the bottom chain) uses the SAME side of the part at both ends - the left
corner on top and the left corner on the bottom, or the right on both. Mixing sides gives two
numbers that look alike (283 and 283) but measure different edges. Confirmed by the user on the
M.48 girder's raked ribs (top 15045.7 with bottom 15122.4, not 15142.3).

Points come from the prepared chains of `get_view_dimension_context`
(`questions="chain,scale"`, `ruleSet="steel"`), as `steel-assembly.md` describes; the tool no
longer answers a `points` question. `get_structural_chain_positions` is the
full-evidence route for a specific doubt. Do not invent coordinates.

Read on twenty-one drawings across three member types: ten HEB160 columns,
`M.73`–`M.82`; eight IPE220 beams, `M.30`/`M.31`/`M.33`/`M.34`/`M.37`/`M.38`/`M.39`/`M.70`;
three HEB800 girders, `M.47`/`M.48`/`M.355` (six more `Binder` drawings selected but not read
in detail). **What this checked, and what it did not.** It is a reading exercise: each
sheet's existing dimensions and its parts list were compared by eye, part type against
point-list coordinate ranges. It confirmed the logic is *plausible* on all three member
types - every part type present has some point that could be it, no chain contradicts
closing on the main part's own ends, and the row type is consistent. It did **not** run
`get_structural_chain_positions` on any of these twenty-one, and did not link one specific
part's `modelId` to one specific `dimensionId` and coordinate. That per-part audit is what
the Checks below require of an actual placement run, and none of these twenty-one were a
placement run - the sheets were already dimensioned, by the plant, before this skill looked
at them.

Two things this reading did establish concretely, because they need no per-part linkage to
see: One beam, `M.38`, has no end plate at either end and its chain still closes on the
beam's own bare ends - closure follows the main part, not what is welded to it. The girders
carry no regular spacing at all - their node gussets sit wherever a diagonal brace actually
connects, and `M.355` has four more of them mid-span than its otherwise identical twins
`M.47`/`M.48`, which is evidence against inventing a position from a pattern, whatever the
per-part linkage.

## Repeats

The code (`DimensionChainRepeats`) finds the repeats when `get_view_dimension_context`
is asked `repeats` and marks each one `incomplete=true`, with `repeat` and the reason;
it drops nothing. A repeat is not placed in a standard run; to keep repeats, read the
view without `repeats`. The repeats are decided before the bolt lines take their rows,
so no row is kept for a repeat, and the batch writes from that same answer. Two numbers are equal within 0.5 (2962.69 and
2962.699 are the same), and segments are compared as the preview gives them.

- **Same view** (`sameView`): `Top` repeats `Bottom` and `Right` repeats `Left` when
  both chains are of the same kind and their segments are equal; `Bottom` and `Left`
  stay. `Local` and `Inclined` chains are never compared with each other inside one
  view: three ribs give three `Local` chains `[199.3]` at three places, all placed.
- **Overall on the sheet** (`overallOnSheet`): an overall chain equal to a
  one-segment dimension of the same measure already on another view. The overall is
  given once. Only front, top, bottom and back views take part. A horizontal overall
  is the same measure on all four; a vertical one is the height on front and back and
  the width on top and bottom, so the height 200 of a square tube on the front view
  does not repeat its width 200 on the top view.
- **Mirror** (`mirror`): on a bottom view against the top view, on a back view against
  the front view, any row (`Top`, `Bottom`, `Left`, `Right`, `Inclined`, `Local`)
  whose segments equal a dimension there in either order: `[200,106]` on a bottom
  view repeats `[106,200]` on the top view. That is why the top view goes before the
  bottom view and the front before the back.
- **Sections and end views** repeat nothing between views: a section shows the same
  parts from another side, so its chain stays even when its numbers match another
  view.

The sheet is read fresh on every call, so what the user placed by hand counts too.

## Settings

Where reasonable people differ. Each has a policy - a default, or a question, or a stop
until something is confirmed. State in the final response which applied.

**What the prepared chains apply today (2026-11-12).** The steel preview applies
`minDimensionLength` and closes location chains on the outer faces. It does not know
`Internal`, `recognizableDistance`, the anchor choice or the datum: it offers no
internal dimensions of secondary parts, and every chain starts at its leftmost or
lowest point. So do not ask for `Internal` or `recognizableDistance` before using
prepared chains; they matter only when a reviewed chain is built from explicit point
IDs. If the main part's start is at the other end, say that the datum is unverified.

| Setting | Default | Notes |
|---|---|---|
| Anchor | faces | An axis is allowed when the sheet already uses one. Compute it only from a qualifying pair - same `modelId`, both points having an owner-specific `supports` entry with `kind=AxisAlignedEdge` (in the legacy compact chain response use `refs[].kind`, paired with its `supportIndex`; a `TiltedEdgeCorner` alone does not qualify), non-null `partExtentAlongChain`, the two coordinates differing by exactly that extent within `partSpanMatchToleranceMm`. Otherwise faces. |
| `Internal` | ask | `None` no secondary-part internal dimensions; `Necessary` keeps what the shape cannot tell; `All` keeps every admissible one. Never blend: `Necessary` under `All` deletes what the plant wants, anything under `None` adds what it does not. |
| `recognizableDistance` | ask | The asymmetry below which a fitter cannot orient a part. Required by `Necessary`, by nothing else; without it `Necessary` stops. Tekla's dialogs use tens of mm. |
| `minDimensionLength` | 3 mm | Local, not Tekla's - its own default is 0. The filter drops anything *shorter* than this, so it must sit above the noise it targets: the radius staircase on a rolled flange steps 0.2-2 mm, and 3 mm clears all of it with headroom. Still below the smallest genuine feature seen - a 5 mm segment at a raked corner on `M.78`. |
| Chain-break test | different reference | A point only earns its own segment when it marks a transition to a *different* reference - another part's edge, or a distinct functional feature (hole, cut). A corner or small radius along one part's own contour is not such a transition, even past `minDimensionLength` - both neighbours already bound the same span, and nobody measures to the midpoint of a rounded corner. Collapse it to the span's two real endpoints. Measured on M.16, SectionView `1641`: a plate's own ~10 mm corner radius between the column's edge and the plate's tip produced a spurious `10 / 70` split of one real `80` mm overhang - the corner point (`viewHull` drops it; only the raw vertex list carries it) sits on the same part as both neighbours and marks nothing a fitter would check independently. |
| Close | closed | An interior position never becomes an endpoint: if an extreme one is dropped, the side loses its chain rather than shrinking. |
| Datum | main part start | For a new chain, its zero is the main part's own model `StartPoint`, unless the plant reverses it (`Reversed direction for running dimensions`) - see `workflows.md`, "Datum". All twenty-one absolute rows count up from one end, never down from the other - consistent from a 2886 mm column to a 20180 mm girder. **Not checked against any main part's own `StartPoint`** via the model API, so the direction is observed on every sheet, not API-confirmed on any of them. |
| Row type | `RelativeAndAbsolute` | An attributes choice, not a geometry one, and twenty-one of twenty-one main chains read use it. But **no attributes file that produces it through `create_dimension` is known** - `standard` gives plain `Relative`, and nothing else has been tried. A fresh chain cannot be guaranteed this type until one is found; see Stop. Recreating an existing chain keeps its own type regardless and needs no attributes file for this. |
| Side | free side | One side per subject, held for the drawing. |

## Checks

Neither the sheet nor the person is authority, so the answer is arithmetic. The first
four run on what is already read and are part of the gate:

- every welded part is located by some chain on the sheet;
- longitudinal location chains close on the main part's ends; transverse plate
  chains use their explicitly planned closure (including plate edges around the
  main-profile edges). Reference body and closure are not interchangeable;
- an absolute row equals the sum of its relative segments;
- no chain's values are contained in another's, the overall excepted.

The fifth - every dimension point lands on real part geometry - starts with the
selected support and the dimension read-back already available. Request extra
geometry only for a specific unresolved anchor or visible warning, not once per
dimension by default. `get_dimension_chain_coverage` is an optional targeted
diagnostic. Its reliability is unresolved, not confirmed broken: it
returned an empty error on M.16 (SectionViews `2152` and `1641`) and M.505 (FrontView `2724`)
on 2026-08-23, but was reported working - checking all four points of a created dimension -
on M.505's EndView `1709` earlier the same day, on a drawing that has since had those
dimensions replaced. If used and it errors, report that diagnostic failure and
do not repeat it unchanged for every chain. Reuse actual geometry already read,
or read the suspect part with `get_part_geometry_in_view` (the whole view only
when several parts genuinely need it). A hull/bbox alone does not prove a point
on a profiled or curved contour; keep a remaining anchor doubt explicit.
The failed diagnostic alone does not block placement, but an unresolved required
anchor does. Geometry verification cannot supply new chain coordinates.

## Not covered

- **Bolt position and check dimensions.** Bolt steps and edge distances come in the `Bolt`
  row (see "Bolts" below). Position dimensions (bolts to the reference line or the member
  end), extreme-bolt checks, centered bolts, `Necessary` and groups skewed to the view are
  not planned yet.
- **Sections and end views.** Three separate findings now, not one guess.
  1. On the ten measured columns, most section views sit in the same small coordinate
     range as the base views; one per drawing carries a large, drawing-specific offset
     (`-58369` on `M.82`, `+67454` on `M.77`, no two alike), consistent with a plane cut at
     the column's own position along a building axis. Whether `create_dimension` accepts
     those large numbers is still untested.
  2. **The old blanket failure is no longer the current routing rule.** Before depth-aware
     selection, three distinct M.505 section/end views (A-A, B-B, C-C) returned
     byte-identical coordinates while every read began with all nine assembly parts.
     `get_structural_chain_positions 1709` now reads the two depth-selected parts and was
     visually checked against that end view. This is evidence for the narrow exception
     below, not proof that every section cut is safe on its own.
  3. The Left/Right coordinates it does return step in 0.2-2 mm increments near the
     web-to-flange transition (51 to 68 mm, dozens of points) - the rolled profile's own
     fillet radius, polygonized. Not a real feature to dimension even once the routing bug
     above is fixed. This is exactly why the `minDimensionLength` setting above is set to 3 mm and
     not 1: a 1 mm cutoff only drops steps *shorter* than 1 mm and lets the 1-2 mm end of
     this same staircase straight through.
- **Skew, grouping, work points, centre of gravity** - Tekla settings with no counterpart here.
- Trusses and braced frames as their own assembly (diagonals as part of this assembly's
  own geometry, not bolted on externally through gusset plates) remain unmeasured.

## Bolts

The `Bolt` row of the preview holds bolt chains chosen by Tekla-like settings
(`BoltChainSettings`). Defaults: `All` for main and secondary parts; groups seen in plan
and from the side are dimensioned; position, check and combining options are off.

- **Class of a group**, from the angle between the bolt axis and the view normal
  (tolerance 1 degree): `Plan` (axis points at the viewer), `Side` (axis lies in the view
  plane), `Skewed` (neither) or `Unresolved` (axis not read). `Skewed` and `Unresolved`
  groups are listed with their reason and not created. A `Side` group is measured only
  across its bolt axis; bolts one behind another give one point.
- **Only bolts seen as circles are placed (skill rule, 2026-11-13):** the code offers
  `Side` chains, but the standard run places `Plan` chains only. The switch lives in the
  skill text (steel-assembly.md step 5), not in `BoltChainSettings`; remove that line to place both.
- **All**: one chain per group, part and axis, edge - bolts - edge, beside the nearer part
  bound. A group joining the main part and secondary parts gets an edge chain on
  every secondary part; the main part takes it only when no secondary part is included.
  Groups are never merged, and two chains may share a part edge.
- **Internal**: the steps of each projected row of a group; no part edges.
- **Sections and end views**: each end needs source section-chain support of the same
  part and axis, before answer merging/formatting, or the face-on part rule. One
  confirmed end suffices; an unconfirmed end is omitted. The end is a square contour
  crossing or the corner of the edge facing the dimension line. Every original bolt
  must lie in the same outer contour, including bolts merged in projection.
  `Internal` still offers steps.
- **Ends, any view**: an edge crossing found square to the chain gives that edge's corner;
  a crossing on a slanted edge gives the corner of the edge facing the dimension line.
  A search that is ambiguous (a contour vertex at the bolts' height) or has no usable
  contour gives no end; the facing corner never stands in for it.
- **Bolts on the contour line** (within the coordinate tolerance, provisional rule): a
  `Side` group is measured along the one edge all its bolts lie on, end to end of that
  edge; a `Plan` group there, or bolts not on one edge along the chain, is refused.
- **No steps without a datum**: under `All` steps between bolts are never placed alone. A
  dimension tied to no part edge or axis of symmetry cannot be measured on the part.
- **Line placement**: a bolt line keeps a gap from overlapping parallel lines reserved
  for the side chains that will be placed (not repeats), `Local` and `Inclined`. It need
  not stand beyond every side-chain row; a line in the way pushes it to one gap beyond,
  and so does a part it would cross along its span (an end plate past a beam end).
- **Merging groups**: groups of one part with the same hole in that part (diameter, type,
  slots where the part's hole flag is on) share a chain along an axis when they stand one
  beyond the other along it, or have the same spacing on it. Setting `GroupMerge`.
- Bolt chains take no part in `repeats`: on a bottom or back view they repeat the bolt
  chains of the top or front view.

## Section/end-view exception

**Prepared chains first.** The preview now offers chains on section and end views
(one per axis; an end plate and a plate seen face-on are located by both edges).
In a standard run they are placed as they come and reported as provisional, as
`steel-assembly.md` (step 8) and `workflows.md` ("Visual checks") say: the visual gate below is then the user's look at the sheet, not a
condition for placing. The gate still applies in full to any chain built by hand
from candidates, and before a section chain is reported as verified.

A `SectionView` or `EndView` may be dimensioned by hand only when all of the following are true:

1. `get_structural_chain_positions <viewId>` returns `isComplete=true` with no issues.
2. Every retained candidate on each side being created/recreated agrees visually
   with geometry in a current image of that exact drawing/view. Use an available
   current view image or request one if needed. `draw_structural_chain_positions`
   is optional, not the gate itself: it creates drawing objects. Use it only when
   the image is insufficient and temporary drawing marks are authorized; remove
   only the overlay objects created by this run after the check. No usable visual
   evidence means this gate remains unresolved, not automatically passed.
3. The plan does not require bolt dimensions beyond the `Bolt` row. Bolt arrays are still
   outside the structural outline contract.
4. The final response says that this was the section/end-view exception, names the view
   type, and records the visual verification.

This is a deliberately narrow manual gate, and it carries a known, accepted risk: the code
selects the right parts by depth, but projects their full solids without a 3D clip, and does
not flag a selected solid that extends past the view depth (see
`ROADMAP_SECTION_CROSS_SECTIONS.md`, "Open gap: no signal when an included solid outgrows
the window" - deliberately not built). On a `SectionView` specifically, a continuous member
cut mid-span is the ordinary case, not the exception, so this risk is live on every such view,
not a corner case. Step 2's visual check is what stands in for the missing code check - treat
it as load-bearing, not a formality, and stop rather than guess when it cannot confirm a
retained point.

## Stop

- no single resolvable main part, or any `mainPartUnresolvedModelIds`;
- a chain built from explicit point IDs needs secondary-part internal dimensions and
  `Internal` is unstated, or it is `Necessary` without a `recognizableDistance`;
- a bolt dimension is required that the `Bolt` row does not offer;
- a `SectionView` or `EndView` needs a chain the preview does not offer, and it does not
  meet every condition in **Section/end-view exception**;
- a fresh `RelativeAndAbsolute` chain is needed and no attributes file producing that type
  has been confirmed - ask the operator for the file name, or limit the run to recreating
  chains that already carry the type.

Tekla's own model behind this file: *Dimensioning rule properties*, *Dimensioning
properties (Integrated dimensioning)* - General, Position, Part, Bolt and Grouping tabs -
and `dim_planes_table.txt` in the environment.
