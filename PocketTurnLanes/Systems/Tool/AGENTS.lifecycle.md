# Intersection tool and hover

## Activation and exit

The tool registers with the vanilla tool system and owns hover, apply and cancellation. Collect connected road edges at the hovered node and resolve whether each edge enters at its start or end before preparing its split.

Disable vanilla validation and node reduction while the tool is active and restore them on exit. Keep the per-frame guard so validation does not mark preview definitions as collisions.
