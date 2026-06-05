# Dedicated Turn Lanes

## Build and navigate

From the repository root, build with `dotnet build .\PocketTurnLanes.sln -c Release /p:ModChannel=Dev`. Use `Dev` on `dev`, `Alpha` for tester builds and `Stable` on `master`. The default channel is Stable. A normal build deploys the selected channel to the local Mods directory and removes the other local channels. Keep `CleanOtherModChannels=true` for normal use.

From `PocketTurnLanes/UI` run `npm run build`, `npm run build:alpha` or `npm run build:dev` for the corresponding frontend. Let the user launch the game and perform in-game checks.

Start with [backend lifecycle](PocketTurnLanes/AGENTS.md), [architecture](PocketTurnLanes/AGENTS.architecture.md), [tool systems](PocketTurnLanes/Systems/Tool/AGENTS.md), [domain helpers](PocketTurnLanes/Tool/AGENTS.md), [overlay](PocketTurnLanes/Systems/Overlay/AGENTS.md), [UI bindings](PocketTurnLanes/Systems/UI/AGENTS.md) or [frontend](PocketTurnLanes/UI/AGENTS.md).

Use Chinese for ordinary collaboration and the audience's language for public copy. Use `rg` to search and `apply_patch` for manual edits. Preserve unrelated changes.

Keep agent notes in Git beside the feature they describe. Use repo-relative paths, environment variables and clean public source links. Update the nearest note when changing a decision rule or workflow. Keep machine configuration, private checkout locations and identifying diagnostic samples outside the repository.
