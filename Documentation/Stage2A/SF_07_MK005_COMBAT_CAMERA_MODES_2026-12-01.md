# SF_07 — MK-005 combat camera modes — 2026-12-01

Base: stage-2a-prereliz @ efd9643ff63eed838dc3f837968da130a08455cd. Presentation only; no production status change.
- SystemScene.unity / Canvas/SafeAreaRoot_BottomHud/SystemMapRightBottomHUD/ActionButtonsBlock (426864318), existing SystemCameraActionButtonsThreatPanelOffset2A (426864321). The component builds two runtime buttons before ReturnToShipButton, using the existing background and layout. Controls are 1:1 and 1:N; no scene or prefab serialization changes.
- Assets/_Project/Scripts/Presentation/StarSystem/Camera/SystemCameraController2A.cs: appended CombatDuel and CombatGroup; ToggleCombatCamera, CanUseCombatCamera, UpdateCombatFraming, StopCombatFraming, ResolveDuelPlayerAbove. Duel selects the current hostile target (otherwise current duel target or nearest attacker). Group includes hostile, living, fighting NPCs in current system with HasTarget/Attacking and empty NPC-target ID, excluding station attack behavior (SystemNpcCombatService.TryAttack/FindTarget currently store null for player and station targets).
- Assets/_Project/Scripts/Presentation/StarSystem/Camera/MapCameraController.cs: TargetZoom exposes ordinary zoom; suppress ordinary automatic ApplyZoom during combat framing; manual zoom exits combat mode. Ordinary zoom and rotation restored on exit; automatic zoom is not persisted.
- Assets/_Project/Scripts/Presentation/Npc/SystemNpcViewBinder.cs: ApplyCombatCameraPresentation passes view visibility/roll, including newly bound NPCs.
- Assets/_Project/Scripts/Presentation/Npc/SystemNpcView.cs: renderer.forceRenderingOff masks nonparticipants; existing root trigger collider disabled for hidden NPC click surfaces and restored. NPC GameObjects and gameplay state remain active. Status/weapon assignment labels counter-rotate in duel mode. Projectiles, damage, movement, AI, rewards and state/saves unchanged.
- Assets/_Project/Tests/EditMode/Sprint4Verification/S04_02_SystemSceneNpcViewTests.cs: Mk005CombatCameraRulesTests adds four rule tests.
- Defaults: same button toggles back; ReturnToShip, drag, manual zoom, object focus or scene/docking transitions leave special mode; no eligible target returns to normal; temporary framing may exceed ordinary map clamp. Other objects and combat FX are not suppressed.
- Static change only. Compile, automatic test execution, Unity PlayMode, Android, performance, owner UA and main integration pending. The existing map background at wide/rotated framing, HUD fit and damage-popup readability require manual validation.

## Follow-up — illustrated combat camera buttons (2026-12-01)

- Owner requested only two new illustrations. Existing ReturnToShipButton artwork and behavior remain untouched.
- Assets/Resources/UI/ui_camera_combat_duel_01.jpg and ui_camera_combat_group_01.jpg: generated MK-005 art, resized to 128x128, JPEG, Sprite (2D and UI), single sprite, no mipmaps, no texture compression on import; GUIDs 59c55c44115e42dfb1dc0a962800a1c9 and 9df5bb0a01e445b6a19ebdbe83419238.
- SystemCameraActionButtonsThreatPanelOffset2A.CreateCombatButton loads these two sprites through Resources.Load<Sprite>; original layout, click handler and interactability unchanged. Text only serves as a missing-resource fallback. Active mode is marked by cyan outline without tinting the artwork. No new scene wiring or Inspector changes needed.
- Asset bytes verified by Git blob SHA; visual acceptance, compile, Unity PlayMode and Android pending. No production-status or main changes.
