# Architecture

`Mod.cs` coordinates module lifetime. `Systems` owns live ECS queries, mutation, update phases and job scheduling. `Tool` owns reusable geometry, prefab matching, topology and Traffic policy. Pass captured data or narrowly scoped reader inputs to domain helpers. Keep retries, timing and mutable per-world state in the owning system.

The TypeScript frontend calls CS2 bindings. Backend systems own eligibility, tool state and apply results. Options owns persisted configuration and localization. Preserve binding names, localization keys, reflected Traffic members and saved settings when moving implementation.

Prefer an existing game or project helper when it implements the same rule. Keep pure decisions independently checkable, and format diagnostics from already computed facts. Budget allocations on hover and repair paths. Review system registration, retry order and cleanup when moving lifecycle-sensitive code. [Network Tools source](https://github.com/lucarager/CS2-NetworkTools).
