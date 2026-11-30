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
