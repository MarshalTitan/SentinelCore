# Sentinel navigation

Install MappingTheRealm 2.0 or later from [Puni.sh](https://love.puni.sh/ment.json).
Core checks the loaded version, API 1, channel availability, player readiness and the current mesh territory separately. Review the [upstream contracts](https://github.com/PunishXIV/MappingTheRealm/tree/2.0.0.0/IPC) before accepting a new API. The old bridge is unnecessary for native calls. Keep external dependencies such as AutoDuty's separate vnavmesh installation where needed.

## Dependency cards

Use `MtrDependency.Draw` for a standard card, or `MtrDependency.Inspect` for a custom layout. Only `ShowRepository` permits the repository action. Call `CopyRepository` to recheck on click. Installation comes from Dalamud's full installed list. Neither a disabled plugin, missing IPC nor an unavailable inventory counts as absence. `OpenSettings` resolves the current provider when clicked and uses the configuration window, main window or filtered Dalamud installer as available. Keep source links in documentation.

## Consumer contract

Use one SentinelCore.Navigation.MtrNavigation per plugin from the UI package. Supply the internal ID, territory and player position on the framework thread. Call Tick before dispatching work and Dispose during unload. The platform-independent NavigationCoordinator still handles mount, takeoff, path and landing phases through INavigationAdapter. Each specialist retains arrival, cost, combat, objective, target and safety decisions.

- Use previewOnly for planners. Calculate, Reachable, Simulate, Floor, Landable and NearestReachable cannot initiate travel. Cancellation tokens and the territory epoch invalidate outstanding calculations. A floor projection is a candidate. Check a path, elevation and the actual arrival before interaction.
- Reserve compound travel before handing off to an external plugin. Release after acknowledgement or cleanup. Separate process-local movement and activity leases work across assembly contexts. A higher priority can win the next turn but cannot evict the active owner. Pending requests expire in three seconds.
- MoveClose follows a native local route until measured 3D proximity. Follow sends reviewed waypoints, keeps an estimated remaining list and leaves any replan to the specialist. CalculateAvoid checks full XZ segments including the origin and can split a crossing into two legs. No shared avoidance polygons are modified.
- Travel, Npc, Interactable and FollowObject accept Hub travel preferences. A configured maximum cost disables paid options conservatively because API 1 has no per-route price ceiling. Preserve stricter spending checks and obtain a verified quote before enabling paid specialist travel. Local MoveClose and Follow use explicit modes and retain the caller's mount and dismount policy.
- Register OnControl to stop or resume specialist work. Hub commands go to the originating plugin. StopAsync is scoped by MappingTheRealm to the calling plugin. Separate external commands without a verified owner must never be stopped globally. Renew a route after an explicit start, login or zone change only after checking the current objective again.
- Core polls the mesh on a bounded cadence. Failures and stalls have delayed, capped retries for local point routes. Loading and mesh generation are distinct. Rewind consumes optional bounded technical events. Hub and Rewind are optional.

## Ground obstacles in 0.13.0.4 and 0.13.0.5

Use the optional `validateDetour` callback on `FollowRecoverable` to check the current position and complete joined ground path. Return false to reject that candidate. Check `ObstacleBlocked` before retrying exhausted routes.

Use `FollowRecoverable` or `MoveCloseRecoverable` only when a different intermediate path to the same destination is allowed. The default replayable ground `MoveClose` also supports recovery. Plain `Follow` and non-replayable `MoveClose` remain strict. Keep duty mechanics, protected waypoints, combat, deliberate landings and external travel under their existing owners. A supplied exclusion circle applies to every segment of the alternate route.

On an early failure, a stall or a loop, Core keeps the lease and the original waypoint suffix. It checks up to six projected points and makes up to two walking attempts within the retry limit. It verifies both legs and rejects routes crossing the obstruction. When allowed, it checks flight access and a landing location, confirms takeoff, calculates a flight, checks touchdown and dismounts. A ground-only route cannot request flight. Hub can disable recovery or flight globally or per plugin. A loading mesh, manual input, duty, combat or another movement owner cannot authorize a new action.

While `RecoveringObstacle` is true, keep ticking the adapter and preserve the original request. Keep cancellation, territory, safety and session limits active. Avoid a competing movement timer. Stop the route if the objective changes. After recovery, check the actual game state before interacting. For explicit specialist calls, exhaustion returns control with the error `Obstacle recovery exhausted`. Do not loop the same request.

## Verification

The navigation coordinator tests cover operation epochs, late results, stall recovery, readiness and grounded landing. The IPC harness exercises provider versions, interrupted routing, contention, preview isolation and caller-scoped cancellation. Supervised client tests must still verify real IPC, same-territory transfers, dismounting, caves, NPCs and external handoffs.

## Movement optimization in 0.13.0.2

With optimization enabled, turning off stuck recovery blocks early and timeout retries for stalled movement. Provider faults can still retry when path recovery is enabled. Turning off path recovery blocks both. Existing limits and manual pauses always apply.

Use one MtrNavigation instance per active plugin on the framework thread. Register OnControl to save or pause the owning workflow and check Blocked before issuing interactions. A preview remains read-only. The existing Hub Preferences.v1 channel carries a Movement default and optional complete per-plugin Overrides. Existing travel permissions and gil caps still apply. Read Optimization for current choices. When Hub unloads, the next preference refresh uses standalone defaults.

A confirmed local ground path may request normal Sprint or Peloton. The adapter checks caller ownership, actual movement, remaining distance, job, game restrictions, action availability and existing effects. A shared request interval spans owner changes. A request is not evidence of a successful buff. Provider travel uses its own travel options. Combat, duties and manual movement do not trigger this feature. Default WASD, Q/E and left-stick movement can pause an owned route. Custom bindings, autorun and externally simulated inputs may require manual Pause. An active owner is never forcibly displaced by another plugin. Priority applies at handoff.

Status adds motion, remaining polyline length, stationary interval, request sequence and recovery count. ETA uses observed velocity where available. A repeated position or reversal can replan replayable local destinations within the existing cap. Exact paths, caves, time-sensitive pulls, duties and target selection stay with the specialist. No recovery permits a paid trip. Check the Windows policy simulations separately from live movement, terrain, input and ability confirmation.

During OnControl("pause"), capture HandlingManualOverride synchronously to distinguish player movement from a deliberate pause. The flag clears when the callback returns, even on failure. Only clients with their own input and workflow guards should use this to yield temporarily. Keep failures paused. Discard old routes using Reset before reassessing the objective, and wait for Reserve to allow movement.
