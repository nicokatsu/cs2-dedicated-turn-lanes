# Backend lifecycle

## Initialization

`Mod.OnLoad` creates the vanilla net tool and the custom tool, overlay and binding systems. The intersection tool runs in `ToolUpdate` and the binding system in `UIUpdate`.

Use **Dedicated Turn Lanes** in player-facing text and **dedicated turn lane segments** for the generated road sections. Keep `PocketTurnLanes` in internal project paths and namespaces. `Mod.BindingGroup` supplies the backend UI group.
