# Cleanup and verification

When road mapping skips, identify stale same-edge U-turns on the split pair. Keep useful connections and unchanged source lanes intact. Verify outcomes against generated connectors.

Persistent U-turn suppression is source-key scoped. Copy existing generated non-U-turn entries, preserving original unsafe flags and Traffic maps. A stale source with no remaining targets can receive an empty override.

Preflight all prepared road directions before any direct rebuild. Require endpoints, a non-master clone template for each missing connection and available node lane indices. If any check fails, skip before clearing flags, removing old connectors or cloning. Verify stable results over consecutive frames after Traffic generates lanes.

Leave runtime same-edge U-turn connectors in place. Removing them directly during a second apply can cause a native crash. Use a readable Traffic snapshot for cleanup-only suppression. When no snapshot exists, leave the source unchanged and log `noTrafficSnapshotRuntimeFallbackDisabled`. Direct reconstruction remains limited to eligible road connectors.

Load-validate copied snapshot entries before persisting cleanup-only overrides. Retain unrelated source keys. Report skipped, preserved, suppressed and empty-source counts so partial validation can be distinguished from an intentionally empty result.

`TrafficRebuildValidator` borrows the current direction's filtered connector list. Complete preflight before the system reuses that scratch list.
