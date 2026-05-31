# Dedicated Turn Lanes

Build the backend from the repository root with `dotnet build .\PocketTurnLanes.sln -c Release`. Build the frontend from `PocketTurnLanes/UI` with `npm run build`. The game and its modding toolchain must be installed for the backend build.

Start with [backend notes](PocketTurnLanes/AGENTS.md), [tool systems](PocketTurnLanes/Systems/Tool/AGENTS.md), [overlay](PocketTurnLanes/Systems/Overlay/AGENTS.md), [bindings](PocketTurnLanes/Systems/UI/AGENTS.md), or [frontend](PocketTurnLanes/UI/AGENTS.md). Leave game launch and in-game checks to the user.

Use Chinese for ordinary collaboration and the audience's language for public copy. Use `rg` to search and `apply_patch` for manual edits. Preserve unrelated changes.

Keep agent notes in Git beside the feature they describe. Use repo-relative paths, environment variables and clean public source links. Update the nearest note when changing a decision rule or workflow. Keep machine configuration, private checkout locations and identifying diagnostic samples outside the repository.
