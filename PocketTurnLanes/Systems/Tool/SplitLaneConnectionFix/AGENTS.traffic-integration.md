# Traffic data contracts

## Traffic buffers

`ModifiedLaneConnections` replaces vanilla generation for a source edge and lane index. Preserve unrelated entries. A generated connection carries methods, `isUnsafe` and lane/carriageway maps. Lane-position maps describe composition lanes rather than world coordinates.

Match endpoints with `EdgeLane.m_EdgeDelta`, lane prefab flags, non-master runtime lanes, `SubLane.m_PathMethods` and Traffic's lateral composition test. Runtime parking-side flags can occur on valid motor lanes. [Traffic lane generation](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Traffic_LaneSystem.cs) · [lane-connector writes](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Tools/LaneConnectorToolSystem.ApplyLaneConnectionsActionJob.cs) · [connection methods](https://github.com/krzychu124/Traffic/blob/43f5ee1102865d0eabed2a2a71762ae98341190f/Code/Systems/Helpers/ConnectionUtils.cs).

Use `TrafficApi` for reflected component/buffer access, including generic method parameters. Keep runtime caching, world ownership and error handling in the system.
