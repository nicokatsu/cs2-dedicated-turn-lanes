# Replacement prefab matching

## Candidate selection

Use runtime edge composition for the source and evaluate both target orientations. The incoming side gains one lane and the opposite side retains its count. Resolve candidate lane data through default lanes, default geometry composition or calculated sections. Scan road prefabs without requiring a `DefaultNetLane` buffer. Count non-master, non-bike-only road lanes and use inversion for direction.
