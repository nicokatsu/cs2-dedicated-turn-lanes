# Preview, retry and apply

## Split validation

Validate a split against a live temporary node on the source edge, with the expected curve position and replacement flag. Exclude deleted/cancelled candidates. After construction, find the pocket by intersection, source or target prefab, split position and expected length. Edge identity can survive a split.

Retry from the current requested pocket in 8 m steps, up to 64 m and eight attempts. Require at least 2 m of forward progress. If the safe range is saturated, try an eligible short-edge fallback and discard the candidate when required split checks and fallbacks are exhausted.

Carry the side-specific personal-car requirement through split, short edge, merge, retry and replacement. Verify it against the final edge's actual `Composition` before queuing Traffic repair, including replacement-only edges. Missing composition cannot establish success.

## Display and click

Find generated pocket and outer temp edges by endpoints, prefab and length. A generated edge can have no original. Display the target on the pocket and a source-prefab recreate on the outer edge through vanilla definitions. On click clear display definitions, rebuild clean construction definitions when needed, apply and clear on the following frame.

Allow split nodes and both generated edges to materialize before submitting replacement visuals. Resolve all members of a batch against the same temp graph. Use vanilla definitions and avoid `CreationFlags.Select` or direct temp prefab/composition edits.

`CandidatesReady` freezes the eligible approaches for one hover, including an empty result. `ClickPending` retains an early click through required validation and retries. `VisualPending` only schedules optional display work. Prioritize a click when construction is ready. A display timeout or replay must preserve eligible candidates.

A clean normal split can apply after its creation frame. If display definitions or short-edge apply work exist, clear the visual batch and surviving markers, rebuild from the captured candidates on the next eligible tool frame, then recheck hover and cancellation before applying. Check batch, marker counts, candidate count and skip reason in the channel log. Exercise early clicks, forced replay, mixed approaches, cancellation and maximum simulation speed manually.

## Verification

After verifying the final replacement, queue Traffic repair for the generated split node. Hover and preview may read connection evidence. Persistent writes belong to the post-apply repair path.

For a precise preview, log the three geometry errors, retained candidate count and whether the click skipped the visual wait. Check a graded or curved approach, underground roads and a same-prefab half merge. Hover must leave live roads and Traffic data unchanged.
