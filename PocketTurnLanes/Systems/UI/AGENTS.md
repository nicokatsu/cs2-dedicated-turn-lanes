# Runtime UI bindings

`PocketTurnLaneUISystem` exposes `ToolEnabled` and handles `ToggleTool`. The backend is the source of truth for the active tool.

Synchronize `ToolEnabled` on the tool-state event with polling as a fallback. Keep persisted Options settings outside these runtime bindings.

Queue toggles on the intersection tool and consume them in tool update so definition cleanup runs against the correct output barrier.

Register the tool-entry prefab on game preload in `UIAssetCategoryPrefab:RoadsServices`. A `UIObject` gives it an icon and priority. `IntersectionToolSystem.TrySetPrefab` handles vanilla prefab-tool activation. [Anarchy prefab registration](https://github.com/yenyang/Anarchy/blob/a6311e898d20a775368668b234aaa32f06e3e1eb/Anarchy/ExtendedRoadUpgrades/UpgradesManager.cs) · [tool UI integration](https://github.com/yenyang/Anarchy/blob/a6311e898d20a775368668b234aaa32f06e3e1eb/Anarchy/Systems/AnarchyComponentsTool/AnarchyComponentsToolUISystem.cs).

The editor reads `CustomRoadAssetMatchState`, searches source and target prefabs, and sets or deletes a rule through call bindings. Validate target lists in the backend matcher.
