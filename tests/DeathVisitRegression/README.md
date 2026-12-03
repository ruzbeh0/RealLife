# Death and visitor cleanup regression checks

Run from the repository root with the installed .NET 11 SDK:

```powershell
dotnet run --project tests/DeathVisitRegression/DeathVisitRegression.csproj --configuration Release
```

The harness links the production `RealLifeDeathVisitCleanup` helper, serializable pending-vanish component and `RealLifeCorpseVanishSystem`. It uses engine contract doubles for ECS, native queues and deferred command-buffer playback. The native visitor consumer contract comes from installed 1.6.5f1: it disables/deletes visitor state only when the citizen is not marked `Deleted`. The actual native consumer and full death job are not executed.

All 33 checks pass. Coverage includes exact death leave metadata, one leave per helper call, deferred structural writes, ordinary corpse behavior, immediate non-leisure disappearance, delayed leisure corpse disappearance, visitor-state and standalone visitor-entity cleanup before citizen deletion, persistence/replay after loading, a disabled event consumer, and deleted/temporary/non-citizen exclusions. Nine added location-visitor checks cover social-only visitors without Leisure, death with or without corpse disappearance, removal after citizen deletion, preservation of other guests, idempotent repeated notifications and rejection of fabricated departures.

The location consumer contract is separate from the area visitor consumer: native `LocationVisitorSystem` removes a visitor by entity identity without requiring the citizen or CurrentVisit component to survive corpse deletion. Production death code now supplies its native event writer with dependencies and producer registration. The helper test models that contract; it does not execute the full death job or actual native consumer.

Why defer leisure corpse disappearance: native `AreaVisitorEventSystem` runs before the late death pass. The death frame's command buffer removes Leisure and adds a pending marker. In the next simulation pass, the native consumer stages its visitor cleanup before the mod's vanish system creates its deletion buffer. The EndFrameBarrier plays those buffers in creation order. Non-leisure corpses keep the existing immediate-deletion behavior. A pending marker saves the provider entity and leisure deadline, and the load-complete hook replays a leave event because the native queue is not serialized as part of citizen state.

Actual Unity/Harmony scheduling, saving at this boundary, ride/location capacity release and large-city performance remain in-game validation tasks. The tests establish the required contracts and production helper/system wiring, not full gameplay compatibility.

The cleanup watcher deliberately does not depend on the settings object, allowing it to finish an already-staged death after settings are removed. This port does not redesign RealLife's preexisting ownership/teardown of all replaced native systems; safe hot-disable of the entire mod remains a separate lifecycle limitation.
