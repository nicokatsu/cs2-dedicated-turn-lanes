# Backend lifecycle

## Initialization

`Mod.OnLoad` creates the vanilla net tool and the custom tool, overlay and binding systems. The intersection tool runs in `ToolUpdate` and the binding system in `UIUpdate`.

Use **Dedicated Turn Lanes** in player-facing text and **dedicated turn lane segments** for the generated road sections. Keep `PocketTurnLanes` in internal project paths and namespaces. `Mod.BindingGroup` supplies the backend UI group.

Reusable topology, lane-count and Traffic detection helpers live under [Tool](Tool/AGENTS.md). The system owns live ECS reads, queued definitions and the order of operations.
