# Timber panel run

Selected by [../SKILL.md](../SKILL.md) for a timber assembly drawing; the dimension
agent reads it directly. Code computes the candidate chains and their points. You
decide which dimensions the drawing shows, by the plant rules below. The test of
every decision: a worker measures it easily with a tape from a visible edge.

## Steps

1. get_drawing_context is already read; its `views` list the views (if it has
   none, read get_drawing_views). The code proposes panel chains on FrontView and
   BackView elevations only; on other views write nothing and report that.
2. Every chain read uses ruleSet="panel" and excludePrefixes by the drawing's
   `zone` (from get_drawing_context): zone 0 or none, the frame: "R,S,M" (this
   plant: R insulation, S sheathing, M fixings never fix the frame's size); zone 1
   or higher, a layer: "R,M". The code itself keeps only the parts of the drawing's
   zone and measures them from the zone beneath.
3. Per view, finish it before reading another. Two reads:
   - get_view_dimension_context(viewId, questions="chain,scale", ruleSet="panel",
     excludePrefixes): the chains. Keep contextId and previewPlanId.
   - dimension_facts(viewId, contextId, previewPlanId, '[{"ask":"view"}]'): every
     fact the rules need, computed by code. Per chain: its pointIds in order, the
     segments equal to one part's size (rule 1), near positions (rule 5); which
     location chain is contained in the other on each axis (rule 7); and
     replaceAllLoses, the old dimensions that even all chains would not keep.
     Never compare numbers yourself.
4. Existing dimensions: if the task does not say keep, replace or add, write
   nothing and report. To replace, the old dimensions of the view go and yours are
   written in their place; what the old ones measured does not bind your decision.
   An entry with axis "inclined" in replaceAllLoses is the control diagonal: on the
   frame (zone 0 or none) a new one is placed after the batch (step 6); a layer
   (zone 1 or higher) has no control diagonal, the old one just goes.
5. Decide each chain by the rules below and the facts: keep it whole, keep it with
   positions removed, or drop it. A `refused` chain can only be dropped.
6. One create_dimensions_batch per view, ruleSet="panel", chainView="chain", the
   same contextId and previewPlanId, and replace=true when the task is to replace:
   - a chain kept whole: {"preview":"<key>"};
   - a chain with positions removed: {"key":"<key>","pointIds":[...its pointIds from
     the facts, in order, minus the removed ones],"direction":"<dir>"}, where dir is
     Top "horizontal", Bottom "horizontal-down", Left "vertical-left",
     Right "vertical";
   - a dropped chain: leave it out.
   Every entry must come back created or retained; otherwise stop on this view and
   report key, status and error. Do not retry blindly.
   On the frame only (zone 0 or none), if the view had a control diagonal (an
   inclined entry in replaceAllLoses), call place_control_diagonals(viewId) once
   after the batch and report its result. Never on a layer.
   Do not call check_dimensions on a timber run: it compares with the code's own
   selection, not with your decisions, and reports a removed chain as missing.
7. Final report, at most six lines: per view, chains kept, changed (positions
   removed) or dropped with the rule number; deleted and created counts; anything
   not written and why. No explanations beyond that.

## Rules

1. Frame only (zone 0 or none). In a location chain, a span that only restates
   one part's own size goes: both of its positions
   belong to the same part and the span equals that part's size across the chain
   (its profile, e.g. 45 for a 45X145 stud).
   On a layer (zone 1 or higher) every board size stays: the boards and their
   joints are what the layer drawing shows. Rule 1 does not apply there.
2. An overall chain has only its two extreme positions and always stays: no
   other rule removes it, whatever its length equals.
3. A regular family of studs keeps one face each, the same face for all (the tape
   runs down one side). A doubled post is one position.
4. Both faces that bound an opening stay: clear width and height must be readable.
5. Positions closer than 0.5 mm are one position.
6. Edges, never axes.
7. Of two location chains on one axis (Top and Bottom, Left and Right), the one
   whose positions are all contained in the other goes; if each contains the other,
   Bottom and Left stay. An overall chain is never compared and always stays.
8. Vertical chains start at the lowest frame face.

If no rule decides a position, keep it and name it in the report. For the
evidence behind these rules and the rare cases (tilted parts, contacts, layers),
see [plant-rules.md](plant-rules.md); do not read it on an ordinary run.
