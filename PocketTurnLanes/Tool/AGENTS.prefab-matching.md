# Replacement prefab matching

## Candidate selection

Use runtime edge composition for the source and evaluate both target orientations. The incoming side gains one lane and the opposite side retains its count. Resolve candidate lane data through default lanes, default geometry composition or calculated sections. Scan road prefabs without requiring a `DefaultNetLane` buffer. Count non-master, non-bike-only road lanes and use inversion for direction.

Match source width within tolerance. Exclude bridges and candidates with marked angled/perpendicular parking. An existing source with marked parking can still be upgraded. Read DLC eligibility from content prerequisites and `RequireDlc`. A base-game source cannot gain a DLC target. For DLC sources prefer compatible DLC targets.

Exclude highways using `RoadFlags.UseHighwayRules` on both source and target. Include the reason and prefab scan counts in diagnostics. A zero-sized scan points to the query itself.

## Transport and upgrades

Preserve directional tram layout using independent tracks, PT+tram lanes and embedded/upgraded tracks. A bus-only lane cannot satisfy a tram requirement. Use placed composition for upgraded roads and test available composition masks. PT layout and lateral offsets affect scoring after orientation. Read effective lane flags and Road Builder transport group options when generated prefab flags omit these semantics.
