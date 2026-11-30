# Standard timber panel run

Selected by [../SKILL.md](../SKILL.md) for a timber assembly drawing; the dimension
agent reads it directly. These steps are complete for ordinary placement. Do not
load other references, source code or roadmaps for this run.

1. get_drawing_context is already read (it chose this file). Read get_drawing_views,
   identify the target views and skip _3DView.
2. Every chain read and the final check use ruleSet="panel" and
   excludePrefixes="R,S,M" (this plant's insulation, sheathing and fixings).
3. One view at a time; finish it before reading another. Call
   get_view_dimension_context(viewId, questions="chain,scale", ruleSet="panel",
   excludePrefixes="R,S,M"). Keep contextId and previewPlanId. If isComplete=false
   or sectionPreviewStatus says refused, write nothing on that view; report the
   reason and continue.
4. Existing dimensions: if the task does not say keep, replace or add, ask once
   (an agent that cannot ask writes nothing and reports). To replace, delete on a
   view only when its `chains` have at least as many keys as dimensions stand on
   it (get_drawing_dimensions(compact=true), that view). Otherwise delete nothing
   on that view and report both counts. After deleting, read the view's chains
   again (step 3) before writing.
5. Select every key in `chains` of every row. Never select a key from `refused`,
   never drop a key by your own judgement, and do not compare positions or
   segments yourself. No keys in `chains` means no batch on that view.
6. Send one create_dimensions_batch for the view with the same viewId, contextId,
   previewPlanId, ruleSet="panel", chainView="chain" and chainsJson of keys only,
   e.g. [{"preview":"Bottom-location"}]. No pointIds, coordinates, direction,
   distance or attributesFile. Every selected key must come back created or
   retained; for any other status stop on this view and report key, status and
   error. Do not retry blindly. The batch is the read-back.
7. After the last view, call check_dimensions once with excludePrefixes="R,S,M".
   It writes nothing; call it only after the last batch. Do not place again
   because of its answer.
8. Short final report: the verdict of check_dimensions, then missing keys and open
   items per view, then dimensions deleted and created per view. Say that line
   positions were not checked by eye.
