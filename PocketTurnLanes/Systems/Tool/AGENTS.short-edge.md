# Short-edge fallbacks

## Construction

After ordinary split planning fails, check whether the far road node connects exactly two unowned roads. For a same-prefab continuation, construct the merged edge, delete the two original edges through definitions, verify the generated edge by endpoints and prefab, then split it. Preserve upgrade flags. Delete the old node only after its connected-edge buffer is empty.
