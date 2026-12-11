# Outer split-pair mapping

## Lane selection

Map N incoming lanes to N+1 pocket lanes, preserving through travel and branching the source on the added turn's side. Resolve the actual downstream turn from connector evidence before choosing the branch lane.

Prepare each supported direction independently. Standard reverse travel uses N-to-N straight mappings. When a direction is unsupported, preserve its existing connections and unsafe state. Avoid treating preservation-only entries as newly generated road mappings.

Balanced repair can branch in both directions. A short-edge transition restores reverse travel from its pre-apply snapshot. Remap lane rank and lateral position in a consistent travel-direction frame.

Use the captured far-node snapshot to identify the reverse extra lane on a balanced repair. If snapshot evidence and geometric fallback cannot distinguish the lane, skip that direction.

An extra road branch requires personal-car-capable endpoints. Preserve existing connections involving a restricted lane even when they cannot supply that branch.

## Preservation

Balanced construction captures all far-node overrides before mutation. Remap old continuation endpoints to the generated outer edge and retain the other edges, methods, unsafe state and Traffic maps.

Capture outer preservation before road preparation. Merge supported road directions, skipped-direction preservation and U-turn suppression into one logical plan. Audit per source before the single outer write. Remove same-edge U-turns on the split pair while preserving unrelated overrides.
