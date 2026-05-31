# Replacement prefab matching

## Candidate selection

Use runtime edge composition for the source and evaluate both target orientations. The incoming side gains one lane and the opposite side retains its count. Resolve candidate lane data through default lanes, default geometry composition or calculated sections. Scan road prefabs without requiring a `DefaultNetLane` buffer. Count non-master, non-bike-only road lanes and use inversion for direction.

Match source width within tolerance. Exclude bridges and candidates with marked angled/perpendicular parking. An existing source with marked parking can still be upgraded. Read DLC eligibility from content prerequisites and `RequireDlc`. A base-game source cannot gain a DLC target. For DLC sources prefer compatible DLC targets.
