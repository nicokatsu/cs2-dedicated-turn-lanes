# Short-edge fallbacks

## Construction

Try ordinary split, same-prefab merge, balanced opposite target, different-prefab replacement-only, then late half-pocket. Late half requires a non-roundabout far intersection with more than two road edges. A same-prefab merge can use half-pocket geometry on the verified merged edge when its ordinary split fails. Keep standard repair, preserve late-half geometry on attempt zero and guard against re-entering the fallback indefinitely.

After ordinary split planning fails, check whether the far road node connects exactly two unowned roads. For a same-prefab continuation, construct the merged edge, delete the two original edges through definitions, verify the generated edge by endpoints and prefab, then split it. Preserve upgrade flags. Delete the old node only after its connected-edge buffer is empty.

When the continuation already has the opposite target layout, require a multi-road far intersection and less usable length than two reserved pockets. Merge in the continuation's orientation, keep its upgrades, split the usable interval in half and replace only the current intersection's half. Keep preview and post-merge orientations distinct. For different-prefab replacement-only, preserve the far node and continuation.

Capture the far intersection's full Traffic override snapshot before a balanced merge. Carry it through retries and replacement verification so repair can restore the far intersection first.

Before applying a balanced retry, wait for the matching temp split node and the minimum apply delay. Accept a guarded position fallback only for the expected or null original with matching curve position and distance. Clear the definitions if the node fails to materialize within the wait limit.

## Hover geometry

Hits on a short-edge preview can maintain hover only within the original intersection's expanded node bounds. Use the distance fallback if node geometry is unavailable.

In a mixed preview resolve the temporary short edge and queue its definitions with the ordinary replacements in the same tool frame. A short-only preview can use the live short edge. Diagnose misses by endpoints, prefab and length.
