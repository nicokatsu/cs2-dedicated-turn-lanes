# Replacement prefab matching

## Candidate selection

Use runtime edge composition for the source and evaluate both target orientations. The incoming side gains one lane and the opposite side retains its count. Resolve candidate lane data through default lanes, default geometry composition or calculated sections. Scan road prefabs without requiring a `DefaultNetLane` buffer. Count non-master, non-bike-only road lanes and use inversion for direction.

Match source width within tolerance. Exclude bridges and candidates with marked angled/perpendicular parking. An existing source with marked parking can still be upgraded. Read DLC eligibility from content prerequisites and `RequireDlc`. A base-game source cannot gain a DLC target. For DLC sources prefer compatible DLC targets.

Exclude highways using `RoadFlags.UseHighwayRules` on both source and target. Include the reason and prefab scan counts in diagnostics. A zero-sized scan points to the query itself.

Skip locked non-source candidates via `UnlockSystem.IsLocked`. An existing source remains eligible as a self-candidate. Verify resulting lane counts when replacing a generated road with its own prefab.

## Road names

Return the current display name for searches and the ordered `Assets.NAME` keys for the editor. Try prefab name, asset identifier, unique name and asset name, skipping blanks and duplicates. Match and persist roads by prefab name only.

## Transport and upgrades

Preserve directional tram layout using independent tracks, PT+tram lanes and embedded/upgraded tracks. A bus-only lane cannot satisfy a tram requirement. Use placed composition for upgraded roads and test available composition masks. PT layout and lateral offsets affect scoring after orientation. Read effective lane flags and Road Builder transport group options when generated prefab flags omit these semantics.

Skip discarded Road Builder prefabs and consult `Config.IsInPlayset()` for generated candidates. A failed reflection read is unknown visibility. Preserve the fallback and report the failing member. [Playset rules](https://github.com/JadHajjar/RoadBuilder-CSII/blob/b9fbd0f84400b43e0cfc405c1ace0cdf73502521/RoadBuilder/Utilities/NetworkConfigExtensionsUtil.cs#L14-L21) · [generation](https://github.com/JadHajjar/RoadBuilder-CSII/blob/b9fbd0f84400b43e0cfc405c1ace0cdf73502521/RoadBuilder/Utilities/NetworkPrefabGenerationUtil.cs#L574-L604) · [serialization](https://github.com/JadHajjar/RoadBuilder-CSII/blob/b9fbd0f84400b43e0cfc405c1ace0cdf73502521/RoadBuilder/Systems/RoadBuilderSerializeSystem.cs#L52-L63) · [save filtering](https://github.com/JadHajjar/RoadBuilder-CSII/blob/b9fbd0f84400b43e0cfc405c1ace0cdf73502521/RoadBuilder/Utilities/LocalSaveUtil.cs#L44-L48).

Keep upgrade-mask evaluation in `ReplacementRoadUpgradeMatcher`. Try calculated section profiles and raw geometry composition, compare directional counts and offsets, and propagate the matched upgrades through replacement.

## Saved rules and access

Resolve source contexts from runtime or default profiles as appropriate. A synthesized transport capability is not evidence of an applied upgrade.

Use the same matcher for custom target lists, saved rule validation and construction. Saved v2 rules key on source prefab and source feature mask. Read legacy source-only entries as generic fallbacks. Canonicalize mandatory default-profile tram/PT bits, keep the existing specific rule on collision and treat asymmetric reverse as a separate context. Exclude a side with zero incoming lanes.

For [#4](https://github.com/nicokatsu/cs2-dedicated-turn-lanes/issues/4), classify saved matches by typed failure. Missing prefabs or required lane data, locked targets and targets outside the Road Builder playset are temporary. Retry against the current world on each refresh and at runtime. Only confirmed structural incompatibility and explicitly discarded candidates permit removal. Keep the existing self-candidate and unknown-visibility behavior.

`CustomRoadAssetMatchRuleStore.Refresh` returns visible rules while retaining unavailable pairs in settings. Defer key migration and deduplication for any canonical key with an unavailable member. Serialize the entire store on changes. The offline suite runs `tests/CustomRoadAssetMatches.ps1` with simulated prefab availability and in-memory settings.

Game 1.7 distinguishes physical road lanes from personal-car access. Read `CarLaneData.m_RestrictedCarTypes` as well as `RoadTypes.Car`. Require a usable extra personal-car lane on the intersection side and preserve explicit restriction counts by direction. Only saved-rule cleanup may retry structural compatibility without access requirements. New choices, hover and apply use the real requirement. [Road Builder 0.8.1 restricted lane generation](https://github.com/JadHajjar/RoadBuilder-CSII/commit/ceae1d9b1163825f1511a790c2b0b9c97588a948) · [playset lookup](https://github.com/JadHajjar/RoadBuilder-CSII/blob/ceae1d9b1163825f1511a790c2b0b9c97588a948/RoadBuilder/Utilities/NetworkConfigExtensionsUtil.cs).
