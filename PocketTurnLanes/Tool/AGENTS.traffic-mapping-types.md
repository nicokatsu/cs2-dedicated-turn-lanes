# Traffic mapping values

`LaneMapping` connects a source and target lane with optional Traffic maps and preservation flags. Source and target keys identify edge and lane index. Use connection keys to compare planned and generated connector pairs.

`TrafficMappingPlan` collects the logical write and `TrafficPlanAuditStats` records its per-source decisions. Mutate ECS buffers only after the owning system finishes validation.

`TrafficMappingPlanAudit` owns method normalization and logical U-turn policy. Distinguish final outer suppression from center preservation. Stable audit counters should be derived from the final plan.

`TrafficReversePolicy` checks default eligibility, target identity, lane order and update decisions for standard splits. Test with `tests/ModRegression.ps1`, which loads `tests/ReverseSplit.ps1`. Keep event queries and Traffic buffer mutation in the split repair system.
