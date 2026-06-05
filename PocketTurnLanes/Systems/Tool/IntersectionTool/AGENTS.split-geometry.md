# Split geometry

Require an edge, curve and prefab geometry and verify the hovered node is an endpoint. Reserve the minimum edge length at both ends. Clear the intersection using the largest crossing-road half width divided by the absolute sine of the crossing angle, plus the exit buffer. Skip nearly parallel crossings. Prefer node-side edge geometry to prefab width.

Anchor a zero-length construction course on the existing edge at the chosen curve position. Measure from the hovered end, invert the curve for end-node travel, clamp the result to the safe range and recompute the actual pocket distance.

Measure the drivable lane envelope, add 16 m, clamp to 24–40 m and round up to the 8 m pocket grid. Fallbacks are prefab width, runtime edge width and finally 32 m when width is unavailable. Keep the pocket and split grids independent. After applying the safe range, require at least 8 m of usable pocket with the configured tolerances.

Keep grid alignment, minimum distance, curve conversion and target planning in `SplitGeometryMath`. The system reads live node and edge geometry, resolves intersection margins and schedules definitions.

For a late half-pocket, split halfway between near and far intersection margins without grid rounding. Require the minimum pocket and a safe curve position. Recompute against the generated edge after a merge.
