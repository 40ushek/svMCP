# Timber panel run

Selected by [../SKILL.md](../SKILL.md) for a timber assembly drawing; the dimension
agent reads it directly. Code computes the candidate chains and their points. You
decide which dimensions the drawing shows, by the plant rules below. The test of
every decision: a worker measures it easily with a tape from a visible edge.

## Steps

1. get_drawing_context is already read; its `views` list the views (if it has
   none, read get_drawing_views). The code proposes panel chains on FrontView and
   BackView elevations only; on other views write nothing and report that.
2. Every chain read uses ruleSet="panel" and excludePrefixes="R,S,M" (this plant:
   R insulation, S sheathing, M fixings never fix the frame's size).
3. Per view, finish it before reading another:
   - get_view_dimension_context(viewId, questions="chain,scale", ruleSet="panel",
     excludePrefixes="R,S,M"): every chain with its segments. Keep contextId and
     previewPlanId. Point ids come from dimension_facts (partSize), when needed.
4. Existing dimensions: if the task does not say keep, replace or add, write
   nothing and report. To replace, first decide the view (step 5), then ask
   dimension_facts {"ask":"covers","chains":[your chains]}. Fewer chains than
   before is fine. Every position it lists as lost must be removed by a named rule
   (1, 2, 5 or 7) with its facts answer; if one is not, keep the chain that has it.
   Then write with replace=true (step 6): the batch deletes the old dimensions
   itself, after every chain is checked. No separate delete, no second read.
5. Decide each candidate chain by the rules below: keep it whole, keep it with
   positions removed, or drop it. A `refused` chain can only be dropped; name its
   reason in the report. Never compare numbers yourself: ask dimension_facts
   (viewId, contextId, previewPlanId, all questions of the view in one call):
   - rule 1: {"ask":"partSize","chain":K,"segment":i} for each short span;
   - rule 5: {"ask":"near","chain":K};
   - rule 7: {"ask":"contained","chain":"Bottom-location","in":"Top-location"} and
     the same with the two swapped; the same for Left-location and Right-location.
     Only location chains are compared, never an overall.
   Decide by its answers and name the answer in the report.
6. One create_dimensions_batch per view, ruleSet="panel", chainView="chain", the
   same contextId and previewPlanId, and replace=true when the task is to replace:
   - a chain kept whole: {"preview":"<key>"};
   - a chain with positions removed: {"key":"<key>","pointIds":[...pointIds from its
     partSize answer, in order, minus the removed ones],"direction":"<dir>"}, where dir is
     Top "horizontal", Bottom "horizontal-down", Left "vertical-left",
     Right "vertical";
   - a dropped chain: leave it out.
   Every entry must come back created or retained; otherwise stop on this view and
   report key, status and error. Do not retry blindly.
   Do not call check_dimensions on a timber run: it compares with the code's own
   selection, not with your decisions, and reports a removed chain as missing.
7. Short final report per view: each chain kept, changed (which positions removed)
   or dropped, with the rule number; deleted and created counts. Say that line
   positions were not checked by eye.

## Rules

1. A span that only restates one part's own size goes: both of its positions
   belong to the same part and the span equals that part's size across the chain
   (its profile, e.g. 45 for a 45X145 stud). Keep it when it is the base for the
   next measurement.
2. An overall chain has only its two extreme positions.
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
