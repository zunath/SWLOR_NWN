# Maintainability Refactor: Space Split (P5-6 part map)

The plan for splitting `Domain/Space/SpaceService`: P5-6 in [MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) ("Split
`SpaceService`"; owner decision 5: the Space, Item and Droid splits come last). Status lives in
[MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-6). The format follows the
[character and companions map](MaintainabilityRefactorCharacterCompanionsSplit.md) and the [UsePerkFeat map](MaintainabilityRefactorUsePerkFeatSplit.md).
This file goes away at cutover (the cutover step that deletes the `MaintainabilityRefactor*.md` guides also removes their entries from `Readmes/README.md`).

Measured on `feature/maintainability-refactor` at `aab2b54b2a` (2026-12-06, after the 2026-12-06 master sync) with `wc -l`, a scan of member
spans (doc comments and attributes included) that records for each member the services, fields and members it reads, the Phase 5 baselines
(`LargeTypes.txt`, `ServicesPerType.txt`, `LongMethods.txt`, `StaticLookups.txt`, `DeferredResolution.txt`, `UpwardEdges.txt`, `DomainCycles.txt`,
`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`), the handler manifest and its snapshots (`ScriptHandlerOrder.txt`, `HandlerRenames.txt`,
`BootHandlerClassification.txt`, `PlayerSessionClassification.txt`, `ReloadAdoption.txt`, `ReloadCarryHistory.txt`), a name search of every
project for callers, the `ServicesPerType` rule (constructor services plus distinct `GameServices` lookups) applied to every file that calls a
moved member, and a scan of the container's constructor graph (`ServiceRegistrations`, `ContentRegistrations` and `NativeSinkRegistrations` with
their aliases; plain parameters and `IEnumerable<T>` resolved, `Lazy<>` left out). Today's graph has 498 nodes and no cycle; with every part
and caller edge of this map added it has 511 nodes and no cycle; of the container's 24 `Lazy<>` parameters only `PlayerListService`'s
`Lazy<ISpaceService>` changes need (D8). Master facts come from `origin/master` at `9c35d6a6ed`; revamp facts from `origin/feature/space-revamp`
at `5895a5f9f2` (2026-12-05, merge base `52f110b62a`). Nothing was built; this guide changes no code and no baseline. Part sizes are
projections (member lines plus header, fields and constructor; about 10%); each PR re-measures.

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. One stay-part, thirteen job parts, all in `Domain/Space`.** `SpaceService` keeps its class and interface name (the stay-part) and what
  every part reads: the ship, module and space object catalog (the three dictionaries, the item and appearance sets, the cache handler), the slot
  and feat arithmetic, the space mode check, the ship status reads and writes (`GetShipStatus`, the six `Restore*` and `Reduce*`), the NPC ship
  registry `_shipNPCs` with the spawn, death and leash handlers that fill and prune it, the recovery tick, the fitting rules (D10), the carried
  pilot registries `_shipClones` and `_playersInSpace` (D3) and the stealth guard. The rest goes to thirteen parts named `Space<Job>Service`
  behind `ISpace<Job>Service` ("Parts"). Every part is in `Domain/Space` and names only what `SpaceService` names today, so no new cross-domain
  edge, upward edge or domain cycle appears.
- **D2. Top-down order.** A member moves no earlier than the last member left in the stay-part that calls it, so the stay-part never calls a part
  (it would take a part that takes `ISpaceService`: a cycle). A moved part reaches members that have not moved yet through `ISpaceService`; the
  stay-part keeps such a member public (on `ISpaceService`) until its own PR, which repoints those receivers (the character and companions map's
  D11 form). Order: the leaves first (landing points, combat stats), then the fire chain (damage, activation, NPC AI), then the top of the pilot
  chain (death and launch), then its middle (entry, exit, pilot appearance), last the two parts every chain calls (target, recast) with examine.
- **D3. Carried state stays where its readers meet, except the pending launches.** `_shipClones` and `_playersInSpace` are read by the stay-part
  (`PlayerShipRecovery` reads `_playersInSpace`) and by the entry, exit, launch and death parts, so they stay on `SpaceService` with their
  `[ReloadState(Carried)]` fields and keys unchanged (`ReloadCarryHistory.txt` lines 58 and 59, `ReloadAdoption.txt` 136 and 137), read through
  two new properties `ShipClones` and `PlayersInSpace` in the `ShipModuleFeats` form (the same instance). `_pendingShipLaunches` is read only by
  the launch members and by `ApplyDeath`; it moves to the launch part with its adopter `OnCarriedStateAdopted` and its seam
  `ScheduleShipLaunchCheck` (cycle C3), and reads the old key with `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Space.SpaceService")]`.
  Death reaches it through a new `ForgetPendingLaunch(uint player)`.
- **D4. The adopted dock points move with every reader.** `_dockPoints` (`[ReloadState(Adopted)]`) and its eight members, both `mod_load`
  handlers included, form the landing part; no other member reads it.
- **D5. One cut, `ActivateShipModule` (155 lines, `LongMethods.txt` line 13).** Lines 1585-1626 (from "Validation succeeded, run the
  module-specific code now." to the end of the target's save) move whole into a private
  `FireShipModule(uint activator, ShipStatus activatorShipStatus, FeatType feat, ShipStatus.ShipStatusModule shipModule, ShipModuleDetail shipModuleDetails, uint target, ShipStatus targetShipStatus, int requiredCapacitor, DateTime now)`
  on the activation part; `ActivateShipModule` ends with the one call (about 115 lines). The name and the boundary are the revamp's: its
  `SpaceToggles.FireShipModule` (`SpaceToggles.cs` 227-276) is the same step, so the revamp port lands there.
- **D6. The NPC AI schedules itself.** `LoadSpaceSystem` (stay) schedules `ProcessSpaceNPCAI` (AI part) at line 140, which would make the stay call
  up into the AI part. Line 140 moves into a new `[BootPhase(BootReload.Rerun)]` handler `ScheduleSpaceNpcAI` on the AI part, listed in
  `ScriptHandlerOrder.txt` right after `LoadSpaceSystem` in `mod_cache_bef` (the Mimicry `ScheduleWitnessSweep` precedent, a service split of
  `SplitBootHandlerTests`). The scheduler's comparer orders items by due time only, so equal deadlines do not keep insertion order. The AI timer (every
  second, no delay) first falls due at 1.0 s and the recovery timer (every second, first after 100 ms) at 1.1 s, so on schedule they do not tie. After
  a delayed frame both can be due in one pass and reschedule for the same time, and then the callback order is not guaranteed. That order does not
  matter to either callback (the AI tick and the recovery tick share no write), so the c2 validation checks each timer on its own (its first
  due time, its one-second cadence and its tick count) before and after the move, and never compares the interleaving of the two.
- **D7. `PilotReturnLocation` stays a static helper in `Domain/Space`.** It reaches no service and holds no static state (P5-12 D4: such a
  member stays static); its two callers move to the exit part (`TryTake` in `WarpPlayerInsideShip`) and the death part (`Clear` in
  `ApplyDeath`). `TryCompleteShipLaunch` (launch part) writes the same two locals inline (lines 807-808); P5-6 moves it verbatim and adds no
  `Set` (Open question 2).
- **D8. `PlayerListService` takes `ISpaceModeQuery`.** Its `Lazy<ISpaceService>` (`DeferredResolution.txt` line 30) breaks the loop
  `ISpaceService -> IEnmityChangeService -> IHologramQuery -> IHoloComService -> IPlayerListRefresh -> IPlayerListService`; of the 19 services only
  `IEnmityChangeService` reaches `PlayerListService`. When P5-6d2 moves the last `IEnmityChangeService` user out of the stay-part, the `Lazy<>` is
  needless and `LazyDependencyCycleTests` fails on it, so d2 replaces it with a plain `ISpaceModeQuery` (the Foundation port `SpaceModeQuery`
  implements with the same body, database only). The plain query stays safe if the revamp gives the stay-part more services.
- **D9. Callers.** Logic and content built by the container take parts by constructor: `StarportDockDialog` adds `ISpaceLandingPointService`
  in c1 (4 -> 5 services) and swaps `ISpaceService` for `ISpaceExitService` in d2 (5); `PropertyExitDialog` swaps `ISpaceService` for
  `ISpaceLaunchService` in d1 (5). Static content and engine tests keep reaching the parts through one `GameServices` property per part in
  `GameServices.Space.cs`. Master's call text maps through a `members` list on the `Space` entry of `RemovedFacades.json`, which
  `Apply-FacadeRemoval.ps1` applies. Each part is registered in `ServiceRegistrations.cs` under `// Space` and listed as a part extra of
  `{ "name": "Space", "domain": "Space" }` in `ConvertedServices.json`. No part name starts with a longer service name of the domain
  (`SpaceModeQuery`, `PlayerShipAccess`), so `UnitClassifier` counts every part as a part of `Space`.
- **D10. The fitting rules stay, `ShipManagementViewModel` is P5-16's.** `CanPlayerUseShip`, `CanPlayerUseShipModule`, `GetModuleBonus` and
  `GetShipBonuses` (134 lines) would make a clean fitting part, but `ShipManagementViewModel` makes 8 of their calls and already reaches 10
  services (lookups of `Space`, `DB`, `Property`, `Item`, `Targeting`, `PlayerShipAccess`, `Area`, `PropertyAccess`, `Gui`, `Enmity`); a
  `SpaceFitting` lookup would make 11 and add a `ServicesPerType.txt` line. They stay on `SpaceService` (it stays at 1 service), and no P5-6 PR
  edits the view model. P5-16 splits `ShipManagementViewModel` (2,081 lines) and `ShipManagementDefinition.BuildWindow` (414) after the space
  revamp; its view model parts reach the stay-part as they do today, and it may then move the fitting rules into a `SpaceFittingService` (D1
  form) taken by the view model part that fits modules.
- **D11. Names follow the revamp's seams.** `SpaceModuleRecastService` is the revamp's `SpaceModuleRecast.cs`, `SpaceDeathService` its
  `SpaceDeath.cs`, `FireShipModule` its `SpaceToggles.FireShipModule`; the landing part is `SpaceLandingPointService`, not "docking", because
  the revamp's `SpaceDocking.cs` is ship-to-ship docking and becomes its own part at the port ("Space revamp port").
- **D12. Moved code stays verbatim** except the rewrites "Named rewrites" lists, proven by a Roslyn token comparison of every moved member (the
  P5-7 and P5-16 form). Handlers keep their events, positions and reload classes.

## What the code is

`Domain/Space/SpaceService.cs`: 2,770 lines, `public class SpaceService : ISpaceService, IReloadStateAdopter`, 135 members: 1 public and 2
private constants, 13 state members (12 fields and the `ShipModuleFeats` property), 19 service fields, the constructor (41 lines) and 99
methods. 19 services (`ServicesPerType.txt` line 16). 18 handler methods on 19 manifest lines; boot handlers `LoadSpaceSystem` (`Rerun`),
`AssignLandingPointIds` (`BootOnly`) and `LoadLandingPoints` (`Rerun`); session handlers `EnterServer` (`LoginOnly`) and `ExitServer`
(`LogoutOnly`). Reload state: 3 carried fields (`_shipClones`, `_pendingShipLaunches`, `_playersInSpace`), 1 adopted (`_dockPoints`), 2 runtime
(`_shipNPCs`, `_spaceObjectInstances`); it is the adopter of the pending launches. One method over 150 lines: `ActivateShipModule` (155 by the
guard; its member span is 156 lines). `ISpaceService.cs`: 370 lines. Member lines add up as: kept 673 + moved 1,895 + service fields 19 + constructor
41 = 2,628; the other 142 lines are usings, the namespace, braces and the blank lines between members.

The rest of `Domain/Space` (22 files, 1,615 lines with `ISpaceService.cs`) is under the limits and stays: `PlayerShipAccessService` (164, 1
service), `ShipModuleBuilder` (315), `ShipBuilder` (209), `SpaceObjectBuilder` (72), `ShipModuleFeat` (68), `ShipModuleDetail` (67), `IPlayerShipAccessService`
(52), `ShipSound` (48), `ShipDetail` (39), `PilotReturnLocation` (33, D7), `SpaceModeQuery` (32, D8), `ShipModuleType` (27), `SpaceObjectDetail`
(20), `ShipBonuses` (18), `ShipModuleRangeRule` (17), `PendingShipLaunch` (15, used by the launch part), `ShipDockPoint` (12),
`ShipModulePowerType` (10) and the three list definition interfaces (9 each). Only `ISpaceService.cs` changes: its declarations move to the parts'
interfaces with the members (it ends with 41 declarations, 10 of them new or promoted by this map, about 250 lines).
`SpaceObjectBuilder`'s two `GameServices.Space` checks call stay members and are P5-12p's. `ShipStatus` lives in `Domain/Foundation`.

### Members

Lines are the span with doc comments and attributes. "Uses" names the engine services a member reads directly (calls into other members are in
"Dependencies"). Callers are outside the file, by name (an overloaded name's callers show on both overloads): production first, then unit and
engine tests. **Carried** and **Adopted** mark reload state (HotReload rules 7 to 9). Home "stay" is `SpaceService`; the other homes are the parts
of "Parts". PR is the PR that moves the member.

| Lines | Member | Uses | Callers outside the file | Home | PR |
|---|---|---|---|---|---|
| 63-81 | the 19 service fields | one each | - | each part declares the fields it uses ("Parts"); the stay keeps `_db` | c1 to e |
| 83-123 | the constructor | all 19 | the container; `SpaceServiceTests.NewSpace`, `SpaceModeQueryTests` | the stay keeps `SpaceService(IDBService db)`; each part has its own | c1 to e |
| 29-29 | `MaxRegisteredShips` | - | - | stay | - |
| 31-31 | `_shipTypes` (private) | - | - | stay | - |
| 32-32 | `_shipModules` (private) | - | - | stay (read through the lookups and `TryGetShipModuleDetail`) | - |
| 33-33 | `_spaceObjects` (private) | - | - | stay (read through `IsRegisteredSpaceObject`, e) | - |
| 35-36 | `_shipNPCs` (private; Runtime) | - | - | stay (read through `NpcShips`, c2) | - |
| 37-38 | `_spaceObjectInstances` (private; Runtime) | - | - | target | e |
| 40-40 | `ShipModuleFeats` | - | unit SpaceServiceTests 4 | stay | - |
| 42-42 | `_shipItemResrefs` (private) | - | - | stay | - |
| 43-43 | `_shipModuleItemTags` (private) | - | - | stay | - |
| 44-44 | `_shipAppearances` (private) | - | - | stay | - |
| 46-47 | `_shipClones` (private; **Carried**) | - | - | stay (read through `ShipClones`, d1) | - |
| 48-49 | `_pendingShipLaunches` (private; **Carried**) | - | - | launch (`ReloadCarriedFrom` the stay) | d1 |
| 51-54 | `_dockPoints` (private; **Adopted**) | - | - | landing | c1 |
| 56-57 | `_playersInSpace` (private; **Carried**) | - | - | stay (read through `PlayersInSpace`, d1) | - |
| 59-59 | `NPCShipKeepDistance` (private) | - | - | AI | c2 |
| 60-60 | `ShipDamageMessageRange` (private) | - | - | damage | c2 |
| 125-142 | `LoadSpaceSystem` (handler `mod_cache_bef`, Rerun) | - | - | stay (line 140 moves to the AI part's `ScheduleSpaceNpcAI`, c2) | - |
| 144-152 | `EnterServer` (handler `mod_enter`, LoginOnly) | - | - | entry | d2 |
| 154-168 | `ExitServer` (handler `mod_exit`, LogoutOnly) | - | - | launch | d1 |
| 170-199 | `AssignLandingPointIds` (handler `mod_load`, BootOnly) | Planet | unit SpaceServiceTests 2 | landing | c1 |
| 201-234 | `LoadLandingPoints` (handler `mod_load`, Rerun) | Planet | unit SpaceServiceTests 2 | landing | c1 |
| 236-252 | `GetDockWaypoints` (private) | - | - | landing | c1 |
| 254-297 | `RegisterLandingPoint` | Planet | StarportLayoutDefinition; unit SpaceServiceTests 15 | landing | c1 |
| 299-324 | `AdoptLandingPoint` | Planet | StarportLayoutDefinition | landing | c1 |
| 326-346 | `RemoveLandingPoint` | Planet | StructureChangedAction; unit SpaceServiceTests | landing | c1 |
| 348-369 | `RemoveLandingPointByPropertyId` | - | StructureChangedAction; unit SpaceServiceTests 2 | landing | c1 |
| 371-382 | `GetDockPointsByPlanet` | - | StarportDockDialog; unit SpaceServiceTests 12; engine StarshipDockReturnEngineTests | landing | c1 |
| 384-407 | `LoadShips` (private) | - | - | stay | - |
| 409-438 | `LoadShipModules` (private) | - | - | stay | - |
| 440-459 | `LoadShipEnemies` (private) | - | - | stay | - |
| 461-469 | `GetShipDetailByItemTag` | - | ShipManagementViewModel 4; engine ShipLaunchEngineTests, ShipManagementAccessEngineTests | stay | - |
| 471-479 | `GetShipModuleDetailByItemTag` | - | ShipManagementViewModel 31, SpaceObjectBuilder | stay | - |
| 481-489 | `IsRegisteredShip` | - | unit SpaceServiceTests | stay | - |
| 491-499 | `IsRegisteredShipModule` | - | ShipManagementViewModel 4, SpaceObjectBuilder; unit SpaceServiceTests | stay | - |
| 501-510 | `IsItemShip` | - | PlayerMarketService, ShipManagementViewModel | stay | - |
| 512-521 | `IsItemShipModule` | - | PlayerMarketService | stay | - |
| 523-537 | `IsStarshipAmmo` | - | PlayerMarketService | stay | - |
| 539-556 | `SetCurrentTarget` (private) | Gui | - | target (public; on `ISpaceService` c2 to e) | e |
| 558-567 | `GetCurrentTarget` | - | TargetStatusViewModel | target | e |
| 569-587 | `ClearCurrentTarget` (private) | Gui | - | target (public; on `ISpaceService` c2 to e) | e |
| 589-621 | `SelectTarget` (handler `input_atk_bef`) | - | - | target | e |
| 623-632 | `UpdateSpacePosition()` (handler `area_enter`) | - | engine ShipLaunchEngineTests | launch | d1 |
| 634-658 | `UpdateSpacePosition(uint)` (private) | DB | engine ShipLaunchEngineTests | launch | d1 |
| 660-674 | `ClearTargetOnAreaExit` (handler `area_exit`) | - | engine ShipLaunchEngineTests | launch | d1 |
| 676-778 | `UseShipComputer` (handler `ship_computer`) | Area, DB, Property | engine ShipLaunchEngineTests 5 | launch | d1 |
| 780-789 | `OnCarriedStateAdopted` | - | - | launch (`IReloadStateAdopter` moves) | d1 |
| 791-795 | `ScheduleShipLaunchCheck` (protected) | - | - | launch | d1 |
| 797-811 | `TryCompleteShipLaunch` (private) | - | - | launch | d1 |
| 813-853 | `CheckShipLaunch` (private) | - | - | launch | d1 |
| 855-864 | `GetFeatSlotNumber` | - | unit SpaceServiceTests 2 | stay | - |
| 866-875 | `HighSlotToFeat` | - | unit SpaceServiceTests; engine SpaceModuleRangeEngineTests | stay | - |
| 877-882 | `HighSlotFeat` (private) | - | - | static helper `ShipModuleSlotFeats.High` (c2) | - |
| 884-893 | `LowSlotToFeat` | - | unit SpaceServiceTests | stay | - |
| 895-901 | `LowSlotFeat` (private) | - | - | static helper `ShipModuleSlotFeats.Low` (c2) | - |
| 903-914 | `HighFeatToSlot` | - | unit SpaceServiceTests | stay | - |
| 916-928 | `LowFeatToSlot` | - | unit SpaceServiceTests | stay | - |
| 930-952 | `ReloadPlayerTlkStrings` (private) | DB | - | entry | d2 |
| 954-967 | `IsPlayerInSpaceMode` | DB | logic on `ISpaceService`: CommunicationAudienceService 2, PerformanceEligibilityService, PlayerListService 2 (d2: `ISpaceModeQuery`); the same name on `ISpaceModeQuery`: DMPresenceService, CombatPointService, HostedEventsService, HoloComService 6; content 7 files; unit SpaceModeQueryTests; engine ShipLaunchEngineTests 11 | stay | - |
| 969-1094 | `EnterSpaceMode` | CreatureStat, DB, StatusEffect | engine HitPointLimitEngineTests | entry | d2 |
| 1096-1114 | `WarpPlayerInsideShip` | AbilityAura | SpaceChatCommand, StarportDockDialog; engine ShipLaunchEngineTests 2 | exit | d2 |
| 1116-1147 | `ClonePlayerAndSit` (private) | - | - | appearance (public) | d2 |
| 1149-1167 | `ApplyShipModuleFeat` (private) | - | - | entry | d2 |
| 1169-1177 | `IsShipAppearance` (private) | - | - | stay (public, d2) | - |
| 1179-1207 | `RestoreCharacterAppearance` (private) | Race, TintMap | - | appearance (public; on `ISpaceService` d1 to d2) | d2 |
| 1209-1264 | `ExitSpaceMode` | CreatureStat, DB, EnmityChange | engine ShipLaunchEngineTests | exit | d2 |
| 1266-1307 | `CloneShip` (private) | DB | - | exit (public; on `ISpaceService` d1 to d2) | d2 |
| 1309-1318 | `DestroyPilotClone` (private) | - | - | appearance (public; on `ISpaceService` d1 to d2) | d2 |
| 1320-1352 | `CanPlayerUseShip` | DB | - | stay | - |
| 1354-1376 | `CanPlayerUseShipModule` | DB | ShipManagementViewModel | stay | - |
| 1378-1386 | `ExamineShipModuleItem` (handler `examine_bef`) | - | - | examine | e |
| 1388-1395 | `ApplyExamineDetails` | - | ExamineItemViewModel; engine ShipModuleExamineEngineTests 2 | examine | e |
| 1397-1408 | `BuildShipModuleDescription` | - | unit ShipModuleDescriptionTests 3 | examine | e |
| 1410-1434 | `ApplyShipModuleExamineDetails` (private) | - | - | examine | e |
| 1436-1443 | `ExamineShipItem` (handler `examine_bef`) | - | - | examine | e |
| 1445-1460 | `ApplyShipExamineDetails` (private) | - | - | examine | e |
| 1462-1470 | `HandleShipModuleFeats` (handler `feat_use_bef`) | - | - | activation | c2 |
| 1472-1627 | `ActivateShipModule` | DB, Perk | engine SpaceRecastEngineTests 5, ShipSupportCombatPointEngineTests 3, SpaceModuleRangeEngineTests | activation (cut: lines 1585-1626 become `FireShipModule`) | c2 |
| 1629-1648 | `ApplyAutoShipRecovery` (private) | - | - | stay (public, c2) | - |
| 1650-1670 | `PlayerShipRecovery` (private) | DB | - | stay | - |
| 1672-1679 | `RestoreShield` | - | DMShipChatCommand, BulwarkShieldGeneratorModuleDefinition, ShieldRepairerModuleDefinition; unit SupportCombatPointTests | stay | - |
| 1681-1688 | `ReduceShield` | - | - | stay | - |
| 1690-1697 | `RestoreHull` | - | DMShipChatCommand, HullRepairerModuleDefinition, RepairFieldGeneratorModuleDefinition; unit SupportCombatPointTests | stay | - |
| 1699-1711 | `ReduceHull` | - | - | stay | - |
| 1713-1720 | `RestoreCapacitor` | - | DMShipChatCommand, HypermatterInjectorModuleDefinition; unit SupportCombatPointTests | stay | - |
| 1722-1729 | `ReduceCapacitor` | - | - | stay | - |
| 1731-1808 | `CreatureSpawn` (handler `crea_spawn_bef`) | - | - | stay | - |
| 1810-1822 | `CreatureDeath` (handler `crea_death_aft`) | - | - | stay | - |
| 1824-1858 | `GetShipStatus` | DB | DMShipChatCommand 7, PlayerStatusPortraitSpaceViewModel 2, PlayerStatusViewModel 2 and 9 more; engine SpaceNPCShipRangeEngineTests 8, SpaceNPCShipLeashEngineTests 4, SpaceModuleRangeEngineTests 3, StripMinerEngineTests | stay | - |
| 1860-1877 | `CalculateChanceToHit` | - | AssaultConcussionMissileModuleDefinition 2, MissileLauncherModuleDefinition 2, ProtonBombModuleDefinition 2 and 7 more | stat | c1 |
| 1879-1905 | `GetShipAccuracy` (private) | DB, Stat | - | stat | c1 |
| 1907-1933 | `GetShipEvasion` (private) | DB, Stat | - | stat | c1 |
| 1935-1961 | `GetShipAttack` | DB, Stat | AssaultConcussionMissileModuleDefinition, BeamCannonModuleDefinition, CombatLaserModuleDefinition and 7 more | stat | c1 |
| 1963-1989 | `GetShipDefense` | DB, Stat | AssaultConcussionMissileModuleDefinition, BeamCannonModuleDefinition, CombatLaserModuleDefinition and 7 more | stat | c1 |
| 1991-2009 | `GetAttackStat` | Stat | AssaultConcussionMissileModuleDefinition, BeamCannonModuleDefinition, CombatLaserModuleDefinition and 7 more | stat | c1 |
| 2011-2110 | `ApplyShipDamage` | DB, PlayerName, Property | IonCannonModuleDefinition 2, StormCannonModuleDefinition 2, BeamCannonModuleDefinition and 5 more; engine SpaceNPCShipLeashEngineTests 2 | damage | c2 |
| 2112-2182 | `ApplyHullDamage` | DB, PlayerName, Property | AssaultConcussionMissileModuleDefinition, ProtonBombModuleDefinition; engine SpaceNPCShipLeashEngineTests | damage | c2 |
| 2185-2199 | `ApplyDeath()` (handler `mod_death`) | - | engine ShipLaunchEngineTests 3, SpaceRecastEngineTests | death | d1 |
| 2201-2314 | `ApplyDeath(uint)` | CreatureStat, DB, EnmityChange, Property | engine ShipLaunchEngineTests 3, SpaceRecastEngineTests | death | d1 |
| 2316-2441 | `ProcessSpaceNPCAI` (private) | CombatLeash, Enmity | - | AI | c2 |
| 2443-2449 | `CanShipFire` | - | BeamCannonModuleDefinition, LaserCannonBatteryModuleDefinition, StormCannonModuleDefinition, TurbolaserModuleDefinition; engine SpaceNPCShipLeashEngineTests | stay | - |
| 2451-2463 | `RestoreLeashedShip` (handler `crea_leash_start`, `crea_leash_end`) | - | - | stay | - |
| 2465-2472 | `HasEnemyShipWithin` (private) | - | - | AI | c2 |
| 2474-2489 | `CanNPCFireShipModule` (private) | - | - | AI | c2 |
| 2491-2504 | `NotifyShipDamage` (private) | Messaging | - | damage | c2 |
| 2506-2517 | `IsOffensiveShipModule` (private) | - | - | stay (public, c2) | - |
| 2519-2530 | `GetShipModuleMaxDistance` (private) | - | - | AI | c2 |
| 2532-2564 | `TargetSpaceObject` (handler `spc_target`) | - | - | target | e |
| 2566-2615 | `PerformEmergencyExit` | DB, Property | PropertyExitDialog; unit PropertyOnDemandLoadingTests; engine ShipLaunchEngineTests 2 | launch | d1 |
| 2617-2635 | `GetModuleBonus` | - | ShipManagementViewModel 6 | stay | - |
| 2637-2695 | `GetShipBonuses` | - | ShipManagementViewModel | stay | - |
| 2697-2715 | `PreventSpaceStealth` (handler `stlent_add_bef`) | - | - | stay | - |
| 2718-2725 | `ModuleRecastSlots` (private) | - | - | recast | e |
| 2727-2741 | `ApplyShipModuleRecast` (private) | Recast | - | recast (public; on `ISpaceService` c2 to e) | e |
| 2743-2755 | `RestoreShipModuleRecasts` | - | engine SpaceRecastEngineTests 3 | recast | e |
| 2757-2768 | `ClearShipModuleRecasts` (private) | AbilityCooldownVisual, DB | - | recast (public; on `ISpaceService` d1 to e) | e |

### Callers and baseline lines

| Kind | Files | Members called (home) |
|---|---:|---|
| Logic | 6 | `PlayerMarketService` (`IsItemShip`, `IsItemShipModule`, `IsStarshipAmmo`: stay); `CommunicationAudienceService`, `PerformanceEligibilityService`, `PlayerListService` (`IsPlayerInSpaceMode`: stay; `PlayerListService` takes `ISpaceModeQuery` in d2, D8); `StructureChangedAction` (static, `RemoveLandingPoint`, `RemoveLandingPointByPropertyId`: landing); `SpaceObjectBuilder` (`IsRegisteredShipModule`, `GetShipModuleDetailByItemTag`: stay) |
| Content, ship modules | 18 | the 10 weapon modules (`CalculateChanceToHit`, `GetShipAttack`, `GetShipDefense`, `GetAttackStat`: stat; `ApplyShipDamage` in 8, `ApplyHullDamage` in 2: damage; `CanShipFire`, `GetShipStatus`: stay); 8 support and mining modules (`Restore*`, `GetShipStatus`: stay, unchanged) |
| Content, other | 13 | `StarportLayoutDefinition` (`RegisterLandingPoint`, `AdoptLandingPoint`: landing); `StarportDockDialog` (`GetDockPointsByPlanet`: landing; `WarpPlayerInsideShip`: exit); `PropertyExitDialog` (`PerformEmergencyExit`: launch); `SpaceChatCommand` (`WarpPlayerInsideShip`: exit); `ExamineItemViewModel` (`ApplyExamineDetails`: examine); `TargetStatusViewModel` (`GetCurrentTarget`: target); stay members only, unchanged: `ShipManagementViewModel` (D10), `DMShipChatCommand`, `PlayerStatusViewModel`, `PlayerStatusPortraitSpaceViewModel`, `PlayerStatusPortraitViewModel`, `PlayerStatusWindow`, `DroidControlItemDefinition` |
| Unit tests | 17 | members: `SpaceServiceTests` (18 methods, 24 cases), `ShipModuleDescriptionTests`, `SupportCombatPointTests`, `SpaceModeQueryTests` (builds `SpaceService`, line 73), `PropertyOnDemandLoadingTests`; by path: `PlayerFacingNameBroadcastTests` (17, 329), `CraftingStyleStatusEffectTests` (204), `CreditChargeContextTests` (23, key `Domain/Space/SpaceService.cs:ClonePlayerAndSit`), `PlayerMessageAuditTests` (52), `PropertyOnDemandLoadingTests` (242); reload: `ReloadStateCarrierTests` (590), `ReloadDigestTests` (242); forwarders of `ISpaceService` for stay members (unchanged): `CommunicationServiceTests`, `PerformanceServiceTests`, `PlayerMarketServiceTests`, `TestCommunicationAudienceService`, `PlayerListServiceTests` (d2); `ShipModuleRangeRuleTests` (assembly scan, unchanged) |
| Engine tests | 11 | `ShipLaunchEngineTests` (launch, death, entry and exit members; reflection on `_pendingShipLaunches` line 389, d1, and `_shipClones` 393, stays), `SpaceRecastEngineTests` (`ActivateShipModule`, `ApplyDeath`, `RestoreShipModuleRecasts`), `ShipSupportCombatPointEngineTests` (`ActivateShipModule`; reflection on `_shipNPCs` line 175, stays), `SpaceModuleRangeEngineTests`, `SpaceNPCShipLeashEngineTests` (`ApplyShipDamage`, `ApplyHullDamage`), `ShipModuleExamineEngineTests`, `StarshipDockReturnEngineTests` (`ISpaceService Space` property, line 54), `HitPointLimitEngineTests` (`EnterSpaceMode`), stay members only: `SpaceNPCShipRangeEngineTests`, `ShipManagementAccessEngineTests`, `StripMinerEngineTests` |
| Architecture tests | 1 | `UnitClassifierTests` (a synthetic `SpaceModuleRecast` fixture and two name cases; unchanged) |
| CombatSim | 0 | no reference to any space type |

Baseline lines the split owns: `LargeTypes.txt` 14 (`SpaceService | 2770`), `ServicesPerType.txt` 16 (`SpaceService | 19`), `LongMethods.txt` 13
(`SpaceService.ActivateShipModule | 155`), `DeferredResolution.txt` 30 (`PlayerListService.cs -> Space (down) | 1`). Not owned: `LargeTypes.txt`
15, `LongMethods.txt` 15 and 16, `StaticLookups.txt` 824 (`ShipManagementViewModel`, `BuildWindow`: P5-16); `UpwardEdges.txt` 29
(`StructureChangedAction.cs: World -> Space`), `DomainCycles.txt` 25 (`Space <-> World | 2`) and `StaticLookups.txt` 512 (`SpaceObjectBuilder.cs |
3`): P5-12p. `PlayerMessageAudit.json` holds 18 rows keyed by `SpaceService.cs`: `UseShipComputer` 6 and `CheckShipLaunch` 1 (d1),
`ActivateShipModule` 7 and `NotifyShipDamage` 2 (c2), `ApplyDeath` 1 (d1), `PreventSpaceStealth` 1 (stays); the `ShipManagementViewModel` row that
names `SpaceService.MaxRegisteredShips` stays.

## Homes

### Parts

Every part is a `public class` in `Domain/Space/` behind its own interface in the same folder, registered with
`services.AddSingleton<ISpace<Job>Service, Space<Job>Service>();` under `// Space` in `ServiceRegistrations.cs`, listed as `{ "part": "Space<Job>" }`
in the `extras` of `{ "name": "Space", "domain": "Space" }` in `ConvertedServices.json` (sorted), with a `GameServices` property `Space<Job>` in
`GameServices.Space.cs`. Services are constructor parameters (`Space` is `ISpaceService`, `Space<Job>` a part); the count in brackets is the
count before e, where it differs. Lines: member lines moved / projected file lines.

| Part (PR) | Members | Interface (public members) | Lines | Services |
|---|---|---|---:|---|
| `SpaceService` (stay) | catalog: the three dictionaries, `ShipModuleFeats`, the three sets, `LoadSpaceSystem`, `LoadShips`, `LoadShipModules`, `LoadShipEnemies`, the seven lookups; slots: `GetFeatSlotNumber`, `HighSlotToFeat`, `HighSlotFeat`, `LowSlotToFeat`, `LowSlotFeat`, `HighFeatToSlot`, `LowFeatToSlot`; `IsPlayerInSpaceMode`, `IsShipAppearance`, `IsOffensiveShipModule`, `CanShipFire`; status: `GetShipStatus`, the six `Restore*` and `Reduce*`, `_shipNPCs` with `CreatureSpawn`, `CreatureDeath`, `RestoreLeashedShip`; recovery: `ApplyAutoShipRecovery`, `PlayerShipRecovery`; fitting: `CanPlayerUseShip`, `CanPlayerUseShipModule`, `GetModuleBonus`, `GetShipBonuses`; `_shipClones`, `_playersInSpace` (**Carried**); `PreventSpaceStealth`; `MaxRegisteredShips`; new: `NpcShips`, `ShipClones`, `PlayersInSpace`, `TryGetShipModuleDetail`, `IsRegisteredSpaceObject` | `ISpaceService`, 41 declarations: every public member listed, with `HighSlotFeat`, `LowSlotFeat`, `IsOffensiveShipModule`, `ApplyAutoShipRecovery` (c2) and `IsShipAppearance` (d2) made public | 673 / about 780 | 1: DB |
| `SpaceLandingPointService` (c1) | `AssignLandingPointIds`, `LoadLandingPoints`, `GetDockWaypoints` (private), `RegisterLandingPoint`, `AdoptLandingPoint`, `RemoveLandingPoint`, `RemoveLandingPointByPropertyId`, `GetDockPointsByPlanet`; `_dockPoints` (**Adopted**) | the seven public members | 210 / about 250 | 1: Planet |
| `SpaceCombatStatService` (c1) | `CalculateChanceToHit`, `GetShipAccuracy`, `GetShipEvasion` (private), `GetShipAttack`, `GetShipDefense`, `GetAttackStat` | `CalculateChanceToHit`, `GetShipAttack`, `GetShipDefense`, `GetAttackStat` | 145 / about 190 | 3: DB, Stat, Space |
| `SpaceDamageService` (c2) | `ApplyShipDamage`, `ApplyHullDamage`, `NotifyShipDamage` (private), `ShipDamageMessageRange` | `ApplyShipDamage`, `ApplyHullDamage` | 186 / about 240 | 6 (5): DB, PlayerName, Property, Messaging, Space, SpaceTarget |
| `SpaceModuleActivationService` (c2) | `HandleShipModuleFeats`, `ActivateShipModule`, `FireShipModule` (new, private, D5) | `HandleShipModuleFeats`, `ActivateShipModule` | 165 / about 220 | 5 (3): DB, Perk, Space, SpaceTarget, SpaceModuleRecast |
| `SpaceNpcAIService` (c2) | `ProcessSpaceNPCAI`, `HasEnemyShipWithin`, `CanNPCFireShipModule`, `GetShipModuleMaxDistance` (all private), `NPCShipKeepDistance`; `ScheduleSpaceNpcAI` (new handler, D6) | `ScheduleSpaceNpcAI` | 163 / about 220 | 4 (3): Enmity, CombatLeash, Space, SpaceTarget |
| `SpaceLaunchService` (d1) | `UseShipComputer`, `OnCarriedStateAdopted`, `ScheduleShipLaunchCheck` (protected virtual), `TryCompleteShipLaunch`, `CheckShipLaunch`, both `UpdateSpacePosition`, `ClearTargetOnAreaExit`, `ExitServer`, `PerformEmergencyExit`; `_pendingShipLaunches` (**Carried**); new `ForgetPendingLaunch` | `UpdateSpacePosition()`, `ClearTargetOnAreaExit`, `UseShipComputer`, `ExitServer`, `PerformEmergencyExit`, `ForgetPendingLaunch`; the class also implements `IReloadStateAdopter` | 291 / about 360 | 7 (4 in d1, 6 in d2): Area, DB, Property, Space, SpaceTarget, SpaceEntry, SpaceExit |
| `SpaceDeathService` (d1) | `ApplyDeath()` (handler), `ApplyDeath(uint)` | both | 129 / about 190 | 9 (6 in d1, 7 in d2): CreatureStat, DB, EnmityChange, Property, Space, SpaceTarget, SpaceModuleRecast, SpacePilotAppearance, SpaceLaunch |
| `SpaceEntryService` (d2) | `EnterServer`, `ReloadPlayerTlkStrings` (private), `EnterSpaceMode`, `ApplyShipModuleFeat` (private) | `EnterServer`, `EnterSpaceMode` | 177 / about 230 | 7 (6): CreatureStat, DB, StatusEffect, Space, SpaceModuleRecast, SpacePilotAppearance, SpaceExit |
| `SpaceExitService` (d2) | `WarpPlayerInsideShip`, `ExitSpaceMode`, `CloneShip` | all three | 117 / about 175 | 8 (6): AbilityAura, CreatureStat, DB, EnmityChange, Space, SpaceModuleRecast, SpaceTarget, SpacePilotAppearance |
| `SpacePilotAppearanceService` (d2) | `ClonePlayerAndSit`, `RestoreCharacterAppearance`, `DestroyPilotClone` | all three | 71 / about 115 | 3: Race, TintMap, Space (4 after P5-12k) |
| `SpaceTargetService` (e) | `SetCurrentTarget`, `GetCurrentTarget`, `ClearCurrentTarget`, `SelectTarget`, `TargetSpaceObject`; `_spaceObjectInstances` (runtime) | all five | 115 / about 160 | 2: Gui, Space |
| `SpaceModuleRecastService` (e) | `ModuleRecastSlots` (private), `ApplyShipModuleRecast`, `RestoreShipModuleRecasts`, `ClearShipModuleRecasts` | the three public | 48 / about 95 | 4: Recast, AbilityCooldownVisual, DB, Space |
| `SpaceExamineService` (e) | `ExamineShipModuleItem`, `ApplyExamineDetails`, `BuildShipModuleDescription`, `ApplyShipModuleExamineDetails` (private), `ExamineShipItem`, `ApplyShipExamineDetails` (private) | the four public | 78 / about 115 | 1: Space |

Totals: 115 members outside the service fields and constructor; 50 stay, 65 move (landing 9, stat 6, damage 4, activation 2, AI 5, launch 11,
death 2, entry 4, exit 3, appearance 3, target 6, recast 4, examine 6). Member lines 673 + 1,895 (210 + 145 + 186 + 165 + 163 + 291 + 129 + 177 + 117
+ 71 + 115 + 48 + 78). The 19 engine services each sit where their users go: DB (stay and eight parts), Planet (landing), Stat (stat), PlayerName,
Messaging (damage), Property (damage, launch, death), Perk (activation), Enmity, CombatLeash (AI), Area (launch), CreatureStat (death, entry,
exit), EnmityChange (death, exit), StatusEffect (entry), AbilityAura (exit), Race, TintMap (appearance), Gui (target), Recast,
AbilityCooldownVisual (recast). Nothing is over 1,000 lines (largest part: launch, about 360; the stay about 780); the death part sits at 9
services and the exit part at 8 (Risks).

### New members

- **`SpaceService`:** `public Dictionary<uint, ShipStatus> NpcShips => _shipNPCs;` (c2), `public Dictionary<string, uint> ShipClones => _shipClones;`
  and `public HashSet<uint> PlayersInSpace => _playersInSpace;` (d1), `public bool TryGetShipModuleDetail(string itemTag, out ShipModuleDetail detail)
  => _shipModules.TryGetValue(itemTag, out detail);` and `public bool IsRegisteredSpaceObject(string tag) => _spaceObjects.ContainsKey(tag);` (e).
  Each is one line with a doc comment, on `ISpaceService`. The fields keep their names and `[ReloadState]` attributes.
- **Kept on `ISpaceService` until their own PR (D2):** `SetCurrentTarget`, `ClearCurrentTarget`, `ApplyShipModuleRecast` (c2 to e),
  `ClearShipModuleRecasts` (d1 to e), `CloneShip`, `RestoreCharacterAppearance`, `DestroyPilotClone` (d1 to d2); the private ones become public
  for that time. `GetCurrentTarget`, `RestoreShipModuleRecasts`, `EnterSpaceMode`, `WarpPlayerInsideShip` and `ExitSpaceMode` are public already.
- **`SpaceLaunchService`:** `public void ForgetPendingLaunch(uint player) => _pendingShipLaunches.Remove(player);` (d1, for death).
- **`SpaceModuleActivationService`:** `FireShipModule` (D5). **`SpaceNpcAIService`:** `ScheduleSpaceNpcAI` (D6): `[BootPhase(BootReload.Rerun)]`,
  `[NWNEventHandler(ScriptName.OnModuleCacheBefore)]`, body `Scheduler.ScheduleRepeating(ProcessSpaceNPCAI, TimeSpan.FromSeconds(1));`.
- No new port: every part is in Space and no lower domain calls one. P5-12p later adds the World port `ILandingPointRemoval`, which
  `ISpaceLandingPointService` extends ("Waiting items").

## Dependencies

Bottom to top; a part takes only parts below it, and `SpaceService` takes no part:

1. `SpaceService` (DB).
2. `SpaceLandingPointService` (no part), `SpaceCombatStatService`, `SpaceExamineService`, `SpaceTargetService`, `SpaceModuleRecastService`,
   `SpacePilotAppearanceService` (each `ISpaceService` and engine services only).
3. `SpaceDamageService` (target), `SpaceModuleActivationService` (target, recast), `SpaceNpcAIService` (target).
4. `SpaceExitService` (target, recast, appearance).
5. `SpaceEntryService` (recast, appearance, exit).
6. `SpaceLaunchService` (target, entry, exit).
7. `SpaceDeathService` (target, recast, appearance, launch).

Holders: `StarportDockDialog` and `PropertyExitDialog` (D9) take parts; no logic service takes a part. The six logic holders of `ISpaceService`
keep calling stay members, `PlayerListService` through `ISpaceModeQuery` from d2.

### Cycles

The constructor graph scan finds none with every part and caller edge of this map added (511 nodes), and none at each PR's intermediate state
(each part takes only the stay-part and parts that moved before or with it). These are the loops a different cut would close, and how each is
broken:

| # | Loop | Break | PR |
|---|---|---|---|
| C1 | A stay member calls a member that moved to a part, and the part takes `ISpaceService` (for example `ExitServer -> CloneShip`, `ApplyDeath -> RestoreCharacterAppearance`, `UseShipComputer -> EnterSpaceMode`, `HandleShipModuleFeats -> ActivateShipModule`) | move: the top-down order (D2); every caller leaves the stay-part in the same PR as its callee or earlier, and an early mover reaches the callee through `ISpaceService` until the callee's PR | all |
| C2 | `LoadSpaceSystem` (stay) schedules `ProcessSpaceNPCAI` (AI part): stay -> AI -> stay | a `Rerun` handler on the AI part schedules its own tick (D6) | c2 |
| C3 | The pending launches kept below the launch part (in the stay-part or a store) would need the reload adoption to call up into `CheckShipLaunch` and `EnterSpaceMode` | move: the launch part owns `_pendingShipLaunches` and is the adopter (D3); death, above it, calls `ForgetPendingLaunch` | d1 |
| C4 | `ExitServer` in the exit part with the pending launches: exit -> launch (`_pendingShipLaunches.Remove`) -> exit (`CloneShip`) | move: `ExitServer` goes to the launch part, which already takes the exit part; `EnterServer` goes to the entry part with `ReloadPlayerTlkStrings` and `ApplyShipModuleFeat` (shared with `EnterSpaceMode`) and calls the exit part's `WarpPlayerInsideShip` from above | d1, d2 |
| C5 | The existing `ISpaceService -> IEnmityChangeService -> ... -> IPlayerListService -> Lazy<ISpaceService>` (D8) | `PlayerListService` takes `ISpaceModeQuery` (a Foundation port, database only) when the `Lazy<>` becomes needless | d2 |
| C6 | The existing `Space <-> World` (`StructureChangedAction -> RemoveLandingPoint*`) | P5-12p: the World port `ILandingPointRemoval`, answered by the landing part | after e |

### Limits

Every type above is at or under 10 services and 1,000 lines. Methods: after D5 the longest are `EnterSpaceMode` and `ProcessSpaceNPCAI` (126 lines
with docs), `ActivateShipModule` (about 115) and `UseShipComputer` (103). Callers stay under 10 services (constructor plus distinct lookups,
measured on every file that calls a moved member): the ten weapon modules 6 -> at most 8 (`SpaceCombatStat` from c1, `SpaceDamage` from c2;
four drop `Space`), `SpaceChatCommand` 2 -> 3, `TargetStatusViewModel` 2 -> 3, `StarportDockDialog` 4 -> 5, `PropertyExitDialog`,
`StarportLayoutDefinition`, `ExamineItemViewModel` and `StructureChangedAction` one for one. `ShipManagementViewModel` stays at 10 (D10).
`PlayerListService` swaps one parameter.

## Handlers and reload state

Each moved handler keeps its event and its line of `ScriptHandlerOrder.txt` (renamed in place), and its `HandlerRenames.txt` line takes the
new branch name (the master name stays). Classification snapshot lines rename in the same PR.

| Handler | Event (manifest line) | Home | PR | Other lines |
|---|---|---|---|---|
| `LoadSpaceSystem` | `mod_cache_bef` (60) | stay | - | `BootHandlerClassification.txt` 61 `Rerun`; `HandlerRenames.txt` 375 gains the AI part's handler (c2) |
| `ScheduleSpaceNpcAI` (new) | `mod_cache_bef` (new line 61) | AI | c2 | new `Rerun` line after 61; `HandlerRenames.txt` 375 becomes `SWLOR.Game.Server.Service.Space.LoadSpaceSystem SWLOR.Game.Server.Domain.Space.SpaceService.LoadSpaceSystem SWLOR.Game.Server.Domain.Space.SpaceNpcAIService.ScheduleSpaceNpcAI`; `SplitBootHandlerTests.ServiceSplitMasterHandlers` gains `SWLOR.Game.Server.Service.Space.LoadSpaceSystem` |
| `AssignLandingPointIds` | `mod_load` (114) | landing | c1 | `BootHandlerClassification.txt` 115 `BootOnly`; `HandlerRenames.txt` 378 (both names); `ReloadAdoption.txt` 33 (its "nothing" reason unchanged) |
| `LoadLandingPoints` | `mod_load` (115) | landing | c1 | `BootHandlerClassification.txt` 116 `Rerun`; `HandlerRenames.txt` 378 |
| `UpdateSpacePosition` | `area_enter` (186) | launch | d1 | `HandlerRenames.txt` 380 |
| `ClearTargetOnAreaExit` | `area_exit` (214) | launch | d1 | 381 |
| `CreatureDeath` | `crea_death_aft` (375) | stay | - | 387 |
| `RestoreLeashedShip` | `crea_leash_end` (401), `crea_leash_start` (404) | stay | - | 389 |
| `CreatureSpawn` | `crea_spawn_bef` (425) | stay | - | 386 |
| `ExamineShipModuleItem`, `ExamineShipItem` | `examine_bef` (571, 572) | examine | e | 383, 384 |
| `HandleShipModuleFeats` | `feat_use_bef` (587) | activation | c2 | 385 |
| `SelectTarget` | `input_atk_bef` (612) | target | e | 379 |
| `ApplyDeath` | `mod_death` (739) | death | d1 | 388 |
| `EnterServer` | `mod_enter` (785) | entry | d2 | 376; `PlayerSessionClassification.txt` 63 `LoginOnly` |
| `ExitServer` | `mod_exit` (858) | launch | d1 | 377; `PlayerSessionClassification.txt` 177 `LogoutOnly` |
| `UseShipComputer` | `ship_computer` (1129) | launch | d1 | 382 |
| `TargetSpaceObject` | `spc_target` (1151) | target | e | 390 |
| `PreventSpaceStealth` | `stlent_add_bef` (1169) | stay | - | 391 |

13 manifest lines move (c1 2, c2 1, d1 5, d2 1, e 4), 6 stay, 1 is added.

| Reload state | Kind | Home | PR | Snapshot and test lines |
|---|---|---|---|---|
| `_dockPoints` | **Adopted** | landing | c1 | `ReloadAdoption.txt` 71 renamed (re-sorted); `ReloadDigestTests` 242 lists `SpaceLandingPointService` beside `SpaceService` (still there through its carried fields) |
| `_pendingShipLaunches` | **Carried** | launch | d1 | `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Space.SpaceService")]`; `ReloadCarryHistory.txt` keeps line 57 and gains `SWLOR.Game.Server.Domain.Space.SpaceLaunchService._pendingShipLaunches`; `ReloadAdoption.txt` 135 renamed (re-sorted); `ReloadStateCarrierTests` 590 names `SpaceLaunchService`; the adopter `OnCarriedStateAdopted` and `IReloadStateAdopter` move with it, so `SpaceService` is no longer an adopter |
| `_shipClones`, `_playersInSpace` | **Carried** | stay | - | none (D3) |
| `_shipNPCs` | runtime | stay | - | none |
| `_spaceObjectInstances` | runtime | target | e | none |

Order on a reload: the bootstrap runs the `Rerun` handlers (so `LoadSpaceSystem`, `ScheduleSpaceNpcAI` and `LoadLandingPoints` have run), then
the adoption steps, then the carried state, class by class in ordinal order of full name: `SpaceLaunchService` before `SpaceService`. Both read the
one former text (`SWLOR.Game.Server.Domain.Space.SpaceService`; the reader caches it, and a field a class no longer has is skipped, the status
effect split's precedent). The launch part's adoption only schedules each check 100 ms later, after the whole adoption, so the order of the two
classes changes nothing.

## How a moved body reaches its code

Each part takes `ISpaceService space` (field `_space`) except the landing part, and the parts it calls (fields `_target`, `_recast`,
`_appearance`, `_entry`, `_exit`, `_launch`). From the scan of each moved member:

| Part | Calls and state it reaches |
|---|---|
| landing | nothing outside its members (`_dockPoints`, `_planet`, statics) |
| stat | `GetShipStatus` |
| damage | `GetShipStatus`, `_shipNPCs` (as `NpcShips`); `ClearCurrentTarget` (target) |
| activation | `GetShipStatus`, `GetFeatSlotNumber`, `IsOffensiveShipModule`, `ShipModuleFeats`, `_shipModules` (as the lookup); `GetCurrentTarget` (target); `ApplyShipModuleRecast` (recast) |
| AI | `GetShipStatus`, `ShipModuleSlotFeats.High` and `.Low` (static), `IsOffensiveShipModule`, `ApplyAutoShipRecovery`, `_shipModules`, `_shipNPCs`; `SetCurrentTarget` (target) |
| launch | `IsPlayerInSpaceMode`, `CanPlayerUseShip`, `_shipClones`, `_playersInSpace`; `ClearCurrentTarget` (target); `EnterSpaceMode` (entry); `CloneShip` (exit) |
| death | `IsPlayerInSpaceMode`, `GetShipModuleDetailByItemTag`, `ShipModuleFeats`, `_shipClones`, `_playersInSpace`; `ClearCurrentTarget`; `ClearShipModuleRecasts`; `RestoreCharacterAppearance`, `DestroyPilotClone` (appearance); `_pendingShipLaunches` (launch); `PilotReturnLocation.Clear` (static) |
| entry | `IsPlayerInSpaceMode`, `IsShipAppearance`, `HighSlotToFeat`, `LowSlotToFeat`, `ShipModuleFeats`, `_shipModules`, `_shipTypes`, `_shipClones`, `_playersInSpace`; `RestoreShipModuleRecasts`; `ClonePlayerAndSit`; `WarpPlayerInsideShip` (exit) |
| exit | `IsPlayerInSpaceMode`, `GetShipDetailByItemTag`, `ShipModuleFeats`, `_shipClones`, `_playersInSpace`; `ClearCurrentTarget`; `ClearShipModuleRecasts`; `RestoreCharacterAppearance`, `DestroyPilotClone`; `PilotReturnLocation.TryTake` (static) |
| appearance | `IsShipAppearance`; `HelmetModelRenderer.SetHeadScale` (static, Companions; P5-12k) |
| target | `GetShipStatus`, `IsPlayerInSpaceMode`, `_spaceObjects` |
| recast | `GetShipStatus`, `HighSlotToFeat`, `LowSlotToFeat`, `ShipModuleFeats`, `_shipModules` |
| examine | `GetShipModuleDetailByItemTag`, `_shipModules`, `_shipTypes` |

## Named rewrites

Every difference the token comparison finds must be one of these. "Receiver" means `X(...)` becomes `_space.X(...)` (or the named part's field).

- **c1.** stat: receiver `_space.` on `GetShipStatus`. landing: none. Callers: `StarportLayoutDefinition`, `StructureChangedAction` and the engine
  tests `Space.` -> `SpaceLandingPoint.` (scripted, `RemovedFacades.json` `members`); `StarportDockDialog` takes `ISpaceLandingPointService
  spaceLandingPoint` for `GetDockPointsByPlanet`; the ten weapon modules `Space.` -> `SpaceCombatStat.` on the four stat calls.
- **c2.** damage: `_shipNPCs[target] = targetShipStatus;` -> `_space.NpcShips[target] = targetShipStatus;` (lines 2097, 2169); receiver
  `_space.` on `GetShipStatus`, `ClearCurrentTarget`. activation: `ShipModuleFeats` -> `_space.ShipModuleFeats`; `_shipModules[k]` ->
  `_space.GetShipModuleDetailByItemTag(k)`; receiver `_space.` on `GetShipStatus`, `GetFeatSlotNumber`, `IsOffensiveShipModule`,
  `GetCurrentTarget`, `ApplyShipModuleRecast`; cut D5 (one call in place of lines 1585-1626, which become `FireShipModule`'s body). AI:
  `_shipNPCs` -> `_space.NpcShips` (lines 2324-2332); `_shipModules[k]` -> lookup; receiver `_space.` on `GetShipStatus`,
  `IsOffensiveShipModule`, `ApplyAutoShipRecovery`, `SetCurrentTarget`; `HighSlotFeat` and `LowSlotFeat` -> `ShipModuleSlotFeats.High` and
  `ShipModuleSlotFeats.Low`, a new static helper in `Domain/Space` (two pure slot-to-feat formulas, no service, no state: the D7 form), which
  `HighSlotToFeat` and `LowSlotToFeat` on the stay also call. The two NPC `Select` lambdas keep calling static methods, so they capture nothing
  and stay cached (a call through `_space` would not compile on a static method, and an instance method would make both lambdas capture); line 140 of `LoadSpaceSystem` becomes the body of
  `ScheduleSpaceNpcAI` (D6). Callers: the ten weapon modules `Space.` -> `SpaceDamage.` on the damage calls; engine tests on
  `ActivateShipModule`, `ApplyShipDamage`, `ApplyHullDamage`.
- **d1.** launch: `_shipClones` -> `_space.ShipClones`, `_playersInSpace` -> `_space.PlayersInSpace`; receiver `_space.` on
  `IsPlayerInSpaceMode`, `CanPlayerUseShip`, `EnterSpaceMode`, `CloneShip`, `ClearCurrentTarget`. death: `_pendingShipLaunches.Remove(creature);`
  -> `_launch.ForgetPendingLaunch(creature);` (line 2204); `_shipClones`, `_playersInSpace` as in launch; `ShipModuleFeats` ->
  `_space.ShipModuleFeats`; receiver `_space.` on `IsPlayerInSpaceMode`, `GetShipModuleDetailByItemTag`, `ClearCurrentTarget`,
  `ClearShipModuleRecasts`, `RestoreCharacterAppearance`, `DestroyPilotClone`. Callers: `PropertyExitDialog` takes `ISpaceLaunchService`; engine
  tests; `ShipLaunchEngineTests.PendingLaunches` reads `typeof(SpaceLaunchService)` from `SpaceLaunch`.
- **d2.** entry: `_shipModules[k]` -> lookup, `_shipTypes[k]` -> `_space.GetShipDetailByItemTag(k)`, `_shipClones`, `_playersInSpace`,
  `ShipModuleFeats` as above; receiver `_space.` on `IsPlayerInSpaceMode`, `IsShipAppearance`, `HighSlotToFeat`, `LowSlotToFeat`,
  `RestoreShipModuleRecasts`; `_appearance.ClonePlayerAndSit`, `_exit.WarpPlayerInsideShip`. exit: as above for `_shipClones`,
  `_playersInSpace`, `ShipModuleFeats`; receiver `_space.` on `IsPlayerInSpaceMode`, `GetShipDetailByItemTag`, `ClearShipModuleRecasts`,
  `ClearCurrentTarget`; `_appearance.` on `RestoreCharacterAppearance`, `DestroyPilotClone`. appearance: receiver `_space.` on
  `IsShipAppearance`. Repointed: launch `_space.EnterSpaceMode` -> `_entry.`, `_space.CloneShip` -> `_exit.`; death `_space.RestoreCharacterAppearance`,
  `_space.DestroyPilotClone` -> `_appearance.`. Callers: `StarportDockDialog` swaps `ISpaceService` for `ISpaceExitService`; `SpaceChatCommand`
  `Space.WarpPlayerInsideShip` -> `SpaceExit.`; `PlayerListService` `Lazy<ISpaceService> space` -> `ISpaceModeQuery spaceMode` and
  `_space.Value.IsPlayerInSpaceMode` -> `_spaceMode.IsPlayerInSpaceMode` (lines 468, 477).
- **e.** target: receiver `_space.` on `GetShipStatus`, `IsPlayerInSpaceMode`; `_spaceObjects.ContainsKey(tag)` ->
  `_space.IsRegisteredSpaceObject(tag)` (line 2544). recast: `_shipModules.TryGetValue(k, out var detail)` -> `_space.TryGetShipModuleDetail(k,
  out var detail)` (lines 2731, 2752); `ShipModuleFeats` -> `_space.ShipModuleFeats`; receiver `_space.` on `GetShipStatus`, `HighSlotToFeat`,
  `LowSlotToFeat`. examine: `_shipModules.ContainsKey(k)` -> `_space.IsRegisteredShipModule(k)` (1417), `_shipTypes.ContainsKey(k)` ->
  `_space.IsRegisteredShip(k)` (1452), `_shipTypes[k]` -> `_space.GetShipDetailByItemTag(k)` (1453); receiver `_space.` on
  `GetShipModuleDetailByItemTag`. Repointed in seven parts: `_space.` -> `_target.` on `SetCurrentTarget`, `GetCurrentTarget`,
  `ClearCurrentTarget` (damage, activation, AI, launch, exit, death) and `_space.` -> `_recast.` on `ApplyShipModuleRecast`,
  `RestoreShipModuleRecasts`, `ClearShipModuleRecasts` (activation, entry, exit, death). Callers: `TargetStatusViewModel` `Space.GetCurrentTarget`
  -> `SpaceTarget.`; `ExamineItemViewModel` `Space.ApplyExamineDetails` -> `SpaceExamine.`; engine tests.

## Tests

- **Source readers.** **P5-6b** adds `SpaceSource` (Tests/Support, the `UsePerkFeatSource` and `CharacterCompanionsSource` form): a homes table
  with one key per `SpaceService` member, each home `Domain/Space/SpaceService.cs` today; it finds a member in any of its homes and drops the
  receivers the moves change in code only (`_space.`, `_target.`, `_recast.`, `_appearance.`, `_entry.`, `_exit.`, `_launch.`, the new
  properties' names, `GameServices.`). b repoints the body readers receiver-free and shows each needle matches at the base:
  `PropertyOnDemandLoadingTests` (242: the `RegisterLandingPoint`, `RemoveLandingPointByPropertyId` and `PerformEmergencyExit` bodies) and
  `PlayerFacingNameBroadcastTests` (329: the pilot stand-in's `CopyObject` and `SetName(copy, "Pilot")`). The readers keyed by file name change in
  the PR that moves their member: `PlayerFacingNameBroadcastTests` 17 and `CreditChargeContextTests` 23 (d2, `SpacePilotAppearanceService.cs`),
  `CraftingStyleStatusEffectTests` 204 (d2, `SpaceEntryService.cs`), `PlayerMessageAuditTests` 52 (c2 the damage and activation files, d1 the
  launch and death files). Later PRs add part files to the homes and edit no needle.
- **Unit tests that call moved members** follow the receivers in the PR that moves the member, with fixture properties read from the container
  (P5-12 D5, owner decision 9). `SpaceServiceTests`: the 11 landing tests become `SpaceLandingPointServiceTests` (c1); the launch adoption test
  and its `LaunchRecordingSpace` double (overriding `ScheduleShipLaunchCheck`) become `SpaceLaunchServiceTests` on `SpaceLaunchService` (d1); the
  slot, feat and registry tests stay. `NewSpace()` (19 named arguments) and `SpaceModeQueryTests` line 73 lose the moved services each PR.
  `ShipModuleDescriptionTests` moves to the examine part (e); `SupportCombatPointTests` is unchanged (the `Restore*` members stay).
  `PlayerListServiceTests.TestableService` passes an `ISpaceModeQuery` double in place of `FacadeForwarder.LazyFor<ISpaceService>()` (d2).
  `ReloadStateCarrierTests` 590 and `ReloadDigestTests` 242 as "Handlers and reload state".
- **New tests.** b: `SpaceSource`; call-order transcripts recorded at the base through the engine fake for `ActivateShipModule` (a module that
  fires, and each refusal) and `ApplyDeath` (a pilot in space, a pilot whose launch is pending), the P5-16u5 form. c1: the landing part
  fixture. c2: `ScheduleSpaceNpcAI` schedules one repeating item per run; the activation transcript equals the base after cut D5. d1: the
  adoption on the launch part; `ForgetPendingLaunch`; a carried text written under `SWLOR.Game.Server.Domain.Space.SpaceService` fills both
  `SpaceService` and `SpaceLaunchService` (the `CarriedFrom/CarriedFromRightPart.cs` form); the death transcript equals the base. d2:
  `PlayerListService` answers "in space" through the query; the death transcript again (its receivers change). e: the death and activation
  transcripts again. Every PR: `ConvertedServiceContainerTests` lists the new parts with their `GameServices` properties.
- **Coverage:** `tools/Refactor/check_coverage.py` per PR; `Domain/Space` floor 20 (`CoverageFloors.json`).
- **Unit filters** (`FullyQualifiedName~`), always: `SpaceService`, `SpaceSource`, `SpaceModeQuery`, `ConvertedService`, `LazyDependencyCycle`,
  `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerSessionClassification`, `HandlerRename`, `SplitBootHandler`, `ReloadHooks`,
  `ReloadStateCarrier`, `ReloadAdoption`, `ReloadCarryHistory`, `ReloadDigest`, `PlayerMessageAudit`, `GameServicesAllocation`;
  `SWLOR.Architecture.Tests` with the baselines regenerated (`SWLOR_UPDATE_SNAPSHOTS=1`, every changed line explained);
  `SWLOR.Game.Server.CharacterizationTests` with no expectation changed. Per PR as well: b every reader file; c1 `SpaceLandingPoint`,
  `PropertyOnDemandLoading`, `ShipModuleRangeRule`; c2 `SupportCombatPoint`, `ShipModuleRangeRule`; d1 `SpaceLaunch`, `PropertyOnDemandLoading`,
  `PlayerFacingNameBroadcast`; d2 `PlayerFacingNameBroadcast`, `CraftingStyleStatusEffect`, `CreditChargeContext`, `PlayerListService`,
  `CommunicationService`, `PerformanceService`; e `ShipModuleDescription`, `PlayerMarketService`. A filter that matches no test is reported in
  the PR, not dropped.
- **Roslyn token comparison** of every moved member, old against new, with modifiers, receivers and the namespace ignored; every difference is a
  row of "Named rewrites".
- **CombatSim and CraftSim:** not run. Neither reaches a space type (`SWLOR.CombatSim` simulates ground combat and names no `Domain/Space` type);
  each PR says so.
- **Engine tests, base against head** (both entries, `-Entry host` and `-Entry native`; the same module and haks; per-test outcomes identical):

| PR | Engine categories |
|---|---|
| b | none (tests only; the transcripts are unit tests) |
| c1 | `StarshipDockReturn`, `SupportXP`, `SpaceModuleRange`, `SpaceNPCAI` (the stat calls fire inside module activations), `Characterization` |
| c2 | `SupportXP`, `SpaceModuleRange`, `SpaceRecast`, `SpaceNPCAI`, `StripMiner`, `Characterization` |
| d1 | `ShipLaunch`, `SpaceRecast`, `ShipManagement`, `StarshipDockReturn`, `Characterization` |
| d2 | `ShipLaunch`, `HitPointLimit`, `StarshipDockReturn`, `Characterization` |
| e | `ShipModuleExamine`, `SpaceRecast`, `SpaceNPCAI`, `SpaceModuleRange`, `ShipLaunch`, `Characterization` |

- **Hot reload check** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`) on every PR that
  moves a handler or reload state; b skips it (tests only) with that reason.
- **Cross-build reload** (c1 and d1, the two PRs that move reload state): the same-build check above cannot see a renamed key, so each also
  boots the base build and reloads the head build once (`SWLOR.CLI --reload` with the head's published build, the #3708 forced-failure
  procedure). Moved fields are compared under their former identity, `SpaceService.<field>` at the base against `<new class>.<field>` at the
  head: d1's carried `_pendingShipLaunches` is read through `[ReloadCarriedFrom]` (`ReloadCarryHistoryTests` pins the old key), so a launch
  pending at the base build still enters space mode after the reload; c1's `_dockPoints` is adopted, not carried (it is rebuilt by
  `AdoptLandingPoint` from the starport properties), so the check compares each planet's dock list after the reload with the base boot's.
  The reload digest snapshots name the class, so the PR regenerates them and lists each moved field as `old class.field -> new class.field`
  with an equal value hash.

| PR | Reload scenario |
|---|---|
| c1 | The two `mod_load` handlers and the adopted `_dockPoints` change class: after each reload a planet's dock list equals the boot's (the rerun `LoadLandingPoints` registers the waypoints, the property adoption's `AdoptLandingPoint` the starport docks). |
| c2 | The new `Rerun` handler: after each reload exactly one NPC AI tick and one recovery tick a second. NPC ship state is runtime state and is lost on reload (`MaintainabilityRefactorHotReload.md`; the spawn handler does not replay for existing creatures), so after each reload the scenario spawns and registers a fresh NPC ship and checks that it engages a ship in range once per second, not twice and not never. |
| d1 | The carried `_pendingShipLaunches` and its adopter change class: a reload while a launch is pending still enters space mode on arrival, and a launch that never starts still expires; a reload from a build before d1 reads the old key (`ReloadCarriedFrom`); a pilot in space keeps the ship clone and the in-space registry (unchanged keys); the `mod_exit` session handler and `ApplyDeath` after a reload. |
| d2 | The `mod_enter` session handler (`LoginOnly`: a reload does not rerun it) with a player in space (`HotReloadPlayers`); the player list's in-space marker after a reload (the query, D8). |
| e | The target and examine handlers move and `_spaceObjectInstances` (runtime) changes class: targeting an NPC ship and a space object after a reload, the target window refreshes. |

- **Client evidence**, one NWN client at the base and at the head, same module, haks, character and steps, no waivers (the owner rule, which
  replaced the branch's old per-PR waiver; see owner decision 4 in `MaintainabilityRefactorPlan.md`); a second client where a
  scene needs an observer (damage messages reach players within 10 m). Message kinds and counts match; random numbers are compared by range. b has
  no in-game surface and says so in the handoff.

| PR | Methods | Client scene |
|---|---|---|
| c1 | landing members; the stat members | At a starport, the dock terminal lists the same landing points (`GetDockPointsByPlanet`) and landing works. In a player city, placing a starport adds its dock to the list and removing it takes the dock away (`RegisterLandingPoint`, `AdoptLandingPoint`, `RemoveLandingPoint`, `RemoveLandingPointByPropertyId`). In space, firing a laser at an NPC ship: the hit or miss line and damage in the combat log (`CalculateChanceToHit`, `GetShipAttack`, `GetShipDefense`, `GetAttackStat`). |
| c2 | `HandleShipModuleFeats`, `ActivateShipModule`, `FireShipModule`, damage members, AI members | A weapon module from the hotbar: capacitor drops, the module and global recast show, the target's shield then hull drop, the observer within 10 m gets the damage message (`NotifyShipDamage`); each refusal (no target, out of range, not enough capacitor, recast) shows its message; an NPC ship engages, keeps its distance and fires back; an NPC ship is destroyed; a missile module's hull damage (`ApplyHullDamage`). |
| d1 | launch members, `ExitServer`, death members | Launch from the ship computer: the jump, arrival in space mode, the six refusal messages (one each); a launch abandoned until it expires (the `CheckShipLaunch` message); emergency exit from a ship interior (`PerformEmergencyExit`); dying in space (the death message, respawn, the clone gone); logging out in space (the ship clone stays) and back in; entering and leaving an area while targeting (`UpdateSpacePosition`, `ClearTargetOnAreaExit`). |
| d2 | entry, exit and appearance members, `EnterServer` | Entering space: the ship appearance, the pilot stand-in seated (named "Pilot"), the module feats on the hotbar, the TLK strings. Docking at a starport: the character's appearance, tints and head scale back, the stand-in gone, the ship clone placed. Logging in while in space (`EnterServer` lands the player inside the ship); the `/space` chat command (`WarpPlayerInsideShip`); the player list's in-space marker. |
| e | target, recast and examine members | Clicking an NPC ship (`SelectTarget`): the target window (`GetCurrentTarget`); targeting a space object (`TargetSpaceObject`); examining a ship module item and a ship item (both `examine_bef` handlers, `ApplyExamineDetails`); a module's recast after firing, after docking and relaunching (`RestoreShipModuleRecasts`) and cleared at exit (`ClearShipModuleRecasts`). |

## Order

One pull request per row; one Sonnet agent builds and proves each, an Opus agent reviews (the Phase 5 row). Lines are member lines moved.

| PR | Contents | Moved lines | Other files touched | Waits for |
|---|---|---:|---|---|
| P5-6a | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - |
| P5-6b | Test groundwork: `SpaceSource`, the two body readers repointed, the transcripts. No production code | 0 | tests only | a; owner decision 5 (the other splits first) |
| P5-6c1 | The landing part (D4) and the combat stat part | 355 | `StarportDockDialog.cs`, `StarportLayoutDefinition.cs`, `StructureChangedAction.cs`, the ten weapon modules, `StarshipDockReturnEngineTests.cs`, `SpaceServiceTests.cs`, `ReloadDigestTests.cs` | b |
| P5-6c2 | The damage, activation (cut D5) and NPC AI (D6) parts; `NpcShips`; the c2 promotions | 514 | the ten weapon modules, `SplitBootHandlerTests.cs`, `PlayerMessageAuditTests.cs`, `ShipSupportCombatPointEngineTests.cs`, `SpaceModuleRangeEngineTests.cs`, `SpaceRecastEngineTests.cs`, `SpaceNPCShipLeashEngineTests.cs` | c1 |
| P5-6d1 | The launch part with the carried launches and the adopter (D3), the death part; `ForgetPendingLaunch`, `ShipClones`, `PlayersInSpace` | 420 | `PropertyExitDialog.cs`, `PlayerMessageAuditTests.cs`, `ReloadStateCarrierTests.cs`, `ShipLaunchEngineTests.cs`, `SpaceRecastEngineTests.cs` | c2 |
| P5-6d2 | The entry, exit and pilot appearance parts; receivers in launch and death; `PlayerListService` (D8) | 365 | `StarportDockDialog.cs`, `SpaceChatCommand.cs`, `PlayerListService.cs`, `PlayerListServiceTests.cs`, `PlayerFacingNameBroadcastTests.cs`, `CraftingStyleStatusEffectTests.cs`, `CreditChargeContextTests.cs`, `HitPointLimitEngineTests.cs`, `ShipLaunchEngineTests.cs` | d1 |
| P5-6e | The target, recast and examine parts; `TryGetShipModuleDetail`, `IsRegisteredSpaceObject`; receivers in seven parts; close-out (this guide's Progress, stale comments in this map's files) | 241 | `TargetStatusViewModel.cs`, `ExamineItemViewModel.cs`, `ShipModuleDescriptionTests.cs`, `ShipModuleExamineEngineTests.cs`, `SpaceRecastEngineTests.cs` | d2 |

Every PR from c1 edits `SpaceService.cs` (it deletes what it moves), `ISpaceService.cs`, `ServiceRegistrations.cs`, `GameServices.Space.cs`,
`ConvertedServices.json`, `RemovedFacades.json`, the `SpaceSource` homes table and the baselines; every one also `ScriptHandlerOrder.txt`,
`HandlerRenames.txt` and the classification and reload snapshots it names in "Handlers and reload state".

**Lanes.** The P5-6 PRs run in series: every one from c1 deletes from `SpaceService.cs` and `ISpaceService.cs` and regenerates the same
baselines, so no two can share a lane. b changes tests only and may run beside any item that edits none of its reader files. Beside the chain
runs any item that touches none of its files (no P5-6 PR edits `ShipManagementViewModel.cs`, `ItemService.cs` or a droid file). **Unblocks:**
P5-12k after d2 (it edits the pilot appearance part, which e does not touch; it starts after e, or beside e when its diff and e's share no file,
checked when it starts); P5-12p after e ("Waiting items").

### Baseline lines each PR changes

- **`LargeTypes.txt` 14** (`SpaceService`): c1 about 2,394; c2 about 1,857; d1 about 1,426; d2 about 1,033; e removed (about 780). Each PR writes
  the measured value; the line goes in the first PR whose measure is under 1,000.
- **`ServicesPerType.txt` 16** (`SpaceService | 19`): c1 17, c2 12, d1 removed (10). No caller gains a line ("Limits").
- **`LongMethods.txt` 13** (`ActivateShipModule | 155`): removed in c2 (cut D5).
- **`DeferredResolution.txt` 30** (`PlayerListService.cs -> Space (down) | 1`): removed in d2 (D8).
- **`StaticLookups.txt`:** no count changes: every rewritten lookup is one for one (`Space.X` -> `Space<Job>.X`) in the lines of the ten weapon
  modules (937-954), `StarportLayoutDefinition.cs` (891), `StructureChangedAction.cs` (515), `SpaceChatCommand.cs` (724),
  `ExamineItemViewModel.cs` (775), `TargetStatusViewModel.cs` (829) and the engine tests (115, 212, 214, 215, 222 to 225); a PR that finds a
  changed count explains it.
- **`UpwardEdges.txt`, `DomainCycles.txt`:** unchanged (line 29 and line 25 stay `World -> Space`; P5-12p removes them).
- **Edge records** (`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`; member counts are information only): no edge appears or disappears;
  counts change where callers name the part interfaces (`Feature/DialogDefinition -> Domain/Space`, `Domain/Social -> Domain/Space` in d2,
  `Feature/GuiDefinition -> Domain/Space`, `Feature/ChatCommandDefinition -> Domain/Space`, `Domain/World -> Domain/Space`) and where the parts
  name Foundation and Platform types.
- **`PlayerMessageAudit.json`:** c2 re-keys 9 rows (activation 7, damage 2), d1 8 (launch 7, death 1); text and kinds unchanged.

## Conflicts

- **P5-12k** (renderers, the `HeadScaleAppearance` fold). `RestoreCharacterAppearance` calls `HelmetModelRenderer.SetHeadScale` (line 1203); k
  gives its home the Character port `IHeadScaleAppearance`. It waits for **P5-6d2** and edits `SpacePilotAppearanceService` (3 -> 4 services).
- **P5-12p** (`SpaceObjectBuilder`'s checks, `StructureChangedAction`). Its World port `ILandingPointRemoval` (`RemoveLandingPoint`,
  `RemoveLandingPointByPropertyId`) is answered by **`SpaceLandingPointService`** (from c1, whose interface extends the port), and
  `SpaceObjectBuilder`'s two checks (`IsRegisteredShipModule`, `GetShipModuleDetailByItemTag`) go to **`SpaceService`**, which every P5-6 PR edits.
  It waits for **P5-6e**.
- **P5-16** (`ShipManagementViewModel`, `ShipManagementDefinition.BuildWindow`), after the space revamp. No P5-6 PR edits either (D10); the view
  model's calls reach stay members and `MaxRegisteredShips` stays on `SpaceService`. When P5-16 splits the view model it takes the stay-part (or
  the fitting part D10 names) by constructor.
- **P5-9** (`ItemService`), **P5-10** (done). No shared file: `SpaceService` takes neither `IItemService` nor a droid service.
- **P5-14.** The parts' `GameServices` properties keep the content and engine-test call text until P5-14 converts content and deletes
  `GameServices`; they are its rows like every part's.
- **P5-15.** d2 removes `PlayerListService`'s `Lazy<ISpaceService>`, one row of P5-15's list; no other `Lazy<>` changes need (measured).
- **The space revamp** ("Space revamp port"). Not on master; until it lands the daily sync brings no revamp code.
- **Master.** 24 master commits touched the space files since 2026-10-01, 5 since 2026-11-01 (#2873, #3263, #3352, #3534, #3691; the last,
  `07b1d7993b` on 2026-12-05, added the pilot return location and is synced). A sync during the chain ports by "Master porting".

## Master porting

From the PR that moves a member, the daily sync ports master's edits to it by hand into the file this table names, with a Port log row in the
status file's form: `| <master sha> (#<PR>) | Service/Space.cs (<member>) | Domain/Space/<Part>.cs (<member>) | #<sync PR> |`. Master's callers of
a moved public member are rewritten by `Apply-FacadeRemoval.ps1` from the `Space` entry's `members` in `RemovedFacades.json`; a master logic file
that calls one is ported by hand as for every converted service.

| Master member or region (`Service/Space.cs`, `Service/SpaceModuleRecast.cs`) | Branch file after P5-6 |
|---|---|
| the catalog, `LoadSpaceSystem` (but its AI schedule line), the loads, lookups and `Is*` checks, slots, `IsPlayerInSpaceMode`, `IsShipAppearance`, ship status, `Restore*`/`Reduce*`, `CreatureSpawn`, `CreatureDeath`, `RestoreLeashedShip`, `CanShipFire`, `IsOffensiveShipModule`, recovery, fitting (`CanPlayerUseShip`, `CanPlayerUseShipModule`, `GetModuleBonus`, `GetShipBonuses`), `PreventSpaceStealth` | `SpaceService.cs` |
| `LoadSpaceSystem`'s `ScheduleRepeating(ProcessSpaceNPCAI, ...)` line | `SpaceNpcAIService.cs` (`ScheduleSpaceNpcAI`) |
| `LoadLandingPoints`, `RegisterLandingPoint`, `RemoveLandingPoint`, `RemoveLandingPointByPropertyId`, `GetDockPointsByPlanet` | `SpaceLandingPointService.cs` |
| `CalculateChanceToHit`, `GetShipAccuracy`, `GetShipEvasion`, `GetShipAttack`, `GetShipDefense`, `GetAttackStat` | `SpaceCombatStatService.cs` |
| `ApplyShipDamage`, `ApplyHullDamage`, `NotifyShipDamage` | `SpaceDamageService.cs` |
| `HandleShipModuleFeats`, `ActivateShipModule` (lines from "Validation succeeded" on: `FireShipModule`) | `SpaceModuleActivationService.cs` |
| `ProcessSpaceNPCAI`, `HasEnemyShipWithin`, `CanNPCFireShipModule`, `GetShipModuleMaxDistance` | `SpaceNpcAIService.cs` |
| `UseShipComputer`, `TryCompleteShipLaunch`, `CheckShipLaunch`, `UpdateSpacePosition`, `ClearTargetOnAreaExit`, `ExitServer`, `PerformEmergencyExit` | `SpaceLaunchService.cs` |
| `ApplyDeath` | `SpaceDeathService.cs` |
| `EnterServer`, `ReloadPlayerTlkStrings`, `EnterSpaceMode`, `ApplyShipModuleFeat` | `SpaceEntryService.cs` |
| `WarpPlayerInsideShip`, `ExitSpaceMode`, `CloneShip` | `SpaceExitService.cs` |
| `ClearPilotReturnLocation` and the inline return-location reads | `PilotReturnLocation.cs` |
| `ClonePlayerAndSit`, `RestoreCharacterAppearance`, `DestroyPilotClone` | `SpacePilotAppearanceService.cs` |
| `SetCurrentTarget`, `GetCurrentTarget`, `ClearCurrentTarget`, `SelectTarget`, `TargetSpaceObject` | `SpaceTargetService.cs` |
| `Service/SpaceModuleRecast.cs` (all) | `SpaceModuleRecastService.cs` |
| the examine members | `SpaceExamineService.cs` |

## Space revamp port

`origin/feature/space-revamp` (`5895a5f9f2`, 1,022 commits not on master) changes 258 space files (+28,178 -748): 245 added, 13 modified. It
keeps master's static `Space` class and its member names, grows `Service/Space.cs` from 2,531 to 3,213 lines, spreads new systems over 35
partial files of `Space` (15,520 lines with `Space.cs`) and adds nine static service classes and many rule and record types under
`Service/SpaceService/`. When it reaches master, the sync ports it member by member into these parts (`Service/Space.cs` line ranges at the
revamp head; "same" means no change to the master member):

| Part | Master members and where the revamp has them | Revamp-only code in `Space.cs` that lands here |
|---|---|---|
| `SpaceService` | catalog fields and `ShipModuleFeats` (31-52, same); `LoadSpaceSystem` (57-76, +3), `LoadShips` (239-268, +5), `LoadShipModules`, `LoadShipEnemies`, the lookups (270-398, same but `IsStarshipAmmo` +1 -1); slots (835-909, same); `IsPlayerInSpaceMode` (951-964), `IsShipAppearance` (1191-1199), same; `ApplyAutoShipRecovery` (1811-1858, +30 -8), `PlayerShipRecovery` (same); `Restore*`/`Reduce*` (1882-1964; `RestoreShield` +3 -2, `ReduceHull` +1 -1); `CreatureSpawn` (1966-1994, +10 -52), `CreatureDeath` (+3), `GetShipStatus` (same), `CanShipFire` (same), `RestoreLeashedShip` (+2), `IsOffensiveShipModule` (+1 -9); fitting: `CanPlayerUseShip` (1362-1378, +6 -18), `GetModuleBonus` (3175-3193, same), `GetShipBonuses` (3195-3210, +1 -43); gone: `CanPlayerUseShipModule`, `PreventSpaceStealth` | `_npcPresets`, `GetShipAppearance`, `MidSlotToFeat`, `MidFeatToSlot`, `GetShipShieldRegenPerSecond`, `GetShipCapacitorRegenPerSecond`, `GetPilotModules`, `GetShipSkillRequirementError`; `RedirectSpaceStealth` on `stlent_add_bef` in place of `PreventSpaceStealth` (the revamp's `SpaceRevampPlan.md`, line 1837) |
| `SpaceLandingPointService` | `_dockPoints` (50), `LoadLandingPoints` (117-134), `RegisterLandingPoint` (136-179), `RemoveLandingPoint` (181-201), `RemoveLandingPointByPropertyId` (203-224), `GetDockPointsByPlanet` (226-237), all same | - |
| `SpaceCombatStatService` | `GetShipAccuracy` (2094-2123, +17 -17), `GetShipEvasion` (2125-2143, +11 -17), `GetShipAttack` (2145-2168, +10 -15), `GetShipDefense` (2170-2187, +10 -15); gone: `CalculateChanceToHit`, `GetAttackStat` | `IsPlayerPilot`, `GetNpcLevel`, `GetPilotScore`, `GetNpcLevelBonus`, `NormalizeShipSize`, `GetShipCriticalRate`, `GetDamageAttribute`, `GetShipResistanceType`, `RollWeaponShot` (205 lines: the port cuts it), `ResolveWeaponShot` |
| `SpaceDamageService` | `ShipDamageMessageRange` (55), `ApplyShipDamage` (2615-2626, +1 -76: now a wrapper), `ApplyHullDamage` (2779-2876, +24 -1), `NotifyShipDamage` (3054-3067, same) | the new `ApplyShipDamage` overload (150 lines, at the limit), `CompleteWeaponShot` (97), `DestroyShipIfStillWrecked`, `ApplyConsumedRiders`, `FindPendingRiders` |
| `SpaceModuleActivationService` | `HandleShipModuleFeats` (1497-1505, same), `ActivateShipModule` (1507-1521, +4 -129: now a wrapper) | `ActivateShipModuleCore` (287 lines: the port cuts it at the D5 boundary into `FireShipModule`, which `SpaceToggles.FireShipModule` also is) |
| `SpaceNpcAIService` | `NPCShipKeepDistance` (54), `ProcessSpaceNPCAI` (2879-3000, +40 -46), `HasEnemyShipWithin` (+1), `CanNPCFireShipModule` (+1 -1), `GetShipModuleMaxDistance` (same) | - |
| `SpaceLaunchService` | `_pendingShipLaunches` (48), `ExitServer` (90-115, +12), both `UpdateSpacePosition` (504-539, same), `ClearTargetOnAreaExit` (541-557, +3 -1), `UseShipComputer` (559-603, +18 -68), `TryCompleteShipLaunch` (771-791, +5), `CheckShipLaunch` (793-833, +1 -1), `PerformEmergencyExit` (3121-3173, +2) | `IsShipComputer`, `TakeShipControls` (127), `BeginShipLaunch` (30), `IsShipLaunchPending` |
| `SpaceDeathService` | both `ApplyDeath` -> `SpaceDeath.cs` 39-217 (+136 -3, +84 -40) | the rest of `SpaceDeath.cs` (408 lines in all) |
| `SpaceEntryService` | `EnterServer` (78-88, +4), `ReloadPlayerTlkStrings` (925-949, +2), `EnterSpaceMode` (966-1083, +31 -36), `ApplyShipModuleFeat` (1171-1189, same) | `RemoveCrewSlotsFromHotBar` |
| `SpaceExitService` | `WarpPlayerInsideShip` (1085-1111, +4), `ExitSpaceMode` (1231-1306, +19), `CloneShip` (1308-1349, +1 -1) | - |
| `SpacePilotAppearanceService` | `ClonePlayerAndSit` (1123-1169, +14 -2), `RestoreCharacterAppearance` (1201-1229, same), `DestroyPilotClone` (1351-1360, same) | `StandInPoseSeconds` |
| `SpaceTargetService` | `_spaceObjectInstances` (39), `SetCurrentTarget` (406-424, +1), `GetCurrentTarget` (426-440, +3), `ClearCurrentTarget` (442-460, same), `SelectTarget` (462-502, +8 -1), `TargetSpaceObject` (3087-3119, same) | - |
| `SpaceModuleRecastService` | `SpaceModuleRecast.cs` (84 lines): `ModuleRecastSlots` (24-33, +5 -3), `ApplyShipModuleRecast` (35-54, +5 -3), `RestoreShipModuleRecasts` (56-69, +4 -3), `ClearShipModuleRecasts` (71-82, same) | - |
| `SpaceExamineService` | `ExamineShipModuleItem` (1446-1453, same), `ApplyExamineDetails` (1455-1461, -1), `BuildShipModuleDescription` (1463-1474, same), `ApplyShipModuleExamineDetails` (1476-1495, +3 -7); gone: `ExamineShipItem`, `ApplyShipExamineDetails` | - |
| `PilotReturnLocation` | `ClearPilotReturnLocation` (1113-1118, same) | - |

Branch-only members have no revamp counterpart and stay as they are: `AssignLandingPointIds`, `AdoptLandingPoint`, `GetDockWaypoints`,
`OnCarriedStateAdopted`, `ScheduleShipLaunchCheck`, `ShipModuleSlotFeats` (was `HighSlotFeat` and `LowSlotFeat`), and this map's new members.

The revamp's own files follow its seams: each becomes a part of `Space` named after the file (`Space<File>Service`, D1 form), above the
parts it calls, unless the table above names its home.

| Revamp file (lines) | Home at the port |
|---|---|
| `SpaceDeath.cs` (408), `SpaceModuleRecast.cs` (84) | the death and recast parts (above) |
| `SpaceToggles.cs` (599), `SpaceToggleControls.cs` (148) | a toggle part above the activation part; its `FireShipModule` meets D5's |
| `SpaceDerelicts.cs` (1,144), `SpaceIncursions.cs` (1,000) | own parts, each cut at the port (over or at the line limit) |
| `SpaceCrewStations.cs` (928), `SpaceRiftRuns.cs` (861), `SpaceDocking.cs` (823, ship-to-ship docking), `SpaceSlicing.cs` (750), `SpaceDroidCrew.cs` (744) | own parts; the three over 800 lines get a cut when measured (aim well under 1,000) |
| `SpaceCloak.cs` (461), `SpaceNpcRoles.cs` (456), `SpaceShipItemMoves.cs` (413), `SpaceSignatureJump.cs` (340), `SpaceRifts.cs` (324), `SpaceScanning.cs` (322), `SpaceElectronicWarfare.cs` (271), `SpaceScanSites.cs` (254), `SpaceCapitalBattles.cs` (211), `SpaceHazards.cs` (167), `SpaceWrecks.cs` (161), `SpacePowerRouting.cs` (148), `SpaceWildSpace.cs` (146), `SpacePvp.cs` (132), `SpaceStatuses.cs` (128), `SpaceAccess.cs` (125), `SpaceAchievements.cs` (125), `SpaceHullDesigns.cs` (113), `SpaceDmTools.cs` (107), `SpaceThreat.cs` (98), `SpaceRevamp.cs` (95), `SpaceStances.cs` (92), `SpaceStarlanes.cs` (80), `SpaceHullAuras.cs` (49) | own parts, or folded into the part that is their only caller when under about 150 lines (measured at the port) |
| `SpaceAbilities.cs` (485), `SpaceAuras.cs` (300), `SpaceCommand.cs` (279), `SpaceOrdnance.cs` (212), `SpaceHud.cs` (183), `SpaceBulwark.cs` (180), `SpaceSustainedFire.cs` (133), `SpaceHostileAbilityRewards.cs` (68), `SpaceWeaponCycles.cs` (43) | converted like any new master service class (the Phase 2 conversion rules), each its own service |
| rule and record types under `Service/SpaceService/` (`SpaceCombatMath` 313, `SpaceCrew` 367, the `*Rules`, `*Tuning` and record types) | stay static where they reach no service and hold no state (P5-12 D4); the port measures each |

The port needs its own map revision: the death part at 9 services today will meet the revamp's wreck, threat and reward calls, and three
methods arrive over 150 lines (`ActivateShipModuleCore` 287, `RollWeaponShot` 205, the new `ApplyShipDamage` overload at 150).

## Waiting items

- **P5-12k** waits for **P5-6d2**: the part is `SpacePilotAppearanceService` (`RestoreCharacterAppearance`'s `HelmetModelRenderer.SetHeadScale`
  call becomes a call on `IHeadScaleAppearance`, 3 -> 4 services).
- **P5-12p** waits for **P5-6e**: the parts are `SpaceLandingPointService` (implements `ILandingPointRemoval`, from c1) and `SpaceService`
  (`SpaceObjectBuilder`'s two checks; the stay-part is edited by every P5-6 PR through e).

## Settled questions

1. **Thirteen parts and a stay-part** (D1), each with one job, all in `Domain/Space`.
2. **Order top-down** (D2), with temporary public members on `ISpaceService` instead of any port.
3. **Carried state** (D3): the pilot registries stay with the stay-part (keys unchanged), the pending launches move with their adopter.
4. **The NPC AI timer** (D6): a `Rerun` handler on the AI part, not a listener.
5. **One method cut** (D5), named and bounded by the revamp's `FireShipModule`.
6. **`PilotReturnLocation`** stays static (D7).
7. **`PlayerListService`** takes `ISpaceModeQuery` in d2 (D8).
8. **The fitting rules stay** until P5-16 (D10), so `ShipManagementViewModel` stays at 10 services.
9. **Session handlers**: `ExitServer` with launch, `EnterServer` with entry (C4).

## Open questions for the owner

1. **Run P5-6 before or after the revamp reaches master?** Recommendation: run it when its turn comes (owner decision 5), not wait. The revamp
   keeps master's member names, so the port follows the table above member by member, and its own files become parts beside these. If the revamp
   has merged into master before P5-6c1 starts, revise this map on the synced branch first (`Space.cs` grows by 682 lines and 35 partial files
   arrive).
2. **A `PilotReturnLocation.Set` for the launch part's two inline writes** (`TryCompleteShipLaunch` lines 807-808)? Recommendation: not in P5-6,
   whose moves stay verbatim; consider it at the revamp port, which rewrites the launch code anyway (`UseShipComputer` +18 -68,
   `TryCompleteShipLaunch` +5, `TakeShipControls` new).
3. **The fitting part** (D10). Recommendation: leave the four fitting members on `SpaceService` in P5-6 and let P5-16 move them with its view
   model split; moving them now would push `ShipManagementViewModel` to 11 services.

## Risks

- **The death part at 9 services and the exit part at 8.** A later need (the revamp's death rules) would pass 10. Fallback for death, without a
  new upward edge: the pending launches stay on `SpaceService` as a store (keys unchanged), the store announces adoption to an
  `IShipLaunchAdoptionListener` the launch part registers from a `Rerun` boot handler (Rerun handlers run before adoption), and death calls the
  store's `ForgetPendingLaunch` through `ISpaceService` it already holds (9 -> 8). The exit part has room for two more; the launch and entry parts
  (7) for three. Each PR regenerates `ServicesPerType.txt` to show no part appears.
- **The hot path.** `ProcessSpaceNPCAI` runs every second over every NPC ship; its rewrites (`_space.NpcShips`, `_space.GetShipModuleDetailByItemTag`)
  add an interface call per read and no allocation (`NpcShips` returns the same dictionary). c2 reports the allocations of one tick at the base and
  the head with the allocation helper of `GameServicesAllocationTests`; an increase is a finding to fix.
- **Carried keys.** The pending launches change class in d1. A reload from an older build reads the old key through `ReloadCarriedFrom`, and the
  carry history keeps both lines; the d1 test and the d1 hot reload check prove it.
- **The AI tick's timing** (D6): the new handler runs in the same `mod_cache_bef` pass right after `LoadSpaceSystem`; the two timers first fall due 0.1 s
  apart and may tie after a delayed frame, where the scheduler gives no order (D6). The c2 reload scenario checks one tick a second of each timer on
  its own and never compares their callback order, which is not guaranteed and must not matter.
- **Engine test churn.** 35 engine call sites and one reflection read in 8 files change receiver over c1 to e; the rewrite is scripted from
  `RemovedFacades.json` and the engine runs on both entries prove it.
- **Master edits during the chain.** Master edits the space files about once a week; a sync between c1 and e ports by member with the master
  table.

## Progress

P5-6a: this guide (2026-12-06). P5-6b: the test groundwork, `SpaceSource`, the two body readers repointed receiver-free and the activation
and death transcripts (2026-12-06, "P5-6b as built" below). P5-6c1: the landing part and the combat stat part (2026-12-07, "P5-6c1 as
built" below, with its engine, hot reload and client runs from 2026-12-08). P5-6c2: the damage part, the module activation part and the
NPC AI part (2026-12-08, "P5-6c2 as built" below, with its engine, hot reload and two-client runs). P5-6d1: the launch part with the
carried launches and the reload adopter, and the death part (2026-12-08, "P5-6d1 as built" below, with its engine, same-build and
cross-build hot reload and client runs from 2026-12-09). P5-6d2: the entry, exit and pilot appearance parts and the player list's space mode query (2026-12-09, "P5-6d2 as built" below, with its engine, hot reload and client runs).

### P5-6b as built (2026-12-06)

Tests only; no production file changed. Base `f34b89d36b` (P5-6a); head the branch tip. Every later P5-6 PR runs the reader files, the reader
tests and the two transcripts below unchanged: none edits a needle, a reader test or a line of a transcript. What a PR may still touch is
`SpaceSource.Homes` (it adds the part files a move creates to the end of the lists of the members that move, and `path#Name` entries for the two
cuts: `Domain/Space/SpaceModuleActivationService.cs#FireShipModule` under `ActivateShipModule` and `Domain/Space/SpaceNpcAIService.cs#ScheduleSpaceNpcAI`
under `LoadSpaceSystem`, both c2; a member a part adds gets a key only when a needle names it), `SpaceSource.PropertyReceivers` and
`SpaceSource.FieldReceivers` (only if a part or the field that holds it is named differently from this map), and the property a transcript test
calls through (`Space` today: the PR that moves `HandleShipModuleFeats`, `ActivateShipModule`, `UseShipComputer`, `UpdateSpacePosition()` or
`ApplyDeath` points that call at its part). **No in-game surface:** the PR changes no production code, so no CombatSim run, engine test, hot
reload check or client run applies ("Tests" skips them for b); the handoff says so.

- **Reader** (`Tests/Support/SpaceReader.cs`, instance, given a repository folder, a table of homes and the receiver names, so its tests run on
  a small folder; `Tests/Support/SpaceSource.cs`, the static entry with the real table `Homes`, 133 keys: the 16 constants, state fields and
  `ShipModuleFeats`, the 19 service fields and the constructor, and the 97 methods, overloads one key (`ApplyDeath`, `UpdateSpacePosition`);
  every key has the one home `Domain/Space/SpaceService.cs`). A home is a file that holds the code of a member; a home that does not exist is
  skipped. `Read()` (every home once, in table order), `Member(name)`, `Members(names)`, `HomeOf(name)`, `HomesOf(name)`, `Keys()`, `Paths()`, `Require(needles)`,
  `Normalise`, `Flatten` and `WithoutModifiers`. `Member` finds a method, constructor, property or field in the homes of its key; overloads read
  together; a member the split cuts across two homes reads as its pieces in the order of the homes, and a `path#Name` home holds the piece under
  another name. A member without a key is an error that says to add it to `SpaceSource.Homes`; a key no home declares is an error that names the
  homes read. `Normalise` drops the receivers the moves change, in code only (never in a string, a character or a comment): the fields a part
  holds the stay part and the other parts in (`_space.`, `_target.`, `_recast.`, `_appearance.`, `_entry.`, `_exit.`, `_launch.`), the 13
  parts' `GameServices` properties (`SpaceLandingPoint.` to `SpaceExamine.`, alone or after `GameServices.`) and `GameServices.`. Nothing else
  is rewritten: `Space.` (the stay part's property; a needle that names it is written without it, as at 182), `other._space.`,
  `_spaceObjects.`, `_db.`, `xSpaceDamage.`, `Composition.GameServices.Space.` and `nameof(SpaceDamage)` stay as they are. A member is found
  by a walk of the types of each home that never enters a member, and each home is parsed once per reader. `Flatten` reads every run of whitespace as one space for a
  needle that spans lines, and `WithoutModifiers` leaves out `public`, `private`, `protected`, `virtual`, `static` and the like from a
  declaration needle.
- **Needles** (the old test names and the meaning of every assertion are kept; a needle lost a receiver, never a member name or the code it
  checks; each matches at the base, because the tests read the receiver-free text and pass). `PropertyOnDemandLoadingTests` 7:
  `PlayerStarportDockpoints_AreRemovedByPropertyId` reads the two bodies through `SpaceSource.Member("RegisterLandingPoint")` and
  `SpaceSource.Member("RemoveLandingPointByPropertyId")` in place of `File.ReadAllText` of `SpaceService.cs` and a cut by declaration text; the
  cut checked each declaration by finding it, so the two declarations are now asserted outright, without modifiers (2 declaration needles), and
  the 4 body needles are unchanged (none names a receiver); `EmergencyExit_OnlyRunsAfterDestinationResolves` checks `PerformEmergencyExit(area);`
  in place of `Space.PerformEmergencyExit(area);` in `PropertyExitDialog.cs` (1 receiver-free needle; d1 changes that receiver).
  `PlayerFacingNameBroadcastTests` 2: `CopiedPlayerObjects_UseGenericDisplaySafeNames` reads the space code through `SpaceSource.Read()` in place
  of `SpaceService.cs` by path; its two needles (`var copy = CopyObject(player` and `SetName(copy, "Pilot");`) name no receiver and are
  unchanged. The readers keyed by file name (`PlayerFacingNameBroadcastTests` 17, `CreditChargeContextTests` 23, `CraftingStyleStatusEffectTests`
  204, `PlayerMessageAuditTests` 52) are unchanged; each changes in the PR that moves its member ("Tests"). No other unit test needle names a
  receiver a later PR changes (`SupportCombatPointTests` searches the weapon modules for `Space.Restore*(`, which stay).
- **New tests: the reader** (`Tests/Service/SpaceSourceTests.cs`, 71 cases): a member is found in the file it is declared in today and in each
  of the 13 part files it can move to; the map has 13 parts, each with its own file; a member cut across two homes reads as both pieces in
  order; a `path#Name` home holds the member under another name; overloads read together; a field, a constant, a property and the constructor
  are members; a missing member and an unlisted member are errors; a missing home is skipped and the homes read once in order; a needle that
  matches nothing fails with the needle; the receivers: the 7 fields and `GameServices.` (8 cases) and the 13 part properties with and without
  `GameServices.` (13) are dropped, a receiver is dropped wherever it stands (5), 13 texts stay as they are (strings, comments, an interpolated
  string, `other._space.`, `_spaceObjects.`, the other service fields, `Space.`, `SpaceObjectBuilder.`, `xSpaceDamage.`,
  `Composition.GameServices.Space.`, `nameof(SpaceDamage)`, `_shipNPCs[target]`), a call before and after a move reads the same; `Flatten` and
  `WithoutModifiers` (4); the table: every member of the real file has a key and every key is found, the first home of each key is
  `SpaceService.cs`, and the real source reads the module recast with its `_recast.` receiver dropped.
- **New tests: the transcripts** (`Tests/Domain/Space/SpaceTranscriptTests.cs` with the bench `Tests/Support/SpaceTranscriptBench.cs`; the
  goldens `Tests/Fixtures/SpaceTranscripts/ShipModuleActivation.txt`, 15 scenarios in 324 lines, and `ShipDeath.txt`, 4 scenarios in 326
  lines, kept LF by a new `.gitattributes` line, compared byte for byte by `CombatTranscriptBench.AssertGolden`; recorded at the base, which is
  this PR's tree, since it changes no production code). The bench is the server's real container with the database replaced by the in-memory
  one behind a recorder, each of the 18 engine services `SpaceService` takes besides the database replaced by a recording leaf, the engine fake
  and the player, creature, object and events plugin fakes behind a recorder, and the shared `Random` seeded (20261206) and recorded; object ids
  read as the scenario's names. The space code is the container's, so the parts write the same text. Activation: fires (a player's laser at an
  NPC ship from the feat event, `HandleShipModuleFeats`; at a player's ship; a low-power repairer that falls back to the pilot's own ship when
  the target is an asteroid; an NPC ship's laser at a player) and each refusal of `ActivateShipModule` (not a ship module, no ship, a slot past
  the low-power slots, capacitor, module recast, global recast, target type, a target without a ship, too far, an NPC ship's offensive module
  out of range (silent), the module's own check). Death: a pilot in space with two fitted modules (one drops, one does not) and a crewmate
  aboard; a pilot whose saved hot bar does not load and whose stored appearance is unusable; a pilot whose launch is pending (uses the ship
  computer, dies before the jump lands, arrives in the space area: the death forgets the launch, so the arrival does not enter space mode); a
  player not in space. Each scenario ends with what it finds after the call (capacitor and recast lengths; active ship, hull, shield, modules,
  ship hot bars, positions, appearance, recasts, hot bar, ship clones, players in space).
- **Departures from the map.** (1) A transcript is one ordered list per scenario: engine and plugin calls (reads included), database calls,
  neighbour calls, random draws and the probe modules' own lines interleaved, where the u5 cast transcript writes the engine calls and then the
  neighbour calls; the interleaved list also pins the order across those seams, which a move could otherwise change unseen. (2)
  `PerformEmergencyExit`: the map lists it among the bodies the test at 242 reads, but that test never read it; the file's only
  `PerformEmergencyExit` needle is the dialog's call at 182, whose receiver d1 changes, so that needle is the one made receiver-free. (3) The
  map's "the new properties' names" is read as the 13 parts' `GameServices` property names; `Space.` is not in the map's list and is not
  dropped, so the one needle that named it lost it in the needle itself. (4) The stay part's field-to-property rewrites ("Named rewrites": `_shipNPCs` to `_space.NpcShips` and the like) are not normalised: no needle
  names those fields. (5) `SpaceService` reads `DateTime.UtcNow`, not the clock seam, so the bench writes the first time in a call as `<time>`
  and each later one as its distance from the first (`<time>+12s` for a recast), the after lines write recast lengths, and a character outside
  printable ASCII (a color token's bytes) is written as its code. (6) The pending launch is made through `UseShipComputer`, not by writing
  `_pendingShipLaunches` (which moves in d1), so the launch request is part of the death transcript too.
- **Findings for later PRs** (nothing changed for them here). The bench reads five fields of the stay part by reflection (`_shipModules`,
  `_shipTypes`, `_shipNPCs`, `_shipClones`, `_playersInSpace`); all stay in `SpaceService` ("Homes"), so no PR has to touch the bench (a PR may
  read the new `NpcShips`, `ShipClones` and `PlayersInSpace` instead). The 18 recording leaves are the engine services the parts take between
  them ("Homes"); a part that took another would get the real one from the container and its calls would be missing from the text.
  `UseShipComputer` queues a `CheckShipLaunch` on the static `Scheduler`, which no unit test runs; once the death has forgotten the launch that
  item does nothing. The homes the readers need: c1 adds the landing part to `RegisterLandingPoint` and `RemoveLandingPointByPropertyId`
  (`PropertyOnDemandLoadingTests`), d2 the pilot appearance part to `ClonePlayerAndSit` (the stand-in `PlayerFacingNameBroadcastTests` reads
  through `Read()`, which reads every home); the other moves add their parts the same way, though no needle reads those bodies today.
- **Verification.** `dotnet build SWLOR.Game.Server.Tests` with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly -m:2` (four builds: the
  first was cut off by a time limit, and the runs found the color token's control bytes in the first goldens and an 82 s key-coverage test,
  both fixed), then `dotnet test --no-build` with two workers (the filters that read through `SpaceReader`, `SpaceSource`,
  `PropertyOnDemandLoading` and `PlayerFacingNameBroadcast`, and `SpaceTranscript` again on the last build): `SpaceSource` 71, `PropertyOnDemandLoading` 12, `PlayerFacingNameBroadcast` 4, `CreditChargeContext` 1,
  `CraftingStyleStatusEffect` 8, `SpaceService` 26, `SpaceModeQuery` 7, `ShipModuleDescription` 5, `SupportCombatPoint` 10,
  `UsePerkFeatSource` 45, `StaticHelperSource` 46, `ClockSeamSourceGuard` 11 and `SpaceTranscript` 2 passed, and `PlayerMessageAudit` 53 of
  54. `CharacterCompanionsSource` matches no test: the helper has no test class of its own (the tests that read through it run under their
  own names). The one failure, `PlayerMessageAuditTests.MessageInventory_CoversEveryRuntimeCallSite`, fails at the base too: it reads only
  production files and `PlayerMessageAudit.json`, none of which this PR changes, and its first difference is a row the audit file lists under
  `StatusEffectService.cs` for a call the code holds in `StatusEffectApplicationService.cs` (not a space file; reported, not fixed here). The
  goldens were written with `SWLOR_UPDATE_SNAPSHOTS=1` after the ASCII fix and matched without it on every later run, each from fresh
  benches. `SWLOR.Architecture.Tests` 300 passed, no baseline changed; `SWLOR.Game.Server.CharacterizationTests` 148 passed, no expectation
  changed. The unfiltered unit run was not made.

### P5-6c1 as built (2026-12-07)

Base `3f98524421` (P5-6b, P5-16v2 and the 2026-12-06 master sync); commits `8c75f348ff` (the split), `c753e3a5e3` (the tests),
`e9f0261f2c` (the baselines) and this record; `11babedb4a`, `be1d4f31e4` and `bd87381cf4` merge the feature branch. Moved bodies are
token-identical but for the named rewrites (below).

- **Landing part** (`Domain/Space/SpaceLandingPointService.cs`, 243 lines, map about 250; `ISpaceLandingPointService.cs`, 64 lines, the seven
  public members): `_dockPoints` (**Adopted**), `_planet` and the constructor (1 service: Planet), `AssignLandingPointIds` (`BootOnly`,
  `mod_load`), `LoadLandingPoints` (`Rerun`, `mod_load`), both at their old places in the manifest, `GetDockWaypoints` (private),
  `RegisterLandingPoint`, `AdoptLandingPoint`, `RemoveLandingPoint`, `RemoveLandingPointByPropertyId`, `GetDockPointsByPlanet`.
- **Combat stat part** (`SpaceCombatStatService.cs`, 178 lines, map about 190; `ISpaceCombatStatService.cs`, 43 lines, `CalculateChanceToHit`,
  `GetShipAttack`, `GetShipDefense`, `GetAttackStat`): `_db`, `_stat`, `_space` and the constructor (3 services: DB, Stat, Space),
  `CalculateChanceToHit`, `GetShipAccuracy` and `GetShipEvasion` (private), `GetShipAttack`, `GetShipDefense`, `GetAttackStat`.
- **`SpaceService`:** 2,770 -> 2,394 lines and 19 -> 17 services (Planet and Stat leave); `ISpaceService.cs` 370 -> 284 lines (11
  declarations leave). No `Lazy<>`, `Func<>`, new edge, cycle or static state; no type passes 10 services or 1,000 lines.
- **Wiring:** `ServiceRegistrations.cs` (two `AddSingleton` lines under `// Space`), `GameServices.Space.cs` (`SpaceCombatStat`,
  `SpaceLandingPoint`), `ConvertedServices.json` (the `Space` entry's `extras`), `RemovedFacades.json` (the `Space` facade's `members`: the
  four stat members to `SpaceCombatStat`, the seven landing members to `SpaceLandingPoint`), `HandlerRenames.txt` 378 (branch column),
  `ScriptHandlerOrder.txt` and `BootHandlerClassification.txt` (the two handlers' class), `ReloadAdoption.txt` (`_dockPoints` and the
  `AssignLandingPointIds` line renamed, reasons unchanged), `ReloadDigestTests` (lists `SpaceLandingPointService`).
- **Callers:** `StarportLayoutDefinition` (`RegisterLandingPoint`, `AdoptLandingPoint`) and `StructureChangedAction`
  (`RemoveLandingPointByPropertyId`, `RemoveLandingPoint`) `Space.` -> `SpaceLandingPoint.`; `StarportDockDialog` takes
  `ISpaceLandingPointService spaceLandingPoint` for `GetDockPointsByPlanet`; the ten weapon modules `Space.` -> `SpaceCombatStat.` on the
  four stat calls (43 call sites; the modules reach `GameServices` through `using static`, so no constructor changes);
  `StarshipDockReturnEngineTests` takes `ISpaceLandingPointService spaceLandingPoint` in place of `ISpaceService space`.
- **Master porting:** from this PR, master's edits to `LoadLandingPoints`, `RegisterLandingPoint`, `RemoveLandingPoint`,
  `RemoveLandingPointByPropertyId` and `GetDockPointsByPlanet` port by hand into `SpaceLandingPointService.cs`, and to the six stat members
  into `SpaceCombatStatService.cs`, each with a Port log row; master's callers of the eleven public members are rewritten by
  `Apply-FacadeRemoval.ps1` from the `members` above. `AssignLandingPointIds`, `GetDockWaypoints` and `AdoptLandingPoint` are branch-only.
- **Tests:** the 11 landing tests moved from `SpaceServiceTests` to `Domain/Space/SpaceLandingPointServiceTests.cs` with their names (the
  landing part fixture: a scripted `IPlanetService` and the engine fake); new `SpaceCombatStatServiceTests` (8 cases: chance to hit from accuracy
  against evasion and zero without a ship, attack, a DM's NPC stats, defense, the attack stat's willpower choice in 3 cases);
  `SpaceServiceTests.NewSpace()` and `SpaceModeQueryTests` lose `planet` and `stat`; `SpaceSource.Homes` adds the two part files after
  `SpaceService.cs` for the 17 members that moved. Every needle and both transcript goldens pass unchanged.
- **Departures from the map.** (1) No `ILandingPointRemoval`: the port does not exist yet (P5-12p adds it, "Waiting items"), so
  `ISpaceLandingPointService` extends nothing; P5-12p makes it extend the port. (2) `DomainMap.json` is unchanged: it lists services, and the
  parts sit in the `extras` of the `Space` entry, as in the earlier splits. (3) `StarshipDockReturnEngineTests` takes the part by constructor
  (it had `ISpaceService` by constructor, not a `GameServices` call), so its rewrite is by hand, not through `RemovedFacades.json`. (4)
  Files beyond the c1 row: `SpaceModeQueryTests.cs` (the constructor arguments), `SpaceSource.cs` (the homes) and `NamespaceMoves.json`
  (the two `StructureChangedAction` text edits now find `SpaceLandingPoint.`, so `Move-SupportNamespaces -Check` still finds them).
  `PlayerMessageAudit.json` is regenerated for line numbers only (28 `Line` values in `SpaceService.cs` and `StarportDockDialog.cs`): no
  moved body sends a player message, and no message is added or removed.
- **Verification.** One build (`-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly -m:2`), then `dotnet test --no-build` with two workers.
  `SWLOR.Game.Server.Tests` filters: `SpaceLandingPoint` 16, `SpaceCombatStat` 13, `SpaceService` 15, `SpaceSource` 71,
  `SpaceTranscript` 2, `SpaceModeQuery` 7, `PropertyOnDemandLoading` 12, `PlayerFacingNameBroadcast` 4, `StarportDock` 2, `ShipModule` 32,
  `ShipModuleRangeRule` 12, `ReloadDigest` 10, `Reload` 145, `ReloadStateCarrier` 50, `ReloadAdoption` 4, `ReloadCarryHistory` 3,
  `ReloadHooks` 5, `BootHandler` 14, `SplitBootHandler` 4, `ScriptHandler` 41, `ScriptHandlerOrder` 7, `HandlerRename` 353,
  `PlayerSessionClassification` 4, `ConvertedService` 1036, `FacadeRemovalData` 7, `LazyDependencyCycle` 4, `GameServicesAllocation` 8,
  `PlayerMessageAudit` 54 (1,466 tests in one run, 1,465 passed). The one failure,
  `ShipModuleRecastTests.EveryActiveModule_HasAllSixNativeCooldownTextures`, reads `SWLOR_Haks` texture files, which the isolated worktree
  has no checkout of; it reads no file this PR changes. `StarportLayout` and `StructureChanged` match no test (no test class has those
  names; `StarshipDockReturnEngineTests` and `PropertyOnDemandLoadingTests` cover the two callers). `SWLOR.Game.Server.CharacterizationTests`
  148 passed, no expectation changed. `SWLOR.Architecture.Tests` 300 passed after regenerating: `LargeTypes.txt` and `ServicesPerType.txt`
  as above, and `DebtReport.md` (their totals, 6,456 -> 6,080 lines and 77 -> 75 services, and the existing `Space <-> World` pair at 13
  Space-side members, was 12: the landing part's constructor takes the World `IPlanetService` while `SpaceService`'s still takes the World
  `IAreaService`); no edge, cycle or upward-edge file changed. `Domain/Space` coverage 40.1% from the filtered run (floor 20). The seven
  mechanical scripts pass `-Check` (`Move-SupportNamespaces` prints the base's three stale-text warnings, none for a file this PR changes).
  Token comparison (Roslyn, base against head, modifiers and namespace ignored): with receivers ignored, the 18 moved class members and 11
  interface declarations are identical (29 of 29); compared strictly, 26 are identical and 3 differ only by the named `_space.` receiver on
  `GetShipStatus` (`CalculateChanceToHit` twice, `GetShipAccuracy`, `GetShipEvasion`). Callers (every member of the 14 caller files): 77
  identical, 19 differ only by `Space.` -> `SpaceLandingPoint.` or `SpaceCombatStat.` or by the constructor parameter and its assignment, and
  3 have no counterpart (the dialog's new `SpaceLandingPoint` property; the engine test's `Space` property, now `SpaceLandingPoint`).
- **After the feature merge** (`be1d4f31e4`, feature at `e634c389d1`): the same filters plus `BootHandlerClassification` 3 and
  `FacadeRemovalRunner` 31 ran 1,524 tests, 1,523 passed (the same haks-texture failure; `HandlerRename` 362 and `ConvertedService` 1063
  grew with the feature's items). `SWLOR.Architecture.Tests` 300 passed after regenerating `DebtReport.md`, `LargeTypes.txt` and
  `ServicesPerType.txt` on the merged tree. A second merge (`bd87381cf4`, feature at `5412ad5447`: P5-16v1 and P5-15d1a, which touch no
  Space, starport or weapon module file) reran the same filters: 1,536 run, 1,535 passed (`HandlerRename` 365, `ConvertedService` 1072,
  `Reload` 146, `BootHandler` 17), and the architecture tests passed again after the same regeneration. The engine, hot reload and client
  runs below are on the first merge.
- **Engine and hot reload** (Docker slot stack-2, 2026-12-08 UTC): base `e634c389d1` against head `be1d4f31e4`, categories
  `StarshipDockReturn` 2, `SupportXP` 8, `SpaceModuleRange` 4, `SpaceNPCAI` 7 and `Characterization` 41. Host entry 62 of 62 passed on
  both sides, native entry 62 of 62 on both, and every test has the same outcome base and head. `run-hot-reload-check.sh --reloads 2` on
  the head passed: generations 2 and 3 match the boot on 252 cache digests and the previous generation on 87 adopted and world digests
  (`SpaceLandingPointService._dockPoints` and `world.dockIds` among them). With `--engine-filter HotReloadPlayers --reloads 2`, 17 of 17
  passed in every generation, and 254 cache and 87 adopted digests match.
- **Client** (live tool, one client; base and head builds as above, each with a temporary evidence driver that is not committed; the
  captures are in the PR). The same on both sides: the driver places a player city and a starport in Viscara's wildlands through the calls a
  deed placement makes (not a click), and the Viscara dock list grows from 1 point to 2. A click on the Ship's Computer launches the ship; a
  click on the orbit's docking point lists `[NPC] Veles Colony` and `[PC] Starport - Style 1`; picking the PC entry docks the ship at the
  starport. Clicks on the Manage Structures window's Starport row, Retrieve Structure and Yes remove the starport: the list drops to the NPC
  point, the ship moves to its last NPC dock, and after a relaunch the docking point lists only `[NPC] Veles Colony`. A Basic Combat Laser
  fired with its hotbar key at a targeted Septra Khanate Fighter logs `*hit* : (89% chance to hit)` and 6 or 7 damage. On the head, a hot
  reload (`SWLOR.CLI --reload`) with the ship in orbit and the starport placed keeps the `_dockPoints` digest (11 points) and the
  `world.dockIds` digest (13) equal at quiescence and after the reload, and a click on the docking point lists the same two entries.

### P5-6c2 as built (2026-12-08)

Base `8cd6c291c0` (the int1208 merges, P5-6c1 among them); commits `3af4c27520` (the split), `0a389d7327` (the tests),
`440c54b839` (the baselines) and this record. Moved bodies are token-identical but for the named rewrites (below).

- **Damage part** (`Domain/Space/SpaceDamageService.cs`, 228 lines, map about 240; `ISpaceDamageService.cs`, 28 lines, `ApplyShipDamage`,
  `ApplyHullDamage`): `ShipDamageMessageRange`, `_db`, `_messaging`, `_playerName`, `_property`, `_space` and the constructor (5 services:
  DB, Messaging, PlayerName, Property, Space), `ApplyShipDamage`, `ApplyHullDamage`, `NotifyShipDamage` (private).
- **Activation part** (`SpaceModuleActivationService.cs`, 214 lines, map about 220; `ISpaceModuleActivationService.cs`, 16 lines,
  `HandleShipModuleFeats`, `ActivateShipModule`): `_db`, `_perk`, `_space` and the constructor (3 services: DB, Perk, Space),
  `HandleShipModuleFeats` (handler `feat_use_bef`, at its old place in the manifest), `ActivateShipModule` up to its checks, and
  `FireShipModule` (new, private, D5: the old fire, recast, capacitor and save tail, called once with the values the checks computed).
- **NPC AI part** (`SpaceNpcAIService.cs`, 208 lines, map about 220; `ISpaceNpcAIService.cs`, 15 lines, `ScheduleSpaceNpcAI`):
  `NPCShipKeepDistance`, `_enmity`, `_leash`, `_space` and the constructor (3 services: Enmity, CombatLeash, Space), `ScheduleSpaceNpcAI`
  (new, D6: `[BootPhase(BootReload.Rerun)]` on `mod_cache_bef`, the line `LoadSpaceSystem` lost; it sits right after `LoadSpaceSystem` in the
  manifest, so the tick is scheduled at the same point of the boot), `ProcessSpaceNPCAI`, `HasEnemyShipWithin`, `CanNPCFireShipModule`,
  `GetShipModuleMaxDistance` (all private).
- **`ShipModuleSlotFeats`** (`Domain/Space/ShipModuleSlotFeats.cs`, 25 lines): static `High(slot)` and `Low(slot)`, the two slot-to-feat
  formulas that were `HighSlotFeat` and `LowSlotFeat` (D7); `HighSlotToFeat` and `LowSlotToFeat` on the stay and the AI part's two NPC
  `Select` lambdas call them, so both lambdas still capture nothing.
- **`SpaceService`:** 2,394 -> 1,841 lines and 17 -> 12 services (CombatLeash, Enmity, Messaging, Perk and PlayerName leave);
  `ISpaceService.cs` 284 -> 283 lines: 4 declarations leave (`HandleShipModuleFeats`, `ActivateShipModule`, `ApplyShipDamage`,
  `ApplyHullDamage`) and 6 come (`NpcShips`, the new one-line property over `_shipNPCs`; `ApplyAutoShipRecovery` and `IsOffensiveShipModule`,
  made public; `SetCurrentTarget`, `ClearCurrentTarget` and `ApplyShipModuleRecast`, public until the target and recast part, D2). The old
  `ActivateShipModule` long method (155 lines) leaves `LongMethods.txt`. No `Lazy<>`, `Func<>`, late lookup, new edge, cycle or static
  state; no type passes 10 services or 1,000 lines.
- **Wiring:** `ServiceRegistrations.cs` (three `AddSingleton` lines under `// Space`), `GameServices.Space.cs` (`SpaceDamage`,
  `SpaceModuleActivation`, `SpaceNpcAI`), `ConvertedServices.json` (the `Space` entry's `extras`), `RemovedFacades.json` (the `Space`
  facade's `members`: `ApplyShipDamage` and `ApplyHullDamage` to `SpaceDamage`, `HandleShipModuleFeats` and `ActivateShipModule` to
  `SpaceModuleActivation`), `ScriptHandlerOrder.txt` (`HandleShipModuleFeats`'s class; the new `ScheduleSpaceNpcAI` line after
  `LoadSpaceSystem`), `HandlerRenames.txt` (the `LoadSpaceSystem` line gains `SpaceNpcAIService.ScheduleSpaceNpcAI`; the
  `HandleShipModuleFeats` line's branch column), `BootHandlerClassification.txt` (the new `Rerun` line, `mod_cache_bef` 64 handlers, `Rerun`
  104), `SplitBootHandlerTests.ServiceSplitMasterHandlers` (`SWLOR.Game.Server.Service.Space.LoadSpaceSystem`, appended).
- **Callers:** the ten weapon modules `Space.` -> `SpaceDamage.` on the damage calls (15 call sites; the modules reach `GameServices`
  through `using static`, so no constructor changes); the engine tests `SpaceRecastEngineTests`, `ShipSupportCombatPointEngineTests` and
  `SpaceModuleRangeEngineTests` `Space.` -> `SpaceModuleActivation.` on `ActivateShipModule` (9 call sites) and
  `SpaceNPCShipLeashEngineTests` `Space.` -> `SpaceDamage.` on `ApplyShipDamage` and `ApplyHullDamage`.
- **Master porting:** from this PR, master's edits to `ApplyShipDamage`, `ApplyHullDamage` and `NotifyShipDamage` port by hand into
  `SpaceDamageService.cs`, to `HandleShipModuleFeats` and `ActivateShipModule` into `SpaceModuleActivationService.cs` (an edit to the old
  lines 1585-1626 lands in `FireShipModule`), and to `ProcessSpaceNPCAI`, `HasEnemyShipWithin`, `CanNPCFireShipModule` and
  `GetShipModuleMaxDistance` into `SpaceNpcAIService.cs`, each with a Port log row; an edit to the `ScheduleRepeating` line of master's
  `LoadSpaceSystem` lands in `ScheduleSpaceNpcAI`. Master's callers of the four public members are rewritten by `Apply-FacadeRemoval.ps1`
  from the `members` above. `ScheduleSpaceNpcAI`, `FireShipModule`, `NpcShips` and `ShipModuleSlotFeats` are branch-only.
- **Tests:** new `SpaceDamageServiceTests` (9: shields first then hull with the NPC kept in the registry, shields that take it all, a
  player target's shield and hull saved, death at zero with the attacker's target cleared, negative damage, a shipless target and a leashed
  ship ignored; hull damage past the shields, and at zero dropping the shields; the message to players near the attacker and to a targeted
  pilot beyond the 10 m range),
  `SpaceModuleActivationServiceTests` (8: a module fires, with the capacitor, module and global recast, the saved ship and the recast
  arguments; a player target's ship saved; the four refusals, capacitor, recast, out of range and no target, each with its message; the global
  recast waited out silently; a feat that is no module ignored), `SpaceNpcAIServiceTests` (10: one repeating one-second tick and the handler's
  attributes; in range it fires and holds its distance, out of range it closes in; a recasting module or one short of capacitor waits; the
  low-slot shield repairer at three quarters of the shield lost; dead and invalid ships dropped; a leashed ship idle; a straying ship starts its
  leash; a ship with no target only recovers), `ShipModuleSlotFeatsTests` (6 cases). `SpaceServiceTests` gains
  `NpcShips_IsTheRegistryTheInstanceKeeps`, `IsOffensiveShipModule_NamesTheNineWeapons` (12 cases) and
  `ApplyAutoShipRecovery_RestoresAShieldPointEachRechargeCycleAndACapacitorPointEachCall`; its fixture and `SpaceModeQueryTests` lose the five
  services. `SpaceTranscriptTests` calls `HandleShipModuleFeats` and `ActivateShipModule` through the activation part; both goldens are
  byte-identical. `SpaceSource.Homes` adds the three part files to the members that moved, the `path#Name` homes
  `SpaceModuleActivationService.cs#FireShipModule` under `ActivateShipModule`, `SpaceNpcAIService.cs#ScheduleSpaceNpcAI` under
  `LoadSpaceSystem` and `ShipModuleSlotFeats.cs#High` and `#Low` under `HighSlotFeat` and `LowSlotFeat`, and a key for `NpcShips` (its
  reads replace `_shipNPCs` in the moved bodies); every needle passes unchanged. Every
  old test name is kept.
- **Departures from the map.** (1) `SpaceSourceTests` line 267 now expects `HomeOf("ActivateShipModule")` to be the activation file:
  `HomeOf` returns the first home that declares the member, which is the activation part once it moves (P5-6b's note says no PR edits a reader
  test; this one line follows the move it checks). (2) `DomainMap.json` is unchanged: the parts sit in the `extras` of the `Space` entry, as
  in c1. (3) The map lists `HighSlotFeat` and `LowSlotFeat` both as made public on `ISpaceService` ("Parts", the stay row) and as moved to the
  static helper ("Named rewrites", c2); the build follows the helper, so neither is on `ISpaceService`. (4) Service counts are 5, 3 and 3,
  not the map's 6, 5 and 4: `SpaceTarget` and `SpaceModuleRecast` do not exist yet, so the parts reach `GetCurrentTarget`, `SetCurrentTarget`,
  `ClearCurrentTarget` and `ApplyShipModuleRecast` through `ISpaceService` (D2), as the map's bracketed counts say. (5) `DebtReport.md`'s
  `Space <-> World` pair counts 15 Space-side members, was 13: the damage part's constructor takes the World `IPropertyService` while
  `SpaceService`'s still takes it. (6) `PlayerMessageAudit.json` is regenerated for the moved files and line numbers (rows stay 949: 903
  Retained, 22 Shared, 18 Testing only, 6 Rate limited; no message is added or removed); `rg` is not installed on this machine, so the export
  ran with a `git ls-files` stand-in that gives the base file byte for byte. (7) `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt`
  are left at the base: regenerating them changed only counts, most of them in files this PR does not touch, and the architecture tests pass
  with them as they are.
- **Verification.** One build (`-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly -m:2`), then `dotnet test --no-build` with two workers.
  `SWLOR.Game.Server.Tests` with the 31 filters `SpaceDamage`, `SpaceModuleActivation`, `SpaceNpcAI`, `SpaceService`, `SpaceSource`,
  `SpaceTranscript`, `SpaceCombatStat`, `ShipModule`, `ModuleDefinition`, `SplitBootHandler`, `ReloadDigest`, `Reload`, `BootHandler`,
  `ScriptHandler`, `ConvertedService`, `FacadeRemovalData`, `PlayerMessageAudit`, `SupportCombatPoint`, `ShipModuleRangeRule`,
  `SpaceModeQuery`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerSessionClassification`,
  `HandlerRename`, `ReloadHooks`, `ReloadStateCarrier`, `ReloadAdoption`, `ReloadCarryHistory`, `GameServicesAllocation` and
  `ShipModuleSlotFeats` ran 1,567 tests before the baseline commit, 1,564 passed: `BootHandlerClassesMatchTheSnapshot` (fixed by
  `440c54b839`), and `ShipModuleRecastTests.EveryActiveModule_HasAllSixNativeCooldownTextures` and
  `ShipItemIconTests.ActionArtwork_CoversAllModuleDefinitionsAndAgreesWithInventoryRoles`, which read `SWLOR_Haks` texture files the
  isolated worktree has no checkout of and read no file this PR changes. `SWLOR.Architecture.Tests` 300 passed after the baseline
  commit. `Domain/Space` coverage 56.0% from a `Space|ShipModule` run (floor 20). The seven mechanical scripts pass `-Check`. Token
  comparison (Roslyn, base against head, modifiers and namespace ignored): with receivers ignored and the named renames applied, 27 of the
  34 moved or edited members are identical and 7 differ only by named rewrites: `_shipModules[k]` -> `GetShipModuleDetailByItemTag(k)`
  (`ActivateShipModule`, `ProcessSpaceNPCAI` three times, `CanNPCFireShipModule`, `GetShipModuleMaxDistance`), the D5 cut
  (`ActivateShipModule` calls `FireShipModule`, whose body is the old tail), the D6 line (`LoadSpaceSystem` loses the `ScheduleRepeating`
  line `ScheduleSpaceNpcAI` holds) and the five services leaving `SpaceService`'s constructor. Compared strictly, 22 are identical and the
  other 12 add only the `_space.` receiver and `_shipNPCs` -> `_space.NpcShips`. Callers (every member of the 14 caller files): 14
  identical with receivers ignored; strictly, all 14 differ only by `Space.` -> `SpaceDamage.` or `SpaceModuleActivation.`.
- **After the feature merge** (feature at `78f8d87828`: P5-15d3b, P5-15d4a and P5-16v5, none of which touches a Space, ship module or
  weapon module file; the one conflict, `DebtReport.md`, is regenerated): the same 31 filters ran 1,573 tests, 1,571 passed (the same two
  haks-texture failures): `SpaceDamage` 17, `SpaceModuleActivation` 13, `SpaceNpcAI` 15, `SpaceService` 29, `SpaceSource` 71,
  `SpaceTranscript` 2, `SpaceCombatStat` 13, `ShipModule` 58, `ModuleDefinition` 1, `SplitBootHandler` 4, `ReloadDigest` 10, `Reload`
  148, `BootHandler` 18, `ScriptHandler` 41, `ConvertedService` 1108, `FacadeRemovalData` 7, `PlayerMessageAudit` 54,
  `SupportCombatPoint` 10, `ShipModuleRangeRule` 12, `SpaceModeQuery` 7, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7,
  `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `HandlerRename` 377, `ReloadHooks` 5, `ReloadStateCarrier` 50,
  `ReloadAdoption` 4, `ReloadCarryHistory` 3, `GameServicesAllocation` 8, `ShipModuleSlotFeats` 6. The boot snapshot's counts
  (`mod_cache_bef` 64, `Rerun` 104 of 141) are what the merged tree registers. `SWLOR.Game.Server.CharacterizationTests` 148 passed.
  `SWLOR.Architecture.Tests` 300 passed after regenerating on the merged tree: `DebtReport.md` takes this PR's totals on the feature's
  (5,527 lines, 3 long methods, 12 services, `Space <-> World` 15 Space-side members, 982 members both ways), while `CrossDomainEdges.txt`
  and `EdgesIntoCoreAndPlatform.txt` changed only counts and stay at the feature's. The seven scripts pass `-Check`. The engine, hot
  reload and client runs below are on the pre-merge head `440c54b839`.
- **Engine and hot reload** (Docker slot stack-2, 2026-12-08 UTC): base `8cd6c291c0` against head `440c54b839`, filter
  `SupportXP|SpaceModuleRange|SpaceRecast|SpaceNPCAI|StripMiner|Characterization|ShipSupportCombatPoint|SpaceNPCShipLeash`
  (`Characterization` 41, `SupportXP` 8, `SpaceNPCAI` 7, `SpaceModuleRange` 4, `SpaceRecast` 4, `StripMiner` 2). Host entry 66 of 66
  passed on both sides, native entry 66 of 66 on both, and every test has the same outcome base and head. `run-hot-reload-check.sh
  --reloads 2` on the head passed: generations 2 and 3 match the boot on 252 cache digests and the previous generation on 87 adopted and
  world digests. With `--engine-filter "HotReloadPlayers|SpaceNpcAITickRate|SpaceNPCAI" --reloads 2` and a temporary evidence test (not
  committed) that counts the repeating jobs and watches a fresh NPC ship, every generation runs exactly one NPC AI tick and one recovery
  tick a second (`ScheduleSpaceNpcAI` reruns on the reload and the old generation's jobs are gone), and the fresh ship lands its first hit
  0.5, 5.2 and 0.8 s after it spawns while its AI ticks about once a second (11 ticks in 10.5 s, 15 in 15.2 s, 11 in 10.8 s); 254 cache and 87
  adopted digests match. The run passed 24, 23 and 24 of 25: `HotReloadStatusEffectKeysEngineTests` fails in every generation on the base
  too (71 keys expected, 74 found; it predates this item), and in generation 2 `NPC ship leashes like ground enemies` missed "a leashed
  ship's repeating salvos stop" under load (other sessions' stacks and builds on the machine); rerun with only itself and the
  status-effect test (`--reloads 2`), it passed in all three generations on base and head.
- **Client** (live tool, base `8cd6c291c0` and head `440c54b839` builds, each with a temporary evidence driver that is not committed; two
  clients on one key, the second pilot an observer; 2026-12-08 UTC). Every scene was played with hotbar keys and clicks, base then head,
  and every message, order and state change matches; only the damage rolls and the NPC's shot timing differ.
  - F1 with no target logs "This module cannot be used on that target type."
  - A click targets a Septra Khanate Fighter 12 m away (its target window opens). F1 fires the Basic Combat Laser: `*hit* : (89% chance
    to hit)`, 6 damage, the window's shield 9 -> 3 (base) and 10 -> 4 (head), the slot's recast sweep and the capacitor bar drop; F1 again
    within the recast logs "That module is not ready."
  - With the shield set low (4 base, 1 head), the next shot takes the rest of the shield and then hull: shield 0, hull 40 -> 38 (base) and
    40 -> 34 (head).
  - The target moved to 40 m: "Target is too far away. Maximum distance: 30 meters."
  - The capacitor set to 0: "Your ship does not have enough capacitor to use that module. (Required: 2)". On the head, presses a second
    apart show the recovery: refused, refused, fired once 2 points came back, then refused for capacitor again before the recast.
  - Observer: the second pilot, 5 m from the shooter, gets "Notable Humanoid deals 7 damage to Septra Khanate Fighter." (the name
    service's mask for a pilot it has not met), the line the shooter gets under its own name.
  - Global recast: F2 one second after F1 does nothing and logs nothing; F2 four seconds after logs the bomb's "Target is too far away.
    Maximum distance: 10 meters." (the fighter is 12 m away).
  - Proton bomb at a targeted Septra Khanate Raidmaster 8 m away: one Proton Bomb is used, "Agan Tarn deals 41 (base) / 55 (head)
    damage directly to hull of Septra Khanate Raidmaster.", the shield stays 200/200, the hull drops 200 -> 159 / 200 -> 145, the
    explosion plays, slot 2 shows its recast, and the observer gets the line too.
  - NPC engage: an armed Septra Khanate Interceptor spawned 6 m away fires at the player (twice in 2 s on the base, four times in 8 s on
    the head), backs off to 8.5 m and then holds without firing. Once
    one laser hit lands (shield 40 -> 34 base, 40 -> 33 head) it moves out to 15 to 18 m and fires a laser every 2 s, cycling three of its
    four (`H4` never fires), 6 to 8 damage a hit. The hold and the unused fourth laser are the same on the base, so they predate this item.
  - Destroyed: with its shield at 0 and hull at 3, one F1 kills it: Piloting XP, "Agan Tarn [Notable Humanoid] killed Septra Khanate
    Interceptor", the target clears and the driver reads `dead=True`. On the head a shot the interceptor fired in the same second lands
    after the kill message (its damage applies after the bolt's delay); the base kill fell between its salvos.

### P5-6d1 as built (2026-12-08)

Base `309303fa23` (P5-6c2 with the feature merge of P5-15d3b, P5-15d4a and P5-16v5); commits `745f23bbb1` (the split), `99fcf1b7d4` (the
tests), `da94434f64` (the baselines) and this record. Moved bodies are token-identical but for the named rewrites (below).

- **Launch part** (`Domain/Space/SpaceLaunchService.cs`, 340 lines, map about 360; `ISpaceLaunchService.cs`, 29 lines, `ExitServer`,
  `UpdateSpacePosition()`, `ClearTargetOnAreaExit`, `UseShipComputer`, `PerformEmergencyExit`, `ForgetPendingLaunch`): `_pendingShipLaunches`
  (**Carried**, `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Space.SpaceService")]`), `_area`, `_db`, `_property`, `_space` and the
  constructor (4 services: Area, DB, Property, Space), `ExitServer` (handler `mod_exit`, `LogoutOnly`), both `UpdateSpacePosition` (handler
  `area_enter`), `ClearTargetOnAreaExit` (handler `area_exit`), `UseShipComputer` (handler `ship_computer`), `OnCarriedStateAdopted` (the class
  is now the `IReloadStateAdopter`; `SpaceService` no longer is), `ScheduleShipLaunchCheck` (protected virtual), `TryCompleteShipLaunch`,
  `CheckShipLaunch`, `PerformEmergencyExit` and the new `ForgetPendingLaunch` (one line, for the death part). Each handler keeps its place in
  the manifest.
- **Death part** (`SpaceDeathService.cs`, 178 lines, map about 190; `ISpaceDeathService.cs`, 14 lines, both `ApplyDeath`): `_creatureStat`,
  `_db`, `_enmityChange`, `_property`, `_space`, `_launch` and the constructor (6 services: CreatureStat, DB, EnmityChange, Property, Space,
  SpaceLaunch), `ApplyDeath()` (handler `mod_death`) and `ApplyDeath(uint)`.
- **`SpaceService`:** 1,841 -> 1,409 lines and 12 -> 10 services (Area and Property leave), so it leaves `ServicesPerType.txt`;
  `ISpaceService.cs` 283 -> 286 lines: 7 declarations leave (`ExitServer`, `UpdateSpacePosition`, `ClearTargetOnAreaExit`,
  `UseShipComputer`, both `ApplyDeath`, `PerformEmergencyExit`) and 6 come (`ShipClones` and `PlayersInSpace`, new one-line properties over
  `_shipClones` and `_playersInSpace`; `CloneShip`, `RestoreCharacterAppearance` and `DestroyPilotClone`, made public until d2;
  `ClearShipModuleRecasts`, made public until e). No `Lazy<>`, `Func<>`, late lookup, new edge, cycle or static state; no type passes 10
  services, and no new type passes 1,000 lines (`SpaceService` stays in `LargeTypes.txt` at 1,409 until d2 and e).
- **Wiring:** `ServiceRegistrations.cs` (two `AddSingleton` lines under `// Space`), `GameServices.Space.cs` (`SpaceLaunch`, `SpaceDeath`),
  `ConvertedServices.json` (the `Space` entry's `extras`), `RemovedFacades.json` (the `Space` facade's `members`: `ExitServer`,
  `UpdateSpacePosition`, `ClearTargetOnAreaExit`, `UseShipComputer` and `PerformEmergencyExit` to `SpaceLaunch`, `ApplyDeath` to
  `SpaceDeath`), `ScriptHandlerOrder.txt` (the five handlers' class, at their old places), `HandlerRenames.txt` (the five lines' target
  class), `PlayerSessionClassification.txt` (the `LogoutOnly` line), `ReloadAdoption.txt` (the carried field's class),
  `ReloadCarryHistory.txt` (keeps the `SpaceService` key and gains `SWLOR.Game.Server.Domain.Space.SpaceLaunchService._pendingShipLaunches`).
- **Callers:** `PropertyExitDialog` takes `ISpaceLaunchService` for `PerformEmergencyExit`; the engine tests `ShipLaunchEngineTests` (the
  launch members through `SpaceLaunch`, `ApplyDeath` through `SpaceDeath`, `PendingLaunches` reads `typeof(SpaceLaunchService)` from
  `SpaceLaunch`) and `SpaceRecastEngineTests` (`ApplyDeath` through `SpaceDeath`).
- **Master porting:** from this PR, master's edits to the launch members above port by hand into `SpaceLaunchService.cs` and to both
  `ApplyDeath` into `SpaceDeathService.cs`, each with a Port log row (an edit to master's `_pendingShipLaunches.Remove(creature)` line in
  `ApplyDeath(uint)` lands as `_launch.ForgetPendingLaunch(creature)`). Master's callers of the moved public members are rewritten by
  `Apply-FacadeRemoval.ps1` from the `members` above. `ForgetPendingLaunch`, `ShipClones` and `PlayersInSpace` are branch-only.
- **Tests:** new `SpaceLaunchServiceTests` (30, from 21 methods: the computer reserves the ship and jumps the pilot; each of the six refusals
  with its message; a ship another player is launching; a pilot in space or a jump under way; a jump canceled inside replaced; arrival completes
  the launch and saves the position, a pilot outside the destination stays on foot; `CheckShipLaunch` expires a jump that never starts with its
  message, waits for one under way or not yet due, drops a launch whose pilot left, died or went elsewhere, enters space mode for a pilot already
  there and ignores a replaced launch; area exit marks the jump departed and clears the target, a DM or another area's jump left alone;
  `ExitServer` with a pilot in space and on foot; the emergency exit's tow, refusal and non-ship area; `ForgetPendingLaunch`; and
  `A_reload_restarts_the_poll_of_every_carried_launch_whose_closure_it_dropped`, moved with its `LaunchRecordingSpace` double from
  `SpaceServiceTests` under its old name) and `SpaceDeathServiceTests` (7: a player on foot only forgets the launch, the death event's player,
  a ship that is no player's only explodes, the pilot's ship stripped and towed home, space mode ended, a hot bar that does not load cleared,
  everyone aboard killed). `SpaceServiceTests` gains `ShipClones_AndPlayersInSpace_AreTheCarriedRegistriesTheInstanceKeeps`; its fixture and
  `SpaceModeQueryTests` lose Area and Property. `ReloadStateCarrierTests` gains
  `AReloadFromTheParentBuildReadsThePendingLaunchesAndThePilotRegistriesFromTheOneTextTheSpaceServiceWrote` (the `CarriedFrom` form: one text
  written by the base's `SpaceService`, read by the head's `SpaceService` and `SpaceLaunchService`) and its adoption checks name
  `SpaceLaunchService`. `SpaceTranscriptTests` calls the launch and death members through the two parts (its unused `Space` property goes);
  both goldens are byte-identical. `SpaceSource.Homes` adds the two part files and the keys `ShipClones` and `PlayersInSpace`;
  `PlayerMessageAuditTests` reads the two part files. Every needle passes unchanged and every old test name is kept.
- **Departures from the map.** (1) `ReloadCarryHistory.txt` keeps the old key, which was line 59, not the map's 57 (lines were added above it
  since the map was written); the new key sorts in above it at 59. (2) `DomainMap.json` and `BootHandlerClassification.txt` are unchanged:
  the parts sit in the `extras` of the `Space` entry, as in c1 and c2, and no boot handler moves. (3) `SpaceTranscriptTests` loses its
  `Space` property, which nothing reads once the launch and death calls go through the parts. (4) `SpaceService.cs` keeps its
  `using SWLOR.Game.Server.Domain.World;`, which nothing in the file uses once Area and Property leave; it was left so the file's diff is only
  the moved members and the constructor, and any later part can drop it. (5) `DebtReport.md`'s `Space <-> World` pair counts 17 Space-side
  members, was 15: the launch and death parts both take `IPropertyService`. (6) `PlayerMessageAudit.json` is regenerated for the moved files
  and line numbers (8 rows re-keyed: launch 7, death 1; no message is added or removed). (7) `CrossDomainEdges.txt` and
  `EdgesIntoCoreAndPlatform.txt` are left at the base: regenerating them changed only counts.
- **Verification.** One build (`-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly -m:2`), then `dotnet test --no-build` with two workers.
  `SWLOR.Game.Server.Tests` with the 30 filters `SpaceLaunch` 36, `SpaceDeath` 12, `SpaceService` 30, `SpaceSource` 71, `SpaceTranscript` 2,
  `PropertyOnDemandLoading` 12, `PropertyExit` 0 (no test is named for it; `PropertyOnDemandLoadingTests` covers `PerformEmergencyExit`),
  `ShipManagement` 1, `SplitBootHandler` 4, `ReloadDigest` 10, `ReloadCarry` 10, `ReloadStateCarrier` 52, `Reload` 150, `BootHandler` 18,
  `ScriptHandler` 41, `PlayerSession` 4, `ConvertedService` 1114, `FacadeRemovalData` 7, `PlayerMessageAudit` 54,
  `PlayerFacingNameBroadcast` 4, `SpaceModeQuery` 7, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3,
  `PlayerSessionClassification` 4, `HandlerRename` 379, `ReloadHooks` 5, `ReloadAdoption` 4, `ReloadCarryHistory` 3 and
  `GameServicesAllocation` 8: 1,562 tests, 1,562 passed after the baseline commit (before it, 1,560: the two snapshot tests the baseline
  commit updates). `SWLOR.Game.Server.CharacterizationTests` 148 passed with no expectation changed. `SWLOR.Architecture.Tests` 300 passed
  after the baseline commit. `Domain/Space` coverage 62.4% from a `Space|ShipModule` run (floor 20). The seven mechanical scripts pass
  `-Check`. Token comparison (Roslyn, base against head, modifiers and namespace ignored): over the three classes, with receivers ignored and
  the named renames applied, every moved member is identical but `_pendingShipLaunches`, which differs only by its `[ReloadCarriedFrom]`
  attribute (99 of 109 keys identical; the other 9 are `SpaceService`'s old and new constructor, the two parts' constructors and the new
  `_launch`, `_space`, `ForgetPendingLaunch`, `ShipClones` and `PlayersInSpace`). Compared strictly, 92 are identical and 8 differ only by
  the `_space.` receiver, `_shipClones` -> `_space.ShipClones`, `_playersInSpace` -> `_space.PlayersInSpace`, `_pendingShipLaunches.Remove`
  -> `_launch.ForgetPendingLaunch` and the attribute. The interfaces: 56 of 63 declarations identical, the 7 others new
  (`ForgetPendingLaunch` and the six promotions). Callers: `PropertyExitDialog`, `ShipLaunchEngineTests` and `SpaceRecastEngineTests` differ
  only by `Space` -> `SpaceLaunch` or `SpaceDeath` and the constructor's interface, and `PendingLaunches` by the type it reads.
- **Engine and hot reload** (Docker slot stack-2, 2026-12-08 and 2026-12-09 UTC): base `309303fa23` against head `da94434f64`, filter
  `ShipLaunch|SpaceRecast|ShipManagement|StarshipDockReturn|Characterization` (`Characterization` 41, `ShipLaunch` 8, `ShipManagement` 8,
  `SpaceRecast` 4, `StarshipDockReturn` 2). Host entry 63 of 63 passed on both sides, native entry 63 of 63 on both, and every test has the
  same outcome base and head. `run-hot-reload-check.sh --reloads 2` on the head passed: generations 2 and 3 match the boot on 252 cache
  digests and the previous generation on 87 adopted and world digests. With `--engine-filter "HotReloadPlayers|HotReloadPendingLaunch"
  --reloads 2` and a temporary evidence test (not committed) holding three pilots: a launch under way across reload 1 enters space mode on
  arrival in generation 2, and the other, unstarted across reload 1, expires on the poll the reload restarted once the test moves its
  expiry into the past (the pilot stays aboard), then starts again, crosses reload 2 and enters space mode on arrival in generation 3; the
  third pilot stays in space through both reloads, still in `PlayersInSpace` with its `ShipClones` entry and pilot clone; after reload 2
  `ApplyDeath` ends its space mode and removes its clone entry, registry entry and pilot clone, and `ExitServer` (`mod_exit`, the exiting
  object set natively) for the other pilot in space leaves its ship clone in space and drops it from the registry. The carried
  `SpaceLaunchService._pendingShipLaunches` digest is equal across each reload (2 entries over reload 1, 1 over reload 2), and 254 cache and
  87 adopted digests match. `HotReloadStatusEffectKeysEngineTests` fails in every generation (71 keys expected, 74 found), as on the base
  since c2; every other test passed. Cross-build reload: the base booted with the base build of the evidence test, which prepared the three
  pilots (`_pendingShipLaunches` still on `SpaceService`), and `SWLOR.CLI --reload` loaded the head build once, staged outside the
  repository with the head's evidence test. In generation 2 the head's `SpaceLaunchService` holds both launches the base had pending (read
  through `[ReloadCarriedFrom]`); the one under way entered space mode on arrival, the unstarted one expired on the restarted poll, the pilot
  in space kept its clone and registry entry, and `ApplyDeath` and `ExitServer` behaved as above. The cache digests match the boot (254), and
  86 of the 87 adopted and world digests match generation 1 at quiescence; the 87th is the moved field, `SpaceService._pendingShipLaunches`
  -> `SpaceLaunchService._pendingShipLaunches`, 2 entries on both sides, whose line hashes (`b321f328b12ef00e`, `4fb4d9cfece2caef`) differ
  only because the digest mixes the declaring class's name in before the value: the value hash is `4677c3c8c13fc975` in both builds (the
  evidence test hashed it with `ReloadDigestHasher.Hash` after the base prepare and again at the head's first run), and that value under
  each name gives exactly the line the server dumped for that build. The base build fails `HotReloadStatusEffectKeysEngineTests` in
  generation 1 the same way. No test failed under load in these runs, so there was no load failure to rerun alone.
- **Client** (live tool, base `309303fa23` and head `da94434f64` builds, each with a temporary evidence driver that is not committed; one
  client; 2026-12-09 UTC). Every scene was played with real clicks (the ship's computer, the target, the starlane, the exit hatch and its
  dialog, the death panel, the options menu), base then head, and every message and state change matches.
  - Refusals, one click on the computer each, the driver setting up each case: "You do not have permission to pilot this starship.",
    "ERROR: Could not locate ship. Notify an admin.", "This ship's controls are in use.", "You do not have the ability to pilot this
    ship.", "Unable to locate this starship's space destination. Notify an admin." and "This starship's space destination is
    unavailable. Notify an admin."
  - Abandoned launch: with the space position moved off the orbit's walkable floor, the click reserves the launch (pending, not departed),
    the jump never starts, and 30 s later "Unable to reach this starship's space destination. Please try again or notify an admin." with
    the pilot still aboard and the launch gone.
  - Launch: the click jumps the pilot to Viscara orbit and enters space mode (ship appearance, shield and hull bars), saves the current
    position, marks the clone entry piloted, adds the pilot to `PlayersInSpace` and seats the pilot's copy in the interior.
  - Targeting and leaving the area: a click on a Septra Khanate Fighter opens its target window; a click on the starlane carries the ship
    to `space_midrim1`, where the target and its window are cleared and the current position is saved there.
  - Emergency exit: `/exit` puts the pilot back aboard with the ship cloned in space; a click on the hatch opens "Starship Exit", and
    "Emergency Exit" moves the pilot to the Veles dock and tows the ship (hull 1/50, shield 0, current position removed, clone gone).
  - Death in space: launched again with hull 1, the ship is killed ("Septra Khanate Fighter killed Agan Tarn"; on the base by a driver
    call of `SpaceDamage.ApplyHullDamage` from the fighter after its shot missed, on the head by the fighter's own shot). The death panel
    shows, space mode ends, the pilot's copy, clone entry and registry entry are gone, the current position is removed, and Respawn takes
    the pilot to the CZ-220 hangar.
  - Logging out in space: Escape, Exit to Main Menu, Yes. The ship's clone stays in space beside the pilot's last position, the pilot
    leaves `PlayersInSpace`, and the pilot's copy stays in the interior (on the base too).
  - Logging back in (a second run, base then head, the head build at `45555fdbef`): launched by a click on the computer, logged out in
    space as above, then the client was started again on the same profile and Play clicked. The pilot enters and is moved at once to
    the pilot seat in the ship's interior (`nw_0` (33.6, 38.0); two area loads), on foot: space mode ended, the active ship cleared,
    out of `PlayersInSpace`. The ship's clone stays in space where it was left (the same object, its `ShipClones` entry and current
    position kept), and the pilot's copy the logout left in the interior is gone. Chat: the welcome line, "[Server] You are now in a
    Full PVP Area.", a loading tip and the same line again; no space message. The login path (`EnterServer`, `WarpPlayerInsideShip`)
    does not move in this PR.

### P5-6d2 as built (2026-12-09)

Base `da94434f64` (P5-6d1's head), then the feature branch merged in through `origin/claude/mr-p5-6d1` (`2c54457e5d`, P5-6c2 among it);
commits `d8aaeb9a1b` (the split), `0c4c703728` (the tests), `56c038c9a3` (the baselines and the message audit), `0a5e58b0a0` (the merge's
test fix and the regenerated baselines) and this record. Moved bodies are token-identical but for the named rewrites (below).

- **Pilot appearance part** (`Domain/Space/SpacePilotAppearanceService.cs`, 106 lines; `ISpacePilotAppearanceService.cs`, 27 lines,
  `ClonePlayerAndSit`, `RestoreCharacterAppearance`, `DestroyPilotClone`): `_race`, `_space`, `_tintMap` and the constructor (3 services:
  Race, Space, TintMap). It stays at 3 services because P5-12k edits it next.
- **Exit part** (`SpaceExitService.cs`, 165 lines; `ISpaceExitService.cs`, 25 lines, `WarpPlayerInsideShip`, `ExitSpaceMode`, `CloneShip`):
  6 services (AbilityAura, CreatureStat, DB, EnmityChange, Space, SpacePilotAppearance).
- **Entry part** (`SpaceEntryService.cs`, 226 lines; `ISpaceEntryService.cs`, 21 lines, `EnterServer`, `EnterSpaceMode`):
  `EnterServer` (handler `mod_enter`, still `LoginOnly`, at its old place in the manifest), `EnterSpaceMode`, and `ReloadPlayerTlkStrings` and
  `ApplyShipModuleFeat` (private); 6 services (CreatureStat, DB, StatusEffect, Space, SpacePilotAppearance, SpaceExit).
- **`SpaceService`:** 1,409 -> 1,016 lines (map about 1,033) and 8 -> 4 services (AbilityCooldownVisual, DB, Gui, Recast); `IsShipAppearance`
  is public; `ISpaceService.cs` loses `EnterServer`, `EnterSpaceMode`, `WarpPlayerInsideShip`, `RestoreCharacterAppearance`,
  `ExitSpaceMode`, `CloneShip` and `DestroyPilotClone` and gains `IsShipAppearance` (255 lines). It stays in `LargeTypes.txt` (1,016).
  Launch now takes 6 services (Area, DB, Property, Space, SpaceEntry, SpaceExit) and death 7 (the pilot appearance part added). The map's
  counts of 7 and 8 for entry and exit include `SpaceModuleRecast` and `SpaceTarget`, which do not exist yet. No `Lazy<>`, `Func<>`, late
  lookup, new edge, cycle or static state; no type passes 10 services or 1,000 lines but `SpaceService` and the two others already listed.
- **Player list (D8):** `PlayerListService` takes `ISpaceModeQuery` in place of `Lazy<ISpaceService>` and asks it twice in `BuildRelation`;
  `DeferredResolution.txt` loses line 30.
- **Wiring:** `ServiceRegistrations.cs` (three `AddSingleton` lines), `GameServices.Space.cs` (`SpaceEntry`, `SpaceExit`,
  `SpacePilotAppearance`), `ConvertedServices.json` extras, `RemovedFacades.json` members, `ScriptHandlerOrder.txt`, `HandlerRenames.txt`
  and the `PlayerSessionClassification.txt` snapshot (`SpaceEntryService.EnterServer`).
- **Callers:** `StarportDockDialog` takes `ISpaceExitService` in place of `ISpaceService`; `SpaceChatCommand` (command name `exit`, not
  `space` as the map says) calls `SpaceExit.WarpPlayerInsideShip`; `ShipLaunchEngineTests` `Space.` -> `SpaceExit.` on three calls;
  one comment in `HitPointLimitEngineTests`.
- **Tests:** new `SpaceEntryServiceTests`, `SpaceExitServiceTests` and `SpacePilotAppearanceServiceTests`; `PlayerListServiceTests` gains
  two (the relation reads the space mode through the query, and never asks for a DM); the launch, death, `SpaceService` and
  `SpaceModeQuery` fixtures take the new constructors; the source readers (`SpaceSource` homes, `PlayerFacingNameBroadcastTests`,
  `CraftingStyleStatusEffectTests`, `CreditChargeContextTests`) follow the moved bodies.
- **Runs:** unit filters (`SpaceEntry`, `SpaceExit`, `SpacePilotAppearance`, `SpaceLaunch`, `SpaceDeath`, `SpaceService`, `SpaceSource`,
  `SpaceTranscript`, `SpaceModeQuery`, `PlayerList`, `PlayerFacingNameBroadcast`, `CraftingStyleStatusEffect`, `CreditChargeContext`,
  `LazyDependencyCycle`, `StarportDock`, `SpaceChatCommand`, `ShipManagement`, `SplitBootHandler`, `ReloadDigest`, `ReloadCarry`,
  `ReloadStateCarrier`, `Reload`, `BootHandler`, `ScriptHandler`, `PlayerSession`, `ConvertedService`, `FacadeRemovalData`,
  `HandlerRename`, `PlayerMessageAudit`) on the merged head: 1,721 tests, 1,720 passed; the one failure is
  `PlayerListRulesTests.Flags_ShipTheirIconsInTheUIHak`, which reads `SWLOR_Haks` (this worktree has no checkout of it). Every filter
  matched tests. `SWLOR.Game.Server.CharacterizationTests`: 148 of 148, no expectation changed. `SWLOR.Architecture.Tests` with
  `SWLOR_UPDATE_SNAPSHOTS=1`: 300 of 300; the baselines changed in `LargeTypes.txt` (`SpaceService` 1,409 -> 1,016) and
  `DeferredResolution.txt` (the `PlayerListService` line goes), with `DebtReport.md` following; the edge files changed only in member counts and
  are reverted. The seven mechanical scripts exit 0 with `-Check`; `PlayerMessageAudit.json` is regenerated (line numbers).
- **Token comparison** (Roslyn, base against head, `tok` tool kept outside the repository): the 11 moved or edited members, 3 identical and 8
  identical after the named rewrites, none differing; the 7 interface declarations identical; of 53 other `SpaceService` methods 52 identical
  (the other is the constructor); the callers differ only by the receiver and constructor rewrites.
- **Engine** (`ShipLaunch`, `HitPointLimit`, `StarshipDockReturn`, `Characterization`, 66 tests): base and head, host entry and native entry,
  all 66 passed with identical per-test outcomes in all four runs (on `da94434f64` and the head before the merge); after the merge of the feature branch (P5-6c2 in it) the head passed 66 of 66 on both entries again with the same outcomes (the base was not rerun on the merged tree). The hot reload check was rerun on the merged head with the same result, and the head client scenes were repeated on the merged build.
- **Hot reload** (`--engine-filter HotReloadPlayers --reloads 2`, head before the merge and again after it): 254 cache digests match the boot after each reload
  and 87 adopted and world digests match the previous generation; 16 of 17 tests pass in every generation, the failure being
  `HotReloadStatusEffectKeysEngineTests` (71 keys expected, 74 found), as on the base. The cross-build reload does not apply (the map's
  table names only c1 and d1).
- **Client** (live tool, base `da94434f64` and head builds, each with a temporary evidence driver that is not committed; one client; real
  clicks on the ship's computer, the dock and its conversation, the options menu and the chat line). Base then head match on every step:
  launch (appearance `SWLORShipNeutralGunship`, shield and hull bars, clone entry piloted, the pilot's copy seated in the interior);
  `/exit` (back aboard on foot, ship cloned in space); a click on the Viscara docking point and "[NPC] Veles Colony" (human appearance,
  clone entry and copy gone, the ship docked at the Veles dock); logging out in space (the clone stays in space, the pilot's copy stays in
  the interior). Three more scenes, base then head, matching on every step: (1) logging back in after the logout in space (key file placed by the coordinator, client relaunched on the same profile, real Play click): the player lands on foot at the pilot seat nw_0 (33.3, 38.1), space mode over, no active ship, the clone entry kept, the leftover pilot copy gone; (2) the player list's in-space marker with two real clients (the pilot in space, a second character with its own key rename and profile watching the list): selecting the pilot shows Call disabled with "That player cannot be reached from space."; (3) module feats: with a Combat Laser I fitted in high slot 1, entering space puts "F1 : Slot #1:Combat Laser I" on the hotbar. Screenshots and driver logs are kept in the run's evidence folder, not committed. The driver commands added for these scenes (perk, fit, rekey, openlist) are temporary and not committed.
