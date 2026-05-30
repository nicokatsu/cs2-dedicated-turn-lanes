# Traffic detection and update order

When Traffic types are available, schedule the pre-lane writer in Modification4 after `SyncCustomLaneConnectionsSystem` and before `TrafficLaneSystem`. Fall back to Modification3 when the ordering is unavailable. Post-lane cleanup runs in Modification4B.
