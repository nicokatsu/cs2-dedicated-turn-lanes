# Backend lifecycle

## Initialization

`Mod.OnLoad` sequences settings and logging, executable asset diagnostics, Traffic detection and static repair state, system creation, then update registration. Keep initialization ahead of consumers. The intersection tool runs in `ToolUpdate` and its UI bindings in `UIUpdate`.

Use **Dedicated Turn Lanes** in player-facing text and **dedicated turn lane segments** for the generated road sections. Keep `PocketTurnLanes` in internal project paths and namespaces. `Mod.BindingGroup` supplies the backend UI group.

Reusable topology, lane-count and Traffic detection helpers live under [Tool](Tool/AGENTS.md). The system owns live ECS reads, queued definitions and the order of operations.

Read [architecture](AGENTS.architecture.md) for cross-module changes. Traffic integration supplies detection and lookup. The repair system owns its registration relative to Traffic.

The channel ID is `DedicatedTurnLanes`, `DedicatedTurnLanesAlpha` or `DedicatedTurnLanesDev`. Assembly, frontend manifest, binding group, persisted settings and mod log use the selected channel. Its log is `Logs/<ModId>.log`.

Register Options and load settings before Traffic detection. `EnableDiagnosticLogging` defaults to false. Use the essential, diagnostic and exception logging wrappers for feature state, candidate/skip detail and caught exceptions respectively. Include the affected node or edge and the reason for a failed branch. Localize Options via embedded JSON in `L10N/lang`. [Options UI](https://cs2.paradoxwikis.com/Options_UI).

## Diagnostics

Use the Colossal mod logger at `Info` with `SetShowsErrorsInUI(false)`. Inspect the mod-specific file in `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Logs` first. For crashes, startup failures or Unity exceptions also inspect `Player.log`.

Keep successful per-entity work bounded and sampled. Preserve version/configuration, registration, exceptional paths and stack traces even when detailed diagnostics are disabled. Manually test a cross intersection with diagnostics enabled to follow demand, preview, apply and Traffic repair through the same channel log.

## Build and compatibility

Before an Alpha update, inspect `ModChannel`, `ModId` and `PublishConfigurationPath` with `dotnet msbuild PocketTurnLanes/PocketTurnLanes.csproj -p:PublishProfile=PublishNewVersionAlpha -getProperty:ModChannel,ModId,PublishConfigurationPath`. Run the same profile with `-t:ValidatePublishChannelConfiguration` to check the tooling without publishing.

The Alpha v0.2.1 release targets the 1.6 game series. Check the channel's publish configuration when testing a released package. [Game 1.6 release notes](https://store.steampowered.com/news/app/949230/view/699893179027031259) · [1.6 patch history](https://cs2.paradoxwikis.com/Patch_1.6.X).
