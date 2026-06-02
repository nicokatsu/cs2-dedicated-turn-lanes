# Split geometry

Require an edge, curve and prefab geometry and verify the hovered node is an endpoint. Reserve the minimum edge length at both ends. Clear the intersection using the largest crossing-road half width divided by the absolute sine of the crossing angle, plus the exit buffer. Skip nearly parallel crossings. Prefer node-side edge geometry to prefab width.

Anchor a zero-length construction course on the existing edge at the chosen curve position. Measure from the hovered end, invert the curve for end-node travel, clamp the result to the safe range and recompute the actual pocket distance.

Resolve pocket length from the drivable lane envelope. Exclude bike-only lanes, parking and pedestrian lanes. Use prefab width, then runtime edge width if the lane profile is unavailable. Record which width supplied the pocket length separately from the crossing width.

Keep grid alignment, minimum distance, curve conversion and target planning in `SplitGeometryMath`. The system reads live node and edge geometry, resolves intersection margins and schedules definitions.
