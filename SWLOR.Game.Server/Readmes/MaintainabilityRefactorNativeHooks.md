# Maintainability Refactor: Native Hooks (P5-16b part map)

The plan for moving the hook logic out of `Native/` and `NativeSinks/` and turning the "sink does no work" baseline into a guard:
P5-16b in [MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) (Items) and decision 3 of
[MaintainabilityRefactorDomainOrder.md](MaintainabilityRefactorDomainOrder.md) (`NativeSinks` counts as wiring under a guard like the
trampoline rule: a sink only forwards; the hook logic moves into Combat services). Status lives in
[MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-16b). The homes P5-7 created are in
[MaintainabilityRefactorCombatServicesSplit.md](MaintainabilityRefactorCombatServicesSplit.md) (Conflicts, the P5-16b note), and the content names
that ride along are in [MaintainabilityRefactorLogicToContent.md](MaintainabilityRefactorLogicToContent.md) ("Native and NativeSinks lines
(P5-16b)", D14). The format follows the [Character and Companions split](MaintainabilityRefactorCharacterCompanionsSplit.md). This file goes away
at cutover.

Measured on `feature/maintainability-refactor` at `a754238ab4` (2026-11-30, after P5-10g2) with `wc -l`, a scan of member spans (doc comments and
attributes included), the Phase 5 baselines (`SinkWork.txt`, `UpwardEdges.txt`, `StaticLookups.txt`, `StaticState.txt`, `ServicesPerType.txt`,
`LogicToContent.txt`, `DomainCycles.txt`) and their `DebtReport.md` detail, and a search of the server, the tests, the engine tests and the tools for
callers. Master facts come from `origin/master` at `e7f8963679`. Nothing was built for the measurements; the architecture tests were run once at the
end to show this guide changes no baseline. Part sizes and service counts are projections (about 10%); each PR re-measures.

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. A sink forwards to one handler.** Each sink keeps a `readonly` field of its handler, a constructor that only assigns it, and one-line
  forwards that pass the sink's own parameters as written (the exact shape `SinkWorkScanner` counts as no work). The handler's member has the sink
  method's signature, `nint original` included, so the engine function is called by the handler exactly where the sink calls it today. A handler
  with no state and no services may be a static class; its sink forwards to it statically (`=> Handler.Method(...)`), as `ResolveAttackRollSink`
  does today.
- **D2. Sinks are built by the container.** Each sink is registered by its contract interface, and `NativeSinkSet` is built from them in
  `Composition/NativeSinkRegistrations.cs`; `NativeSinks/NativeSinkFactory.cs` is deleted. Both entries bind the set in a new shared bootstrap step,
  `BindNativeSinks`, right after `BuildServiceContainer` and before `RegisterEventHandlers`: the native entry through `new NativeHookTable()` as
  today, the host entry through the `INativeSinkBinding` that `HostedBoot` now carries; `IGenerationBoot` hands the bound set back, and
  `GameGeneration.DisposeAsync` unbinds it as today. Nothing can call a hook between the old and the new binding point: constructors do not call
  the engine (hot reload rule 9), the hooks stay uninstalled until the boot handlers enable them, and on a reload the hooks are unbound in that
  window today as well.
- **D3. Where hook code lands.** Combat hook logic goes into new Combat parts. Engine glue that names no domain type stays in `Native/`
  (Platform): stateless members stay or become static members of the hook file; per-build state goes into an instance hook class in `Native/`
  built by the container (never back into a static field). Hook logic of other domains goes into a hook class of the domain that owns the
  behaviour when that domain is at or above everything the code names, otherwise of the lowest domain that is. A `Native/` file keeps its hook
  install and the members that name no domain type, hold no static state and are used outside the moved code; private helpers move with their
  callers.
- **D4. New files only.** No existing Combat service gains moved code. Existing files change only where they call a moved type
  (`TwinPistolAbilityService`, `CombatRecordDamageService`, two content files, the sinks) or gain a port (`IAbilityAuraService`).
- **D5. Moved code stays verbatim** except for the named rewrites ("Named rewrites"): receivers (a `GameServices` property or a moved static class
  becomes an injected field), `static` dropped where a member now reads instance state or services, visibility raised where another part calls a
  member, the attack tables reached through the part that owns them, the four cuts, `RangedWeaponAttackContext.Roll` renamed, and two ports. Every
  moved body is compared token by token (Tests).
- **D6. No upward edge, no cycle, no deferred resolution.** The two calls that would point up go through Combat-owned ports: the leash through the
  existing `ICombatLeash`, the Leadership weapon hit through a new `ILeadershipWeaponHitRecording` that `IAbilityAuraService` extends (the
  precedent is `ICombatLeash` in the Creatures split and D12 of the P5-2 map: the call text binds to the lower member). Every part's dependencies
  point down or across Combat, and no part depends on a part above it ("Dependencies"). No `Lazy<>`, `Func<>`, `IServiceProvider` or late lookup
  is added.
- **D7. The lower references into `Native` stay down.** `AppliedEffects` (read by `StatusEffectNativeService`, `StatusEffectSessionService`,
  `AIDecisionService`, `StealthService`) and `VitalityHitPoints.CalculateOddScoreBonus` (read by `SavedCharacter`) name no domain type and stay in
  `Native/`, so the `Character -> Native`, `Creatures -> Native` and `Foundation -> Native` rows of Appendix C of the domain order never point up
  (the paragraph after the measures table: they would only if the helper moved into Combat). `CombatRecorderService -> CombatRecorderEffectHooks`
  keeps calling `Install`, which stays in `Native/`. `TwinPistolAbilityService -> PairedRangedAttackCycle` becomes Abilities -> Combat (down).
- **D8. Content names ride along.** A content name moves with its code and keeps its `LogicToContent.txt` line, re-keyed to the new file (P5-2 D14
  and its table). The removals stay with their owners: `UsePerkFeat` and `EmbattledStatusEffect` (P5-16), `TwinPistolEquipmentValidation` and
  `PistolAnimationRemap` and the saber formula (P5-2o), `TemporaryHitPointEffects` (P5-2g).
- **D9. Static helpers the moved code calls stay static** (P5-12's, P5-16's and P5-2's work is not done twice): `WeaponAttackTiming`,
  `WeaponDamage`, `WeaponShotProfile.Capture`, `EquipmentPredicates`, `CombatRules`, `ColorToken`, `Random`, `Clock`, `Log`, `ServerManager.Executor`,
  the NWNX plugins and the content statics of D8.
- **D10. How a hook body reaches its services: through constructors only.** The sink is built by the container with its handler; the handler and
  every Combat part take their services through their constructors. No moved body uses `GameServices`. Four new parts get a `GameServices`
  property because content or engine tests call them statically (`CombatOffHandCycle`, `CombatPairedRangedPresentation`, `CombatSwingAnimation`,
  `CombatAttackWeapon`); P5-14 deletes them with the lookup when those callers take the parts through their constructors.
- **D11. State moves onto instances.** A static field that moves into a domain becomes an instance field of a container singleton, which a new
  build creates fresh, as a new build's assembly creates its statics fresh today. Markers move with the fields (`[ReloadState(Runtime)]` on the
  muzzle anchors); the one carried field, `RangedWeaponAttackContext._nextRoll`, keeps its key with `[ReloadCarriedFrom]`. Handlers and the reload
  hook move onto the part's instance and keep their events and positions (`HandlerRenames.txt` lines).
- **D12. Engine-only hook code keeps its own coverage measurement** (owner ruling, 2026-11-30, made for P5-2j). P5-2j gives
  `tools/Refactor/check_coverage.py` an `areaFiles` list in `CoverageFloors.json` (a path pattern, the area it counts in, and the reason) and the
  area `Engine-only code` (its first entry is the native `PlayerEquipmentStorage`, floor 0). Each PR that moves hook code into a `Domain/` folder
  adds an `areaFiles` entry per moved file and re-sets the area's floor by hand to its measurement in that PR (rounded down), with the reason in
  the PR. P5-16b2 moves no file, so it changes no coverage entry. The `Domain/` floors do not change, so they keep measuring unit-testable logic, and the overall figure does not move (lines move within
  `SWLOR.Game.Server`). The `Native` and `NativeSinks` floors are re-set by hand as their code leaves, with the reason in the PR (the floors
  file's documented by-hand edit).
- **D13. Top-down inside the combat code.** A piece moves only after every `Native/` caller of it has moved, so no `Native/` code ever calls a
  part through a lookup and no temporary upward edge appears. The order is: the paired and dual-wield cycles, the attack action, the attack roll,
  the damage roll, the presentation, the attack weapon context ("Order").
- **D14. Every part at or under 10 services and 1,000 lines; no method over 150.** The largest part is `CombatAttackMovementService` at about 370
  lines. Two parts sit at 10 (`CombatOffHandCycleService`, `CombatWeaponHitEffectsService`) and so does `TwinPistolAbilityService` after the move;
  each has a named fallback (Risks). Three of today's `ServicesPerType.txt` lines go (`AttackRollCritical` 11, `ResolveAttackRoll` 11,
  `DamageRollCreature` 12).
- **D15. The guard.** Once `SinkWork.txt` is empty, `NativeHookRulesTests.Every_native_sink_only_forwards` fails on any working sink member, the
  `SinkWork.txt` baseline and its debt measure go, and `SinkWorkScanner` stays as the rule's scanner (P5-16b13).

## What the code is

`Native/` holds 43 `.cs` files (4,558 lines) and `Symbols/` (the symbol table and its readme); `NativeSinks/` holds 18 sinks and the factory
(2,628 lines). The sinks do 2,194 lines of work in 120 members in 16 sinks (`SinkWork.txt`; `GetDamageRollSink` and `ResolveAttackRollSink` already
forward). The combat hook files reach services through 170 lookups (`StaticLookups.txt`, 16 files), the sinks through 50 (7 files); 51 lines of
`UpwardEdges.txt` (123 members) and 15 lines of `LogicToContent.txt` come from them.

### NativeSinks

| Sink | Lines | Work | What it does | Names (services, content) | State | Home |
|---|---:|---:|---|---|---|---|
| `OnAIActionAttackObjectSink` | 916 | 879 | Replaces the attack action: target checks, approach, delay, round, swing | `UsePerkFeat`, `TwinPistolEquipmentValidation`; PairedRangedTraits, OrdinaryAttackTraits, CombatQueries, CombatAttackTiming, WeaponAttackEligibility, Skill, TwinPistolEquipment, StatusEffectCombatEvent | none (tables in the hook file) | five Combat parts (b7, b8) |
| `ClientJsonUtf8GuardSink` | 279 | 225 | Repairs or rejects client NUI JSON with invalid UTF-8, reports per sender | PlayerName | instance: reports, text, flag, sender | UI hook (b4) |
| `VitalityHitPointsSink` | 222 | 190 | Odd-Vitality HP across seven engine functions | none | instance: three tables | `Native` hook class (b3) |
| `LegacyItemPropertiesSink` | 174 | 146 | Rewrites retired item property rows before the item loader | none | six static label arrays | `Native/LegacyItemProperties.cs` (b3) |
| `CombatRecorderEffectHooksSink` | 166 | 144 | Records damage and heal applications for the combat recorder | CombatRecorder, CombatRecordSession, CombatRecordDamage | none | Combat recorder part (b5) |
| `PlayerFileCheckpointSink` | 149 | 124 | Writes and restores the migration checkpoint and the craft file sequence in the BIC | `MigrationService` constant, `CraftSessionFileSequence`, `NwnCraftSessionWorld` | three static label arrays | Crafting hook (b4), labels stay in `Native` |
| `PlayerSlotAssignmentSink` | 135 | 109 | Rotates connection slots | none | instance: rotation, checked layer | `Native` hook class (b3) |
| `WeaponAttackAnimationSink` | 119 | 100 | The two per-frame object update hooks of the swing animation | none | none (playbacks in the hook file) | Combat part (b12) |
| `StaleDriveAfterJumpSink` | 96 | 75 | Corrects stale drive paths after a teleport | none | instance: watches | `Native` hook class (b3) |
| `ProgFxCoatEffectHooksSink` | 80 | 57 | Queues coat tint refreshes on visual effects and petrify | ProgFxCoat, TintMapApply | none | Companions hook (b4) |
| `NeckAppearanceSerializationSink` | 61 | 44 | Projects neck, shoulder and part-skin models into the sent appearance | the Companions model renderers (static) | none | Companions hook, static (b4) |
| `PlayerListNamePrivacySink` | 51 | 35 | Sends player-list additions per observer | none | none | `Native/PlayerListNamePrivacy.cs` (b3) |
| `PlayerCreationSink` | 49 | 35 | Records an accepted new character for initial setup | DB (`Entity.Player`) | none | Foundation hook (b4) |
| `ChatPortraitSpeakersSink` | 29 | 13 | Records each chat line's speaker for portrait tells | ChatPortraitTells | none | Social hook (b4) |
| `QuickbarFeatLoadingSink` | 22 | 10 | Applies quick cast preferences after the quickbar loads | QuickCast | none | Abilities hook (b4) |
| `SavedPlayerInventorySink` | 17 | 8 | Keeps saved item stacks apart while a player file loads | none | none | `Native/SavedPlayerInventory.cs` (b3) |
| `GetDamageRollSink` | 14 | 0 | Forwards to `Native.GetDamageRoll.ResolveWeaponDamage` | - | - | forwards to `CombatWeaponDamageRollService` (b10) |
| `ResolveAttackRollSink` | 14 | 0 | Forwards to `Native.ResolveAttackRoll.ResolveWeaponRoll` | - | - | forwards to `CombatAttackRollService` (b9) |
| `NativeSinkFactory` | 35 | - | Creates the set (not measured) | - | - | deleted; the set is built in Composition (b2) |

**Sink work to move for the guard to reach zero: 2,194 lines.** By home: Combat 1,123 (attack action 879, recorder 144, swing animation 100);
`Native` 563 (Vitality 190, legacy item properties 146, slots 109, stale drive 75, player list 35, saved inventory 8); UI 225; Crafting 124;
Companions 101; Foundation 35; Social 13; Abilities 10.

### Native

Kinds: **install** (the `[NWNEventHandler]` that enables the hook, `[BootPhase(NativeHook)]`), **logic** (game rules that name domain types),
**glue** (engine data access, engine constants, pure geometry or packet code that names no domain type), **data**.

| File | Lines | Kind | Domain names (upward lines) | Static state | Outcome |
|---|---:|---|---|---|---|
| `ResolveAttackRoll.cs` | 254 | install, logic, glue | Character, Combat, Foundation (3); `UsePerkFeat` | - | logic to the attack roll parts (b9); install, the attack result constants (now `internal`) and `IsSuccessfulAttackResult` stay |
| `AttackRollAccuracy.cs` | 191 | logic | Character, Combat, Foundation, Items (4); `UsePerkFeat` | - | accuracy and defense parts (b9); deleted |
| `AttackRollCritical.cs` | 133 | logic | Character, Combat, Foundation (3); `UsePerkFeat` | - | critical and critical rate parts (b9); deleted |
| `AttackRollDefense.cs` | 85 | logic | Character, Combat, Foundation (3); `UsePerkFeat` | - | defense part (b9); deleted |
| `AttackRollFeedback.cs` | 80 | logic | Character, Combat, Foundation (3); `UsePerkFeat` | - | feedback part (b9); deleted |
| `AttackRollSettlement.cs` | 84 | logic | Character, Combat, Foundation (3); `UsePerkFeat`, `EmbattledStatusEffect` | - | settlement part (b9); deleted |
| `GetDamageRoll.cs` | 400 | install, logic | Character, Combat, Foundation (3); `UsePerkFeat` | - | damage roll, target and force conversion parts (b10); install stays |
| `DamageRollCreature.cs` | 151 | logic | Combat, Foundation (2) | - | creature damage, stats and mitigation parts (b11); deleted |
| `DamageRollHitEffects.cs` | 96 | logic | Combat, Foundation (2) | - | hit effects part (b11); deleted |
| `DamageRollMitigation.cs` | 109 | logic | Combat, Foundation (2) | - | mitigation part (b11), `ResolveDamagePower` to the attack weapon part (b14); deleted |
| `DamageRollWeapon.cs` | 148 | logic | Character, Combat, Foundation, Items (4) | - | stats part (b11); deleted |
| `WeaponDamageProfile.cs` | 20 | data | Foundation (1) | - | `Domain/Combat/WeaponDamageProfile.cs`, public (b11) |
| `OnAIActionAttackObject.cs` | 266 | install, logic, glue | Combat (1) | 2 tables | tables, movement plan and leash cancel to the movement part (b7); install, engine constants, records and engine geometry stay (about 130 lines) |
| `AttackSwing.cs` | 22 | data | Foundation (1) | - | `Domain/Combat/AttackSwing.cs`, public (b7) |
| `WeaponAttackCycle.cs` | 186 | logic | Abilities, Character, Combat, Items (4); `UsePerkFeat` | pending hands | off-hand cycle part (b6); `GetAttackWeapon` to the attack weapon part (b14); deleted in b14 |
| `PairedRangedAttackCycle.cs` | 235 | logic | Abilities, Character, Combat, Foundation, Items (5); `UsePerkFeat` | pending hands | off-hand cycle and paired shot parts (b6); deleted |
| `ResolvedCombatDamage.cs` | 40 | logic | Combat, Foundation (2) | - | paired shot part as `ApplyResolvedDamage` (b6); deleted |
| `RangedWeaponAttackContext.cs` | 76 | logic | Combat, Foundation (2) | 3 (one carried) | attack weapon part, `Roll` to `WeaponRollShot` (b14); deleted |
| `PairedRangedPresentation.cs` | 274 | logic, glue | Character (1, `ITwinPistolPairQuery`); `PistolAnimationRemap` | 5 (3 runtime) | anchors, handlers and launches to the presentation part (b12); muzzle geometry, constants and offsets stay (about 75 lines) |
| `WeaponAttackAnimation.cs` | 316 | install, logic, glue | Combat (1, `CombatRules`) | playbacks | playbacks, timing and the heartbeat to the swing animation part (b12); install and packet glue stay (about 215 lines) |
| `CombatRecorderEffectHooks.cs` | 74 | install, glue | Combat (1); `TemporaryHitPointEffects` | - | the two pool reads to `CombatRecordHitPointReads` (b5); `Install` stays |
| `AppliedEffects.cs` | 52 | glue | - | - | stays (D7) |
| `VitalityHitPoints.cs`, `VitalityPlayerState.cs` | 26, 32 | install, glue | - | - | stay (D7); the sink body joins them as `VitalityHitPointsHook` (b3) |
| `StaleDriveAfterJump.cs`, `StaleDriveDecision.cs`, `StaleDriveState.cs` | 87, 15, 17 | install, glue | - | - | stay; `StaleDriveAfterJumpHook` joins them (b3) |
| `PlayerSlotAssignment.cs`, `PlayerSlotRotation.cs` | 84, 74 | install, glue | - | 1 (`HookDisabled`) | stay; `PlayerSlotAssignmentHook` joins them (b3) |
| `LegacyItemProperties.cs` | 48 | install, glue | `SaberRecalibration` | 1 table | stays and takes the sink's conversion, about 195 lines (b3); the formula is P5-2o's |
| `PlayerListNamePrivacy.cs` | 18 | install | - | - | stays and takes the sink's dispatch (b3) |
| `SavedPlayerInventory.cs`, `SavedPlayerClassLayout.cs` | 52, 140 | install, glue | - | 1, 4 | stay; `CompareItem` joins (b3) |
| `PlayerFileCheckpoint.cs` | 25 | install | - | - | stays and takes the three GFF labels and `ReadCharacterId` (b4) |
| `ClientJsonUtf8Guard.cs`, `ClientJsonRepairReport.cs`, `UbjsonTextRepair.cs`, `Utf8TextRepair.cs` | 30, 61, 349, 107 | install, glue, data | - | 2 counters | stay (the counters are read outside the hook) |
| `ChatPortraitSpeakers.cs`, `NeckAppearanceSerialization.cs`, `PlayerCreation.cs`, `ProgFxCoatEffectHooks.cs`, `QuickbarFeatLoading.cs` | 23, 18, 21, 22, 17 | install | - | - | stay |

**Hook logic to move out of `Native/`: about 2,360 member lines** (attack roll 650, damage roll 780, cycles 390, attack action 150, presentation
200, swing animation 100, weapon context 55, recorder reads 40). With the sink work, P5-16b moves about **4,560 lines**: Combat 3,480, `Native`
(from the sinks) 560, UI 225, Crafting 125, Companions 100, Foundation 35, Social 15, Abilities 10.

**After P5-16b, `Native/` keeps** the 18 hook files and their engine glue: 15 files are deleted (the five `AttackRoll*.cs`, the four
`DamageRoll*.cs`, `WeaponDamageProfile.cs`, `AttackSwing.cs`, `PairedRangedAttackCycle.cs`, `ResolvedCombatDamage.cs`,
`RangedWeaponAttackContext.cs`, `WeaponAttackCycle.cs`) and three are added (`VitalityHitPointsHook.cs`, `StaleDriveAfterJumpHook.cs`,
`PlayerSlotAssignmentHook.cs`): 31 `.cs` files, about 2,500 lines, none of which names a domain type, uses the lookup or names content (except
`LegacyItemProperties.cs` until P5-2o). Why each stays: hook installs must be `SWLOR.Game.Server.Native.<HookFile>` (`NativeSinkBindingTests`) and
are `[BootPhase(NativeHook)]` handlers; the rest reads or writes engine memory, GFF fields or packets with engine constants and is used by code of
several domains (`AppliedEffects`, the muzzle geometry, the packet projection, the attack result codes), or holds counters other code reads.
`NativeSinks/` keeps 18 forwarding sinks of about 15 to 45 lines each (the Vitality sink forwards seven methods).

## Homes

All Combat parts go in `Domain/Combat/`, namespace `SWLOR.Game.Server.Domain.Combat`, each with its own interface `I<Part>`, listed in
`ConvertedServices.json` as parts (extras) of `Combat` (sorted), except `CombatRecordDamageEffectHooksService`, a part of `CombatRecordDamage`.
No name starts with a longer Combat service name (`CombatPoint`, `CombatRating`, `CombatRecorder`, `CombatRecordAbility`,
`CombatDeflectionReaction`), so `UnitClassifier` counts each as a part of `Combat`, and `CombatRecordDamageEffectHooksService` as a part of
`CombatRecordDamage`. They are `public class` (as the P5-7 parts), `unsafe` where a member takes a pointer. "Final" service counts are after every
PR; "at birth" gives the count in the PR that adds the part.

### Combat parts

| Part (PR) | From | Public members (interface) | Lines | Services (final) |
|---|---|---|---:|---|
| `CombatAttackActionService` (b8) | the sink: `AttackObject`, `IsActiveAttackTarget`, `ApproachAttackTarget` | `int AttackObject(void* creature, void* node)` | 270 | 8: PairedRangedTraits, OrdinaryAttackTraits, CombatQueries, CombatAttackTiming, WeaponAttackEligibility, OffHandCycle, AttackMovement, AttackReady |
| `CombatAttackMovementService` (b7) | the sink: `MoveTowardAttackTarget`, `QueueMoveToAttackTarget`; the hook file: both tables, `CreateBlockedLineMovementPlan`, `GetRangedLineRepositionDestination`, `GetRangedRepositionDirection`, `AlternateRangedRepositionDirection`, `ResolveEngineDesiredAttackRange` (static), `TryCancelAttackForCombatLeash` | `Dictionary<uint, DateTime> CreatureAttackDelays { get; }`, `Dictionary<uint, float> RangedRepositionDirections { get; }`, `TryCancelAttackForCombatLeash`, `MoveTowardAttackTarget` | 370 | 2: `ICombatLeash`, CombatAttackTiming |
| `CombatAttackReadyService` (b8) | the sink: `ResolveReadyAttack` | `int ResolveReadyAttack(...)` | 160 | 9: AttackMovement, TwinPistolEquipment, PairedRangedTraits, OrdinaryAttackTraits, Skill, AttackSwing, AttackRound, SwingAnimation (b12), AttackWeapon (b14); 7 at birth |
| `CombatAttackRoundService` (b7) | the sink: `ProcessUnpausedCombatRound`, `ProcessPendingAction`, `ResolvePendingAttack` | `int ProcessUnpausedCombatRound(...)` | 250 | 3: AttackMovement, CombatAttackTiming, AttackSwing |
| `CombatAttackSwingService` (b7) | the sink: `CalculateAttackSwing`, `ResolveSwing` | `AttackSwing CalculateAttackSwing(...)`, `void ResolveSwing(...)` | 180 | 4: StatusEffectCombatEvent, CombatAttackTiming, OffHandCycle, SwingAnimation (b12); 3 at birth |
| `CombatOffHandCycleService` (b6) | `WeaponAttackCycle` except `GetAttackWeapon`; `PairedRangedAttackCycle` except `ResolveCompanion` | `ResolveDualWield`, `CancelPendingHand`, `Resolve`, `HasPendingCompanion`, `Cancel`, `ForgetDestroyed`; static `PrepareDualWieldAttacks`, `CompanionDelaySeconds` | 340 | 10: StatusEffectCombatEvent, PowerGloveEquipment, CombatPoint, Skill, `ILeadershipWeaponHitRecording`, Loot, TwinPistolEquipment, PairedRangedShot, SwingAnimation (b12), PairedRangedPresentation (b12); 8 at birth |
| `CombatPairedRangedShotService` (b6) | `PairedRangedAttackCycle.ResolveCompanion`; `ResolvedCombatDamage.Apply` as private `ApplyResolvedDamage` | `void ResolveCompanion(CNWSCreature creature, CNWSObject target, WeaponShotProfile profile)` | 130 | 9: AttackWeapon (b14), AttackRoll (b9), WeaponDamageRoll (b10), PairedRangedPresentation (b12), `ILeadershipWeaponHitRecording`, Loot, CombatRecorder, CombatPoint, TwinPistolMastery; 5 at birth |
| `CombatPairedRangedPresentationService` (b12) | `PairedRangedPresentation`: the three anchor tables, `Prepare`, `GetLaunchCount`, `ReleaseAllForReload`, `Release`, `Park`, `MoveIfNeeded`, `VisualScale`, `ParkSettledActors`, `StartParking`, `OnCompanionLaunch`, `OnAbilityWeaponLaunch`, `OnLaunch`, `Launch`, `DestroyAnchors`, the handlers, the two private constants | `Prepare`, `GetLaunchCount`, `Release`, `Park`, `OnCompanionLaunch`, `OnAbilityWeaponLaunch`, `ReleaseFor`; handlers and the reload hook on the instance | 210 | 1: TwinPistolEquipment |
| `CombatSwingAnimationService` (b12) | `WeaponAttackAnimation`: playbacks, `Playback`, `CalculateSwingDuration` (static), `Capture`, `Cancel`, `CompleteOffHand`, `IsPlaying`, `TryGetPlayback`, `ObserverStage`, `NeedsAnimationUpdate`, `ClearInactive` (heartbeat); the sink: `ComputeUpdate`, `WriteUpdate`, `WriteObjectUpdate` | `Capture`, `Cancel`, `CompleteOffHand`, `IsPlaying`, `NeedsAnimationUpdate`, `ComputeUpdate`, `WriteUpdate` | 260 | 0 |
| `CombatAttackWeaponService` (b14) | `RangedWeaponAttackContext` (all, `Roll` aside); `WeaponAttackCycle.GetAttackWeapon` and `OffHandAttackType`; `ResolveDamagePower` from the mitigation part | `SelectProfile`, `GetProfile`, `IsSimulated`, `GetWeapon`, `BeginRoll`, `GetRoll`, `Clear`, `GetAttackWeapon`, `ResolveDamagePower` | 140 | 1: PowerGloveEquipment |
| `CombatForceConversionStanceService` (b10) | `GetDamageRoll`: `PrepareForceConversionStanceAttack`, `SettleForceConversionStanceAttack`, `ApplyForceConversionStance`, the two local-variable constants | the three, public | 75 | 1: Stat |
| `CombatAttackRollService` (b9) | `ResolveAttackRoll.ResolveWeaponRoll` | `void ResolveWeaponRoll(void* thisPtr, void* pTarget)` | 120 | 9: AttackWeapon (b14), WeaponAttackEligibility, Skill, ForceConversionStance (b10), CombatQueries, MeleeTechnique, PairedRangedTraits, StatusEffectCombatEvent, CreatureAttackRoll; 7 at birth |
| `CombatCreatureAttackRollService` (b9) | `ResolveAttackRoll.ResolveCreatureTargetRoll` (cut: the hit and miss branch goes to the settlement part) | `void ResolveCreatureTargetRoll(...)` | 95 | 8: AttackAccuracy, AttackDefense, AttackSettlement, AttackFeedback, CombatQueries, CombatRateModifiers, CombatAbilityHit, CombatDamageReflection |
| `CombatAttackAccuracyService` (b9) | `AttackRollAccuracy`: `GetAttackerAccuracy`, `GetAccuracyModifiers`, `CalculateRangeModifiers`, the constants | `GetAttackerAccuracy`, `GetAccuracyModifiers` | 140 | 7: CombatQueries, AttackWeapon (b14), CombatRating, Stat, MeleeTechnique, CombatDamageModifiers, Item; 6 at birth |
| `CombatAttackDefenseService` (b9) | `AttackRollDefense` (all); `AttackRollAccuracy.GetHitChanceModifier` | `GetDefenderEvasion`, `GetHitChanceModifier`, `CheckDeflection` | 110 | 8: CombatRating, CombatRateModifiers, CombatDamageTaken, CombatDeflectionReaction, AttackFeedback, CombatSuppression, CombatAbilityHitAdjustment, CombatQueuedAbilityBonus |
| `CombatAttackCriticalService` (b9) | `AttackRollCritical.ResolveHitResult` | `ResolveHitResult` | 85 | 8: CombatAbilityBonus, CombatAttackTiming, CombatQueuedAbilityBonus, CombatRateModifiers, CombatDamageModifiers, TemporaryStatModifier, PlayerName, AttackCriticalRate |
| `CombatAttackCriticalRateService` (b9) | `AttackRollCritical`: `CalculateCriticalRateModifier`, `GetCriticalSkillRank` | both, public | 65 | 5: Stat, CombatDamageModifiers, CombatAbilityHitAdjustment, Skill, DB |
| `CombatAttackSettlementService` (b9) | `AttackRollSettlement.SettleAttackRoll`; the new `ApplyRollResult` (cut) | `SettleAttackRoll`, `ApplyRollResult` | 120 | 8: CombatDamageTakenEffects, CombatRecorder, ForceConversionStance (b10), CombatQueuedAbilityBonus, PairedRangedTraits, StatusEffectCombatEvent, AttackCritical, CombatActivity; 7 at birth |
| `CombatAttackFeedbackService` (b9) | `AttackRollFeedback` (all) | `SendAttackFeedback`, `BuildDeflectionFeedback` | 70 | 2: CombatFeedback, PlayerName |
| `CombatWeaponDamageRollService` (b10) | `GetDamageRoll`: `ResolveWeaponDamage`, `LogAttackInfo`, `GetFallbackAttackWeapon`, `GetCreatureNaturalWeapon`, `LogDamageCalculation`, `IsLandedAttackOnDamageableTarget`, the attribute constants | `int ResolveWeaponDamage(void* thisPtr, void* pTarget, int bOffHand, int bCritical, int bSneakAttack = 0, int bDeathAttack = 0, int bForceMax = 0, Action<Action> convertedDamageScheduler = null, Action<Action<int>> weaponImpactScheduler = null, Action<Func<int>> damageTakenResolverCapture = null)` | 185 | 9: AttackWeapon (b14), WeaponAttackEligibility, WeaponDamageStats (b11), Skill, ForceConversionStance, CombatRating, CombatPoint, WeaponDamageTarget, WeaponHitEffects (b11); 6 at birth |
| `CombatWeaponDamageTargetService` (b10) | `GetDamageRoll`: `ProcessDamage`, `ApplyNonCreatureOrdinaryAttackDamage` (static), `AddDamageToAttackData`, `CalculateTargetSpecificDamage` | `ProcessDamage`; static `ApplyNonCreatureOrdinaryAttackDamage` | 140 | 7: CombatAutoAttackEffects, AttackWeapon (b14), Stat, StatusEffectCombatEvent, CombatDamageReflection, CreatureWeaponDamage (b11), CombatDamageRoll; 5 at birth |
| `CombatWeaponDamageStatsService` (b11) | `DamageRollWeapon` (all); the new `CalculateAttackDamage` (cut B) | `ExtractWeaponDamageProfile`, `GetWeaponDamageAbilityType`, `GetWeaponDeltaCap`, `ApplyCombatModeBonus`, `ApplyMightModifierDamageBonus`, `CalculateAttackDamage` | 165 | 7: CombatQueries, CombatRating, Stat, Item, CombatAbilityBonus, CombatHitEffects, MeleeTechnique |
| `CombatCreatureWeaponDamageService` (b11) | `DamageRollCreature.CalculateCreatureDamage` with cuts D, B and T | `CalculateCreatureDamage` | 110 | 8: WeaponDamageMitigation, WeaponDamageStats, MeleeTechnique, CombatDamageModifiers, CombatFeedback, CombatQueuedAbilityBonus, CombatAutoAttackEffects, AttackWeapon (b14); 7 at birth |
| `CombatWeaponDamageMitigationService` (b11) | `DamageRollMitigation` (all; `ResolveDamagePower` leaves in b14); the new `ResolveCreatureDefense` (cut D) and `ApplyCreatureDamageTail` (cut T, with `ElectricalDroidMultiplier`) | `CaptureDamageTakenResolution`, `ApplyCreatureDamageTaken`, `ResolveCreatureDefense`, `ApplyCreatureDamageTail` | 150 | 9: CombatGuardedHit, CombatDamageTakenEffects, CombatDamageTaken, CombatAbilityBonus, CombatDamageReflection, Resistance, CombatRating, CombatDamageModifiers, AttackWeapon (b14, in place of PowerGloveEquipment) |
| `CombatWeaponHitEffectsService` (b11) | `DamageRollHitEffects` (all) | `CompleteShot`, `ApplyLandedHitEffects` | 95 | 10: PairedRangedTraits, OrdinaryAttackTraits, TwinPistolMastery, CombatPoint, CombatResources, CombatFeedback, CombatCriticalHitEffects, CombatRecorder, CombatHitEffects, AttackWeapon (b14); 9 at birth |
| `CombatRecordDamageEffectHooksService` (b5, part of `CombatRecordDamage`) | the sink: `ApplyDamage`, `ApplyHeal`, `LogFailure` | `ApplyDamage`, `ApplyHeal` | 170 | 3: CombatRecorder, `ICombatRecordSession`, CombatRecordDamage |

Service names are the `GameServices` property names; the injected type is the property's type (`ICombatLeash` for the leash, the new port for
`AbilityAura`). Parts named here by their short name are the `Combat<Name>Service` parts of this table.

**Other new Combat types.** `ILeadershipWeaponHitRecording` (b6, `Domain/Combat/`): `void RecordLeadershipWeaponHit(uint player, uint target);`
`IAbilityAuraService` extends it (the member moves to the port; `AbilityAuraService` is unchanged) and `ServiceRegistrations` aliases it
(`services.AddSingleton<ILeadershipWeaponHitRecording>(provider => provider.GetRequiredService<IAbilityAuraService>())`, the form of the
`IDisplayNameLookup` line). `CombatRecordHitPointReads` (b5, static): `GetHitPointsExcludingTemporary`, both `CaptureTemporaryHitPointPools` and
`EngineTemporaryHitPointsEffectType`, the pure native reads of `CombatRecorderEffectHooks`. `AttackSwing` (b7), `WeaponDamageProfile` (b11) and
`WeaponRollShot` (b14, the former `RangedWeaponAttackContext.Roll`) become public types of their own files (a public interface may not take an
internal type).

### Hooks outside Combat

| Hook (PR) | File | Kind | Members | Services |
|---|---|---|---|---|
| `VitalityHitPointsHook` (b3) | `Native/VitalityHitPointsHook.cs` | `public sealed unsafe class`, registered as itself | all sink members and its three tables | none |
| `StaleDriveAfterJumpHook` (b3) | `Native/StaleDriveAfterJumpHook.cs` | same | `JumpToPoint`, `AddDriveAction`, the watches | none |
| `PlayerSlotAssignmentHook` (b3) | `Native/PlayerSlotAssignmentHook.cs` | same | `SetSlidingWindow`, `HoldBackSlotsBefore`, `Release`, `Disable`, the rotation and checked layer | none |
| `LegacyItemProperties` (b3) | `Native/LegacyItemProperties.cs` | static, existing | the sink's `LoadItem` and its helpers, constants and labels | none |
| `PlayerListNamePrivacy` (b3) | `Native/PlayerListNamePrivacy.cs` | static, existing | `SendPlayerListAdd`, `Dispatch`, the three recipient constants | none |
| `SavedPlayerInventory` (b3) | `Native/SavedPlayerInventory.cs` | static, existing | `CompareItem` | none |
| `ChatPortraitSpeakersHook` (b4) | `Domain/Social/` with `IChatPortraitSpeakersHook` | instance | `Send` | ChatPortraitTells |
| `ClientJsonUtf8GuardHook` (b4) | `Domain/UI/` with `IClientJsonUtf8GuardHook` | instance | `HandleNuiEvent`, `ReadJson` and every private member, the four state fields | PlayerName |
| `NeckAppearanceSerializationHook` (b4) | `Domain/Companions/` | static | `Write` | none (the renderers are static) |
| `ProgFxCoatEffectHook` (b4) | `Domain/Companions/` with `IProgFxCoatEffectHook` | instance | the four hooks, `QueueVisualEffect`, `QueueCreature`, `LogFailure` | ProgFxCoat, TintMapApply |
| `PlayerCreationHook` (b4) | `Domain/Foundation/` with `IPlayerCreationHook` | instance | `Validate`; `RecordValidatedCreation` stays `internal static` | DB |
| `PlayerFileCheckpointHook` (b4) | `Domain/Crafting/Minigame/` | static | `Save`, `Load`, `ReadStats`, `RestoreCheckpoint` | none; the three GFF labels, `CharacterIdFieldName` and `ReadCharacterId` stay in `Native/PlayerFileCheckpoint.cs` as `internal static` (a static array in `Domain` breaks the static-state rule) |
| `QuickbarFeatLoadingHook` (b4) | `Domain/Abilities/` with `IQuickbarFeatLoadingHook` | instance | `LoadQuickButtons` | QuickCast |

Why these homes (D3): the chat portrait, coat, neck, creation and quickbar hooks sit in the domain of the one service or helper they call. The
client JSON guard is about NUI messages, which UI owns, and UI sits above `PlayerName` (Character), the only domain type it names. The file
checkpoint belongs to the character file (Foundation) but names the craft session types, so it goes to the lowest domain at or above them,
Crafting, beside `CraftSessionFileSequence` (the craft login handler already moved there, `HandlerRenames.txt` line 420). The `Native` hook
classes are registered as their sealed types, so the per-frame Vitality hooks call them without an interface dispatch.

## Dependencies

Checked against the order (bottom to top: Platform, Foundation, Character, UI, Gameplay, Items, Administration, Combat, Abilities, Creatures,
Crafting, World, Companions, Quests, Space, Economy, Social; content above all logic).

| New or moved | Target | Uses (highest) | Callers (lowest) |
|---|---|---|---|
| The 26 Combat parts, the port, `CombatRecordHitPointReads`, the three data types | Combat | Combat (Items for `Item` and `Loot`; Character; Foundation; Platform) | the sinks (wiring), Abilities (`TwinPistolAbilityService`), content and engine tests through `GameServices` |
| `VitalityHitPointsHook`, `StaleDriveAfterJumpHook`, `PlayerSlotAssignmentHook`, the static additions | Platform | Platform (`Core`, NWN API, `SWLOR.Game.NativeHooks`) | the sinks |
| `ChatPortraitSpeakersHook` | Social | Social | the sink |
| `ClientJsonUtf8GuardHook` | UI | Character (`PlayerName`), Platform | the sink |
| `NeckAppearanceSerializationHook`, `ProgFxCoatEffectHook` | Companions | Companions | the sinks |
| `PlayerCreationHook` | Foundation | Foundation | the sink |
| `PlayerFileCheckpointHook` | Crafting | Crafting, Foundation, Platform | the sink |
| `QuickbarFeatLoadingHook` | Abilities | Abilities | the sink |

**Part graph (no cycle).** Bottom to top: AttackWeapon, ForceConversionStance, SwingAnimation, AttackFeedback, AttackCriticalRate,
PairedRangedPresentation, WeaponDamageStats, AttackMovement; then AttackAccuracy, AttackDefense (on Feedback), AttackCritical (on CriticalRate),
WeaponDamageMitigation, WeaponHitEffects; AttackSettlement (on Critical), CreatureWeaponDamage (on Mitigation, Stats); CreatureAttackRoll,
WeaponDamageTarget (on CreatureWeaponDamage); AttackRoll, WeaponDamageRoll; PairedRangedShot; OffHandCycle; AttackSwing; AttackRound; AttackReady;
AttackAction. `CombatRecordDamageEffectHooksService` sits on the recorder, the session core and `CombatRecordDamageService`, none of which takes it.
`TwinPistolAbilityService` takes OffHandCycle and PairedRangedPresentation; nothing below it takes `TwinPistolAbilityService`.
`AbilityAuraService` takes Status, Party, Stat and `CombatPoint` services and none of the parts, so the port adds no construction cycle.

**Upward edges.** `UpwardEdges.txt` loses all 51 `Native/` lines (123 members) and gains none: the leash goes through `ICombatLeash`
(`hook: Native -> Creatures`), the aura through the port (`hook: Native -> Abilities`), and everything else the parts name is Combat or below.
`DomainCycles.txt` loses `Abilities <-> Platform` (b6), `Items <-> Platform` (b11), `Combat <-> Platform` and `Foundation <-> Platform` (b14):
their `Platform -> X` halves came only from `Native/`. `Character <-> Platform` stays (`ApplicationSettings`, P5-1h's line).

## How a hook body reaches its code

- **Thread.** Hooks run on the engine thread inside the engine call that NWNX intercepted. Nothing about that changes: the trampoline still reads
  its sink from its `volatile` static field and calls it; the sink now makes one more interface or direct call to its handler. Bodies that wrapped
  their work in `ServerManager.Executor.ExecuteInScriptContext` keep the wrap at the same place, now inside the handler.
- **Services.** The container builds every sink with its handler (D2), and every handler and part takes its services through its constructor
  (D10). On the attack path that replaces about 220 lookups (170 in `Native/`, 50 in `NativeSinks/`) and about 70 static calls between the moved
  pieces with injected fields. The lambdas and local functions that used static services now capture `this` in the closure object they already
  allocate, so no allocation is added.
- **Hot reload.** The trampolines (`SWLOR.Game.NativeHooks`, never reloaded) hold only the current set in their volatile fields, the engine
  functions' pointers and two thread-static data scopes (`VitalityRecalculation.Current`, `PlayerFileLoadDepth`), as today. The sinks, their
  handlers and every service they reach belong to the generation's container and are released when `GameGeneration.DisposeAsync` unbinds the set,
  so nothing a reload replaces is captured outside the generation; `RealBuildReloadTests` (25 reloads, zero retained contexts) and the reload check
  prove it per PR. State that moves keeps its lifetime (D11): the attack tables, pending hands, playbacks and anchors were statics that died with
  their build and are now singletons that die with it; `_nextRoll` stays carried under its old key.
- **Later items.** P5-12 has no hook body left to move, but it converts the `Native/` install classes that read `NativeHookAccess` into container-built singletons (`MaintainabilityRefactorStaticHelpers.md`, D16, which supersedes the earlier "no file left" note here): P5-12r takes the 13 install classes no P5-16b PR edits after b6, and P5-12s takes the other five after b14 and P5-2o. P5-14 deletes the four `GameServices` properties of D10 when
  `TwinPistolCombatLifecycle` and `PistolAnimationRemap` (content waves) and the engine tests (the runner's factory) take the parts through their
  constructors. P5-16's `UsePerkFeat` split rewrites the `UsePerkFeat.X` call sites in the parts (11 part files after b10: attack roll,
  accuracy, defense, critical, settlement, feedback, force conversion, damage target, off-hand cycle, shot, action).

## Named rewrites

Every difference the token comparison may report, by PR. Anything else is a defect.

- **Everywhere:** the receiver of a service call (`GameServices.Stat.X`, or `Stat.X` under `using static GameServices`) becomes the injected field
  (`_stat.X`); field names follow the P5-7 parts (`_queries`, `_rateModifiers`, `_attackTiming`, ...) or, for a new one, the property name in camel
  case without a leading `Combat`. A call into a moved static class becomes a call on its part (`AttackRollAccuracy.GetAttackerAccuracy(` ->
  `_accuracy.GetAttackerAccuracy(`); a call to a member that moved into the same class loses its receiver. `static` is dropped from a member that
  reads instance state or a field; `private` or `internal` becomes `public` where another part or the sink calls the member. The
  `using static SWLOR.Game.Server.Composition.GameServices;` line goes from every moved file.
- **b3:** none beyond moving members between classes (`LegacyItemProperties.ConvertedVariable` and `TryGetLegacyDamageBonus` keep their qualified
  text inside their own class).
- **b4:** `PlayerFileCheckpoint`'s three labels, `CharacterIdFieldName` and `ReadCharacterId` move into `Native/PlayerFileCheckpoint.cs` as
  `internal static`; the Crafting hook reads them through `using static SWLOR.Game.Server.Native.PlayerFileCheckpoint` (same text).
- **b5:** `CombatRecorderEffectHooks.CaptureTemporaryHitPointPools(` and `.GetHitPointsExcludingTemporary(` -> `CombatRecordHitPointReads.` (in the
  part and in `CombatRecordDamageService`, two sites).
- **b6:** `ResolvedCombatDamage.Apply(` -> `ApplyResolvedDamage(` (one site and the declaration); `ResolveCompanion(` in `Finish` ->
  `_pairedRangedShot.ResolveCompanion(`; `GameServices.AbilityAura.` -> `_abilityAura.` typed as the port. Callers: the sink's
  `WeaponAttackCycle.ResolveDualWield`, `.CancelPendingHand` and `PairedRangedAttackCycle.Resolve`, `.Cancel` -> `_offHandCycle.`;
  `WeaponAttackCycle.PrepareDualWieldAttacks(` -> `CombatOffHandCycleService.PrepareDualWieldAttacks(`; `TwinPistolAbilityService`'s two seam bodies;
  `TwinPistolCombatLifecycle`'s three calls -> `CombatOffHandCycle.` (the new property under its existing `using static`).
- **b7:** `ContinueAttackAction` moves from the sink into `Native/OnAIActionAttackObject.cs` beside the `ACTION_*` constants (`internal const`, its
  comment kept), so every part reads it unchanged. Outside the movement part, `_creatureAttackDelays.` -> `_movement.CreatureAttackDelays.` and
  `_rangedRepositionDirections.` -> `_movement.RangedRepositionDirections.` (inside it the fields keep their names and the properties return them).
  `AI.TryStartCombatLeashEvade(` -> `_leash.TryStartCombatLeashEvade(`. The sink's calls into moved members -> `_movement.`, `_round.`, `_swing.`;
  `ResolveEngineDesiredAttackRange(` stays bare through `using static SWLOR.Game.Server.Domain.Combat.CombatAttackMovementService`.
- **b8:** `ResolveReadyAttack(` in `AttackObject` -> `_ready.ResolveReadyAttack(`; the sink forwards.
- **b9:** `DefaultMissedBy`, `DefaultToHitMod` and `DefaultToHitRoll` become `internal` in `Native/ResolveAttackRoll.cs`; the parts read them and
  the `AttackResult*` constants through `using static SWLOR.Game.Server.Native.ResolveAttackRoll` as today. **Cut:** in `ResolveCreatureTargetRoll`
  the `// Hit` and `// Miss` blocks (the `if (isHit) { ... } else { ... }` statement, 28 lines) move unchanged into
  `CombatAttackSettlementService.ApplyRollResult(CNWSCreature attacker, CNWSCreature defender, CNWSCreatureStats attackerStats,
  CNWSCombatAttackData pAttackData, CNWSItem weapon, SkillType weaponSkillType, int autoAttackCycleCriticalRate, bool isHit,
  bool accuracyEvasionMiss, bool deflected)`, called at the same place. `PairedRangedShot`'s `ResolveAttackRoll.ResolveWeaponRoll(` ->
  `_attackRoll.ResolveWeaponRoll(`; the sink -> `_attackRoll.ResolveWeaponRoll(thisPtr, pTarget)`.
- **b10:** `GetDamageRoll.PrepareForceConversionStanceAttack(` (attack roll) and `.SettleForceConversionStanceAttack(` (settlement) ->
  `_forceConversion.`; `ApplyForceConversionStance(` -> `_forceConversion.ApplyForceConversionStance(`; `ProcessDamage(` -> `_damageTarget.`;
  `PairedRangedShot`'s `GetDamageRoll.ResolveWeaponDamage(` -> `_weaponDamageRoll.`; the sink forwards its seven parameters.
- **b11:** the remaining `DamageRollWeapon.`, `DamageRollCreature.`, `DamageRollMitigation.`, `DamageRollHitEffects.` receivers -> the parts.
  **Cut D:** lines 29-42 of `CalculateCreatureDamage` (from `var defenderAbility` to `ApplyRangedAttackDefenseIgnore`) become
  `int ResolveCreatureDefense(CNWSCreature attacker, CNWSCreature target, CombatDamageType damageType, int bOffHand, SkillType skillType,
  out int defenderStat, out byte damagePower)` on the mitigation part. **Cut B:** lines 46-61 (`guardedHitBonuses` to `attackDamage`) become
  `int CalculateAttackDamage(CNWSCreature attacker, CNWSCreature target, WeaponDamageProfile damageProfile, SkillType skillType,
  bool isLandedAttack, out <the type ConsumeNextAttackGuardedHitAutoAttackBonuses returns> guardedHitBonuses)` on the stats part.
  **Cut T:** lines 119-148 (from the Saber Ward comment to the final `return`) become `int ApplyCreatureDamageTail(CNWSCreature attacker,
  CNWSCreature target, CombatDamageType damageType, int damage, int targetStatusDamageAdjustment, Action<Action> convertedDamageScheduler,
  Action<Func<int>> damageTakenResolverCapture, uint damageFlags, byte damagePower, uint attackType, bool isLandedAttack,
  <the same type> guardedHitBonuses)` on the mitigation part, with `ElectricalDroidMultiplier`; the body keeps its text
  (`guardedHitBonuses.EnmityBonus`, `ref damage` on its own parameter, both returns). The creature part ends with
  `return _mitigation.ApplyCreatureDamageTail(...)`. Each cut is a contiguous run, so every call keeps its order and every draw its place.
  `WeaponDamageProfile` becomes `public`.
- **b12:** `WeaponAttackAnimation.Capture`, `.Cancel`, `.CompleteOffHand`, `.IsPlaying` -> `_swingAnimation.`;
  `WeaponAttackAnimation.CalculateSwingDuration(` -> `CombatSwingAnimationService.CalculateSwingDuration(`; the members that stay in `Native/`
  (`HasQueuedAttack`, `Roll`, `TransitionDuration`, `WithSwingVariant`, ...) keep their text. `PairedRangedPresentation.Park`,
  `.OnCompanionLaunch`, `.OnAbilityWeaponLaunch`, `.Prepare`, `.Release` -> the presentation part; the pure geometry stays
  `PairedRangedPresentation.` (Native) and reads bare in the part through `using static`. Content (`PistolAnimationRemap` two sites,
  `TwinPistolCombatLifecycle` one) -> `CombatPairedRangedPresentation.`; `TwinPistolAbilityService`'s third seam.
- **b14:** `RangedWeaponAttackContext.X(` -> `_attackWeapon.X(` in every part and `CombatAttackWeapon.` in `TwinPistolCombatLifecycle` (three
  sites); `WeaponAttackCycle.GetAttackWeapon(` -> `_attackWeapon.GetAttackWeapon(`; `ResolveDamagePower(` in the mitigation part ->
  `_attackWeapon.ResolveDamagePower(`, and inside it `RangedWeaponAttackContext.IsSimulated(` -> `IsSimulated(`. The type
  `RangedWeaponAttackContext.Roll` -> `WeaponRollShot` in every signature and local; `Id { get; } = Interlocked.Increment(ref _nextRoll)` ->
  `Id { get; init; }` and `BeginRoll` sets `Id = Interlocked.Increment(ref _nextRoll)` first in its initializer (the same increment per roll);
  `Scope` takes the `_weapons` dictionary as its first constructor parameter. `_nextRoll` gets
  `[ReloadCarriedFrom("SWLOR.Game.Server.Native.RangedWeaponAttackContext", "_nextRoll")]`.

## Tests

- **Source readers.** 16 test files read the hook code by path or through `NativeCombatSource` (`CombatDamageTests` 17 reads,
  `GeneratedWeaponPerkBehaviorTests` 8, `ForceConversionStanceTests` 6, `CrossSkillPerkInteractionSafetyTests` 4, `CombatAttackDelayTests` 3,
  `LightsaberPerkBehaviorTests` 3, `AIModelTests` 2, `BareHandedAttackSkillTests` 2, `PlayerMessageAuditTests` 2, `WeaponDeflectionTests`,
  `EnmityTests`, `LeadershipCombatUpgradeTests`, `ForceLightGuardianTests`, `RifleSuppressionFeedbackTests`, `DestroyedOwnerCleanupTests`,
  `CraftFileSequenceReaderTests`), plus `ClockSeamSourceGuardTests` by file list. **P5-16b1** makes
  `NativeCombatSource` find a member wherever it lives (the `Native/` file, the sink, or the part this map names, in reading order) and drop the
  receivers that the moves change: a moved static class's name, a `GameServices` property name (`GameServices.X.` or `X.`), and an injected field
  of the same file. It rewrites every needle to that receiver-free form and shows each still matches at the base, and points
  `ForceConversionStanceTests`' Roslyn matches at member names. It also adds a `HookParts` set to `CombatParts` (EngineTests framework) with the 26
  part names: `CombatParts.IsPartTypeName` and so `CombatSource` and `CombatMembers` exclude them, so the combined Combat source the P5-7 tests read
  does not change. No later PR edits a needle.
- **Unit tests that call moved members.** `CombatDamageTests` (`ApplyNonCreatureOrdinaryAttackDamage`, b10), `WeaponImpactProfileTests` (the
  context, b14, on an instance), `TwinPistolPresentationTests` (`CompanionDelaySeconds` b6; the pure geometry stays), `WeaponAttackAnimationTests`
  (`CalculateSwingDuration` b12; the rest stays), `NativeSinkBehaviorTests` (each sink built with its handler, b3 to b5), `PlayerMigrationTests`
  (`RecordValidatedCreation` on `PlayerCreationHook`, b4), `PlayerListNamePrivacyTests` (`Dispatch` on `PlayerListNamePrivacy`, b3),
  `PairedRangedPresentationReloadTests` (b12), `TwinPistolAbility*` doubles (b6, b12), `NativeSinkBindingTests` and `GameGenerationTests` (b2).
- **Engine tests that call moved members** move to the `GameServices` properties of D10: 18 files, 75 sites (`DualWield` 15,
  `TwinPistolPresentation` 10, `TwinPistolPvpBalance` 10, `TwinPistolCrossSkill` 8, `PowerGlovePair` 5, the rest 1 to 3), each in the PR that
  moves the member. The pure members that stay in `Native/` (`HasQueuedAttack`, `ReadAnimationReplacements`, the muzzle geometry, ...) keep their
  call text.
- **New tests.** b1: the reader's own tests (a member is found in each of its possible homes; each rewrite is shown). b2: the set is built from
  the container, a new set per container, bound after the container and before any handler is registered, unbound on dispose. b13: the guard and
  its fixture (a working member fails it). Each part with a pure static member keeps its existing tests.
- **Coverage.** Under D12 the moved files count in `Engine-only code`; each PR runs `check_coverage.py` and records the `Engine-only code`, `Native` and
  `NativeSinks` figures. No `Domain/` floor changes.

**Per PR** (build once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test <project> --no-build --filter`):

- **Unit filters** (`FullyQualifiedName~`), always: `NativeSink`, `NativeHook`, `NativeCombatSource`, `CombatSource`, `ConvertedService`,
  `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerSessionClassification`, `ReloadCarryHistory`,
  `ReloadStateCarrier`, `ReloadAdoption`, `ReloadDigest`, `ClockSeamSourceGuard`, `PlayerMessageAudit`; `SWLOR.Architecture.Tests` with the
  baselines regenerated (`SWLOR_UPDATE_SNAPSHOTS=1`, every changed line explained); `SWLOR.Game.Server.CharacterizationTests` with no expectation
  changed. Per PR as well: b1 every reader file above; b2 `GameGeneration`, `ServerBootstrapper`, `CompositionRoot`, `SWLOR.Game.NativeHooks.Tests`,
  `SWLOR.Game.Host.Tests` (`RealBuildReload`); b3 `VitalityHitPoints`, `StaleDriveAfterJump`, `PlayerSlot`, `PlayerListNamePrivacy`,
  `LegacyItemProperties`, `SavedPlayerInventory`, `MaxHitPoint`; b4 `PlayerMigration`, `CraftFileSequenceReader`, `ClientJson`, `Utf8TextRepair`,
  `UbjsonTextRepair`, `ChatPortraitTells`, `QuickCast`, `ProgFxCoat`, `NeckAppearance`; b5 `CombatRecordDamage`, `CombatRecorder`,
  `CombatRecordSession`, `TemporaryHitPoint`; b6 `TwinPistolAbility`, `TwinPistolPresentation`, `DestroyedOwnerCleanup`, `AbilityAura`; b7 and b8
  `CombatAttackDelay`, `GeneratedWeaponPerkBehavior`, `AIModel`, `Enmity`, `MeleeTechnique`, `CombatAttackTiming`; b9 `CombatDamage`,
  `WeaponDeflection`, `ForceConversionStance`, `CrossSkillPerkInteractionSafety`, `LightsaberPerkBehavior`, `LeadershipCombatUpgrade`,
  `ForceLightGuardian`, `RifleSuppressionFeedback`; b10 and b11 `CombatDamage`, `ForceConversionStance`, `BareHandedAttackSkill`,
  `SingleWeaponDamage`, `CombatAttackDelay`, `WeaponImpactProfile`; b12 `TwinPistolPresentation`, `PairedRangedPresentationReload`,
  `WeaponAttackAnimation`, `ReloadHooks`, `DestroyedOwnerCleanup`, `TwinPistolAbility`, `SWLOR.Game.Host.Tests`; b13 `NativeHookRules`,
  `DomainOrderMeasure`, `Phase5Debt`; b14 `WeaponImpactProfile`, `TwinPistol`, `DestroyedOwnerCleanup`, `SWLOR.Game.Host.Tests`. A filter that
  matches no test is reported in the PR, not dropped.
- **Roslyn token comparison** of every moved member, old against new, with modifiers, receivers and the namespace ignored (the P5-7 and P5-10
  form); every difference is a row of "Named rewrites".
- **CombatSim** on b2 and b5 to b14: `team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire` and `solo-boss` (seed 1, 50 runs, Markdown and
  JSON) and the ability table (`abilities`), built at the base and at the head: all nine files byte-identical. CombatSim reads `CombatRules`,
  `StatusEffectRules` and `StatRules` only, so a difference means a rule changed. b1, b3, b4 and b13 change no combat code and skip it.
- **Engine tests, base against head** (host entry, same module and haks; per-test outcomes identical), and the engine characterization
  (`Update-EngineCharacterization.ps1`, `WeaponAttackScenarios` and `WeaponProcScenarios` with the other 39 snapshots, none changed) on b6 to b12
  and b14:

| PR | Engine tests |
|---|---|
| b2 | `CombatPipelineEngineTests`, `DualWieldEngineTests`, `VitalityHitPointsEngineTests`, `ChatPortraitTellEngineTests`, `ClientJsonUtf8EngineTests`, `PlayerSlotAssignmentEngineTests`, `CombatRecorderEngineTests`, `NeckAppearanceEngineTests`, on both entries (`-Entry host` and `-Entry native`): every hook bound |
| b3 | `VitalityHitPointsEngineTests`, `MaxHitPointReconciliationEngineTests`, `StaleDriveAfterJumpEngineTests`, `PlayerSlotAssignmentEngineTests`, `PlayerListNamePrivacyEngineTests`, `PlayerListEngineTests`, `MigrationLegacyAccuracyEngineTests`, `SavedPlayerInventoryEngineTests`, `SavedPlayerClassLayoutEngineTests`, `PlayerFileMigrationEngineTests` |
| b4 | `ChatPortraitTellEngineTests`, `ClientJsonUtf8EngineTests`, `NeckAppearanceEngineTests`, `PowerGloveAppearanceEngineTests`, `TwinPistolAppearanceEngineTests`, `TintMapEngineTests`, `PlayerFileCheckpointEngineTests`, `PlayerFileMigrationEngineTests`, `PlayerInitializationEngineTests`, `QuickCastEngineTests`, `AutomaticTargetingOwnershipEngineTests` |
| b5 | `CombatRecorderEngineTests`, `TemporaryHitPointCapEngineTests`, `TemporaryHitPointDisplayEngineTests` |
| b6 | twin pistol: `TwinPistolEngineTests`, `TwinPistolAccuracyEngineTests`, `TwinPistolCastCancellationEngineTests`, `TwinPistolCompanionArrivalEngineTests`, `TwinPistolCrossSkillEngineTests`, `TwinPistolEquipmentEngineTests`, `TwinPistolFatalSaveEngineTests`, `TwinPistolFocusedBurstEngineTests`, `TwinPistolHostileDelayEngineTests`, `TwinPistolMasteryEngineTests`, `TwinPistolPvpBalanceEngineTests`, `PairedRangedConversionEngineTests`; dual wield: `DualWieldEngineTests`, `DoubleWeaponEngineTests`, `PowerGlovePairEngineTests`, `PowerGloveKatarParityEngineTests`, `PairedHandWeightEngineTests`, `WeaponRotationBalanceEngineTests` |
| b7, b8 | `CombatPipelineEngineTests`, `MeleeTechniqueEngineTests`, `MeleeTechniqueLifecycleEngineTests`, `BareHandedAttackSkillEngineTests`, `SingleWeaponEngineTests`, `DualWieldEngineTests`, `DoubleWeaponEngineTests`, `TwinPistolEngineTests`, `TwinPistolEquipmentEngineTests`, `AbilityAttackResumeEngineTests`, `BossMinimumHitChanceEngineTests`, `WeaponRotationBalanceEngineTests` |
| b9 | attack roll and deflection: `CombatPipelineEngineTests`, `BossMinimumHitChanceEngineTests`, `TwinPistolAccuracyEngineTests`, `WeaponAbilityCrossSkillTraitEngineTests`, `MeleeTechniqueEngineTests`, `DualWieldEngineTests`, `DoubleWeaponEngineTests`, `TwinPistolEngineTests`, `TwinPistolCompanionArrivalEngineTests` |
| b10, b11 | damage roll: `CombatPipelineEngineTests`, `SingleWeaponEngineTests`, `BareHandedAttackSkillEngineTests`, `WeaponAbilityDamageTypeEngineTests`, `PeriodicDamageMitigationEngineTests`, `RepeatedTargetDamageEngineTests`, `DroidCombatWeaponEngineTests`, `KorcryptRareWeaponEngineTests`, `RareEliteWeaponEngineTests`, `WeaponStatusSpreadEngineTests`, `PowerGlovePairEngineTests`, `TwinPistolEngineTests`, `TwinPistolCompanionArrivalEngineTests`, `PairedRangedConversionEngineTests` |
| b12 | `TwinPistolPresentationEngineTests`, `TwinPistolEngineTests`, `DualWieldEngineTests`, `DoubleWeaponEngineTests`, `KatarAnimationRemapEngineTests`, `SavedAnimationMappingsEngineTests`, `PowerGloveKatarParityEngineTests`, `WeaponRotationBalanceEngineTests` |
| b14 | the b6 twin pistol set, `PowerGlovePairEngineTests`, `DualWieldEngineTests`, `WeaponAbilityCrossSkillTraitEngineTests` |

- **Hot reload check** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`, as P5-10 ran it) on
  every PR that moves a sink's handler or state: b2 (the binding point), b3, b4, b5, b6, b7, b8, b9, b10, b12 (the muzzle tables with
  `[ReloadState(Runtime)]`, the handlers and `ReleaseAllForReload`) and b14 (the carried `_nextRoll`: `ReloadCarryHistory.txt` gains
  `SWLOR.Game.Server.Domain.Combat.CombatAttackWeaponService._nextRoll`, `ReloadAdoption.txt` re-keys it, and a reload from the base build carries
  the counter). b1, b11 (stateless parts, no sink change) and b13 skip it with that reason.
- **Client evidence**, one NWN client at the base and at the head, same module, haks and steps, no waivers (the owner rule); a second client where
  the scene needs an observer. Message kinds and counts match; random numbers are compared by range. b1 and b13 have no in-game surface and say
  so in the handoff.

| PR | Client scene |
|---|---|
| b2 | On the host entry: log in, attack an NPC (hits and misses in the log), the sheet's max HP of an odd-Vitality character, a tell between two clients, typing in a NUI text field, log out and back in |
| b3 | An odd-Vitality character's max HP before and after a Vitality buff and debuff; two clients joining and leaving (each sees its own names in the player list; the newcomer does not take the departed player's slot); Shadow Step or Force Leap while holding a movement key (no pull-back); log in a character with a legacy saber (the converted property on examine) |
| b4 | A new character to initial setup; a portrait tell between two clients; accented text typed in a NUI field; armor with a custom neck and shoulders seen by a second client; a DM coating visual effect on a creature (tint refresh); quickbar targeting preferences after a relog; a craft, then log out and in (the craft file sequence) |
| b5 | A combat recording: hits on a character with a temporary HP shield, a heal, the export; record lines match |
| b6 | Dual-wield rounds (both hands hit and animate), a Power Glove pair's off-hand on-hit, twin pistol rounds (the companion shot after the main one, ammunition spent, the companion's damage on arrival), a twin pistol ability cancelling a cycle |
| b7, b8 | Melee approach and the swing delay; a ranged attack around a blocking obstacle (the arc reposition); an unreachable target (the can't-reach feedback); a weapon equipped mid-round; an NPC leashing home; haste rounds; the twin pistol unusable-equipment refusal |
| b9 | Hits, misses, critical hits, a critical-immune target's message, shield, melee and ranged deflection lines on both sides, Deflecting Return, a queued weapon ability's hit message, the hit-rate log lines |
| b10, b11 | Damage numbers against an NPC (normal and critical), a placeable and a door; Imbuement Stance (FP spent only on landed swings); Guard; Saber Ward's Force share; a droid hit with electrical damage; the twin pistol companion's damage on arrival |
| b12 | Twin pistol bolts from both muzzles seen by a second client; dual-wield alternating swings seen by an observer; an area change and a death releasing the anchors |
| b14 | Twin pistol ordinary hits with the haste trait (roll ids); a Power Glove pair's off-hand damage power; a dev-stack reload during twin pistol combat, combat carrying on |

## Order

One pull request per row; one Sonnet agent builds and proves each (the P5-7 and P5-10 rows are the yardstick: 170 to 850 moved lines). Lines are
member lines moved. Sink work is the `SinkWork.txt` total once the PRs before it have merged.

| PR | Contents | Lines | Other files touched | Waits for | Sink work after |
|---|---|---:|---|---|---:|
| P5-16b0 | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - | 2,194 |
| P5-16b1 | Test groundwork: `NativeCombatSource` by member, the needles receiver-free, `CombatParts.HookParts`. No production code | 0 | tests only | b0 | 2,194 |
| P5-16b2 | Sinks built by the container (D2): `Composition/NativeSinkRegistrations.cs`, the `BindNativeSinks` step, `HostedBoot` carries the binding, `NativeSinkFactory.cs` deleted; `CoreSystems.md` "Binding" | 0 | `ServerBootstrapper.cs`, `IGenerationBoot.cs`, `HostedBoot.cs`, `GameGeneration.cs`, `ServiceRegistrations.cs` | b0 | 2,194 |
| P5-16b3 | `Native` hooks: Vitality, stale drive, slots (instance classes); legacy item properties, player list, saved inventory (static) | 563 | 6 sinks, 3 new `Native` files, 3 `Native` files | b2 | 1,631 |
| P5-16b4 | Hooks of other domains: Social, UI, Companions (2), Foundation, Crafting, Abilities | 508 | 7 sinks, 11 new files, `Native/PlayerFileCheckpoint.cs` | b2 | 1,123 |
| P5-16b5 | `CombatRecordDamageEffectHooksService`, `CombatRecordHitPointReads` | 186 | the sink, `Native/CombatRecorderEffectHooks.cs`, `CombatRecordDamageService.cs` | b2 | 979 |
| P5-16b6 | `CombatOffHandCycleService`, `CombatPairedRangedShotService`, `ILeadershipWeaponHitRecording` | 390 | `OnAIActionAttackObjectSink.cs` (receivers, constructor), `IAbilityAuraService.cs`, `TwinPistolAbilityService.cs`, `Feature/TwinPistolCombatLifecycle.cs`; deletes `PairedRangedAttackCycle.cs`, `ResolvedCombatDamage.cs`; `WeaponAttackCycle.cs` keeps `GetAttackWeapon` | b1, b2 | 979 |
| P5-16b7 | `CombatAttackMovementService`, `CombatAttackRoundService`, `CombatAttackSwingService`, `AttackSwing` | 700 | the sink, `Native/OnAIActionAttackObject.cs`; deletes `AttackSwing.cs` | b6 | about 430 |
| P5-16b8 | `CombatAttackActionService`, `CombatAttackReadyService`; the attack action sink forwards | 330 | the sink | b7 | 100 |
| P5-16b9 | The eight attack roll parts with the result cut; `ResolveAttackRollSink` forwards to the part | 650 | `Native/ResolveAttackRoll.cs`, the sink, `CombatPairedRangedShotService.cs`; deletes the five `AttackRoll*.cs` | b6 | 100 |
| P5-16b10 | `CombatWeaponDamageRollService`, `CombatWeaponDamageTargetService`, `CombatForceConversionStanceService` | 430 | `Native/GetDamageRoll.cs`, the sink, `CombatAttackRollService.cs`, `CombatAttackSettlementService.cs`, `CombatPairedRangedShotService.cs` | b9 | 100 |
| P5-16b11 | `CombatWeaponDamageStatsService`, `CombatCreatureWeaponDamageService`, `CombatWeaponDamageMitigationService`, `CombatWeaponHitEffectsService`; cuts D, B and T; `WeaponDamageProfile` | 425 | `CombatWeaponDamageRollService.cs`, `CombatWeaponDamageTargetService.cs`; deletes the four `DamageRoll*.cs` and `WeaponDamageProfile.cs` | b10 | 100 |
| P5-16b12 | `CombatPairedRangedPresentationService`, `CombatSwingAnimationService`; the animation sink forwards; seven handlers and the reload hook move | 400 | `PairedRangedPresentation.cs`, `WeaponAttackAnimation.cs`, the sink, `CombatOffHandCycleService.cs`, `CombatPairedRangedShotService.cs`, `CombatAttackReadyService.cs`, `CombatAttackSwingService.cs`, `TwinPistolAbilityService.cs`, `Feature/PistolAnimationRemap.cs`, `Feature/TwinPistolCombatLifecycle.cs`, `ScriptHandlerOrder.txt`, `HandlerRenames.txt`, the classification snapshots | b8, b10 | 0 |
| P5-16b13 | The guard (D15): `Every_native_sink_only_forwards`, `SinkWork.txt` and its measure removed, `SinkWorkScanner.FactoryType` removed; `CoreSystems.md` "Native hooks and sinks" and `HotReload.md` rule 8 say where hook bodies live now | 0 | `SWLOR.Architecture.Tests`, `Readmes` | b3, b4, b5, b8, b12 | guard |
| P5-16b14 | `CombatAttackWeaponService`, `WeaponRollShot`, the carried counter; close-out: this guide's Progress, the README line, the `Native` and `NativeSinks` floors, `NativeCombatSource`'s `Native/` paths that no longer exist | 95 (and receivers in 11 part files) | 11 part files (attack roll, creature roll, accuracy, settlement, ready, damage roll, target, creature damage, mitigation, hit effects, shot), `Feature/TwinPistolCombatLifecycle.cs`; deletes `RangedWeaponAttackContext.cs`, `WeaponAttackCycle.cs` | b11, b12, b13 | guard |

**Parallel lanes** (at most three agents; two never on the same files; every PR rebases and regenerates the baselines, and the shared
registration files `ServiceRegistrations.cs`, `NativeSinkRegistrations.cs`, `GameServices.Combat.cs` and `ConvertedServices.json` take appends
only):

- **Start:** b1 and b2 together (tests against production files).
- **Lane A (hooks outside the attack path, after b2):** b3, b4, b5 in any order; they share no file.
- **Lane B (attack action, after b1 and b2):** b6, b7, b8.
- **Lane C (rolls, after b6):** b9, b10, b11. b9 and b10 edit `CombatPairedRangedShotService.cs`, so lane C is serial; lane B does not touch the
  shot part after b6.
- **Last:** b12 after b8 and b10 (it edits the shot, the ready and swing parts and `TwinPistolAbilityService.cs`); b11 and b12 may overlap. b13
  once the sink work is zero. b14 after b11, b12 and b13.

With three agents: b1, b2; then b3, b6, b4; then b5, b7, b9; then b8, b10; then b11, b12; then b13; then b14.

### Baseline lines each PR changes

- **`SinkWork.txt`:** b3 six lines go (Vitality 190, legacy items 146, slots 109, stale drive 75, player list 35, saved inventory 8); b4 seven
  (client JSON 225, checkpoint 124, coat 57, neck 44, creation 35, chat portrait 13, quickbar 10); b5 recorder 144; b7 the attack action 879 ->
  about 327 (`AttackObject` 98, `IsActiveAttackTarget` 46, `ApproachAttackTarget` 73, `ResolveReadyAttack` 110); b8 that line goes; b12 animation
  100 goes; b13 deletes the file.
- **`UpwardEdges.txt`** (51 `Native/` lines, 123 members; none added): b5 `CombatRecorderEffectHooks.cs` (1); b6 `PairedRangedAttackCycle.cs`
  (5), `ResolvedCombatDamage.cs` (2), `WeaponAttackCycle.cs` 4 lines -> 1 (`GetAttackWeapon` names `PowerGloveEquipment`); b7
  `OnAIActionAttackObject.cs` (1), `AttackSwing.cs` (1); b9 the five `AttackRoll*.cs` (16), `ResolveAttackRoll.cs` (3); b10 `GetDamageRoll.cs` (3);
  b11 the four `DamageRoll*.cs` (10), `WeaponDamageProfile.cs` (1); b12 `PairedRangedPresentation.cs` (1), `WeaponAttackAnimation.cs` (1); b14
  `RangedWeaponAttackContext.cs` (2), `WeaponAttackCycle.cs` (1).
- **`DomainCycles.txt`:** b6 `Abilities <-> Platform` goes; b11 `Items <-> Platform`; b14 `Combat <-> Platform` and `Foundation <-> Platform`
  (22 -> 18 pairs).
- **`ServicesPerType.txt`:** b9 `Native.AttackRollCritical` (11) and `Native.ResolveAttackRoll` (11) go; b11 `Native.DamageRollCreature` (12) goes.
  No part reaches 11; `TwinPistolAbilityService` reaches 10 at b12 (no line).
- **`StaticLookups.txt`:** the `Native/` and `NativeSinks/` lines go with their code (b4 `ChatPortraitSpeakersSink` 2, `ClientJsonUtf8GuardSink` 2,
  `PlayerCreationSink` 3, `ProgFxCoatEffectHooksSink` 3, `QuickbarFeatLoadingSink` 2; b5 `CombatRecorderEffectHooksSink` 9; b6
  `PairedRangedAttackCycle.cs` 17, `ResolvedCombatDamage.cs` 3, `WeaponAttackCycle.cs` 11 -> 1; b7 `OnAIActionAttackObject.cs` 3; b8
  `OnAIActionAttackObjectSink.cs` 29; b9 the five `AttackRoll*.cs` 52, `ResolveAttackRoll.cs` 15; b10 `GetDamageRoll.cs` 17; b11 the four
  `DamageRoll*.cs` 47; b12 `PairedRangedPresentation.cs` 5; b14 `WeaponAttackCycle.cs` 1). They grow where content and engine tests switch from a
  static `Native` call to a D10 property: `TwinPistolCombatLifecycle.cs` 16 -> 19 (b6) -> 20 (b12) -> 23 (b14), `PistolAnimationRemap.cs` 6 -> 8
  (b12), and the 18 engine test files of "Tests" (75 uses, each in its PR). Every moved part has none.
- **`StaticState.txt`:** b3 `NativeSinks.LegacyItemPropertiesSink` 6 goes and `Native.LegacyItemProperties` 1 -> 7; b4
  `NativeSinks.PlayerFileCheckpointSink` 3 goes and `Native.PlayerFileCheckpoint` 3 appears (the labels); b6 `Native.WeaponAttackCycle` 1 and
  `Native.PairedRangedAttackCycle` 1 go; b7 `Native.OnAIActionAttackObject` 2 goes; b12 `Native.PairedRangedPresentation` 5 -> 2 (the offsets)
  and `Native.WeaponAttackAnimation` 1 goes; b14 `Native.RangedWeaponAttackContext` 3 goes.
- **`LogicToContent.txt`** (lines re-keyed, D8): b5 `Native/CombatRecorderEffectHooks.cs` -> `Domain/Combat/CombatRecordHitPointReads.cs`; b6
  `Native/PairedRangedAttackCycle.cs` -> `CombatPairedRangedShotService.cs`, `Native/WeaponAttackCycle.cs` -> `CombatOffHandCycleService.cs`; b8
  both `OnAIActionAttackObjectSink.cs` lines -> `CombatAttackActionService.cs`; b9 seven lines -> `CombatAttackRollService.cs`,
  `CombatAttackAccuracyService.cs`, `CombatAttackDefenseService.cs`, `CombatAttackCriticalService.cs`, `CombatAttackFeedbackService.cs` and
  `CombatAttackSettlementService.cs` (two); b10 `Native/GetDamageRoll.cs` -> `CombatWeaponDamageTargetService.cs` and
  `CombatForceConversionStanceService.cs` (one line becomes two, so the file gains a line; both are P5-16's `UsePerkFeat` lines); b12
  `Native/PairedRangedPresentation.cs` -> `CombatPairedRangedPresentationService.cs`. `Native/LegacyItemProperties.cs` stays.
- **`LargeTypes.txt`, `LongMethods.txt`, `DeferredResolution.txt`:** no change (the attack action's longest member is `ResolveReadyAttack`, 110
  lines).
- **`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`:** the `Platform/Native -> ...` edges lose members and go as their files move (b6 to
  b14); new edges into Platform appear from `Domain/UI` and `Domain/Crafting` (b4). Regenerate and explain each line.

`DebtReport.md` is regenerated with each. Also with each PR, where it applies: `ServiceRegistrations.cs` and `NativeSinkRegistrations.cs` (a
handler and its sink), `ConvertedServices.json` (the parts), `GameServices.Combat.cs` (the four D10 properties: b6, b12, b12, b14),
`CoverageFloors.json` `areaFiles` (every moved domain file), `ClockSeamFiles.txt` (b4 the checkpoint hook; b7 and b8 the ready and round parts
replace the sink; b12 the two parts replace `PairedRangedPresentation.cs`, `WeaponAttackAnimation.cs` and `WeaponAttackAnimationSink.cs`;
`Native/OnAIActionAttackObject.cs` leaves when it no longer reads the clock), `PlayerMessageAudit.json` (b7 the can't-reach row of
`MoveTowardAttackTarget` -> the movement part; b8 the equipment error row of `AttackObject` -> the action part; b9 five rows -> the critical,
defense and feedback parts, the defense rows' call text naming `_feedback.BuildDeflectionFeedback`), and in b12 `ScriptHandlerOrder.txt` (eight
lines change type in place), `HandlerRenames.txt` (seven lines: `StartParking`, `OnAreaEnter`, `OnExit`, `OnCreatureDeath`, `OnPlayerDeath`,
`RemoveAbandonedAnchors`, `ClearInactive`, each `SWLOR.Game.Server.Native.<Class>.<Method> SWLOR.Game.Server.Domain.Combat.<Part>.<Method>`),
`BootHandlerClassification.txt` (`StartParking`) and `PlayerSessionClassification.txt` (`OnExit -> ReleaseFor`).

## Conflicts

**With in-flight and queued items.**

- **P5-2 (c to p).** D14 of the P5-2 map holds both ways: P5-2 edits no `Native/` or `NativeSinks/` file, and P5-16b edits no file a P5-2 row
  lists, except `Feature/PistolAnimationRemap.cs` (b12, two receivers), which P5-2o moves only after b12. P5-2g waits for **b5** and then edits
  `Domain/Combat/CombatRecordHitPointReads.cs` (`TemporaryHitPointEffects.GetEffectKey`). P5-2o waits for **b3** (`Native/LegacyItemProperties.cs`
  holds the saber formula's caller), **b8** (`CombatAttackActionService.AttackObject` calls `TwinPistolEquipmentValidation.GetUnusableEquipmentError`)
  and **b12** (`CombatPairedRangedPresentationService.Launch` reads `PistolAnimationRemap.PistolShotSound`). The P5-2 consumer rows edit Combat
  services the parts call (`PairedRangedTraits`, `OrdinaryAttackTraits`, the damage modifiers and reflection parts, ...) but none of the parts.
- **P5-16 (`UsePerkFeat`, static content state).** P5-16b does not edit `UsePerkFeat.cs` or `EmbattledStatusEffect.cs` (order rule 4); the parts
  call them as the hook files do. P5-16's `UsePerkFeat` split runs after P5-16b and rewrites the call sites in the parts.
- **P5-9 (`ItemService`).** The accuracy part (`CalculateRangeModifiers`, three reads of `RifleBaseItemTypes`) and the stats part
  (`ApplyMightModifierDamageBonus`, `StaffBaseItemTypes`) read `IItemService`; the off-hand cycle and the shot read `ILootService`. Whichever lands
  second changes those receivers by script.
- **P5-10i1 to i3 (`DroidService`), P5-6 (`SpaceService`).** No shared file.
- **P5-12, P5-13, P5-14.** P5-12's `Native` and `NativeSinks` work is done here (the moved code takes its services through constructors); the
  static helpers the parts call stay P5-12's (D9). P5-14 removes the D10 properties. P5-13's content factory is not involved.
- **P5-15.** No `Lazy<>` is added or removed; the port is an interface extension, not a construction cycle.
- **Within P5-16b.** "Order" serializes every shared file; the shared registration files take appends.

**With master.** Master still holds this code in its `Native/` hook files, with the bodies inline (no sinks, no P5-16a split). Commits since
2026-10-01 at `e7f8963679`: `GetDamageRoll.cs` 20, `ResolveAttackRoll.cs` 15, `PairedRangedAttackCycle.cs` 11, `CombatRecorderEffectHooks.cs` 8,
`OnAIActionAttackObject.cs` 6, `PairedRangedPresentation.cs` 5, `WeaponAttackAnimation.cs` 3, `NeckAppearanceSerialization.cs` 3, two or fewer for
the rest; 91 commits in all, 9 since 2026-11-01 (the latest, #3521 coat tint and #3520 JSON report sender, are synced), none since the last sync
(`61e47b4c6`). No master freeze is needed: the rate is low and every edit is ported by the table below.

## Master porting

From the PR that moves a member, the daily sync ports master's edits to it by hand into the file this table names, with a Port log row in the
status file's form: `| <master sha> (#<PR>) | Native/<File>.cs (<member or region>) | Domain/Combat/<Part>.cs (<member>) | #<sync PR> |`. Master's
monolithic methods map by region (the P5-16a split named the regions; the hook entry methods `*Hook` and `RegisterHook*` are trampolines and
installs and stay where they are).

| Master file | Member or region | Branch file after P5-16b |
|---|---|---|
| `Native/ResolveAttackRoll.cs` | `ResolveWeaponRoll` up to the creature check (eligibility, queued ability, technique, shot) | `CombatAttackRollService.ResolveWeaponRoll` |
| | the creature roll (accuracy sum, roll, hit rate, deflection call, override) | `CombatCreatureAttackRollService.ResolveCreatureTargetRoll` |
| | the hit and miss branch | `CombatAttackSettlementService.ApplyRollResult` |
| | accuracy and modifiers; `CalculateRangeModifiers` | `CombatAttackAccuracyService` |
| | evasion, hit chance modifier; `CheckDeflection`, `GetDeflectionChance` | `CombatAttackDefenseService` |
| | the critical block; `CalculateCriticalRateModifier`, `GetCriticalSkillRank` | `CombatAttackCriticalService`; `CombatAttackCriticalRateService` |
| | Embattled, defensive effects, force conversion settle, queued ability, recording | `CombatAttackSettlementService.SettleAttackRoll` |
| | `BuildAttackFeedbackMessage`, `BuildDeflectionFeedback`, the feedback sends | `CombatAttackFeedbackService` |
| | constants, `IsSuccessfulAttackResult` | `Native/ResolveAttackRoll.cs` (unchanged) |
| `Native/GetDamageRoll.cs` | `ResolveWeaponDamage`, its logging and fallback weapon helpers | `CombatWeaponDamageRollService` |
| | `ProcessDamage`, `ApplyNonCreatureOrdinaryAttackDamage`, `AddDamageToAttackData`, `CalculateTargetSpecificDamage` | `CombatWeaponDamageTargetService` |
| | the three force conversion members | `CombatForceConversionStanceService` |
| | `ExtractWeaponDamageProfile` to `ApplyMightModifierDamageBonus`, `WeaponDamageProfile` | `CombatWeaponDamageStatsService`; `Domain/Combat/WeaponDamageProfile.cs` |
| | `CalculateCreatureDamage`: defense lines; DMG riders; the formula to Leadership; the Saber Ward tail | mitigation `ResolveCreatureDefense`; stats `CalculateAttackDamage`; `CombatCreatureWeaponDamageService`; mitigation `ApplyCreatureDamageTail` |
| | `CaptureDamageTakenResolution`, `ApplyCreatureDamageTaken`; `ResolveDamagePower` | `CombatWeaponDamageMitigationService`; `CombatAttackWeaponService` |
| | the landed hit effects, `PublishDamageDealtEvent` | `CombatWeaponHitEffectsService` |
| `Native/OnAIActionAttackObject.cs` | `HandleOnAIActionAttackObject`: entry checks and target activity, approach | `CombatAttackActionService` |
| | movement and path queueing; the tables; `CreateBlockedLineMovementPlan` to `AlternateRangedRepositionDirection`; `ResolveEngineDesiredAttackRange`; `TryCancelAttackForCombatLeash` | `CombatAttackMovementService` |
| | ready check and delay gate | `CombatAttackReadyService` |
| | the round and pending actions | `CombatAttackRoundService` |
| | the swing (delay calculation, attacks per swing, the three cycles) | `CombatAttackSwingService` |
| | constants, `ResolveWeaponEngagementRange`, `ResolveMaximumAttackRange`, `MagnitudeSquared`, `Sqr`, `IsAIState` | `Native/OnAIActionAttackObject.cs` (unchanged) |
| `Native/WeaponAttackCycle.cs` | `GetAttackWeapon`; the rest | `CombatAttackWeaponService`; `CombatOffHandCycleService` |
| `Native/PairedRangedAttackCycle.cs` | `ResolveCompanion`; the rest | `CombatPairedRangedShotService`; `CombatOffHandCycleService` |
| `Native/ResolvedCombatDamage.cs` | `Apply` | `CombatPairedRangedShotService.ApplyResolvedDamage` |
| `Native/RangedWeaponAttackContext.cs` | all; `Roll` | `CombatAttackWeaponService`; `Domain/Combat/WeaponRollShot.cs` |
| `Native/PairedRangedPresentation.cs` | anchors, launches, handlers; the muzzle geometry | `CombatPairedRangedPresentationService`; `Native/PairedRangedPresentation.cs` |
| `Native/WeaponAttackAnimation.cs` | playbacks, timing, `ClearInactive`, the two update hook bodies; the packet glue | `CombatSwingAnimationService`; `Native/WeaponAttackAnimation.cs` |
| `Native/CombatRecorderEffectHooks.cs` | the damage and heal hook bodies; the pool reads | `CombatRecordDamageEffectHooksService`; `CombatRecordHitPointReads` |
| The other hook files | the hook body | the handler of "Hooks outside Combat" |

Master code that calls a moved static (`PairedRangedAttackCycle.Cancel(...)` in a content file, say) is rewritten at the sync to the D10 property
or to the part's field, as the facade tool does for the old service statics (`Apply-FacadeRemoval.ps1`); `RemovedFacades.json` does not apply
(these are not `Service/` facades), so the sync agent rewrites such a line by hand and records it.

## Settled questions

1. **Combat parts or helpers in `Native`?** Parts (decision 3). `Native` keeps engine glue only (D3).
2. **How sinks get their handlers:** constructor injection, sinks built by the container (D2), not a lookup.
3. **Homes of the hooks outside Combat:** the domain that owns the behaviour when it is at or above what the code names, otherwise the lowest
   domain that is (D3, "Hooks outside Combat").
4. **The two upward calls:** `ICombatLeash` and the new `ILeadershipWeaponHitRecording` (D6).
5. **`AppliedEffects` and `VitalityHitPoints`:** stay in `Native` (D7), which closes the three lower rows of Appendix C without a move.
6. **Static state:** onto container singletons, the carried counter re-keyed (D11).
7. **Cuts:** four, each a contiguous run (Named rewrites); no part needs another.
8. **Coverage:** engine-only hook code counts in the `Engine-only code` area (D12; owner ruling for P5-2j, 2026-11-30).
9. **The guard:** a named rule in `NativeHookRulesTests` once the baseline is empty (D15).

## Open questions for the owner

None. No decision here changes player-visible behaviour or stored data: every moved body is token-identical apart from the named rewrites, the
four cuts keep every call and draw in order, the hooks keep their engine functions and install moments, handlers keep their events and positions,
and the one carried key (`_nextRoll`, dev and test servers only) is read under its old name. The coverage measurement of D12 is the question the
owner is already answering for P5-2j; P5-16b follows that answer.

## Risks

- **Parts at 10 services.** `CombatOffHandCycleService` and `CombatWeaponHitEffectsService` (10 each) and `TwinPistolAbilityService` (8 -> 10 at
  b12). Fallbacks: `CompleteShot` moves to a small part with the three trait services and the context (the hit effects part drops to 6); the
  off-hand cycle splits back into dual-wield and paired-ranged parts and `TwinPistolAbilityService` takes a one-member Combat port for the
  ability launch. A reviewer regenerates `ServicesPerType.txt` in b6, b11, b12 and b14 to confirm none appears.
- **The binding point (b2).** Binding moves from before the container build to after it on the native entry, and from before the boot to inside it
  on the host entry. A hook enabled earlier than today would run unbound (the engine function alone): the b2 test pins that binding precedes
  handler registration, and the engine runs on both entries show every hook bound.
- **The cuts (b9, b11).** Four bodies are not pure moves. Each is a contiguous run with its order kept; the token comparison reports them as the
  only intended differences, and the engine characterization and the damage roll engine tests show the outcomes unchanged.
- **One more call per hook.** Each hooked engine call gains one call from the sink to its handler; the per-frame hooks (`GetMaximum`,
  `CalculateModifier`, `ComputeUpdate`, `WriteUpdate`) gain a direct call (Vitality) or one interface call (animation), no allocation. The
  `SWLOR.Game.NativeHooks.Tests` allocation pins stay; b12's client run compares the `ObjectUpdateHook` frame metric at base and head.
- **Domain code with native pointers.** About 3,500 lines of pointer code join `Domain/` (Combat mostly). Precedent: `CombatDeflectionReactionService`,
  `ItemService`. D12 keeps it out of the `Domain/` coverage floors.
- **Carried key.** Without `[ReloadCarriedFrom]` a reload from a build before b14 would restart roll ids at 1 and the haste trait's dedup history
  could match a stale id. `ReloadCarryHistoryTests` fails without the attribute.
- **Master edits during the chain.** Master's monolithic methods map to several parts; a sync during lanes B and C ports by region (the table)
  and the token comparison of the next PR shows the ported lines.

## Progress

P5-16b0: this guide (2026-11-30). P5-16b1: the test groundwork and proof (2026-11-30, "P5-16b1 as built" below). P5-16b2: sinks built by the container and bound in `BindNativeSinks` (2026-12-01, "P5-16b2 as built" below). P5-16b3: the six `Native` hooks gave their bodies to `Native/` (2026-12-01, "P5-16b3 as built" below). P5-16b4: seven hook bodies moved into the domains that own them (2026-12-01, "P5-16b4 as built" below). P5-16b5: the combat recorder hook bodies and pool reads (2026-12-01, "P5-16b5 as built" below). P5-16b6: the off-hand and paired ranged cycles became two Combat parts (2026-12-01, "P5-16b6 as built" below). Next: P5-16b6 (building), then the rest of lanes B and C.

### P5-16b1 as built (2026-11-30)

Tests only; no production file changed. Every later P5-16b PR runs the reader files below unchanged: none edits a needle, a reader test or `CombatParts.HookParts`. What a PR may still touch is
`NativeCombatSource.Homes` (the table of files and the parts that hold their code), and only when it creates a part that no entry names yet (`CombatSwingAnimationService` and
`CombatRecordDamageEffectHooksService` are not in it because no test reads that code). **No in-game surface:** the PR changes no production code, so no CombatSim run, engine test, hot reload check or
client run applies (the map's "Tests" section skips them for b1); the handoff says so.

- **Reader** (`Tests/Support/NativeCombatReader.cs`, instance, given a repository folder and a table of homes, so its tests run on a small folder; `Tests/Support/NativeCombatSource.cs`, the static
  entry with the real table `Homes`, 19 keys). A home is a file that holds the code of a file the hooks started in: the file itself, then the parts the map's "Homes" names, in reading order; a home
  that does not exist is skipped. `AttackRoll()`, `DamageRoll()`, `AttackAction()` (the sink, the hook file, then the five attack action parts in the order the sink ran its members), `Read(file)`,
  `PathOf(file)`, `AttackRollPaths()`, `DamageRollPaths()`, `HomesOf(file)` and the new `Member(name)`, `Members(names)`, `HomeOf(name)`, `NodesOf<T>(files)` and `CalledName(call)`. `Member` finds a
  method, constructor, property or field in any home, a sink included, and prefers the declaration that holds code over a sink member that only forwards. `Normalise` drops, from the text the readers
  return, the receivers the moves change: a `GameServices` property (`GameServices.X.`, or `X.` under `using static`; the property names come from the type by reflection, so a property a PR adds is
  covered), a moved static class's name (20 names, `NativeResolveAttackRoll` and `NativeGetDamageRoll` the sink aliases included), and an injected field of the same file (`private readonly I... _x`).
  The movement part's two properties read as the static fields they were (`_movement.CreatureAttackDelays` -> `_creatureAttackDelays`, the named rewrite of b7). Nothing else is rewritten.
- **Needles** (the old test names and the meaning of every assertion are kept; a needle lost a receiver, never a member name or the code it checks): `CombatDamageTests` 34 receiver-free and 4 declarations,
  `GeneratedWeaponPerkBehaviorTests` 15, `WeaponDeflectionTests` 7, `LightsaberPerkBehaviorTests` 4, `CrossSkillPerkInteractionSafetyTests` 3, `CombatAttackDelayTests` 2 and 2 declarations,
  `AIModelTests` 2 and 1 declaration, `BareHandedAttackSkillTests` 2 and 1, `ForceLightGuardianTests` 2 and 2, `DestroyedOwnerCleanupTests` 7 (six expected calls of the three lifecycle handlers, which
  read through `Normalise`, a call listed twice counted twice, and the paired ranged cycle needle), `ForceConversionStanceTests` 4 Roslyn matches (`CalledName`, the member name, in place of
  `Expression.ToString() == "GetDamageRoll.X"`) and the sink needle; `EnmityTests`, `LeadershipCombatUpgradeTests`, `RifleSuppressionFeedbackTests` and `PlayerMessageAuditTests` had none to change.
  71 receiver-free needles, 10 declaration needles without modifiers (`private static` and `internal static` are what a move changes, so a declaration needle names the type and the member), and every read
  of a hook file by path went through the reader: `CombatDamageTests` (the hit-chance and creature roll reads are `Member("GetHitChanceModifier")` and `Member("ResolveCreatureTargetRoll")`),
  `GeneratedWeaponPerkBehaviorTests` (3 sink reads), `CombatAttackDelayTests`, `EnmityTests`, `AIModelTests` (`AttackAction()`, and the text between `ResolvePendingAttack` and the end of the sink is
  `Members("ResolvePendingAttack", "ResolveSwing")`), `BareHandedAttackSkillTests`, `ForceConversionStanceTests` (the trees come from `NodesOf`), `DestroyedOwnerCleanupTests` and
  `PlayerMessageAuditTests` (`AttackRollPaths()`). The file-list tests ask the reader for homes: `CraftFileSequenceReaderTests` (the third owner is the sink or the hook it forwards to),
  `ClockSeamSourceGuardTests` (the three hook entries leave the fixed list; each of the two families, the presentation and the attack action, must have one home in the manifest) and
  `CrossSkillPerkInteractionSafetyTests` (besides the ability source, the files that dispatch reflection are homes of the damage roll).
- **`CombatParts.HookParts`** (`SWLOR.Game.Server.EngineTests/Framework/CombatParts.cs`): the 26 part names of "Homes" (the 25 Combat parts and `CombatRecordDamageEffectHooksService`), sorted, listed before the
  files exist as the recorder layers are in `OtherServices`. `IsPartTypeName` is false for each, so `CombatSource`, `CombatMembers` (its `Owners`) and the `CombatSource.Load` of a repository that has the
  files read what they read today. No other framework file changed, and no `[NWNEventHandler]` was added to the engine tests.
- **New tests** (`Tests/Service/NativeCombatSourceTests.cs`, 52 cases): a member is found in the hook file, in the sink, in a part with the other homes gone, a sink forwarder (expression body and one-statement
  block) gives way to the handler that holds the code and stands alone when it is the only declaration, a field and a property are members, a missing member and an unlisted file are errors, a missing home is
  skipped, the homes read once in order; the receivers: 6 `GameServices` property forms (qualified, bare, generic, `AI`, `DB`), 8 moved static classes (the alias, `WeaponAttackCycle`,
  `RangedWeaponAttackContext` ...), an injected field of the same file, the two movement properties, 10 texts that stay as they are (`CombatRules.`, `UsePerkFeat.`, `attacker.Stat.`, `StatType.`, a static
  dictionary field, a file name), and a needle matching before and after a move (`WeaponAttackCycle.GetAttackWeapon(` and `_attackWeapon.GetAttackWeapon(`); the table: every file has a home that exists,
  every part it names is in `HookParts`; `HookParts` has 26 names, none is a part of Combat, a repository with 26 hook part files and one real part reads only the real part, the parts of Combat stay parts.
- **Departures from the map.** (1) The reader is two types, an instance class and a static entry, so that its own tests do not need production files in other homes. (2) Declaration needles lose their
  modifiers (10), which the map does not say: `static` is dropped and `private` raised by the moves, and a needle edit later would break "no later PR edits a needle". (3) The three lifecycle handlers of
  `DestroyedOwnerCleanupTests` are not hook code but name the receivers b6 and b12 change, so their text and their expected calls go through `Normalise`. (4) `ClockSeamSourceGuardTests` is weaker for the three hook
  entries at the base (one home per family instead of each entry), because b7 and b12 change which parts read the clock; the manifest test and `ClockSeamFiles.txt` are not edited. (5) Not done:
  `ForceConversionStanceTests` compiles the production text of the three conversion methods into a harness that declares `Stat` and `UsePerkFeat` as static classes; at the head of b10 those
  members call `_stat.` on an instance part, so b10 edits the harness (the Roslyn matches and the reads are done here).
- **Runs** (`SWLOR.Game.Server.Tests --no-build`, base `c6fa6558bc` plus this PR, hak submodule not checked out): the reader files, `CombatDamage` 277 (4 failed), `GeneratedWeaponPerkBehavior` 37 (3),
  `ForceConversionStance` 26, `CrossSkillPerkInteractionSafety` 11, `CombatAttackDelay` 70, `LightsaberPerkBehavior` 19, `AIModel` 79 (1), `BareHandedAttackSkill` 7, `PlayerMessageAudit` 54,
  `WeaponDeflection` 12, `Enmity` 196, `LeadershipCombatUpgrade` 12 (1), `ForceLightGuardian` 10 (1), `RifleSuppressionFeedback` 3, `DestroyedOwnerCleanup` 4, `CraftFileSequenceReader` 7,
  `ClockSeamSourceGuard` 6, `NativeCombatSource` 52; the always filters `NativeSink` 50, `NativeHook` 26, `CombatSource` 104, `ConvertedService` 836, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7,
  `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `ReloadCarryHistory` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10 (every filter matched tests). The ten failures of the
  reader filters are the same ten tests (they read `SWLOR_Haks/sw_2da`, which the sparse worktree lacks: nine, and `ReportedLeadershipFailPerks_UseDynamicRadiusAndTemporaryHitPoints`, whose
  `FindRepositoryRoot` walks up to the main checkout when `sw_2da` is missing and reads its older `BreakMoraleAbilityDefinition.cs`); none reads a hook file. The CI job fetches `sw_2da`, `sw_tlk` and
  `sw_ability`, and none of the ten is in the exclusion list of `scripts/ci/run-unit-tests.sh`, which lists only tests of the other hak folders. `CombatSource` and `CombatMembers` return the same text at the base
  and at the head: `CombatSource.Read()` 734,420 bytes, `CombatSource.Paths()` 43 files, the 43 owners of `CombatMembers.Owners()` and their 1,160 members, byte for byte (a throwaway test, kept outside the
  repository, run in a worktree of the base and in this one). `SWLOR.Architecture.Tests`: 298 passed, no baseline changed (the reader names `GameServices` by its type name, not as an identifier, so
  `StaticLookups.txt` stays). `SWLOR.Game.Server.CharacterizationTests`: 148 passed, no expectation changed. The whole of `SWLOR.Game.Server.Tests`, unfiltered, once at the end: 20,886 tests, 20,628 passed, 3 skipped, 255 failed (the same 255 in an earlier run of the same code before two late edits of the reader). Every failure is the missing hak submodule of the sparse worktree: 235 name a path under `SWLOR_Haks` (`sw_2da` and `sw_item`, `sw_weapon`, `sw_da`, `sw_pt_robe` and the other hak folders the models, walkmeshes, icons, sounds and shaders tests read), 7 more are hak model, walkmesh and placeable checks, and 13 are tests whose `FindRepositoryRoot` needs `sw_2da` and so walks up to the main checkout and reads its older source files (`ArmorDualWield`, `FirstAid`, `ForceDark`, `Mimicry`, `SereneFocus`, `AssaultGadget`, `MedicalInjectorRig`, `AreaShots` and the leadership test above); none reads a hook file or a file this PR changed. The exclusion list of `scripts/ci/run-unit-tests.sh` holds only the tests of the folders CI does not fetch (models, textures, shaders, tilesets, walkmeshes, icons, sounds); the `sw_2da` ones run in CI.


### P5-16b2 as built (2026-12-01)

The binding step of D2. Base `6048de7d5a` (the feature branch after P5-2j). 11 files, +250 -62: 1 new production file, 1 deleted, 8 changed, 3 test files changed (new tests included). No hook body moved (0 lines), so no coverage entry changed.

- **Code.** `Composition/NativeSinkRegistrations.cs` (new, called from `ServiceRegistrations` in its own 2 lines after `IHookControl`) registers the 18 sinks, each by its contract interface (`AddSingleton<IXSink, XSink>`), and the `NativeSinkSet` from them (`AddSingleton(provider => new NativeSinkSet(provider.GetRequiredService<I...>(), ...))`, the factory's argument order). `NativeSinks/NativeSinkFactory.cs` is deleted. `ServerBootstrapper` has a new shared step `BindNativeSinks`, run right after `BuildServiceContainer` and before `RegisterEventHandlers` (the shared list is now: `InitializeSWLORSystems`, `BuildServiceContainer`, `BindNativeSinks`, `RegisterEventHandlers`, `LoadEngineTestAssembly`, `LoadScripts`; the native entry has `InitializeNWNCore` and `RegisterNativeHandlers` before them, the host entry `InitializeHostedNWNCore`). It resolves the set from the container and binds it through `HostedBoot.SinkBinding` on the host entry or `new NativeHookTable()` on the native entry. `RegisterNativeHandlers` now only registers the NWNX callbacks. `HostedBoot` takes and exposes the `INativeSinkBinding` (4th constructor argument, before `gameDirectory`); `IGenerationBoot.Activate` returns the bound `NativeSinkSet` (`HostedServerBoot` and `ServerBootstrapper.BootstrapHosted` pass it on); `GameGeneration` passes its binding in `HostedBoot`, keeps the returned set and unbinds it in `DisposeAsync` as before. No new upward edge, domain cycle, `Lazy<>`, `Func<>` or late lookup: the container resolves the set once, in the boot step, as it resolves `IProcessEventSubscriptions` one step later. `ConvertedServices.json` and `DomainMap.json` did not need a line (the sinks are Platform wiring, not converted services). `CoreSystems.md` "Binding" and the step sentence of `DependencyInjection.md` describe the new point.
- **Tests.** `NativeSinkBindingTests` (43 cases) has `The_set_is_built_from_the_sinks_the_container_registers_by_their_contract_interfaces` (one registration per interface, the set is a singleton, each property is the container's own sink) and the old `The_game_binds_a_new_set_of_its_sinks_one_per_hook_file` builds two containers (each build has sinks of its own). `ServerBootstrapperOrderTests` has the new step in both step lists, a test that the sinks are bound after the container is built and before `RegisterEventHandlers` and `LoadScripts` run, one that binding without a container is refused, and one that runs the real native-entry steps and shows each of the 18 trampolines holds the container's sink (the hooks unbound afterwards). `GameGenerationTests` uses a recording boot that binds a set of the real container through `HostedBoot.SinkBinding`: bound with one `bind`, the set is the boot's, unbound on dispose; every old name is kept. `SWLOR.Game.Host.Tests` `RealBuildReload` passes: every one of the 18 sinks is bound after each real activation and none after the retire.
- **Departures from the map.** (1) A boot that fails after `BindNativeSinks` unbinds in `ServerBootstrapper.BootstrapHosted` (the generation never receives the set then); the map does not say, and without it a failed activation would leave the hooks forwarding to the failed build, which `DisposeAsync` unbound before. No unit test reaches it (the real hosted boot needs the engine); `RealBuildReload` does not fail a boot. (2) `SinkWorkScanner.FactoryType` and its fixture stay: the scanner measures every type of the sink namespace except that name, and the type no longer exists, so the constant is dead; it is architecture-test code outside this PR's scope. (3) The map's `ClockSeamSourceGuard` count (6 at b1) is 11 here, because other items landed on the feature branch since. (4) The native entry's `INativeSinkBinding` is a new `NativeHookTable` created in the step, as the map says; the shared trampoline state makes it a view of the process's one set.
- **Roslyn token comparison** of the moved member (the factory's `Create` body into the registration lambda, `new NativeSinkSet(...)`): 0 of 1 identical, by design: all 18 arguments are in the same order and name the same sink, each `new XSink()` is `provider.GetRequiredService<IXSink>()` (18 of 18 same sink at the same position); the 18 registration lines are new.
- **Unit runs** (`--no-build`; hak submodule not checked out): `GameGeneration` 31, `ServerBootstrapper` 15, `CompositionRoot` 12, `NativeSinkBinding` 43, `NativeCombatSource` 65, `ConvertedServiceContainer` 842, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54 (all pass, none empty); `SWLOR.Game.NativeHooks.Tests` 220; `SWLOR.Game.Host.Tests` 153 (`RealBuildReload` 1 passes after building the Release game and fakes); `SWLOR.Architecture.Tests` 298 passed; `SWLOR.Game.Server.CharacterizationTests` 148 passed, none changed. `PlayerMessageAudit` passes, so `PlayerMessageAudit.json` needs no regeneration. The whole of `SWLOR.Game.Server.Tests`, unfiltered, once: 20,957 tests, 20,699 passed, 3 skipped, 255 failed. The same suite at the base in a scratch worktree outside the main checkout: 20,953 tests, 456 failed. The 254 failures that both runs share name a path under `SWLOR_Haks` (the missing submodule); the base run's 202 extra failures are the same kind (tests whose repository-root search walks up to the main checkout's haks from a worktree inside it, which the scratch worktree cannot); the one failure only at the head, `WeatherTypes_KeepTheBaseGameRowsAndModels`, reads `SWLOR_Haks/sw_2da/weathertypes.2da`, absent from this worktree's sparse hak checkout, and reads no file of this PR. The 4 new tests of the head are in the 20,957.
- **Baselines.** Regenerated with `SWLOR_UPDATE_SNAPSHOTS=1`: only `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed, in member counts only (no edge added or removed; the counts had drifted at the base from the items that landed after it), and both were reverted. No other baseline changed.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`): built at the base and at the head, all nine files byte-identical (`cmp`).
- **Engine tests** (host entry and native entry, the same module packed from this tree, the deployed haks): the categories and names of `CombatPipeline`, `DualWield`, `VitalityHitPoints`, `ChatPortraitTell`, `ClientJsonUtf8`, `PlayerSlotAssignment`, `CombatRecorder`, `NeckAppearance` and the `Characterization` scenarios, 93 tests per run: head host 93 passed, head native 93 passed, base native 93 passed, base host 91 passed with 2 `DualWield` timing failures under load (`Dual wield commanded attacks resolve both hands on one shared cadence`, `Dual wield fastest commanded animation sequence retains both visible hands`) that pass when the base host runs the 21 `DualWield` tests alone on a quiet machine (21 of 21). Per-test outcomes are identical between the sides apart from those two (rerun and passed); no characterization snapshot changed (`git status` clean). Each of these tests exercises a bound hook (the Vitality, chat portrait, client JSON, slot, recorder, neck and attack-path sinks), so a hook that was unbound would fail one; the bound state itself is shown by `RealBuildReload` (host) and the native-entry step test.
- **Hot reload check** (`--engine-filter HotReloadPlayers --reloads 2`, head): both reloads applied, every digest matched (generation 2 and 3 cache 255 of 255; adopted state and world 87 of 87), `HotReloadPlayers` 11 of 11 in each of the 3 generations, server still running. Each generation builds its own container and so its own set; `RealBuildReload` shows each activation binds every sink to that generation's set and the retire unbinds them.
- **Client evidence** (host entry, base against head, same module, haks, character and steps; local, under `C:/Temp/mr-p5-16b2/evidence/{base,head}`): the scripted smoke run (`tools/SmokeTest.py run`): boot, login, the rifle and the knife attacks on mynocks (hits and misses, damage numbers and the server's attack log naming the weapon), a purchased and used ability with its cooldown refusal, and the bank deposit and withdrawal pass on both; the crafting step fails the same way on both (`the item window opens`), so the later steps are skipped on both; `SmokeTest.py compare` says the runs agree. The sheet, the text field and the relog (one session per side, `NwnLiveClient.py`): the character sheet shows HP 190/190 at Vitality 16 and, after the one-time stat bonus on Vitality (17), 210/210, identically on both sides, and again 210/210 after a log out and back in; a typed line in the bug report text field shows as typed on both. Chat lines differ only in rolled outcomes (hit or miss, hit chance 66 to 77 percent). **The tell between two clients** (a second client with its own profile, the first re-keyed through a temporary driver built outside the repository, a second character): tells go through the Player List (`p`, select the row, Send Tell). On both sides each client received the other's tell with the sender's portrait beside the line, and the sender's own client shows its chat; the base lines read `[Tell] hello from Agan` and `[Tell] hello back from Bree`. At the head the second line arrived as `Brehello back from e` at both clients because the typed keys were interleaved by the input tool, so the text the sink passed on is identical at sender and receiver; the first tell is clean on both sides. The 5 `ChatPortraitTell` engine tests also pass on both entries and both sides.
- **Not done.** `check_coverage.py` was not run (the new registration lines run in every container build, `BindNativeSinks` in the native-entry step test; the failure unbind of `BootstrapHosted` has no test). `Update-EngineCharacterization.ps1` was not run (a PowerShell script; the map asks for it from b6).

### P5-16b3 as built (2026-12-01)

Base `bae546df49` (the built P5-16b2 branch). Three commits: the move with its tests and baselines, the reload test extension, and this record with the coverage floors. 563 sink-work lines moved out of six sinks; each sink only forwards.

- **Code.** `Native/VitalityHitPointsHook.cs` (222 lines), `Native/StaleDriveAfterJumpHook.cs` (94) and `Native/PlayerSlotAssignmentHook.cs` (134) are `public sealed unsafe class`es registered as themselves in `Composition/NativeSinkRegistrations.cs`; each takes all members and state of its sink (the three Vitality tables, the stale drive watches, the slot rotation and checked layer). Their sinks (39, 25 and 22 lines) hold a `readonly` hook field, a constructor that only assigns it and one-line forwards. `Native/LegacyItemProperties.cs` (48 -> 209 lines, now `public static unsafe`) took `LoadItem` with its helpers, constants and six labels; `Native/PlayerListNamePrivacy.cs` (18 -> 63) took `SendPlayerListAdd`, `Dispatch` and the three recipient constants; `Native/SavedPlayerInventory.cs` (52 -> 61) took `CompareItem`. Their sinks (15, 11 and 11 lines) forward statically. The install files `VitalityHitPoints`, `StaleDriveAfterJump` and `PlayerSlotAssignment` keep their install and glue (`PlayerSlotAssignment.HookDisabled` stays static there, written by the hook). No file moved into `Domain/`, no new upward edge, cycle, `Lazy<>`, `Func<>` or late lookup; the hook classes' constructors call no engine function.
- **Tests.** `NativeSinkBehaviorTests` builds each sink with its handler (every old name kept) and gains `A_sink_only_forwards_each_hooked_function_to_its_handler` (6 cases: a Roslyn read of each sink: expression-bodied members that call the handler member of the same name with the sink's own parameters, one assigned field), a slot test that drives `PlayerSlotAssignmentSink` against a fake engine net layer (a freed slot waits behind never-used ones, held-back slots are released) and a player-list test (a failed observer list is not broadcast). `NativeSinkBindingTests` gains the test that each stateful sink takes its container's hook class, registered as itself, one per build. `PlayerListNamePrivacyTests` calls `PlayerListNamePrivacy.Dispatch`. `RealBuildReloadTests` also asserts that the three stateful sinks of each generation hold a hook class of that generation's assembly and never the previous generation's instance (weak references). `VitalityHitPointsEngineTests.CacheLifetime` reads `_playerStates` through the sink's `_hook` (an edit to an existing engine test, no handler added).
- **Departures from the map.** (1) No `[ReloadState]` field moved: the sinks' state fields carried no marker at the base, hold no carried data and were created fresh by every build, so nothing needed `[ReloadCarriedFrom]`; each generation builds its own hook instances, which the reload test above shows. (2) `ClockSeamFiles.txt` is unchanged: the stale drive body reads `Environment.TickCount64` directly at the base and verbatim after the move, so it was never a seam file. (3) The two static `Native` files that took unsafe members became `unsafe` classes; `LoadItem` and `CompareItem` are `internal static`, `SendPlayerListAdd` is `public static`. (4) Unused `using` lines of the old sinks were not carried (`Domain.Foundation` in four of them), so the new `Native` files name no domain type except the existing `SaberRecalibration` caller of `LegacyItemProperties` (P5-2o's). (5) The reload test and one engine test needed the edits above, which the map's "Tests" list does not name.
- **Roslyn token comparison** of the 50 moved members (the Vitality 3 fields and 13 methods, the stale drive field and 2 methods, the slot 2 fields and 4 methods, the legacy item properties 11 fields and 8 methods, the player list 3 constants and 2 methods, `CompareItem`), base sink against head hook or static class, modifiers ignored: 50 of 50 identical, 0 different (no receiver changed in b3; the qualified `LegacyItemProperties.ConvertedVariable` and `TryGetLegacyDamageBonus` read unchanged inside their own class).
- **Unit runs** (`--no-build`, hak submodule not checked out): `ConvertedServiceContainer` 842, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `VitalityHitPoints` 17, `StaleDriveAfterJump` 17, `PlayerSlot` 17, `PlayerListNamePrivacy` 11, `LegacyItemProperties` 3, `SavedPlayerInventory` 4, `MaxHitPoint` 20, `NativeSinkBehavior` 16, `NativeSinkBinding` 44, `NativeCombatSource` 65 (every filter matched tests, all pass); `SWLOR.Game.NativeHooks.Tests` 220; `SWLOR.Game.Host.Tests` 153 (the real-build reload test passes with the new assertion); `SWLOR.Architecture.Tests` 298 passed; `SWLOR.Game.Server.CharacterizationTests` 148 passed, none changed. `PlayerMessageAudit.json` needs no regeneration. The whole of `SWLOR.Game.Server.Tests`, unfiltered, once at the end: head 20,966 tests, 20,708 passed, 3 skipped, 255 failed; the same suite at the base in a scratch worktree outside the main checkout: 20,957 tests, 456 failed. Head-only failures: none. The 255 are the missing hak submodule (235 name a path under `SWLOR_Haks`, 6 more are missing files, 14 are hak model and walkmesh checks and tests whose repository-root search walks up to the main checkout's older sources, the same set as in P5-16b2); the base run's 201 extra are the same kind. The 9 tests only at the head are the new ones.
- **Baselines.** Regenerated with `SWLOR_UPDATE_SNAPSHOTS=1`. `SinkWork.txt` loses six lines (Vitality 190, legacy item properties 146, slots 109, stale drive 75, player list 35, saved inventory 8: 2,194 -> 1,631 lines, 16 -> 10 sink types); `StaticState.txt` loses `NativeSinks.LegacyItemPropertiesSink` (6) and `Native.LegacyItemProperties` goes 1 -> 7 (the labels), 121 -> 120 types; `DebtReport.md` follows. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (no edge added or removed; drift from items that landed before the base) and were reverted.
- **Coverage** (`scripts/ci/run-unit-tests.sh` at the head, hak submodule absent, so the 255 hak failures above reduce the figures): overall 76.1% (floor 73), `Native` 24.4%, `NativeSinks` 4.9% (971 lines), `Engine-only code` 0.0%. Reset by hand in `CoverageFloors.json`: `Native` 21 -> 24 (the moved bodies now sit in `Native/` and the new sink tests reach them) and `NativeSinks` 8 -> 4 (the work left the sinks, so what is measured there is mostly the untested attack-path sink code). No `areaFiles` entry (nothing moved into `Domain/`); no `Domain/` floor changed.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`): built at the base and at the head, all nine files byte-identical (`cmp`).
- **Engine tests** (the 68 selected by `VitalityHitPoints`, `MaxHitPointReconciliation`, the stale drive, slot, player list, `LegacyItemProperties`, saved inventory, class layout and migration tests and `Characterization`, same packed module and deployed haks, scratch home): head host, head native, base host and base native each 67 passed, 0 failed, 1 skipped (`Saved character upgrade sequence`, which needs a private character corpus); per-test outcomes identical on all four, no characterization snapshot changed.
- **Hot reload check** (`--engine-filter HotReloadPlayers --reloads 2`, head): both reloads applied, cache digests 255 of 255 and adopted state and world 87 of 87 matched in each generation, `HotReloadPlayers` 11 of 11 in each of the 3 generations, server still running. The moved state is per-build instance state (no carried field): each generation builds its own Vitality tables, stale drive watches and slot rotation inside its own hook instances, and `RealBuildReload` shows each generation's sinks hold their own generation's hook classes.
- **Client evidence** (host entry, base against head, same module, haks, characters and steps; local, under `C:/Temp/mr-p5-16b3/evidence/{base,head}`: screenshots, normalized chat of both clients, the driver readouts). Vitality 27: sheet 410 HP; a Vitality buff (28) 430; ended 410; a debuff (26) 390; ended 410, identical on both sides, and the chat readout lines match. Held forward key with Force Leap's `JumpToLocation` and Shadow Step's `ActionJumpToLocation`: the character keeps advancing from the landing point, no pull-back, on both sides (the backward step trial ended at a wall on the head and did not move the character; the two trials before it are the evidence). Two clients: Agan took slot 0, Bree slot 1; each player list shows its own names (client 1 sees Bree under its private label, client 2 sees `Bree Vale (You)` and the other as Unassigned); after Bree left (`docker kill` plus a server kick) and rejoined she got slot 2, not the departed slot 1, on both sides. A raw legacy saber (Enhancement 4, Accuracy 6, flat 5 Damage Bonus rows) given to Bree before she left came back converted at login on both sides (Accuracy 10, DMG 5, marker 1; read from the driver and shown as a chat line; the item examine window was not captured because the inventory cannot be opened from the stack). Chat lines differ only in the random login names and the loading screen tip. The key copies: one per side, client 2 killed with exit 137 so the one copy served both of its joins; no `cdkey.ini` remained after either teardown.
- **Not done.** The player list tab of the character select screen was empty before joining (the native list fills only in game); the examine window of the saber is not captured, as above.

### P5-16b4 as built (2026-12-01)

Seven sink bodies (508 sink-work lines) moved into hook classes of the domains that own them. Base `f08d09a164` (the feature branch after P5-16b2). 11 new files in `Domain/`, 7 sinks and `Native/PlayerFileCheckpoint.cs` changed, 2 data files and 3 test files changed, 8 test files new.

- **Code.** `Domain/Social/ChatPortraitSpeakersHook` (34 lines, `IChatPortraitSpeakersHook`, takes `IChatPortraitTellsService`), `Domain/UI/ClientJsonUtf8GuardHook` (285, takes `IPlayerNameService`; the four state fields and every private member moved, the counters stay on `Native/ClientJsonUtf8Guard`), `Domain/Companions/NeckAppearanceSerializationHook` (59, static), `Domain/Companions/ProgFxCoatEffectHook` (87, takes `IProgFxCoatService` and `ITintMapApplyService`), `Domain/Foundation/PlayerCreationHook` (54, takes `IDBService`; `RecordValidatedCreation` stays `internal static`), `Domain/Crafting/Minigame/PlayerFileCheckpointHook` (130, static) and `Domain/Abilities/QuickbarFeatLoadingHook` (27, takes `IQuickCastService`). The five instance hooks are registered by their interfaces in `NativeSinkRegistrations.RegisterHooks` (its own method, so P5-16b3's lines stay apart); each sink takes its hook by its constructor and only forwards (`SinkWork.txt` 2,194 -> 1,686 lines, 16 -> 9 sink types). `Native/PlayerFileCheckpoint.cs` holds the three GFF labels, `CharacterIdFieldName` and `ReadCharacterId` as `internal static`; the Crafting hook reads them through `using static`. The character id label held a raw NUL byte in the sink and now writes the escape `"\0"` (the same compiled string; the token comparison shows it as the one literal difference). `ClockSeamFiles.txt` gains the checkpoint hook. No new upward edge, domain cycle, `Lazy<>`, `Func<>` or late lookup; the constructors only keep what they are given and call no engine function.
- **Departures from the map.** (1) None of the sinks' state fields carried a `[ReloadState]` marker, so nothing moved with one and no `[ReloadCarriedFrom]` was written; the reload check shows no carried state changed. (2) `ConvertedServiceContainerTests` lists the five hook interfaces among its "not services" (it treats every registered `Domain.*` interface as a converted service); `ConvertedServices.json`, `DomainMap.json` and `upward.py` needed no line (a hook is no `...Service`). (3) The map said the Native floor and `Domain/` floors stay: they do. (4) The sink's old NUL byte is written as the escape (see above).
- **Tests.** `NativeSinkBehaviorTests` builds each sink with its hook (all names kept; `PlayerMigrationTests` reads `RecordValidatedCreation` on `PlayerCreationHook`). New: `NativeSinkForwardingTests` (17: each sink member is one call to its hook with its own parameters, the container builds each instance sink with the hook it registers, each container builds hooks of its own so a reload generation never shares one, each hook's domain and shape), `ScriptedService` (a recording stand-in for a service interface), and one test class per hook (`ChatPortraitSpeakersHookTests` 2, `ClientJsonUtf8GuardHookTests` 7 over a hand-built nlohmann layout in native memory, `PlayerFileCheckpointHookTests` 4, `PlayerCreationHookTests` 3, `QuickbarFeatLoadingHookTests` 1, `ProgFxCoatEffectHookTests` 4).
- **Roslyn token comparison** of every moved member (modifiers, receivers and the namespace ignored): 52 members, 43 identical, 8 identical after receivers (`ChatPortraitTells.`, `PlayerName.`, `ProgFxCoat.`, `TintMapApply.`, `QuickCast.`, `DB.` -> the injected field; `PlayerFileCheckpoint.` dropped from the two label initializers), 1 different: `CharacterIdLabel`, a raw NUL byte in the literal -> `"\0"` (the same compiled string).
- **Unit runs** (`--no-build`, hak submodule not checked out): `ConvertedServiceContainer` 842, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `PlayerMigration` 31, `CraftFileSequenceReader` 7, `ClientJson` 15, `Utf8TextRepair` 26, `UbjsonTextRepair` 19, `ChatPortraitTells` 35, `PlayerCreation` 8, `PlayerFileCheckpoint` 9, `NativeSinkBehavior` 8, `NativeSinkBinding` 43, `NativeCombatSource` 65 (all pass); `QuickCast` 75 (2 fail), `ProgFxCoat` 37 (4), `NeckAppearance` 17 (1): the seven read the missing hak submodule and fail at the base too. No filter was empty. `SWLOR.Game.NativeHooks.Tests` 220, `SWLOR.Game.Host.Tests` 153 (`RealBuildReload` passes), `python -B -m unittest tools.tests.test_check_coverage` 17, `SWLOR.Architecture.Tests` 298, `SWLOR.Game.Server.CharacterizationTests` 148 (no expectation changed). The whole of `SWLOR.Game.Server.Tests`, unfiltered, once: 20,994 tests, 255 failed. The same suite at the base in a scratch worktree outside the checkout: 20,957 tests, 456 failed. All 255 head failures also fail at the base (the missing hak submodule; the base's 201 extra failures are tests whose repository-root search walks up to the main checkout from a scratch worktree); none fails only at the head. One test (the reload generation test) was added after that run and run with the `NativeSink` filter (68 pass).
- **Baselines.** `SinkWork.txt` loses the seven sinks' lines (508 lines); `StaticLookups.txt` loses the five sink files that used `GameServices` (12,823 -> 12,811 uses); `StaticState.txt` `NativeSinks.PlayerFileCheckpointSink` 3 -> `Native.PlayerFileCheckpoint` 3 (the labels); `EdgesIntoCoreAndPlatform.txt` gains `Domain/Crafting -> Platform/Native` (3 members) and `Domain/UI -> Platform/Native` (6) with their edge counts; the member-count-only changes of both edge files were reverted. `DebtReport.md` follows.
- **Coverage floors.** Seven `areaFiles` entries (`Engine-only code`, one per moved hook file). Measured with `scripts/ci/run-unit-tests.sh` (hak submodule not checked out): `Engine-only code` 33.2% (121 of 365), `NativeSinks` 7.6% (78 of 1,021), `Native` 23.4%. Floors set by hand: `Engine-only code` 0 -> 33 (the moved hook code is measured there), `NativeSinks` 8 -> 7 (its work lines left, 7.64% measured). The `Native` floor and every `Domain/` floor are unchanged and met (Social 95.8, UI 83.0, Companions 88.9, Foundation 83.6, Crafting 90.8, Abilities 95.5).
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`): built at the base and at the head, all nine files byte-identical.
- **Engine tests** (the 11 classes of the b4 row and the Characterization scenarios, 87 tests per run, the same module, the deployed haks, both entries): host base, host head and native head each 84 passed, 1 failed, 2 skipped, per-test outcomes identical; native base 83 passed, 2 failed, 2 skipped. The skips are two tests that need a private corpus. `Tint single-material edits preserve other rows without native reset records` fails on every run, base and head ("expected '66' but was '85'", the deployed hak set against this module); `Tint native robe palette preserves authored colors and restores custom edits` failed at the base on both entries with the same message and passed at the head on both (a test that depends on that environment, not on the head). A rerun of both tint tests on the host entry gave the same result at each side. No characterization snapshot changed.
- **Hot reload check** (head, `--engine-filter HotReloadPlayers --reloads 2`): both reloads applied, generation 2 and 3 cache 255 of 255 digests match the boot, adopted state and world 87 of 87 match the build each replaced, `HotReloadPlayers` 12, 11 and 11 of 11 passed in the three generations, the server still ran. No state moved (see departures 1), so nothing is carried or adopted under a new owner. Each generation builds its own container and so its own hooks and sinks: `NativeSinkForwardingTests` shows two containers hold different hooks and each sink holds the hook of its own container, and `RealBuildReload` shows each activation binds every sink to that generation's set. Two earlier attempts at the same check failed on the busy machine (the server stopped during the module load once, and once after the first run with no receipt in 900 s); the third passed on the same build and the same home.
- **Client evidence** (host entry, base against head, the same module, haks, characters and steps, a GPU client in Docker; local under `C:/Temp/mr-p5-16b4/evidence/{base,head}`; the base's neck and shoulders step ran on the head's stack after a switch to the base build, which is the same stack, characters and steps). **A new character**: client 2 created "Bree" through native chargen (Human, defaults); at both sides the server accepted it and the driver read version 26, initial setup done (`initPending=False`), level 40 and starter armor. **The portrait tell, both ways through the Player List** (`p`, select the row, Send Tell): at both sides each client got the other's line, `Notable Humanoid: [Tell] hello from Agan` and the reply, with the speaker's portrait beside the line (the random public descriptors differ between runs). **Accented text in a NUI field** (the bug report window): the screenshot shows the typed text with its three accented letters (e-acute, n-tilde, e-grave) and the server read it as 18 UTF-8 bytes (`C3 A9 C3 B1 C3 A8`), the guard counters stayed 0 and 0, identically at both sides. **Armor with a custom neck and shoulders seen by client 2**: three captures of client 2 at each side (a baseline, neck 257 with robe 187, neck 257 with shoulders 12 and 12 and no robe); the three crops of client 2's view are pixel-identical between base and head (0 pixels differ). The first attempt set shoulders 2 and 2 with robe 187 and the read-back showed 0: `EquippedItemAppearance.Refresh` runs `ArmorPartAppearance.RemoveUnavailableParts`, which repairs a part the body cannot render, and a robe's phenotype renders no shoulder, so shoulders only hold with no robe. **A DM coating effect** (a coating visual effect row on a spawned creature): the coat read 0 -> 3 -> 0 at both sides and the capture differs by 124 pixels around the creature. **Quickbar preferences after a relog**: with the self preference on, a stale original ability on slot 2 (2478) became its alias (3160) after the relog, identically at both sides. **A craft, then log out and in**: the craft file sequence read file=1 and, after the relog, loaded=1 exported=1 at both sides. The craft is the sequence advance the craft session calls (`NwnCraftSessionWorld.AdvanceFileSequence`), made by the temporary driver, not through the craft windows; the save and the restore on the relog are the real hooked engine paths. The creature in the coating capture is small and the area is mostly fogged, so the coating evidence is the readout plus the pixel difference.
- **Not done.** `Update-EngineCharacterization.ps1` (a PowerShell script, asked from b6). The content, facade and clock `-Check` scripts and `ExportPlayerMessageAudit.ps1` were not run; `PlayerMessageAudit.json` needs no change (the audit passes).

### P5-16b5 as built (2026-12-01)

The combat recorder hook (lane A). Base `c087851c0f` (the feature branch after P5-16b2 and P5-10i3). 17 files, +419 -232: 3 new production files, 4 changed (`CombatRecorderEffectHooksSink.cs`, `Native/CombatRecorderEffectHooks.cs`, `CombatRecordDamageService.cs`, `ServiceRegistrations.cs`), 1 new test file and 1 changed (`NativeSinkBehaviorTests.cs`), `ConvertedServices.json`, `CoverageFloors.json` and 6 Phase 5 baselines. 186 lines moved: 144 from the sink, 42 from the hook file.

- **Code.** `Domain/Combat/CombatRecordDamageEffectHooksService.cs` (176 lines, `public unsafe class`, a part of `CombatRecordDamage`) and `ICombatRecordDamageEffectHooksService.cs` (17) take the sink's `ApplyDamage`, `ApplyHeal` and `LogFailure`; the constructor takes `ICombatRecorderService`, `ICombatRecordSession` and `ICombatRecordDamageService` (the three services of the map, no `GameServices`). `CombatRecorderEffectHooksSink` (166 -> 26 lines) keeps one `readonly` field of the part, a constructor that only assigns it and two one-line forwards with `nint original` as the last argument; the engine function is still called by the part where the sink called it. `Domain/Combat/CombatRecordHitPointReads.cs` (59 lines, `public static`) takes `GetHitPointsExcludingTemporary`, both `CaptureTemporaryHitPointPools` overloads and `EngineTemporaryHitPointsEffectType`; `Native/CombatRecorderEffectHooks.cs` (74 -> 25 lines) keeps `Install` and says where the rest went. `CombatRecordDamageService`'s two seam bodies call `CombatRecordHitPointReads.` (the named rewrite; its `using SWLOR.Game.Server.Native;` line goes, nothing else there named `Native`). `ServiceRegistrations` registers the part by its interface after `ICombatRecordDamageService`; `ConvertedServices.json` gives `CombatRecordDamage` the extra `{ "part": "CombatRecordDamageEffectHooks" }`. `CoverageFloors.json` has an `areaFiles` entry in `Engine-only code` for each of the two files, each with its reason, at the end of the list. No new upward edge, domain cycle, `Lazy<>`, `Func<>` or late lookup; no `[ReloadState]` field, clock read or `[NWNEventHandler]` moved or was added (the part holds three services and no state, so no reload list and not `ClockSeamFiles.txt` changes).
- **Tests.** `Domain/Combat/CombatRecordDamageEffectHooksServiceTests.cs` (3 tests, scripted doubles for the three services, null pointers and a stand-in engine function): nothing recorded means the part only asks the recorder and runs the engine function; a file that is loading is never recorded while a recording runs; an object that cannot be read still runs the engine function exactly once and writes nothing to the session or the damage part. `NativeSinkBehaviorTests` has the new `The_sink_only_forwards_each_hook_with_every_argument_as_it_was_given` (the sink built with a part double passes every argument, `original` included, to the matching member and returns its result); it had no recorder test to re-point, and every old test name is kept.
- **Departures from the map.** (1) `DomainMap.json`, `upward.py` and `RemovedFacades.json` are unchanged: `DomainMap.json` lists services, not their parts (the part counts through its `ConvertedServices.json` extra), `upward.py` is the historical analysis script and holds no per-type entry, and the part gets no `GameServices` property, so there is no facade to remove. (2) The map says `UpwardEdges.txt` and `SinkWork.txt` lose a line each and `StaticLookups.txt` the sink's 9: that is what happened; `LogicToContent.txt` was re-keyed (`Native/CombatRecorderEffectHooks.cs` -> `Domain/Combat/CombatRecordHitPointReads.cs`, same 1). (3) The only structural edge-file change is `Platform -> Abilities (2 edges)` -> `(1 edge)` in `CrossDomainEdges.txt` (`Platform/Native -> Feature/AbilityDefinition` is gone with the file's `TemporaryHitPointEffects` read); every other line the regeneration changed was a member count and was reverted. (4) `Native/CombatRecorderEffectHooks.cs` keeps `using SWLOR.Game.Server.Composition;` (`NativeHookAccess`). (5) The sink's `using static GameServices` and the `Core`, `Foundation` and `NWN.Native.API` usings left with the body. (6) `TemporaryHitPointEffects` stays where it is, so P5-2g can start.
- **Roslyn token comparison** (modifiers ignored; base `c087851c0f` against the head): 6 moved members and 2 rewritten seam bodies, all compared: `ApplyDamage` 416 tokens, `ApplyHeal` 316, `LogFailure` 33, `GetHitPointsExcludingTemporary` 39, `CaptureTemporaryHitPointPools(uint)` 40, `CaptureTemporaryHitPointPools(CNWSObject)` 104 are token for token the same apart from the named rewrites; `CombatRecordDamageService`'s two seam bodies (14 and 17 tokens) differ only in the receiver `CombatRecorderEffectHooks` -> `CombatRecordHitPointReads`. Raw differences: `ApplyDamage` 6 and `ApplyHeal` 4 (the receivers `CombatRecorder` -> `_recorder`, `CombatRecordSession` -> `_session`, `CombatRecordDamage` -> `_damage`, and twice `CombatRecorderEffectHooks` -> `CombatRecordHitPointReads`); after those rewrites 0 differences in every member (6 of 6 moved members identical, 8 of 8 compared bodies). The members that moved without a receiver change (`LogFailure` and the three reads) have 0 raw differences.
- **Unit runs** (`SWLOR.Game.Server.Tests --no-build`; hak submodule not checked out; every filter matched tests): `ConvertedServiceContainer` 853, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `CombatRecordDamage` 21, `CombatRecorder` 169, `NativeSinkBehavior` 9, `NativeSinkBinding` 43, `NativeCombatSource` 65 all pass; `TemporaryHitPoint` 47 with 1 failure, `ReportedLeadershipFailPerks_UseDynamicRadiusAndTemporaryHitPoints` (it reads `SWLOR_Haks` data and fails at the base too). `python -B -m unittest tools.tests.test_check_coverage` 17 pass. From the CI-style run (`scripts/ci/run-unit-tests.sh`, Release, with its test exclusions): `SWLOR.Game.NativeHooks.Tests` 220 passed, `SWLOR.Game.Host.Tests` 153 passed (`RealBuildReload` among them: every one of the 18 sinks is bound after each real activation, the recorder's included, and none after the retire), `SWLOR.Architecture.Tests` 298 passed, `SWLOR.Game.Server.CharacterizationTests` 148 passed with no expectation changed, `SWLOR.CombatSim.Tests` 893, `SWLOR.CLI.Tests` 54, `SWLOR.NWN.API.Tests` 341, `SWLOR.CraftSim.Tests` 1,092 (5 skipped) and `SWLOR.NWN.Formats.Tests` 94 of 96 (1 skipped; `Writer_ReproducesTheCheckedInSwlorCustomTlk` reads the missing `SWLOR_Haks/sw_tlk`) all as expected. **The whole of `SWLOR.Game.Server.Tests`, unfiltered, once** (Debug, head before one forwarding test moved between two test files): 20,979 tests, 20,721 passed, 3 skipped, 255 failed (24 minutes). The same suite at the base in a scratch worktree outside the main checkout: 456 failed. Every one of the head's 255 also fails at the base (255 of 255, `comm` of the two name lists), and none fails only at the head. 241 of the head's failures name a path under `SWLOR_Haks` or a missing hak file (the empty submodule: art, 2DA, TLK, walkmesh, sound and shader checks), and the other 14 are source and content tests over main-checkout files or empty module resources (`AreaShots_...`, `SereneFocus_...`, `ForceDark..._IncludeBibleBehavior`, `FirstAidSources_...`, `MimicryStatusDurations...`, `ReportedLeadershipFailPerks_...`, `HeadquartersFloors_...`, `StaticPlaceables_...`), none reads a file this PR changed. The base's 201 extra failures are the same kind (the scratch worktree cannot find the main checkout's haks). The final Release run of the same tests with the CI exclusions (after the test move) failed 133, every one in the 255 above. Head has 6 more tests than the base (20,983 against 20,977 results), 4 of them this PR's.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`, then a plain run: 298 pass): `SinkWork.txt` loses `CombatRecorderEffectHooksSink | 144`; `UpwardEdges.txt` loses `Native/CombatRecorderEffectHooks.cs: Platform -> Combat | 1`; `StaticLookups.txt` loses `NativeSinks/CombatRecorderEffectHooksSink.cs | 9`; `LogicToContent.txt` re-keys its one line to `Domain/Combat/CombatRecordHitPointReads.cs`; `CrossDomainEdges.txt` loses the `Platform/Native -> Feature/AbilityDefinition` edge (and its header counts 2 -> 1 edge); `EdgesIntoCoreAndPlatform.txt` is unchanged (its regenerated changes were member counts and were reverted); `DebtReport.md` follows (sink work 16 types and 2,194 lines -> 15 and 2,050 with the recorder sink now among the forwarding ones, upward references 106 -> 105 and 209 -> 208 members, static lookups 1,086 -> 1,085 files and 12,823 -> 12,814 uses, unit edges from Platform 7 -> 6). `DomainCycles.txt` and `ServicesPerType.txt` did not change (the map says none do). `PlayerMessageAudit.json` needs no change (the audit test passes, the moved bodies hold no player message).
- **Coverage** (`check_coverage.py` over the CI-style run's Cobertura files, 8 of them: `run-unit-tests.sh` under Git Bash wrote its results to a `C:\c\...` path its own copy step could not find, so I collected the files by hand; the architecture and CraftSim projects had no file in the set; sparse worktree, so every `SWLOR_Haks`-reading test failed and the figures are a floor of the CI's): `Engine-only code` 46 of 184 lines, 25.0% (was 0): `PlayerEquipmentStorage.cs` 71 lines at 0, the hook part 98 lines at 46.9% (the unit tests reach the unrecorded, loading and unreadable-object paths) and `CombatRecordHitPointReads.cs` 15 lines at 0 (native reads only the engine reaches); `Native` 487 of 2,087, 23.3%; `NativeSinks` 93 of 1,196, 7.8%; `Domain/Combat` 97.0% (the part's lines count in `Engine-only code`, not here), overall 76.1%. Floors changed by hand in `CoverageFloors.json`, each to its measurement rounded down: `Engine-only code` 0 -> 25 (the area now holds the two hook files; measurement 25.0%), `Native` 21 -> 23 and `NativeSinks` 6 -> 7 (the sink's body and the pool reads left them; I did not measure the base, the figures are above the old floors). No `Domain/` floor changed or dropped (all `ok`); the other areas the check says "can raise" (overall, Core, Domain/Economy, Foundation, UI, Entity, Feature, ...) were left for their own PRs. After the merge with P5-16b4 (its seven `areaFiles` entries first, these two after them) the gate measured `Engine-only code` 34.9% (167 of 478 lines), `Native` 24.8% and `NativeSinks` 6.9%, so the floors are 34, 24 and 6.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`; Release builds at the base and at the head): all nine files byte-identical (`cmp`).
- **Engine tests** (filter `CombatRecorder|Temporary HP|Characterization`: `CombatRecorderEngineTests` (9), the 19 tests whose names contain `Temporary HP` (the cap and display tests of `TemporaryHitPointCapEngineTests` and `TemporaryHitPointDisplayEngineTests` among them), and the 41 `Characterization` scenarios; 69 tests; scratch server home with the dev stack's module `Star Wars LOR v2.mod` and haks, the same for both sides, Discord webhooks blanked): head host 69 passed, head native 69 passed, base host 69 passed, base native 69 passed; the 69 names and every outcome are identical across the four runs (`cmp.js`), no characterization snapshot changed (`git status` clean after the runs). Nothing failed, so there was nothing to rerun.
- **Hot reload check** (`scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2`, head, a scratch copy with its own project name and longer waits): 2 reloads applied (pauses 124 s and 71 s), every digest matched (generation 2 and 3 cache 255 of 255, adopted state and world 87 of 87), `HotReloadPlayers` 11 of 11 in each of the 3 generations, server still running. No state moved (the part holds three services; `_temporaryHitPointGrants` and `_deathFrames` stay on `CombatRecordDamageService`), so no carry or adoption line changed. Each generation builds its own container, and with it its own set, sink and part (the sink takes the part from the container, the part its three services from the same container); `RealBuildReload` shows each activation binds the recorder sink to that generation's set and the retire unbinds it.
- **Client evidence** (host entry, base against head, `tools/NwnLiveClient.py`, same module, haks, test character and steps, one client each; a temporary driver kept outside the repository, an environment-gated command file in `SWLOR_ENVIRONMENT=test`). Steps at both sides: the character (HP 190) enters; the combat recording starts for the area (the real `CombatRecorder.Start`, the driver sends its message to the player); a temporary HP shield of 40 is granted through `TemporaryHitPointEffects`; a hit of 25 (the shield takes all of it), then a hit of 30 (the 15 left in the shield and 15 HP); a heal of 20 (15 effective); the recording stops (the files are named in the chat). Screenshots of each step (chat window and portrait) and the client chat log are kept: the damage lines read `damages Agan Tarn ...: 25 (25 Force)` and `30 (30 Force)`, the heal `Healed 15 hit points.`, and the recorder's start and stop messages name the two files. The recorded events (`damage` with `temp_hp_absorbed` 25 and `hp_lost` 0, then 15 and 15 with `hp_after` 175, two `temp_hp_absorb` lines, `temp_hp_grant`, `heal` with `requested` 20, `effective` 15, `overheal` 5) and the summary are identical at base and head once the timestamps and frame numbers are removed: 148 non-snapshot lines identical; the only difference is two more once-a-second `snapshot` lines at the head (the head's recording ran 46.2 seconds against 44.2 at the base; the steps were driven by hand, so their timing differs), with `events` 55 against 53 and `seconds_observed` to match. **Weapon-hit scene** (added the same day, the same stack at both sides: host entry, the dev module and haks, Agan Tarn, one client, a temporary driver kept outside the repository): the character enters, the driver jumps it to `veles_sewers` (`SEWERS_GATE`), clears the creatures and equips a short sword (`nw_wswss001`), starts the recording for the area (`/combatrecord` is staff only, which is why the typed command was refused in the first scene; the driver starts the recorder as before), then real weapon hits land both ways: the player attacks a paralyzed 20,000 HP rat until a dozen hits land (base 11, head 12), the rat is removed, a temporary HP shield of 60 is granted through `TemporaryHitPointEffects`, and a hostile `looter_1` Outlaw (rifle) attacks the player: its hits land on the shield (the chat reads `Outlaw deals N damage against Agan Tarn's temporary HP.`), and a hit that outlasts the shield takes the rest from HP; the recording stops. The `damage` lines of the weapon hits carry `engine_applied` true with the weapon as `source_name` (`Vibroknife` for the player, `Rifle` for the Outlaw), so the moved `ApplyDamage` body's engine-applied branch ran in the client at both sides; the Outlaw's two abilities (`Precision Shot`, `Suppressing Shot`, script damage with `engine_applied` false) also fired. Rolled hits differ between runs, so the comparison is of event kinds, field names and the arithmetic of each line, not of amounts. Base against head: every event type has identical field names; 306 events at the base (219 `snapshot`) and 329 at the head (223); damage lines 20 against 22 (base 11 `Vibroknife` + 7 `Rifle` + 2 abilities, head 12 + 5 + 5) with `source_kind`, `source_name`, `engine_applied`, `source` and `target` identical for each kind; `temp_hp_absorb` lines 4 and 3, each equal to the `temp_hp_absorbed` of the damage line before it and to the number of damage lines with `temp_hp_absorbed` above 0; one damage line at each side where the shield ran out inside the hit (absorbed plus lost); on all 42 damage lines `total` = `hp_lost` + `temp_hp_absorbed` + `overkill`, `hp_after` = `hp_before` - `hp_lost` and `temp_hp_after` = `temp_hp_before` - `temp_hp_absorbed` (0 problems). The chat shows the same 17 to 19 line shapes with different counts (hits and misses), and the recorder's start and stop messages at both. No difference between base and head. Screenshots of each step (`w00` to `w08`: chat window and portrait), the client chat logs, the driver output with the full record, the normalized record lines (timestamps and frame numbers removed) and the two comparison reports are in `C:/Temp/mr-p5-16b5/evidence/{base,head}/weapon/` and `C:/Temp/mr-p5-16b5/evidence/weapon-compare.txt`. **Limits of the first scene** (closed by the weapon-hit scene above): the damage and heal were applied by script effects from the driver, not by a weapon, so the hook's `isEngineApplied` branch was not seen; the typed `/combatrecord` command was refused ("Invalid chat command"; the command is staff only), so the driver calls the recorder; the base session also ran the whole scene once before the captured run, which is why its client log has more lines. Screenshots, contact sheets, the client chat logs, the normalized record lines, the driver output, the four engine reports and the reload log are in `C:/Temp/mr-p5-16b5/evidence/{base,head}/`.
- **Not done.** `Update-EngineCharacterization.ps1` was not run (a PowerShell script; the map asks for it from b6), the characterization scenarios ran as the engine tests above. No `-Check` tool (content, facade, clock, `ExportPlayerMessageAudit.ps1`) needs a run for this change: no content file, facade, clock read or player message moved.

### P5-16b6 as built (2026-12-01)

The attack-path hook code of the off-hand and paired-ranged cycles. Base `a5ef415f48` (the feature branch after P5-16b4 and P5-2h). 390 member lines moved out of three `Native/` files into two Combat parts; each part has an interface, and the Leadership weapon hit has a Combat port.

- **Code.** `Domain/Combat/CombatOffHandCycleService.cs` (341 lines, 8 services: StatusEffectCombatEvent, PowerGloveEquipment, CombatPoint, Skill, `ILeadershipWeaponHitRecording`, Loot, TwinPistolEquipment, `ICombatPairedRangedShotService`) takes `WeaponAttackCycle` except `GetAttackWeapon` and `PairedRangedAttackCycle` except `ResolveCompanion`; the two pending-hand tables, static fields of the old classes, are its instance fields; `PrepareDualWieldAttacks` and `CompanionDelaySeconds` stay static. `Domain/Combat/CombatPairedRangedShotService.cs` (150 lines, 5 services) takes `ResolveCompanion` and `ResolvedCombatDamage.Apply` as the private `ApplyResolvedDamage`. Interfaces `ICombatOffHandCycleService` (35) and `ICombatPairedRangedShotService` (14); the port `ILeadershipWeaponHitRecording` (12), which `IAbilityAuraService` extends (the member moved to the port) and `ServiceRegistrations` aliases to the aura service. `Native/PairedRangedAttackCycle.cs` (235 lines) and `Native/ResolvedCombatDamage.cs` (40) are deleted; `Native/WeaponAttackCycle.cs` (186 -> 33) keeps `GetAttackWeapon`. `OnAIActionAttackObjectSink` takes the cycle part through its constructor and calls it as `_offHandCycle.` (`CombatOffHandCycleService.PrepareDualWieldAttacks(` for the static member); `TwinPistolAbilityService` takes the part (its two seam bodies, 9 services); `TwinPistolCombatLifecycle` calls `CombatOffHandCycle.`. Registered in `ServiceRegistrations`, listed as parts of Combat in `ConvertedServices.json`. No new upward edge, domain cycle, `Lazy<>`, `Func<>` or late lookup; the constructors only keep what they are given. `ClockSeamFiles.txt` needs no line (no moved body reads the clock).
- **Departures from the map.** (1) No `[ReloadState]` marker existed on the pending-hand fields in the code, so no `[ReloadCarriedFrom]` was written and nothing is carried: each build's part has pending-hand tables of its own, as each build's assembly had static ones. (2) `ConvertedServiceContainerTests` requires a `GameServices` property for every part of Combat, so the shot part has one too (`CombatPairedRangedShot`, beside `CombatOffHandCycle`); the engine tests that call `ResolveCompanion` by reflection invoke it on that instance. Later hook parts need the same property, which D10 lists for four only. (3) Five sink members lose `static` (`ResolveReadyAttack`, `ProcessUnpausedCombatRound`, `ProcessPendingAction`, `ResolvePendingAttack`, `ResolveSwing`): `ResolveSwing` reads the injected part and the others call it. (4) `Combat_lists_its_forty_one_parts...` became `..._forty_three_parts...` (43), `ConvertedServicesTests` lists the two new parts and `ConvertedServiceContainerTests` lists the port among the Domain interfaces that are no services. (5) `StaticLookups.txt` shows `WeaponAttackCycle.cs` 11 -> 2, not 1: `GetAttackWeapon` still has its `PowerGloveEquipment` use and the `using static` import. (6) No source-reading needle needed an edit.
- **Roslyn token comparison** of the 20 moved members (modifiers, receivers and the namespace ignored): 19 identical, 1 different, the named rewrite `ResolvedCombatDamage.Apply(` -> `ApplyResolvedDamage(` (the call and the declaration).
- **Tests.** `CombatOffHandCycleServiceTests` (new): an actor with nothing pending has no companion and no cancel touches a service, the companion delay, the parts are singletons of each container (the port is the aura service itself), the attack sink holds its container's cycle and its constructor only assigns it, and the Twin Pistol ability seams end the companion shot and the pending hand through the cycle. `NativeSinkBehaviorTests` needed no change (the attack sink is built by the container and still does work until P5-16b8). `RealBuildReloadTests` also asserts that the attack sink of each generation holds that generation's cycle part and never the previous one's. `TwinPistolAbilityServiceTests` and `TwinPistolPresentationTests` take the new constructor argument and receiver; 15 engine test files switch receivers to `GameServices.CombatOffHandCycle`, `CombatOffHandCycleService.PrepareDualWieldAttacks` and `GameServices.CombatPairedRangedShot`; no engine-test script handler was added.
- **Unit runs** (`--no-build`, hak submodule not checked out): `ConvertedServiceContainer` 857, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `PairedRanged` 50, `WeaponAttackCycle` 1, `OffHand` 89, `DestroyedOwnerCleanup` 4, `NativeSinkBehavior` 16, `NativeSinkBinding` 44, `NativeCombatSource` 65 (all pass); `TwinPistol` 196 (1 fails), `DualWield` 23 (1), `PowerGlove` 284 (10), `CombatDamage` 277 (4): the 16 read the missing hak submodule (the base fails the same tests in the unfiltered comparison below). Every filter matched tests. `SWLOR.Game.NativeHooks.Tests` 220, `SWLOR.Game.Host.Tests` 153 (the real-build reload test passes with the new assertion), `python -B -m unittest tools.tests.test_check_coverage` 17, `SWLOR.Architecture.Tests` 298, `SWLOR.Game.Server.CharacterizationTests` 148 (no expectation changed). The whole of `SWLOR.Game.Server.Tests`, unfiltered, once at the end: head 21,088 tests, 256 failed; the same suite at the base in a scratch worktree outside the checkout: 21,074 tests, 456 failed. Head-only failures: none (the 256 are the missing hak submodule; the base's 200 extra are tests whose repository-root search walks up to the main checkout's older sources). The 14 tests only at the head are the 8 new cases and the per-service container cases of the two new parts. `SWLOR.NWN.Formats.Tests` (coverage run) has one failure, `Writer_ReproducesTheCheckedInSwlorCustomTlk`, which reads `SWLOR_Haks/sw_tlk`.
- **Baselines.** `UpwardEdges.txt` loses the `PairedRangedAttackCycle.cs` (5 lines) and `ResolvedCombatDamage.cs` (2) lines and `WeaponAttackCycle.cs` goes 4 lines -> 1 (`GetAttackWeapon` names `PowerGloveEquipment`); `DomainCycles.txt` loses `Abilities <-> Platform`; `StaticState.txt` loses `Native.PairedRangedAttackCycle` and `Native.WeaponAttackCycle`; `StaticLookups.txt` loses `PairedRangedAttackCycle.cs` 17, `ResolvedCombatDamage.cs` 3, `WeaponAttackCycle.cs` 11 -> 2 and grows `TwinPistolCombatLifecycle.cs` 16 -> 19 and the engine test files that switched receivers; `LogicToContent.txt` re-keys the two `UsePerkFeat` lines to the two parts; `CrossDomainEdges.txt` loses the `Platform/Native -> Domain/Abilities` edge (header 2 -> 1 edge); `DebtReport.md` follows. `SinkWork.txt` and `ServicesPerType.txt` did not change (the sink gains a constructor and no work line; no part reaches 11). The member-count-only changes of `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` (drift from earlier items) were reverted.
- **Coverage** (`scripts/ci/run-unit-tests.sh`, hak submodule absent): overall 76.2% (floor 73), `Engine-only code` 23.8% (160 of 673 lines), `Native` 27.7%, `NativeSinks` 5.7%; `Domain/Combat` 97.0% (floor 96), `Domain/Abilities` 95.6% (95). Two `areaFiles` entries (`CombatOffHandCycleService.cs`, `CombatPairedRangedShotService.cs`, area `Engine-only code`: the cycles run on native combat rounds, which only the in-engine tests reach). Floors set by hand (D12) to the landing gate's full run, after the merge with P5-16b5 and P5-2k (`Engine-only code` 216 of 961 lines, 22.5%; `Native` 27.9%; `NativeSinks` 7.3%): `Engine-only code` 27 -> 22 (the moved cycle code is mostly unreachable by unit tests), `Native` 24 -> 27 (what is left of `Native/` is better covered), `NativeSinks` 6 -> 7. No `Domain/` floor changed.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`): built at the base and at the head, all nine files byte-identical (`cmp`).
- **Engine tests** (the 18 classes of the b6 row and the Characterization scenarios; the filter terms also select the other `TwinPistol*` categories, 173 tests per run; the same module packed from this tree, the deployed haks, a scratch home, both entries): base host 172 passed, 1 failed; base native 172, 1; head host 172, 1; head native 172, 1. The base failure on both entries is `Dual wield commanded attacks resolve both hands on one shared cadence` ("The off-hand hit follows the completed main-hand swing inside the same delay cycle"), which passed in the two full head runs and failed when each side ran it alone (base twice, head once), so it is an order-dependent timing test, not a difference. The head failure on both entries was `Characterization: abilities - HeavyVibroblade` (one Earthshatter row, the target's HP before and after), which passed on all base runs and when the head host ran it alone; no snapshot file changed (`git status` clean). Per-test outcomes are otherwise identical. The coordinator asked for the full filter once more: on the host entry the head passed all 173 (HeavyVibroblade and the DualWield test among them) and the base had one failure, `Focused Burst shares direct-damage and ability-hit proc limits across all six impacts` ("The three volleys resolve in separate timed waves rather than one instant attack", a timing assertion), with HeavyVibroblade passing. HeavyVibroblade runs 7th of 173, after Characterization ability scenarios only, which start no dual-wield or paired cycle, so no pending-hand state of an earlier test can reach it, and the part's tables have the same lifetime as the old statics (one instance per container); it failed in two of the three full head runs and passed alone and in the third, so I read it as a load-dependent row (not bisected further). Three more side-by-side rounds of the 173 on one module: HeavyVibroblade passed at both sides in all six runs (head 2 failures in 7 full runs, both on the most loaded machine; base 0 of 6), so it is a load-dependent row. Those rounds showed head-only dual-wield timing failures (off-hand hits at 911 and 924 ms against the tests' 1,000 ms), so `DualWield|DoubleWeapon|TwinPistol` (105 tests) ran five more rounds side by side: base 8 failures, head 6, in the same tests, and the one early off-hand hit was the base's (737 ms). The timing failures are load, not this change.
- **Hot reload check** (`--engine-filter HotReloadPlayers --reloads 2`, head): both reloads applied, cache digests 255 of 255 and adopted state and world 87 of 87 matched in each generation, `HotReloadPlayers` 12 of 12 in each of the 3 generations, server still running. No state is carried (departure 1): each generation builds its own off-hand cycle and shot parts, and `RealBuildReload` shows each generation's attack sink holds its own generation's cycle part.
- **Client evidence** (host entry, base against head, the same module, haks, character and steps, a GPU client in Docker, one client; a temporary driver built outside the repository with the same source on both sides; local under `C:/Temp/mr-p5-16b6/evidence/{base,head}`: screenshots, the combat log of the client, the driver readouts). In `veles_sewers` against a paralysed 20,000 HP rat: **dual wield** (two short swords): damage events in pairs about one second apart per cycle (main hand, then off hand), the client log showing hits and misses with the hit chance; **a Power Glove pair** (the glove with an on-hit property): the same pairs, with the on-hit event of the main glove; **twin pistol rounds** (finite ammunition, 12): each cycle a main shot, the companion pending for about 1.2 seconds, the companion's damage on arrival, and the stack falling by two per cycle (12, 11, 10, ...); **the cycle cancelled**: the main pistol unequipped the moment a companion shot is pending (the lifecycle handler): the pending state ends 0.05 seconds later, only the main shot's damage arrives and the stack falls by one (12 -> 11), identically on both sides; **a twin pistol ability** (Twin Suns, started by the driver through the real ability path in the same 50 ms tick in which a companion shot became pending): the ability started (`active`, `pending=True`, no denial), the pending state ended at its usual 1.2 seconds with the stack unchanged (12) and no companion damage for that cycle, the cast's two volleys landed about 2 seconds after the start (89 to 124 each), and the next cycle's companion fired normally (stack 11, 10, ...), identically at base and at head. The seam's `Cancel` at the cast's completion finds nothing pending, on both sides: the paired cycle waits for the cast, so the pending state is already false when the volleys land. A second probe per side (seven casts, the cast started 2.2 to 4.6 seconds after a companion window opened) showed the same; the ability has a recast of about 70 seconds, so two of the seven started (the volleys landed 2.0 to 2.4 s after the start, before the next companion window opened). A pending entry at completion is therefore not reachable in live play; the two seam bodies run at every channelled cast, and the unit test of the seams and the `TwinPistolCancellation` engine tests cover the call itself. Event counts match within random variation (base 52 damage events, 45 hits, 8 misses, 5 criticals; head 55, 49, 7, 4); amounts compare by range.
- **Not done.** `Update-EngineCharacterization.ps1`, the content, facade and clock `-Check` scripts and `ExportPlayerMessageAudit.ps1` were not run (PowerShell scripts left to the owner); `PlayerMessageAudit.json` needs no change (the audit passes).
