# Backend lifecycle

## Initialization

`Mod.OnLoad` sequences settings and logging, executable asset diagnostics, Traffic detection and static repair state, system creation, then update registration. Keep initialization ahead of consumers. The intersection tool runs in `ToolUpdate` and its UI bindings in `UIUpdate`.

Use **Dedicated Turn Lanes** and **dedicated turn lane segments** in English. Translate the in-game name in other languages. Keep `PocketTurnLanes` in internal project paths and namespaces. `Mod.BindingGroup` supplies the backend UI group.

Reusable topology, lane-count and Traffic detection helpers live under [Tool](Tool/AGENTS.md). The system owns live ECS reads, queued definitions and the order of operations.

Read [architecture](AGENTS.architecture.md) for cross-module changes. Traffic integration supplies detection and lookup. The repair system owns its registration relative to Traffic.

The channel ID is `DedicatedTurnLanes`, `DedicatedTurnLanesAlpha` or `DedicatedTurnLanesDev`. Assembly, frontend manifest, binding group, persisted settings and mod log use the selected channel. Its log is `Logs/<ModId>.log`.

Register Options and load settings before Traffic detection. `EnableDiagnosticLogging` defaults to false. Use the essential, diagnostic and exception logging wrappers for feature state, candidate/skip detail and caught exceptions respectively. Include the affected node or edge and the reason for a failed branch. Localize Options via embedded JSON in `L10N/lang`. [Options UI](https://cs2.paradoxwikis.com/Options_UI).

## Localization

Maintain one UTF-8 JSON dictionary per built-in game locale in `L10N/lang`. Match the case of the locale IDs in the game's `Locale.cok`. Use `en-US` as the complete fallback. `OptionsLocalizationLoader` expands `{ModId}` in keys and `{ModName}` in text from the translated `ModName` and the Alpha or Dev suffix. Keep assembly, binding and settings IDs stable. Return `LocalizedString` for the read-only Traffic status so the game translates it on locale changes.

The offline suite runs `tests/Localization.ps1` against the built assembly. Check the `[L10N]` startup summary and switch languages with the editor open during manual testing. [Localize your mod](https://cs2.paradoxwikis.com/Localize_your_mod) (revision 4770) · [Options UI](https://cs2.paradoxwikis.com/Options_UI) (revision 6799).

## Diagnostics

Use the Colossal mod logger at `Info` with `SetShowsErrorsInUI(false)`. Inspect the mod-specific file in `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Logs` first. For crashes, startup failures or Unity exceptions also inspect `Player.log`.

`Diagnostics/ModLogger.cs` routes messages through the game logger, normalizes diagnostic line breaks and caps diagnostic messages at 20,000 characters. Keep per-entity success messages bounded. Preserve version, configuration, registration and exception details. For manual verification, use a cross intersection and trace demand, preview, apply and Traffic repair in the same channel log.

## Build and compatibility

Before an Alpha update, inspect `ModChannel`, `ModId` and `PublishConfigurationPath` with `dotnet msbuild PocketTurnLanes/PocketTurnLanes.csproj -p:PublishProfile=PublishNewVersionAlpha -getProperty:ModChannel,ModId,PublishConfigurationPath`. Run the same profile with `-t:ValidatePublishChannelConfiguration` to check the tooling without publishing.

Stable and Alpha target game 1.7.*. The backend reads `CarLaneData.m_RestrictedCarTypes` and declares the Traffic and Unified Icon Library dependencies. Run `pwsh -NoProfile -File .\tests\CarLaneAccess.ps1` from the solution root after a Dev build. [Game 1.7 release notes](https://store.steampowered.com/news/app/949230/view/704412002724873322).

Run `pwsh -NoProfile -File .\tests\ModRegression.ps1` after a Dev build for the full offline suite, including car access, tool lifecycle, curve length and Traffic rebuild checks. Use `-AssemblyPath` for an isolated DLL. Use `node --test tests/RoadAssetEditor.test.cjs` for the editor contract.
