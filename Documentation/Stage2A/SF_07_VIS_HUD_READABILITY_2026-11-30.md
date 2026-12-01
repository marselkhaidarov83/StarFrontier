# SF_07 — VIS HUD layout and readability corrections — 2026-11-30

Base: stage-2a-prereliz @ d5b98b29fbf7d6de19f66e3144241efea79b83f3. User-approved VIS-06–14 correction package (11 findings). Production traceability pending Navigator; no production completion claim.

- Prefabs/Hud/PF_HudTopRoot.prefab: shared top HUD 240 units, separated title/resources, object list and target panel repositioned and widened. Target maximum height 1100.
- Prefabs/Hud/PF_SystemHudBottomRoot.prefab and PF_GalaxyHudBottomRoot.prefab: shared height 220; battle lists and bottom rows repositioned; existing artwork stretches with root, safe-area adapter already uses live HUD rect height.
- Scenes/SystemScene.unity and GalaxyScene.unity: root height overrides synchronized; system right-action button blocks moved clear of HUD.
- Scripts/Presentation/Galaxy/BottomPanel/GalaxySystemInfoPanel2A.cs: sector label created in bottom HUD; config lookup via GalaxyConfig.Sectors and SectorConfig.Systems; current system on cleared selection. GalaxySectorNodeView2A hides title of unlocked sector only. SystemNodePrefab2A title lowered.
- Prefabs/Planet/PF_SystemMapPlanet_Pseudo3D.prefab: planet title lowered.
- Scripts/Presentation/Travel/SystemTravelHudController.cs: status label renders speed only.
- Scripts/Presentation/HUD/SystemObjectsListHud2A.cs: removes uninhabited suffix, measures actual text height; retains color semantics. SystemSelectedTargetInfoHud2A measures rendered rows after binding, uses actual NPC weapon list; explicit missing-data indicator for hostile NPCs without usable weapon records.
- Scripts/Presentation/Station/SystemStationPanel2A.cs: wider station panel, short level label, no-wrap where text fits; long descriptions may wrap. StationPanelStyle2A reserves bottom HUD margin.
- Scripts/Presentation/Market/MarketPanelView2A.cs: separate horizontal scroll for primary kinds, existing category scroll retained.
- Service panel offsets adjusted in MarketPanelView2A, HangarPanelView2A, StationResearchPanelView2A, RefuelPanelView2A, MissionScreenController, PlanetGovernmentMissionPresenter and PlanetController (top 234/240, bottom 212; small artwork seam retained).
- No authoritative Config/State/Save changes, no new artwork. Static changes only; compile, PlayMode, Android, QA and UA pending. No main integration.

## Follow-up correction (user request, 2026-11-30)

- Removed the runtime sector label from GalaxySystemInfoPanel2A; the three existing bottom HUD rows are centered again. Unlocked sector map titles remain hidden; closed sector artwork titles remain unchanged.
- Shared top HUD resource groups moved up 10 units; system bottom HUD row separation reduced from 84 to 68 units with time buttons aligned. Both HUD root heights remain 240/220.
- PlanetTitle anchored Y changed from -11 to -9.5.
- Market primary filter All moved to first visual sibling; enum values, callbacks and indexed highlighting unchanged.
- Static changes only; compile, PlayMode and UA pending.

## Follow-up: long target and quantity controls

- PF_SystemHudBottomRoot.prefab / TargetText: height 62 -> 94, center Y 34 -> 49; wrapping remains enabled, ellipsis only as overflow fallback. Target stays within left column; speed row unchanged and separated by 5 units. Root height unchanged.
- MarketPanelView2A.cs / CreateQuantityPicker and LayoutQuantity: button font 32, quantity font 34, minimum 26; use wider 64-unit-high controls and a second row on narrow columns. Scroll areas reserve the quantity controls and action buttons. Buy/sell callbacks and rules unchanged.
- Static source change; compile, PlayMode and UA pending.

## Follow-up: compact HUD and loading progress

- Shared top HUD height 240 -> 220 in prefab and SystemScene/GalaxyScene overrides. Resource groups preserve their absolute offset from top; target/list panels and right-side controls move up 20 units. Service screen insets adjusted accordingly.
- System bottom HUD: target, date, speed, time controls moved down 16 units as a group. Target retains 94-unit wrapping rectangle, with 5-unit separation from speed. Root height remains 220.
- LoadingScene.unity / ProgressBar (RectTransform 1253510240): bottom anchor Y 160 -> 225; size 846 x 40 -> 760 x 32. Existing slider and loading progress logic unchanged. Applies to shared loading scene, including intersystem travel.
- Static changes only; compile, PlayMode and UA pending.

## Follow-up: loading caption and bottom HUD alignment

- LoadingScene.unity / BottomText: anchor Y 210 and top pivot; preferred height expands downwards, keeping a 15-unit gap below the progress bar regardless of one/two-line caption. Existing progress bar unchanged.
- PF_SystemHudBottomRoot.prefab / DayText: center Y 33, height 94, vertical margins 1; matches TargetText vertical center and bounds. Speed and time-control row unchanged.
- Static source changes only; compile, PlayMode and UA pending.

## Follow-up: current / maximum speed

- SystemTravelHudController.RefreshStatusTextWithSpeed renders `Скорость: X / Y` with integer formatting. X retains the existing actual speed logic. Y reads ShipStatCalculator.GetEngineSpeed(activeShip, config), the same maximum used by SystemTravelService and ShipMovementService2A. No ship/config displays a dash for Y; an installed loadout without an engine retains the existing zero speed semantics. Existing refresh interval and layout unchanged. Compile, PlayMode and UA pending.

## Follow-up: two-line target and accepted HUD offset (2026-12-01)

- SystemTravelHudController: explicit newline separates target type and object name for planet, station, system exit, NPC (player-facing label корабль) and explicit enemy selection. Existing planet/system color rules and name resolution retained. Unnamed map point and no target retain their single-line labels. Both event and state-based target builders updated.
- PF_SystemHudBottomRoot.prefab: TargetText and DayText anchored Y = 24, as manually checked by the owner; existing height and speed row unchanged. No corresponding scene overrides found in SystemScene.
- Static source change; compile, PlayMode and UA pending.

## Follow-up: distinguish allied and hostile NPC targets (2026-12-01)

- SystemTravelHudController.BuildNpcTargetLabel uses the runtime NPC classification: IsHostileToPlayer (enemy or pirate) -> враг; IsAlly -> союзник. Both destination event and state-based paths use the same formatter. The object name stays on the second line. Unresolved/other NPCs retain the generic корабль fallback rather than a false affiliation. Explicit SetEnemyTarget remains unchanged. No HUD geometry or gameplay changes. Compile, PlayMode and UA pending.
