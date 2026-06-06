# Runtime UI bindings

`PocketTurnLaneUISystem` exposes `ToolEnabled` and handles `ToggleTool`. The backend is the source of truth for the active tool.

Synchronize `ToolEnabled` on the tool-state event with polling as a fallback. Keep persisted Options settings outside these runtime bindings.

Queue toggles on the intersection tool and consume them in tool update so definition cleanup runs against the correct output barrier.
