# Traffic detection and update order

When Traffic types are available, schedule the pre-lane writer in Modification4 after `SyncCustomLaneConnectionsSystem` and before `TrafficLaneSystem`. Fall back to Modification3 when the ordering is unavailable. Post-lane cleanup runs in Modification4B.

Match the Traffic mod ID/name, published dependency 80095, exact assembly name or known runtime types such as `Traffic.Systems.TrafficLaneSystem`. The enabled-mod list may be incomplete during load. Record the evidence used by detection.

If detection during load is inconclusive, register guarded repair and retry runtime lookup briefly. Skip pending work with the exact missing type or defaults if it remains unavailable.

`TrafficIntegration` supplies detection and runtime type lookup. `SplitLaneConnectionRepairSystemRegistration` owns ECS update ordering. Keep the detected status available to Options.

Report the reflection operation, missing member, external assembly and version on compatibility failure. Preserve failure context across the guarded fallback path.
