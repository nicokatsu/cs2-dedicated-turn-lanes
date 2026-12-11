# Frontend

## Entry and builds

The TypeScript entry point is `src/index.tsx`. Use CS2 components and the game's binding API. Keep construction eligibility in the backend. Run `npm run build` in this directory for a frontend build.

Match the frontend bundle to the installed backend channel. Webpack emits the selected channel's manifest. Use the selected channel's build or watch script when inspecting a running UI.

Road services lists the tool through the backend prefab. Webpack packages its icon. Keep this entry in the vanilla category so the frontend does not need to intercept the asset grid.

Use `npm run dev` for live Dev-channel UI updates after installing the matching backend. For a one-off check use `npm run build:dev`.

## Road asset editor

Use `useLocalization()` from `cs2/l10n` for labels and road names. Keep raw responses in state. Resolve `displayNameKeys` in order for lists, selections and rule endpoints before sorting by lane count and translated name. Changing language must preserve the selected prefabs and mask without a query or save. Keep older responses without keys readable via `displayName`.

Register the custom road match panel on the `Game` extension point while the tool is active. Use the official draggable `Panel`, `PanelSectionRow`, dropdowns, checkboxes and selected-info theme. Centralize internal module addresses in `src/vanilla-ui.ts`. Reserve the title-bar button for close and keep rule controls in the body. Use layout CSS only for draggable and scroll bounds. [Unified Icon Library](https://github.com/algernon-A/UnifiedIconLibrary) · [published icon library](https://mods.paradoxplaza.com/mods/74417/Windows).

The editor distinguishes tram, public transport and reverse rule contexts. Use official checkbox controls with descriptive tooltips. The matching backend determines which targets are available.

Use the normalized feature mask for display and target searches. When deleting or editing an existing match in the same direction, preserve its stored `sourceFeatureMask`, including zero. A temporary collision with a hidden rule can postpone migration of the visible rule's key. A forced orientation change still writes to the selected direction.

Use native `DoubleTramTrack.svg` and `DoublePublicTransportLane.svg` icons and the [UIL colored Reset icon](https://github.com/algernon-A/UnifiedIconLibrary/blob/master/Icons/Colored/Reset.svg) for reverse. Use the game's checkbox theme and keep labels accessible via tooltips.

Show localized names and icons, ordered by total lanes then name. Inherent tram and public transport bits are checked and disabled. Keep applicable upgrade options and previously saved feature bits visible. For asymmetric sources, expose reverse when both orientations work, lock it on when only reverse works and hide it when only forward works. Restore the rule's mask when editing and initialize a newly selected source with its mandatory bits.

`use-custom-road-asset-match-editor.ts` owns editor state. Opening queries sources once, selecting a source consumes its returned targets, changing the mask searches once and selecting a target saves immediately. From this directory run `npm run typecheck`. From the repo root run `node --test tests/RoadAssetEditor.test.cjs` for masks, sorting, binding argument order and request counts.
