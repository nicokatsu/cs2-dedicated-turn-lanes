# Outer split-pair mapping

## Lane selection

Map N incoming lanes to N+1 pocket lanes, preserving through travel and branching the source on the added turn's side. Resolve the actual downstream turn from connector evidence before choosing the branch lane.

Prepare each supported direction independently. Standard reverse travel uses N-to-N straight mappings. When a direction is unsupported, preserve its existing connections and unsafe state. Avoid treating preservation-only entries as newly generated road mappings.

For a standard reverse split, use unambiguous lateral order in the same travel frame. Protect existing Traffic sources. Only leave an ordinary reverse car lane on defaults when the pocket's node composition at this end explicitly has `BlockUTurn`, the existing connection is a single usable straight, and no other layer needs a write. Keep the expected mapping for verification. Omit the entire default source after preservation merges because even an empty source blocks default generation.

Traffic 0.2.14 references at `d5a5800` include [default source exclusion](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/Traffic_LaneSystem.cs#L7331-L7347), [U-turn rejection](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/Traffic_LaneSystem.cs#L7645-L7655) and [custom target lookup](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/Traffic_LaneSystem.cs#L1274-L1299).

Balanced repair can branch in both directions. A short-edge transition restores reverse travel from its pre-apply snapshot. Remap lane rank and lateral position in a consistent travel-direction frame.

Use the captured far-node snapshot to identify the reverse extra lane on a balanced repair. If snapshot evidence and geometric fallback cannot distinguish the lane, skip that direction.

An extra road branch requires personal-car-capable endpoints. Preserve existing connections involving a restricted lane even when they cannot supply that branch.

## Preservation

Balanced construction captures all far-node overrides before mutation. Remap old continuation endpoints to the generated outer edge and retain the other edges, methods, unsafe state and Traffic maps.

Capture outer preservation before road preparation. Merge supported road directions, skipped-direction preservation and U-turn suppression into one logical plan. Audit per source before the single outer write. Remove same-edge U-turns on the split pair while preserving unrelated overrides.
