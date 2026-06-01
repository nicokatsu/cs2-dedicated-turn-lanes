# Cleanup and verification

When road mapping skips, identify stale same-edge U-turns on the split pair. Keep useful connections and unchanged source lanes intact. Verify outcomes against generated connectors.

Persistent U-turn suppression is source-key scoped. Copy existing generated non-U-turn entries, preserving original unsafe flags and Traffic maps. A stale source with no remaining targets can receive an empty override.
