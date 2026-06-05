# Center-intersection repair

Classify the current pocket approach before changing its Traffic buffer. Mirror big and small turns for left-hand traffic. Skip ambiguous endpoints or movement patterns. Write at the source-lane boundary and preserve U-turns, Track layers, independent non-road methods and prior unsafe flags.

For the two-lane shift and three-lane cascade, resolve the adjacent straight target from lane order. Retain big and small turns on the appropriate source. Skip uncertain shifts instead of guessing the target.

Only remove an off-pocket legacy override when its small, road-only generated buffer exactly matches the known old shape. Track or unsafe entries disqualify cleanup. Preserve arbitrary user mappings.

A separate big-turn-exclusive lane alongside the mixed big-turn lane disqualifies a cascade. Preserve the deliberate layout. Ignore runtime same-edge U-turns during classification while retaining them in rewritten center source keys.
