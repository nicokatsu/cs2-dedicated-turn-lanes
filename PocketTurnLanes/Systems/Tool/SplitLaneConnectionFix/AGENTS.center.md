# Center-intersection repair

Classify the current pocket approach before changing its Traffic buffer. Mirror big and small turns for left-hand traffic. Skip ambiguous endpoints or movement patterns. Write at the source-lane boundary and preserve U-turns, Track layers, independent non-road methods and prior unsafe flags.

The two-lane shift moves one reliable straight connection to the small-turn lane. For a cascade, require an ordered run and consecutive straight target lanes on the same edge. Keep exclusive big turns, remove conflicting small turns in the middle and skip when lateral evidence cannot prove the shift. Record the rewrite mode and reason for a skip.

Only remove an off-pocket legacy override when its small, road-only generated buffer exactly matches the known old shape. Track or unsafe entries disqualify cleanup. Preserve arbitrary user mappings.

A separate big-turn-exclusive lane alongside the mixed big-turn lane disqualifies a cascade. Preserve the deliberate layout. Ignore runtime same-edge U-turns during classification while retaining them in rewritten center source keys.

Filter center road allocation by actual personal-car endpoint access. Preserve the companion Bicycle bit on shared road/bicycle connectors and give retained unsafe non-road layers precedence on merged targets.
