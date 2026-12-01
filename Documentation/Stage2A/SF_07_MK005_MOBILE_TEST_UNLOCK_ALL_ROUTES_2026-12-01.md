# SF_07 addendum — MK-005 Mobile Test Unlock All Routes

Date: 2026-12-01. Branch: `stage-2a-prereliz`. Base HEAD: `1192f9d607156f363686abc5c25a8c5000f46d2f`.

- `Assets/_Project/Scenes/BootstrapScene.unity`: BootstrapRoot (860668902), DebugSettings component on that object. New serialized `mobileTestUnlockAllRoutes: 0` under Mobile Test; default disabled. Existing mobile test values unchanged.
- `Assets/_Project/Scripts/Core/Bootstrap/DebugSettings.cs`: `mobileTestUnlockAllRoutes` and `IsUnlockAllRoutesEnabled` (master `mobileTestMode` AND new flag).
- `Assets/_Project/Scripts/Core/Bootstrap/Bootstrapper.cs`: existing DebugSettings reference passed to ConfigService; no registration changes.
- `Assets/_Project/Scripts/Core/Services/Game/NewGameFactory.cs`: `CreateNewGame` passes the gated property to the existing `routeAllUnlocked` parameter of `GalaxyRuntimeStateFactory.CreateNewGalaxyRuntimeState`.
- `Assets/_Project/Scripts/Data/Runtime/Galaxy/GalaxyRuntimeStateFactory.cs`: existing route initialization `IsUnlocked = routeAllUnlocked || !routeConfig.IsLockedAtStart` is reused; no config assets changed.
- `Assets/_Project/Scripts/Core/Services/Route/RouteService.cs`: existing sector access checks retained; `TravelService2A` uses IRouteService and retains fuel/equipment/discovery checks. GalaxyGraphFactory reads route state. No new links, sector access bypass or runtime save mutation.
- Scope: new game only, consistent with existing Mobile Test starting settings. Existing saves are not rewritten; a test save retains routes unlocked at creation, as ordinary persistent route state. For normal defaults after disabling the flag, start a new game.
- Verification: static code review only. Unity compile, automated tests and owner PlayMode acceptance pending. Verify all four flag combinations with fresh games; only both enabled unlock all valid configured routes. Verify closed sector stays closed. No production status changes.
