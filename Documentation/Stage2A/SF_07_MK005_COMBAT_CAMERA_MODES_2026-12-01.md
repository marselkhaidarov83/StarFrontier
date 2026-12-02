# SUPERSEDED — previous two-mode camera implementation

2026-12-02: Owner explicitly requested rollback to pre-combat-mode implementation `efd9643ff63eed838dc3f837968da130a08455cd` and a single combat mode control. All code, test and asset changes specific to the three previous combat-mode commits were reverted; independent economy commit `b143c4f2b2b9eb61b4ac9ca5db4a3dc00f3a5c7e` preserved. Only one new scene button is added; no combat mode behavior is implemented yet.

## Current implementation

- `Assets/_Project/Scenes/SystemScene.unity` / Canvas/SafeAreaRoot_BottomHud/SystemMapRightBottomHUD/ActionButtonsBlock/CombatModeButton. Scene object fileID 2126020100, RectTransform 2126020101, Button 2126020103, Image 2126020104. Cloned existing ReturnToShipButton layout (90x90), inserted immediately above it; existing center button and editor zoom remain unchanged. No click handler intentionally: UI-only step.
- `Assets/Art/Icons/ui_button_combat_mode_icon_01.png`: generated circular PNG, 128x128 with transparent outside, sprite import GUID 5a981def9ed3400faf4d17e2f35a1a78.
- No production completion or user acceptance claim. Compile, Unity PlayMode and Android pending; main untouched.

## Icon revision (2026-12-02)

- Replaced the combat-mode sprite with the generated crossed-cannons icon, based on the actual scene-bound `ui_button_return_to_ship_icon_01.png` and `ui_button_center_to_target_icon_01.png`. Optimized to 128x128 indexed PNG with transparency. Original combat button GUID, layout and scene binding remain unchanged; no click functionality added. Existing two centering icons untouched. Visual acceptance pending.

## Historical notes (not current implementation)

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

## Follow-up — owner corrections to duel camera and HUD (2026-12-01)

- Replace the two JPG icons with circular cyan HUD-style generated PNG sprites at the same Resources keys; 96x96 with alpha outside the circle, original sprite GUIDs retained. ReturnToShipButton remains untouched.
- SystemCameraController2A: duel fits projected ship bounds to the live top/bottom HUD viewport edges (PF_HudTopRoot, PF_SystemHudBottomRoot), with a 1.5% screen-height gutter. Duel bypasses normal map minimum zoom; group framing unchanged. Collapse/restore weapon and threat panels and suppress enemy info while in duel. Info panel can be reopened after exit by selecting a target. Camera roll counter-rotates planet image/title, station and exit visuals; original rotations restored on mode exit, including switching to group. World positions and planet orbits are untouched.
- PlayerAttackService.AssignAllWeaponsForDuel: updates every equipped slot to the selected hostile NPC in one idempotent assignment, does not call movement or change fire/damage rules. No interface changes; controller uses the existing concrete service. Assignments remain after leaving duel; normal manual distribution resumes.
- SystemPlayerWeaponListHud2A: selected target name without prefix ЦЕЛЬ. SystemPlayerWeaponListHud2A / SystemPlayerThreatListHud2A: SetDuelCollapsed saves/restores previous collapse state and blocks opening while in duel. SystemSelectedTargetInfoHud2A: hides panel without clearing target, ignores open requests while in duel.
- PlanetNodeView2.CombatCameraVisual exposes planet image parent (title child). SystemExitNodeView2A keeps fuel and war badges aligned to exit rotation rather than forced world identity.
- No scene/prefab wiring, Config or Save changes. Static implementation only; Unity compile, PlayMode, Android, automated QA, user acceptance and main integration pending. Validate ship HUD margins at close separation and during roll, screen profiles, object labels and badges, and retreat with all weapons assigned.

## Single combat mode — implementation (2026-12-02)

Owner-approved: one toggle, show only when live hostile NPC exists in system, enable only with installed weapon assigned to live hostile in current system, automatic exit when assignments empty. Existing return/center controls exit. No rotation, no hiding objects, no retargeting. The camera computes bounds of player and assigned targets, prefers nearest targets under 10% visible player width limit, excludes at 150% and re-includes at 130% of max assigned installed weapon range (legacy fallback RangeMax). Fixed viewport captured after HUD collapse; opening panels does not recalculate it. SmoothDamp move .35s, out .3s, in .8s, 5% dead zone, 1s delay; 3% frame padding. SystemCameraConfig stores these inspector settings. Manual zoom/drag blocked. Restores pre-combat camera mode and zoom. Weapon/threat/info panel collapses on entry and restores prior state on exit, independent header toggles. Existing scene CombatModeButton bound in SystemCameraActionButtonsThreatPanelOffset2A; active color green-cyan. PlayerAttackService.OnNpcDestroyed requests normal tick-boundary game pause before removing assignments for hostile NPC in current system, including allied kills. No combat simulation/route changes. No tests or Unity execution, no main integration or user acceptance. Pending exact SHA PlayMode verification, especially camera HUD clipping, min player width, event order and pause indication.

### Death versus despawn / stable width cap

- SystemNpcRuntimeService.ApplyDamage now publishes SystemNpcDeathConfirmedEvent2A immediately after lethal damage, before loot, damaged-event, encounter and destruction notifications. PlayerAttackService subscribes for pause; existing SystemNpcDestroyedEvent remains exclusively the normal cleanup path in that service. DespawnNpc does not emit the death-confirmed event, and its original notifications are unchanged. This also handles the last kill before encounter callbacks clear assignments. Pause follows the existing tick-boundary semantics, not an immediate Time.timeScale change.
- The 10% cap uses the smaller of the two scaled sprite dimensions (conservative, stable under rotation) to avoid cap oscillation when the ship turns. Final displayed width must be visually checked in Unity; transparent sprite margins can affect apparent hull width.


### Owner corrections — combat HUD, active sprite, range and pan (2026-12-02)

- Weapon-list header shows selected enemy name without ЦЕЛЬ; grouped weapon rows and threat-list rows show names without the Враг prefix. Missing names use Неизвестная цель.
- Active combat button uses a separate amber crossed-cannons PNG, Assets/Art/Icons/ui_button_combat_mode_active_icon_01.png (96x96 with alpha; GUID 73c5d340cfb348e6b15d18396863a7c2), serialized on ActionButtonsBlock in SystemScene; idle button retains its cyan sprite. No active tint.
- Combat target collection reads installed RolledStats.Range independently of hit reach, falls back to WeaponConfig.RangeMin/RangeMax when nonpositive or invalid, and does not disqualify unknown-range targets solely for a zero value. Existing 150/130% distance hysteresis retained for positive ranges. If no assigned enemy fits the 10% player-width cap, the camera uses the widest allowed combat frame rather than zooming into the player alone; biases toward the nearest eligible enemy while preserving player visibility. Actual save-specific range is not yet verified.
- SystemCameraDragInput2A BeginManualPan/EndManualPan: manual drag allowed in combat without exiting mode; automatic position tracking suspended during drag and for CombatPanResumeDelay (1s) afterwards, then resumes smoothly. Combat zoom remains automatic; ordinary wheel/pinch/editor zoom blocked. No rotation or weapon logic changes. Verification in Unity pending; no compile/tests/main changes.
