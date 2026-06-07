# Dedicated Turn Lanes

## Build and navigate

From the repository root, build with `dotnet build .\PocketTurnLanes.sln -c Release /p:ModChannel=Dev`. Use `Dev` on `dev`, `Alpha` for tester builds and `Stable` on `master`. The default channel is Stable. A normal build deploys the selected channel to the local Mods directory and removes the other local channels. Keep `CleanOtherModChannels=true` for normal use.

From `PocketTurnLanes/UI` run `npm run build`, `npm run build:alpha` or `npm run build:dev` for the corresponding frontend. Let the user launch the game and perform in-game checks.

Start with [backend lifecycle](PocketTurnLanes/AGENTS.md), [architecture](PocketTurnLanes/AGENTS.architecture.md), [tool systems](PocketTurnLanes/Systems/Tool/AGENTS.md), [domain helpers](PocketTurnLanes/Tool/AGENTS.md), [overlay](PocketTurnLanes/Systems/Overlay/AGENTS.md), [UI bindings](PocketTurnLanes/Systems/UI/AGENTS.md) or [frontend](PocketTurnLanes/UI/AGENTS.md).

Use Chinese for ordinary collaboration and the audience's language for public copy. Use `rg` to search and `apply_patch` for manual edits. Preserve unrelated changes.

Keep agent notes in Git beside the feature they describe. Use repo-relative paths, environment variables and clean public source links. Update the nearest note when changing a decision rule or workflow. Keep machine configuration, private checkout locations and identifying diagnostic samples outside the repository.

## Releases

Publishing requires an explicit request for the intended channel and action. Verify the publish profile resolves the intended mod ID, assembly and configuration before upload. Stable uses the unsuffixed profiles and Alpha uses the `Alpha` suffix. Update an existing Alpha with `PublishNewVersionAlpha`. See [toolchain documentation](https://cs2.paradoxwikis.com/Modding_Toolchain) (revision 6258).

For modding references, [Cities2-MCP](https://github.com/mayor-modder/Cities2-MCP/tree/7a5ca2fa2549d6c9a6245158b64f6f26e8219c50) is an optional source (v0.1.9). Check game APIs against the target game version.

Use the previous same-channel Git tag to review the changes included in `PublishConfiguration.*.xml`'s `ChangeLog`. After publishing, commit the released configuration and assets and push an annotated channel/version tag such as `alpha-v0.1.1`.
