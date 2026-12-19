# Cleanup and verification

When road mapping skips, identify stale same-edge U-turns on the split pair. Keep useful connections and unchanged source lanes intact. Verify outcomes against generated connectors.

Persistent U-turn suppression is source-key scoped. Copy existing generated non-U-turn entries, preserving original unsafe flags and Traffic maps. A stale source with no remaining targets can receive an empty override.

Preflight all prepared road directions before any direct rebuild. Require endpoints, a non-master clone template for each missing connection and available node lane indices. If any check fails, skip before clearing flags, removing old connectors or cloning. Verify stable results over consecutive frames after Traffic generates lanes.

Leave runtime same-edge U-turn connectors in place. Removing them directly during a second apply can cause a native crash. Use a readable Traffic snapshot for cleanup-only suppression. When no snapshot exists, leave the source unchanged and log `noTrafficSnapshotRuntimeFallbackDisabled`. Direct reconstruction remains limited to eligible road connectors.

Load-validate copied snapshot entries before persisting cleanup-only overrides. Retain unrelated source keys. Report skipped, preserved, suppressed and empty-source counts so partial validation can be distinguished from an intentionally empty result.

`TrafficRebuildValidator` borrows the current direction's filtered connector list. Complete preflight before the system reuses that scratch list.

## Reverse connections after construction

Check reverse automotive U-turns independently of the forward Traffic write. `ReverseUpdates` watches only verified standard splits in the current session. Inspect non-preview node and edge changes, then allow a quiet pass before acting. Clear ownership on preload. Do not infer permission to edit a saved or manually changed connection from road geometry. Never directly delete a runtime U-turn.

Use `[ReverseSplit]` in the Dev log with diagnostics enabled. Compare the verified source and target with the records before generation, after generation and after changes settle. Check for an unchanged single automatic target before a local correction. Preserve ambiguous or edited records and limit regeneration to one retry. For manual testing, place buildings beside the original segment and check through traffic, both directions' connections and the absence of new U-turns. Include a manual Traffic edit as a control.

See Traffic 0.2.14 [synchronization](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/LaneConnections/SyncCustomLaneConnectionsSystem.SyncConnectionsJob.cs#L160-L257), [writeback](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/LaneConnections/ApplyLaneConnectionsSystem.HandleTempEntitiesJob.cs#L128-L178) and [short connections](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/Traffic_LaneSystem.cs#L7853-L7870). [Common ECS components](https://cs2.paradoxwikis.com/Common_ECS_Components) revision 3731 covers marker cleanup.
