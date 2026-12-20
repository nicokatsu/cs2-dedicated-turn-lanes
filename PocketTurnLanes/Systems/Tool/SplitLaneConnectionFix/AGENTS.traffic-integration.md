# Traffic data contracts

## Traffic buffers

`ModifiedLaneConnections` replaces vanilla generation for a source edge and lane index. Preserve unrelated entries. A generated connection carries methods, `isUnsafe` and lane/carriageway maps. Lane-position maps describe composition lanes rather than world coordinates.

Match endpoints with `EdgeLane.m_EdgeDelta`, lane prefab flags, non-master runtime lanes, `SubLane.m_PathMethods` and Traffic's lateral composition test. Runtime parking-side flags can occur on valid motor lanes. [Traffic lane generation](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Traffic_LaneSystem.cs) · [lane-connector writes](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Tools/LaneConnectorToolSystem.ApplyLaneConnectionsActionJob.cs) · [connection methods](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Helpers/ConnectionUtils.cs).

Use `TrafficApi` for reflected component/buffer access, including generic method parameters. Keep runtime caching, world ownership and error handling in the system.

For the outer split, stage the source entries, create the connection owners, then reacquire the node buffer for the entire write. Retire replaced owners afterward. [Unity Entities buffer lifetime](https://docs.unity.cn/Packages/com.unity.entities%401.0/manual/components-buffer-introducing.html) covers structural changes.

With Dev diagnostics enabled, compare `[SplitTraffic]` at write, verification, verification of a neighboring split (`adjacent`) and a fresh hover over the original intersection. A two-edge split cannot trigger intersection hover. Reopening the tool samples up to 16 roads with car lane icons once (`laneIcon`). Both directions appear in `saved` and `actual`. Compare targets against the live edges and endpoints. [Traffic 0.2.14.1 synchronization](https://github.com/krzychu124/Traffic/blob/e44936afb861608e2309ef93afe6cfb171b3dfff/Code/Systems/LaneConnections/SyncCustomLaneConnectionsSystem.SyncConnectionsJob.cs#L162-L256) remaps targets during road edits.

## Migration and validation

Traffic 0.2.12.1 can leave first-load migration pending while its query is empty. On an eligible empty center node, create an empty `ModifiedLaneConnections` buffer with `ModifiedConnections` and wait for migration to consume it before persistent writes. A fixed frame delay cannot prove migration ran. [System registration](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Mod.cs) · [migration](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Serialization/TrafficDataMigrationSystem.cs).

Reconstruct Traffic's owner-node edge/composition map, check source and target lane indices and methods, then refresh composition lane/carriageway maps before writing. Log invalid-entry reasons and counts. [Load validation](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Serialization/TrafficDataMigrationSystem.ValidateLoadedDataJob.cs) · [synchronization](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/LaneConnections/SyncCustomLaneConnectionsSystem.cs).

Use `TrafficLoadValidationStats` for bounded samples and `passed`, `partial` or `failed` results. Live owner-node traversal and mutation-facing sanitization belong to the repair system.

The 1.7 compatibility reference is Traffic 0.2.14. Recheck reflected fields, load validation and update order against the pinned implementation when changing dependencies. [Upstream comparison](https://github.com/krzychu124/Traffic/compare/43f5ee1102865d0eabed2a2a71762ae98341190f...d5a5800500086d731e9ca568290384a30b284ebf) · [lane generation](https://github.com/krzychu124/Traffic/blob/d5a5800500086d731e9ca568290384a30b284ebf/Code/Systems/Traffic_LaneSystem.cs).
