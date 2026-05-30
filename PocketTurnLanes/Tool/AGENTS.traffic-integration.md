# Traffic detection and update order

When Traffic types are available, schedule the pre-lane writer in Modification4 after `SyncCustomLaneConnectionsSystem` and before `TrafficLaneSystem`. Fall back to Modification3 when the ordering is unavailable. Post-lane cleanup runs in Modification4B.

Match the Traffic mod ID/name, published dependency 80095, exact assembly name or known runtime types such as `Traffic.Systems.TrafficLaneSystem`. The enabled-mod list may be incomplete during load. Record the evidence used by detection.
