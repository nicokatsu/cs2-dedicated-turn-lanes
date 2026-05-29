# Split geometry

Require an edge, curve and prefab geometry and verify the hovered node is an endpoint. Reserve the minimum edge length at both ends. Clear the intersection using the largest crossing-road half width divided by the absolute sine of the crossing angle, plus the exit buffer. Skip nearly parallel crossings. Prefer node-side edge geometry to prefab width.

Anchor a zero-length construction course on the existing edge at the chosen curve position. Measure from the hovered end, invert the curve for end-node travel, clamp the result to the safe range and recompute the actual pocket distance.
