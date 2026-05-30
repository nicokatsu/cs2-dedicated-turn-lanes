# Traffic data contracts

## Traffic buffers

`ModifiedLaneConnections` replaces vanilla generation for a source edge and lane index. Preserve unrelated entries. A generated connection carries methods, `isUnsafe` and lane/carriageway maps. Lane-position maps describe composition lanes rather than world coordinates.
