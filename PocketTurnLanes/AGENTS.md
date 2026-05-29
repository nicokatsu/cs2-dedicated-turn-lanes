# Backend lifecycle

## Initialization

`Mod.OnLoad` creates the vanilla net tool and the custom tool, overlay and binding systems. The intersection tool runs in `ToolUpdate` and the binding system in `UIUpdate`.
