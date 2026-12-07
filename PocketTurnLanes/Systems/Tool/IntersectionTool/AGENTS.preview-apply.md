# Preview, retry and apply

## Split validation

Validate a split against a live temporary node on the source edge, with the expected curve position and replacement flag. Exclude deleted/cancelled candidates. After construction, find the pocket by intersection, source or target prefab, split position and expected length. Edge identity can survive a split.

Retry from the current requested pocket in 8 m steps, up to 64 m and eight attempts. Require at least 2 m of forward progress. If the safe range is saturated, try an eligible short-edge fallback and discard the candidate when required split checks and fallbacks are exhausted.

Carry the side-specific personal-car requirement through split, short edge, merge, retry and replacement. Verify it against the final edge's actual `Composition` before queuing Traffic repair, including replacement-only edges. Missing composition cannot establish success.

## Display and click

Find generated pocket and outer temp edges by endpoints, prefab and length. A generated edge can have no original. Display the target on the pocket and a source-prefab recreate on the outer edge through vanilla definitions. On click clear display definitions, rebuild clean construction definitions when needed, apply and clear on the following frame.

Allow split nodes and both generated edges to materialize before submitting replacement visuals. Resolve all members of a batch against the same temp graph. Use vanilla definitions and avoid `CreationFlags.Select` or direct temp prefab/composition edits.

## Verification

After verifying the final replacement, queue Traffic repair for the generated split node. Hover and preview may read connection evidence. Persistent writes belong to the post-apply repair path.
