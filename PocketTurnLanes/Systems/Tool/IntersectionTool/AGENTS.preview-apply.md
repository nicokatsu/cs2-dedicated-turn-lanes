# Preview, retry and apply

## Split validation

Validate a split against a live temporary node on the source edge, with the expected curve position and replacement flag. Exclude deleted/cancelled candidates. After construction, find the pocket by intersection, source or target prefab, split position and expected length. Edge identity can survive a split.

Share retry preparation between preview and apply. Advance the requested distance in fixed steps, clamp to the safe range and require minimum forward progress. Let the system promote an exhausted candidate to an eligible short-edge fallback.

## Display and click

Find generated pocket and outer temp edges by endpoints, prefab and length. A generated edge can have no original. Display the target on the pocket and a source-prefab recreate on the outer edge through vanilla definitions. On click clear display definitions, rebuild clean construction definitions when needed, apply and clear on the following frame.

## Verification

After verifying the final replacement, queue Traffic repair for the generated split node. Hover and preview may read connection evidence. Persistent writes belong to the post-apply repair path.
