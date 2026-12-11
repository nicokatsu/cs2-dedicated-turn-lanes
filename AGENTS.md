# Dedicated Turn Lanes

`main` is the only long-lived branch. For non-trivial work, track an issue and use a short-lived branch and pull request in the primary checkout. Merge only with explicit approval, then verify the merge and remove the task branch.

## Build and navigate

From the repository root, build with `dotnet build .\PocketTurnLanes.sln -c Release /p:ModChannel=Dev`. Select `ModChannel` independently of the Git branch. Use `Dev` for local development, `Alpha` for testers and `Stable` (the default) for public releases. A normal build deploys the selected channel to the local Mods directory and removes the other local channels. Keep `CleanOtherModChannels=true` for normal use.

From `PocketTurnLanes/UI` run `npm run build`, `npm run build:alpha` or `npm run build:dev` for the corresponding frontend. Let the user launch the game and perform in-game checks.

Start with [backend lifecycle](PocketTurnLanes/AGENTS.md), [architecture](PocketTurnLanes/AGENTS.architecture.md), [tool systems](PocketTurnLanes/Systems/Tool/AGENTS.md), [domain helpers](PocketTurnLanes/Tool/AGENTS.md), [overlay](PocketTurnLanes/Systems/Overlay/AGENTS.md), [UI bindings](PocketTurnLanes/Systems/UI/AGENTS.md) or [frontend](PocketTurnLanes/UI/AGENTS.md).

Use Chinese for ordinary collaboration and the audience's language for public copy. Use `rg` to search and `apply_patch` for manual edits. Preserve unrelated changes.

Keep agent notes in Git beside the feature they describe. Use repo-relative paths, environment variables and clean public source links. Update the nearest note when changing a decision rule or workflow. Keep machine configuration, private checkout locations and identifying diagnostic samples outside the repository.

## Releases

Publishing requires an explicit request for the intended channel and action. Verify the publish profile resolves the intended mod ID, assembly and configuration before upload. Stable uses the unsuffixed profiles and Alpha uses the `Alpha` suffix. Update an existing Alpha with `PublishNewVersionAlpha`. See [toolchain documentation](https://cs2.paradoxwikis.com/Modding_Toolchain) (revision 6258).

For modding references, [Cities2-MCP](https://github.com/mayor-modder/Cities2-MCP/tree/7a5ca2fa2549d6c9a6245158b64f6f26e8219c50) is an optional source (v0.1.9). Check game APIs against the target game version.

When the channel has a previous release, use `git log` and `git diff` from its actual release commit to verify the `ChangeLog` in `PublishConfiguration.*.xml`. For the first Alpha update after 0.2.1, use commit `21448ff`.

After a successful mod publication, commit the exact published configuration, metadata and assets. Create one GitHub Release per channel and version at that commit using the verified changelog as the release notes. Check for an existing release before retrying. Let GitHub create the tag automatically when publishing the release. Keep historical tags intact.
