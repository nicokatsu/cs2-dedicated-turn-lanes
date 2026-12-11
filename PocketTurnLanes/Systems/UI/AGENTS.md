# Runtime UI bindings

`PocketTurnLaneUISystem` exposes `ToolEnabled` and handles `ToggleTool`. The backend is the source of truth for the active tool.

Synchronize `ToolEnabled` on the tool-state event with polling as a fallback. Keep persisted Options settings outside these runtime bindings.

Queue toggles on the intersection tool and consume them in tool update so definition cleanup runs against the correct output barrier.

Register the tool-entry prefab on game preload in `UIAssetCategoryPrefab:RoadsServices`. A `UIObject` gives it an icon and priority. `IntersectionToolSystem.TrySetPrefab` handles vanilla prefab-tool activation. [Anarchy prefab registration](https://github.com/yenyang/Anarchy/blob/a6311e898d20a775368668b234aaa32f06e3e1eb/Anarchy/ExtendedRoadUpgrades/UpgradesManager.cs) · [tool UI integration](https://github.com/yenyang/Anarchy/blob/a6311e898d20a775368668b234aaa32f06e3e1eb/Anarchy/Systems/AnarchyComponentsTool/AnarchyComponentsToolUISystem.cs).

Searches and edits are grouped by source and feature mask. Preserve compatibility with saved rules as the editor evolves.

Publish `CustomRoadAssetMatchState` and expose source selection, source/target search, set and delete calls. Target eligibility depends on the source feature mask. Refresh saved rules when enabling the tool. Preserve the set binding's positional order of source, target, then mask.

Leave the binding empty during UI creation, since city-specific prefabs may still be loading. Refresh on tool activation and use the tool's per-world `CustomRoadAssetMatchQueries` to return the search result and refreshed state in one pass. Set and delete address the stored key before refreshing. Only visible rules contribute to `ruleCount`, and only removed rules contribute to `cleanedInvalidRules`. See [saved match availability](../../Tool/AGENTS.prefab-matching.md#saved-rules-and-access).
