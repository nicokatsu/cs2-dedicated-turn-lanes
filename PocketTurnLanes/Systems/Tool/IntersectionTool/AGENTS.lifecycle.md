# Intersection tool and hover

## Activation and exit

The tool registers with the vanilla tool system and owns hover, apply and cancellation. Collect connected road edges at the hovered node and resolve whether each edge enters at its start or end before preparing its split.

Disable vanilla validation and node reduction while the tool is active and restore them on exit. Keep the per-frame guard so validation does not mark preview definitions as collisions.

Synchronize raycast and display underground mode with the vanilla tool so the standard toggle and shortcuts select the correct network layer.

Clean queued definitions on tool exit, then restore vanilla systems and clear hover/overlay state. Destruction completes the tracked job and relies on world disposal for remaining definitions. Creating a new tool output command buffer during destruction is unsafe.

A tool-change callback can run during a toolbar UI trigger. Queue a deferred disable and consume it in the cleanup system during `ToolUpdate`. An inactive intersection tool may never get another update of its own.

`IntersectionToolLifecycle` holds the latest command and enabled state. Only deferred disables may be consumed by the cleanup runner. The system owns events, tracked jobs, definition destruction and restoration of vanilla systems.

Check the current raycast before rebuilding apply definitions. Changing intersection, leaving hover, switching underground mode, cancelling, UI blocking or exiting invalidates the pending click and visual batch. During world teardown, switching to the default tool can call listeners in other mods. Diagnose shutdown exceptions separately from a construction failure.

## Hover

For intersection selection count connected road edges and exclude roundabouts. Keep the stricter multi-road test for fallbacks that require more than two roads.

Derive turn demand from center connector allocation. Group each incoming source lane by movement and concrete target edge. Skip simple bends and approaches where every turn already has an exclusive lane. Counts alone cannot establish demand.
