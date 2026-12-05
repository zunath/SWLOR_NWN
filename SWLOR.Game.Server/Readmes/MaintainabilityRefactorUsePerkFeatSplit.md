# Maintainability Refactor: UsePerkFeat Split (P5-16u part map)

The plan for splitting `Feature/UsePerkFeat.cs`, the static content class that runs every ability activation: P5-16 in
[MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) (Items: "Every type and method over the limits that no split covers"), with
the members logic calls placed as the [logic-to-content map](MaintainabilityRefactorLogicToContent.md) asks (section "`Feature.UsePerkFeat` (19
lines, P5-16)", D13), the activation state the [ability split](MaintainabilityRefactorAbilitySplit.md) left in Abilities ("If P5-16 moves
`UsePerkFeat` into logic, the part moves with it") and the queued hit callers the [native hooks map](MaintainabilityRefactorNativeHooks.md) moved
into Combat parts ("P5-16's `UsePerkFeat` split rewrites the `UsePerkFeat.X` call sites in the parts"). Status lives in
[MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-16). The format follows the native hooks map. This file goes away at
cutover.

Measured on `feature/maintainability-refactor` at `cfe3de8a78` (2026-12-03, after P5-16b14, P5-12f1, P5-12f2 and P5-12r) with `wc -l`, a scan of
member spans (doc comments and attributes included), the Phase 5 baselines (`LogicToContent.txt`, `StaticLookups.txt`, `StaticState.txt`,
`LargeTypes.txt`, `LongMethods.txt`, `ServicesPerType.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `CrossDomainEdges.txt`,
`EdgesIntoCoreAndPlatform.txt`), the handler manifest and its snapshots, a name search of every project for callers, and a scan of the container's
constructor graph (`ServiceRegistrations`, `ContentRegistrations` and `NativeSinkRegistrations` with their aliases; plain parameters and
`IEnumerable<T>` resolved to their registrations, `Lazy<>` left out) with every planned part and caller edge of this map added: it finds no
construction cycle, and it finds the loops of "Cycles" when their steps are left out. Master facts come from `origin/master` at
`4805cf6aac`. Nothing was built for the measurements; the architecture tests were run once at the end to show this guide changes no baseline. Part
sizes and service counts are projections (about 10%); each PR re-measures.

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. Homes follow who reads the code and what the code names.** What Combat reads and can live in Combat goes to Combat: the activation and
  queued-attack state, the reads of the active cast, and the queued weapon ability (its queries, its attack-roll reservation, its clearing and its
  handlers). The rest goes to Abilities: the use entry, the cast, the weapon queue, the shared steps, and two pieces Combat calls but that name
  Abilities code, so they cannot live in Combat: the interruption (`AbilityAnimationBinding`, the attack resume) and the queued hit's impact
  (`AbilityImpactLifecycle`, `MimicryWitness`); Combat reaches those two through Combat-owned ports (D5). The attack resume goes to Creatures, the
  lowest domain at or above what it names (`CompanionControl`). Content keeps what only content calls (D9). No logic caller names a type above it,
  so no upward edge appears (target 4).
- **D2. The activation state joins the Combat ability state store.** `AbilityActivationStateService` (68 lines, 0 services, three `Runtime`
  dictionaries) folds into `AbilityImpactStore` behind `IAbilityImpactState`, the Combat-owned store the ability split created. This is the store
  the domain order planned ("impact queries and activation and queued attack state are pushed into a Combat-owned store", section 7), and the
  holders that read the active cast already hold it or have room: `TwinPistolAbilityService` sits at 10 services and holds `IAbilityImpactState`,
  so its two reads add nothing. The store also takes the four reads that touch only the store and the cast's local status marker
  (`GetActiveWeaponTraits`, `GetQueuedWeaponTraitAccuracy` beside the impact store's `GetWeaponTraitAccuracy`, `GetActiveAbilityActivationId`,
  `SuppressesAutoAttacks`) and one new snapshot member for the reload hook (`GetActiveAbilityActivators`). The store keeps 0 services.
  `IAbilityActivationStateService`, its class and the `GameServices.AbilityActivationState` property are deleted; the members keep their names.
- **D3. Abilities parts, each with one job.** The interruption, the shared activation steps, the cast (five parts, D10), the impact run, the
  weapon queue and its use step, the queued hit and the use entry are parts of `Ability` (`ConvertedServices.json` extras), named
  `Ability<Job>Service` behind `IAbility<Job>Service`, each at or under 10 services and 1,000 lines ("Homes").
- **D4. The attack resume is a Creatures part behind an Abilities notice.** `ResumeAttack` calls `CompanionControl.TryProcessPendingDefensiveReaction`
  and `ResumeModePosition`; companion control in turn reaches the cast through the AI (`AIActionService.TryUseAbility`) and interrupts casts. Every
  edge of that loop but one returns a value the caller uses; the resume is the one notice (void). So `ResumeAttack` moves to the Creatures part
  `AIAttackResumeService`, which implements the Abilities-owned `IAbilityAttackResumeListener` and registers itself with the shared steps part from a
  `Rerun` boot handler (supply rule 3: the lower domain announces and asks nothing). The steps part keeps the list and its `ResumeAttack` loops over
  it, as `StatusEffectService` does for its melee listeners; an empty list throws (`RequireMeleeListeners`, the P5-5d precedent).
- **D5. Combat reaches Abilities code only through Combat-owned ports.** Three interfaces are declared in `Domain/Combat` and implemented by Abilities
  parts, whose own interfaces extend them (the `ILeadershipWeaponHitRecording` precedent of P5-16b D6; the call text binds to the lower member):
  `IAbilityActivationInterruption` (the interruption part), `IQueuedWeaponAbilityHitListener` (the queued hit part) and `IQueuedWeaponAbilityClearing`
  (implemented by the Combat queued weapon ability part, for `DeathService`, D6). Combat code names none of the Abilities types. The companion checks
  of the cast go through Combat's existing `ICompanionTargetQuery`, which gains `IsHostileAbilityTargetAuthorized` (the declaration moves there from
  `ICompanionTargetAuthorityService`, which extends it; the implementation does not change).
- **D6. Callers at the limit use the listener form for notices.** Five callers would pass 10 services, and each calls a member whose result it
  discards: four sit at 10 (`CombatDamageTakenEffectsService` with `InterruptActivationOnDamage`, `TwinPistolAbilityService` with
  `InterruptAbilityActivation`, `CombatOffHandCycleService` with `ResolveQueuedWeaponAbilityHit`, `DeathService` with `ClearQueuedAbility`), and
  `CompanionControlService` sits at 9 and needs two parts (`InterruptAbilityActivation`, and the dequeue part, which it takes directly). Each takes `IEnumerable<T>` of the
  Combat port, copied to an array once, and loops over it at the old call site: the `ICreatureRevivedListener` form, which `ServicesPerType.txt` does
  not count (P5-3c's `DeathService` listeners; P5-12's `IPlayerDeathListener`). One implementer is registered, so the call happens once, at the same
  place. A seam that returns the result keeps its signature and returns the `|=` of the calls. The one value-returning call at a full caller,
  `AIActionService.TryUseAbility`, gets an overflow cut instead (D8).
- **D7. No construction cycle, no deferred resolution.** No `Lazy<>`, `Func<>`, `IServiceProvider` or late lookup is added. The two loops the
  explicit dependencies expose are broken by two boot registrations ("Cycles"): the attack resume (D4) and the queued hit's impact, which the Combat
  queued weapon ability part announces to the queued hit part (a notice: `ResolveQueuedWeaponAbilityHitCore` returns nothing). The queued hit part
  registers from a `Rerun` boot handler. A third loop (quick cast) is broken by moving code (D8).
- **D8. Two hand steps outside `UsePerkFeat`.** (1) `QuickCastService.TryCast` and its three seams move to the use part: `QuickCastService` is reached
  by `MimicryService` and `PerkGrantedFeatService`, which the use part reaches through the activation checks, so `QuickCastService` cannot take the
  use part (rule 2 of the supply rule: split so the provider does not need the owner). `IQuickCastService` loses `TryCast` and makes `GetSettings`
  public. (2) `AIActionService` is at 10 and needs the use part for `TryUseAbility`: its one `IWalkmeshService` use, the random walk case of
  `ExecuteAction`, moves into `AIService` (which already holds `IWalkmeshService` and `GetAIFlag`) as `IAIService.RandomWalk(uint creature)`, so
  `AIActionService` stays at 10.
- **D9. Content keeps what only content calls.** `Feature/UsePerkFeat.cs` keeps the `UseFeat` handler (`feat_use_bef`: the quick cast alias, the
  performance mode feats and the ability path; it names Social's `Performance`, so content is its home) and `InterruptAbilityActivationFromHit`
  (called only by `PounceAbilityDefinition`, `InnateAbility` and `WeaponAbilityHitRiders`; `WeaponAbilityHitRiders` is a content singleton at 10
  services, so a lookup there would push it to 11). Both reach the moved code through `GameServices` properties until P5-14 converts the class.
- **D10. Moved code stays verbatim except the named rewrites** ("Named rewrites"): receivers, `static` dropped, visibility raised where another part
  calls a member, local functions of `ActivateAbility` turned into methods that take what they captured as parameters (same names, so the body tokens
  do not change), four contiguous cuts, the store's new snapshot member, the three listener loops, the resume and hit registrations and the two hand
  steps of D8. No method takes a record of the cast's values: plain parameters keep every body token-identical. Every moved body is compared token by
  token ("Tests").
- **D11. Handlers move onto their parts and keep their events and positions.** Five handler methods (six manifest lines) move to the Combat queued
  weapon ability part and the queued hit part; each manifest line is renamed in place and `tools/Refactor/HandlerRenames.txt` gains
  `SWLOR.Game.Server.Feature.UsePerkFeat.<Method> SWLOR.Game.Server.Domain.<Domain>.<Part>.<Method>`. The two new `Rerun` registration handlers stand
  right after `AbilityCatalogService.CacheData` (the first line of `mod_cache_bef`) and extend the existing split line
  `SWLOR.Game.Server.Service.Ability.CacheData SWLOR.Game.Server.Domain.Abilities.AbilityCatalogService.CacheData` (the form of the
  `Service.StatusEffect.CacheData` line), so parity places them where master's handler stands. `UseFeat` does not move.
- **D12. State and reload.** `UsePerkFeat` holds no static state. The three dictionaries keep `[ReloadState(ReloadStateKind.Runtime)]` in their new
  class; none is carried, so `ReloadCarryHistory.txt` and `ReloadAdoption.txt` do not change and no `[ReloadCarriedFrom]` is needed. The
  `[ReloadHook(Quiesce)]` that interrupts every cast moves to the interruption part (it calls the interruption, which the store cannot reach); hooks
  run by order, then class full name, and `SWLOR.Game.Server.Domain.Abilities.AbilityInterruptionService` still sorts before every other quiesce
  hook (`Domain.Combat.CombatPairedRangedPresentationService`, `Domain.Combat.StealthService`, `Domain.Items`, `Domain.World`, `Feature`), as
  `Domain.Abilities.AbilityActivationStateService` does today. The two registration lists are `[ReloadState(ReloadStateKind.Runtime)]` and filled
  by `Rerun` handlers, so a reload fills them in the new build (the `StealthService` listener form).
- **D13. Call text and the sync.** Every new part gets a `GameServices` property of its name (`ConvertedServiceContainerTests`); content, engine
  tests and unconverted callers write `<Property>.<Member>` with the old member name. `tools/Refactor/RemovedFacades.json` gains a `UsePerkFeat`
  entry (P5-12 D6: the bare name of a type master keeps outside `Service/`) that lists each moved public member under its new owner, so the sync
  rewrites master's `UsePerkFeat.<member>` callers; members it does not list (`UseFeat`, `InterruptAbilityActivationFromHit`) keep their text.
  The `Ability` entry's `AbilityActivationState` owner becomes `AbilityImpactState`. The engine characterization table label
  `"UsePerkFeat.TryUseAbility"` (`AbilityScenarios.cs`) stays: it is snapshot text, and target 6 keeps the snapshots unchanged.
- **D14. Coverage floors do not change.** The moved code runs under the engine fake today (`AbilityActivationPathTests`, `AbilityDamageQueueTests`,
  `AbilityActivationStateTests`), so it counts in `Domain/Abilities` (floor 95) and `Domain/Combat` (floor 96). Each PR runs `check_coverage.py`
  and adds fake-engine unit tests for moved members its existing tests do not reach. No `areaFiles` entry is expected: this split moves no
  native-pointer code (the native hooks map's D12 is for that).
- **D15. Order.** A PR runs only when no in-flight item owns a file it edits ("Order", "Conflicts"). In flight now: P5-12f3 (the prospecting,
  scavenge and fishing worlds; no shared file) and P5-2o (`PistolAnimationRemap` and `TwinPistolEquipmentErrors` into Combat; it owns
  `CombatAttackActionService.cs`, `NamedAnimationService.cs`, `AbilityActivationService.cs`, `AbilityService.cs` and the files that name
  `PistolAnimationRemap`). The cast PR moves the code that calls `PistolAnimationRemap` and edits `CombatAttackActionService.cs`, so it waits for
  P5-2o; nothing else does.

## What the code is

`Feature/UsePerkFeat.cs`: 1,689 lines (1,477 non-blank), one `public static class` in `SWLOR.Game.Server.Feature` (domain Gameplay content),
62 members: 55 methods, 6 constants and 1 private nested enum. 35 services by lookup (`ServicesPerType.txt`), 174 lookup uses
(`StaticLookups.txt`). Handlers (6 methods, 7 manifest lines): `UseFeat` (`feat_use_bef`, line 582 of `ScriptHandlerOrder.txt`),
`ProcessQueuedWeaponAbility` (`item_on_hit`, 656), `ForgetDestroyedQueuedWeaponAbility` (`object_destroyed`, 945),
`ClearTemporaryQueuedVariables` (`mod_enter`, 804; `[PlayerSession(Restore)]`, step `ClearTemporaryQueuedVariablesFor`),
`ClearTemporaryQueuedVariablesOnRest` (`rest_started`, 1101), `ClearTemporaryQueuedVariablesOnEquip` (`item_eqp_bef` 631 and `item_uneqp_bef`
681). No boot handler, no static field, no `[ReloadState]` field. Its state lives in `Domain/Abilities/AbilityActivationStateService.cs` (68 lines:
`_activeAbilityActivations`, `_queuedWeaponTraits`, `_queuedWeaponAttacks`, all `Runtime`, and the quiesce hook) and in creature locals.

### Members

Lines are the span with doc comments and attributes. "Uses" names the `GameServices` properties a member reads directly (statics in italics are
static classes without a lookup). PR is the PR that moves it.

| Lines | Member | Uses | Callers outside the file | Home | PR |
|---|---|---|---|---|---|
| 26-32 | `ActivationStatus` (private enum) | - | - | `Domain/Combat/ActivationStatus.cs` (public) | u2 |
| 35-39 | the five queued local names (`ActiveAbilityIdName` to `ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName`) | - | - | `CombatQueuedWeaponAbilityService` (public const) | u3 |
| 40 | `HeldHostileAbilityPressName` | - | - | `AbilityUseService` (private const) | u6 |
| 42-43 | `GetActiveWeaponTraits` | AbilityActivationState | `TwinPistolAbilityService` | `AbilityImpactStore` | u2 |
| 45-46 | `GetQueuedWeaponTraitAccuracy` | AbilityActivationState | `CombatAttackAccuracyService` | `AbilityImpactStore` | u2 |
| 48-74 | `GetResumeAttackTarget` | CompanionTargetAuthority, EnmityAttack; *ActionInterruption* | - | `AbilityActivationStepsService` | u2 |
| 76-90 | `ResolveAbilityTarget` | - | - | `AbilityUseService` | u6 |
| 92-134 | `ResumeAttack` | CompanionControl, CompanionTargetAuthority, EnmityAttack, Stealth | - | `AIAttackResumeService` (Creatures) | u2 |
| 136-144 | `InterruptActivationOnDamage` | AbilityActivationState | `CombatDamageTakenEffectsService` | `AbilityInterruptionService` | u2 |
| 146-152 | `InterruptAbilityActivation(uint)` | - | `AbilityActivationStateService`, `CompanionControlService` | `AbilityInterruptionService` | u2 |
| 154-157 | `GetActiveAbilityActivationId` | AbilityActivationState | `TwinPistolAbilityService`, `MeleeTechniqueService`, `TwinPistolCombatLifecycle` (content, 3) | `AbilityImpactStore` | u2 |
| 159-162 | `SuppressesAutoAttacks` | AbilityActivationState | `CombatAttackActionService` | `AbilityImpactStore` | u5 |
| 164-165 | `InterruptAbilityActivation(uint, string)` | - | tests | `AbilityInterruptionService` | u2 |
| 167-170 | `InterruptAbilityActivation(uint, string, cause)` | - | `TwinPistolAbilityService` | `AbilityInterruptionService` | u2 |
| 172-218 | `InterruptAbilityActivation(uint, string, cause, uint)` (private) | AbilityActivationState, CombatRecorder, CombatRecordAbility, Messaging, PlayerName, Activity, CombatResources, NamedAnimation; *AbilityAnimationBinding*, *Log* | - | `AbilityInterruptionService` (private) | u2 |
| 220-230 | `InterruptAbilityActivationFromHit` | Messaging | content (3) | stays | - |
| 232-236 | `ClearAbilityActivationIdleSnapshots` | CombatActivity, CombatQueuedAbilityBonus | - | `AbilityActivationStepsService` | u2 |
| 238-245 | `ClearActiveAbilityActivation` | AbilityActivationState | - | `AbilityActivationStepsService` | u2 |
| 247-291 | `IsDelayedImpactTargetValid` | CompanionTargetAuthority | - | `AbilityActivationStepsService` | u2 |
| 293-309 | `ResumeAttackAfterDelay` | CompanionTargetAuthority | - | `AbilityActivationStepsService` | u2 |
| 311-328 | `HandleStealthBreaking` | CombatActivity | - | `AbilityActivationStepsService` | u2 |
| 330-370 | `UseFeat` (handler) | QuickCast, Performance; *QuickCastFeatMap* | engine | stays | - |
| 372-379 | `IsWeaponAbilityQueued` | - | tests, engine | `CombatQueuedWeaponAbilityService` | u3 |
| 381-470 | `TryUseAbility` | AbilityCatalog, Perk, AbilityActivation, CombatQueuedAbilityBonus, Messaging, PlayerName, CombatAbilityActivation, CombatRecorder, CombatRecordAbility | `QuickCastService`, `AIActionService`, `ExtraHotbarsService`, tests, engine (91 sites) | `AbilityUseService`; lines 415-436 to `AbilityWeaponUseService` | u6; u4 |
| 472-506 | `HoldForHostileAbilityDelay` | *HostileAbilityDelay* | - | `AbilityUseService` | u6 |
| 508-526 | `ApplyRequirementEffects` | CombatRecordAbility, MeleeTechnique, AbilityActivationState, PairedRangedTraits | - | `AbilityActivationStepsService` | u2 |
| 528-558 | `PlayAbilitySound` | Stealth | - | `AbilityImpactRunService` | u5 |
| 560-606 | `ExecuteAbilityImpact` | CombatRecorder, AbilityImpactLifecycle, CombatRecordAbility, CombatAbilityActivation, CombatAbilityHitRiders, MimicryWitness, CombatResources, MeleeTechnique | - | `AbilityImpactRunService` | u5 |
| 609-1050 | `ActivateAbility` (432 lines from its declaration) | 18 services (below) | - | five cast parts and the interruption part | u5 |
| 1052-1101 | `QueueWeaponAbility` | CombatRecorder, CombatRecordAbility, AbilityActivationState, QueuedAttackAnimation, PairedRangedTraits, CombatAbilityBonus, Recast; *AbilityAnimationBinding* | - | `AbilityWeaponQueueService` | u4 |
| 1103-1136 | `DequeueWeaponAbility` | AbilityCatalog, Messaging, PlayerName, PlayerFeedback | `CompanionControlService` | `CombatWeaponAbilityDequeueService` | u3 |
| 1138-1141 | `HasQueuedWeaponAbility(uint)` | - | `TwinPistolCombatLifecycle` (content), tests, engine | `CombatQueuedWeaponAbilityService` | u3 |
| 1143-1146 | `HasQueuedWeaponAbility(uint, SkillType, int?)` | - | attack critical, defense (2), roll, settlement, force conversion, damage target, paired shot parts | `CombatQueuedWeaponAbilityService` | u3 |
| 1148-1164 | `TryGetQueuedWeaponAbility(uint, SkillType, out, int?)` | AbilityActivationState; *CombatRules* | attack roll, feedback parts | `CombatQueuedWeaponAbilityService` | u3 |
| 1166-1182 | `ReserveQueuedWeaponAbilityAttack` | TwinPistolEquipment, AbilityActivationState; *WeaponDamage* | attack roll, settlement parts | `CombatQueuedWeaponAbilityService` | u3 |
| 1184-1200 | `GetAttackProjectile` | - | - | `CombatQueuedWeaponAbilityService` (private) | u3 |
| 1202-1209 | `BeginWeaponAttackRoll` | AbilityActivationState | attack roll part | `CombatQueuedWeaponAbilityService` | u3 |
| 1211-1244 | `TryGetQueuedWeaponAbility(uint, out)` | AbilityCatalog | tests, engine | `CombatQueuedWeaponAbilityService` | u3 |
| 1246-1268 | `IsQueuedWeaponAbilityStillAvailable` | Perk, PerkGrantedFeat | - | `CombatQueuedWeaponAbilityService` (private) | u3 |
| 1270-1304 | `DisplayActivationTargetingTelegraphs` | - | - | `AbilityActivationStepsService` | u2 |
| 1306-1398 | `AddActivationTargetingTelegraph` | Telegraph; *CombatImpactShapeGeometry* | - | `AbilityActivationStepsService` (private) | u2 |
| 1400-1409 | `CancelActivationTargetingTelegraphs` | Telegraph | - | `AbilityActivationStepsService` | u2 |
| 1411-1455 | `ResolveActivationTargetingPosition`, `ResolveActivationTargetingDestination`, `ResolveActivationTargetingRotation` | - | - | `AbilityActivationStepsService` (private) | u2 |
| 1457-1464 | `ProcessQueuedWeaponAbility` (handler) | - | tests | `AbilityQueuedWeaponHitService` | u4 |
| 1466-1468 | `ResolveQueuedWeaponAbilityHit` | - | `CombatOffHandCycleService`, tests, engine | `AbilityQueuedWeaponHitService` | u4 |
| 1470-1498 | `CaptureQueuedWeaponAbilityHit` | AbilityActivationState | `CombatPairedRangedShotService`, tests | `CombatQueuedWeaponAbilityService` | u4 |
| 1500-1578 | `ResolveQueuedWeaponAbilityHitCore` | AbilityActivationState, CombatQueries, CombatRecorder, CombatRecordAbility, AbilityImpactLifecycle, CombatAbilityActivation, CombatAbilityHitRiders, MimicryWitness, CombatResources, QueuedAttackAnimation | - | `AbilityQueuedWeaponHitService`; lines 1569-1576 to `CombatQueuedWeaponAbilityService.CompleteQueuedWeaponAbilityHit` | u4 |
| 1580-1594 | `ForgetDestroyedQueuedWeaponAbility` (handler) | AbilityActivationState | tests | `CombatQueuedWeaponAbilityService` | u3 |
| 1596-1612 | `ClearTemporaryQueuedVariables` (handler), `ClearTemporaryQueuedVariablesFor` | - | - | `CombatQueuedWeaponAbilityService` | u3 |
| 1614-1631 | `ClearTemporaryQueuedVariablesOnRest`, `ClearTemporaryQueuedVariablesOnEquip` (handlers) | - | - | `CombatQueuedWeaponAbilityService` | u3 |
| 1633-1654 | `ClearQueuedAbility` | AbilityActivationState, QueuedAttackAnimation, CombatQueuedAbilityBonus, AbilityCatalog, CombatResources | `DeathService`, `CreatureDeathAnimation` (content), tests, engine | `CombatQueuedWeaponAbilityService` | u3 |
| 1656-1687 | `SuppressQueuedAbilityFeedback`, `RestoreQueuedAbilityFeedback`, `RestoreQueuedAbilityFeedbackIfNoQueuedAbility` | - (`FeedbackPlugin`) | - | `CombatQueuedWeaponAbilityService` | u3 |

`ActivateAbility`'s 18 services: CombatAttackTiming, Stat, CombatAbilityBonus, NamedAnimation, Stealth, Telegraph, PairedRangedTraits,
AbilityActivationState, CombatRecorder, CombatRecordAbility, MeleeTechnique, Recast, Activity, CompanionTargetAuthority, Perk, AbilityActivation,
EnmityAttack, CombatResources; and the statics `AbilityAnimationBinding`, `PistolAnimationRemap` (content until P5-2o), `BiowarePosition`. Its
pieces (lines, of the 442 with the doc comment): `weaponTraits` declaration 626; `CalculateActivationDelay` 627-643; `ProcessAnimationAndVisualEffects`
645-766 with the nested `PlayActivationAnimation` 648-719; `CheckForActivationInterruption` 768-789; `CompleteActivation` 791-958 with the nested
`CancelActivation` 802-810 and `ResolveImpact` 874-900; the main body 960-1049.

### Callers and baseline lines

| Kind | Files | Members called |
|---|---:|---|
| Logic, Abilities | 3 | `AbilityActivationStateService` (the reload seam), `QuickCastService` (`TryUseAbility`), `TwinPistolAbilityService` (`GetActiveAbilityActivationId`, `GetActiveWeaponTraits`, `InterruptAbilityActivation`) |
| Logic, Combat | 14 | the eight attack parts (accuracy, action, critical, defense, feedback, roll, settlement, damage target), the force conversion, off-hand cycle and paired shot parts, `CombatDamageTakenEffectsService`, `DeathService` (seam), `MeleeTechniqueService` |
| Logic, Creatures | 2 | `AIActionService` (`TryUseAbility`), `CompanionControlService` (`InterruptAbilityActivation`, `DequeueWeaponAbility`) |
| Logic, Social | 1 | `ExtraHotbarsService` (`TryUseAbility`) |
| Content | 5 | `PounceAbilityDefinition`, `InnateAbility`, `WeaponAbilityHitRiders` (`InterruptAbilityActivationFromHit`); `CreatureDeathAnimation` (`ClearQueuedAbility`); `TwinPistolCombatLifecycle` (`GetActiveAbilityActivationId` 3, `HasQueuedWeaponAbility`) |
| Unit tests | 27 | 11 call members (`TryUseAbility` 9, `HasQueuedWeaponAbility` 7, `GetQueuedWeaponTraitAccuracy` 4, `CaptureQueuedWeaponAbilityHit` 4, ...); 17 read the file by path (`AIModelTests`, `AbilityAttackResumeTests`, `AbilityDamageQueueTests`, `AbilityImpactAnimationAuditTests`, `AbilityLineOfSightTests`, `ActiveAttackTargetAbilityTests`, `DestroyedOwnerCleanupTests`, `PistolAnimationRemapTests`, `PlayerFacingNameBroadcastTests`, `CrossSkillPerkInteractionSafetyTests`, `ForceSensitiveEspionageTests`, `GeneratedWeaponPerkBehaviorTests`, `CombatDamageTests`, `EquipmentAnimationPlaybackTests`, `PlayerMessageAuditTests`, `ReworkedAbilityAnimationTests`, `TelegraphTests`) |
| Engine tests | 51 | 167 call sites in 50 files: `TryUseAbility` 91, `HasQueuedWeaponAbility` 25, `GetActiveAbilityActivationId` 13, `ClearQueuedAbility` 12, `InterruptAbilityActivation` 12, `IsWeaponAbilityQueued` 7, `TryGetQueuedWeaponAbility` 3, `GetQueuedWeaponTraitAccuracy` 2, `BeginWeaponAttackRoll` 1, `ResolveQueuedWeaponAbilityHit` 1; `AbilityActivationEngineTests` also uses `typeof(UsePerkFeat).Assembly` (the class stays); `GlobalUsings.cs` names it in a comment |
| Architecture tests | 3 | synthetic fixtures that use the name as text; unchanged |
| CombatSim | 1 | a comment in `Data/AbilityCatalog.cs`; unchanged |

Baseline lines the split owns: `LogicToContent.txt` 20 (`-> Feature.UsePerkFeat | 1` from the 20 logic files above; the P5-2 map counted 19 at
`8a6b2df206`, P5-16b10 split one into two), `StaticLookups.txt` 1 (`Feature/UsePerkFeat.cs | 174`), `LargeTypes.txt` 1 (`Feature.UsePerkFeat |
1689`), `LongMethods.txt` 1 (`Feature.UsePerkFeat.ActivateAbility | 432`), `ServicesPerType.txt` 1 (`Feature.UsePerkFeat | 35`), `StaticState.txt`
0, `UpwardEdges.txt` 0, `DomainCycles.txt` 0. Edge records: `CrossDomainEdges.txt` `Domain/Abilities`, `Domain/Combat`, `Domain/Creatures`,
`Domain/Social -> Feature.UsePerkFeat` and the five `Feature.UsePerkFeat -> Domain/*` lines; `EdgesIntoCoreAndPlatform.txt` three
`Feature.UsePerkFeat ->` lines. `PlayerMessageAudit.json` holds 7 rows keyed by the file (the interrupt, `UseFeat`, three `TryUseAbility` messages,
two `DequeueWeaponAbility` messages).

## Homes

### Parts

Abilities parts are in `Domain/Abilities/`, Combat parts in `Domain/Combat/`, the Creatures part in `Domain/Creatures/`; each is a `public class`
behind its own interface in the same folder, listed in `ConvertedServices.json` as a part (extra) of `Ability`, `Combat` or `AI` (sorted), with a
`GameServices` property of its name in `GameServices.<Domain>.cs` (D13). No new name starts with a longer service name of its domain, so
`UnitClassifier` counts each as a part of `Ability`, `Combat` or `AI`. Services are the `GameServices` property names; parts named by their short
name are the parts of this table.

| Part (PR) | From | Public members (interface) | Lines | Services |
|---|---|---|---:|---|
| `AbilityImpactStore` (existing, u2 and u5) | `AbilityActivationStateService` (all; the hook to the interruption part); `GetActiveWeaponTraits`, `GetQueuedWeaponTraitAccuracy`, `GetActiveAbilityActivationId` (u2), `SuppressesAutoAttacks` (u5) | the nine store members (`TryGetActiveAbilityActivation`, `SetActiveAbilityActivation`, `RemoveActiveAbilityActivation`, `TryGetQueuedWeaponTraits`, `SetQueuedWeaponTraits`, `RemoveQueuedWeaponTraits`, `TryGetQueuedWeaponAttack`, `TryAddQueuedWeaponAttack`, `RemoveQueuedWeaponAttack`), `GetActiveAbilityActivators` (new: `_activeAbilityActivations.Keys.ToArray()`), the four reads | 188 -> 245 | 0 |
| `CombatQueuedWeaponAbilityService` (u3, u4) | the five queued constants; `IsWeaponAbilityQueued`, both `HasQueuedWeaponAbility`, both `TryGetQueuedWeaponAbility`, `IsQueuedWeaponAbilityStillAvailable`, `ReserveQueuedWeaponAbilityAttack`, `GetAttackProjectile`, `BeginWeaponAttackRoll`, `ClearQueuedAbility`, the three feedback members, the four queued handlers and `ClearTemporaryQueuedVariablesFor` (u3); `CaptureQueuedWeaponAbilityHit`, cut Q (`CompleteQueuedWeaponAbilityHit`), the hit listener list (u4) | `IsWeaponAbilityQueued`, `HasQueuedWeaponAbility` (2), `TryGetQueuedWeaponAbility` (2), `ReserveQueuedWeaponAbilityAttack`, `BeginWeaponAttackRoll`, `ClearQueuedAbility` (from `IQueuedWeaponAbilityClearing`), `SuppressQueuedAbilityFeedback`, `RestoreQueuedAbilityFeedback`, `RestoreQueuedAbilityFeedbackIfNoQueuedAbility` (u3 only, while content's hit core calls it), `ClearTemporaryQueuedVariablesFor`, `CaptureQueuedWeaponAbilityHit`, `CompleteQueuedWeaponAbilityHit`, `RegisterQueuedWeaponAbilityHitListener` (u4); handlers on the instance | 330 | 8: AbilityImpactState, AbilityCatalog, Perk, PerkGrantedFeat, TwinPistolEquipment, QueuedAttackAnimation, CombatQueuedAbilityBonus, CombatResources |
| `CombatWeaponAbilityDequeueService` (u3) | `DequeueWeaponAbility` | `DequeueWeaponAbility` | 60 | 5: AbilityCatalog, CombatQueuedWeaponAbility, Messaging, PlayerName, PlayerFeedback |
| `AbilityActivationStepsService` (u2) | `ClearAbilityActivationIdleSnapshots`, `ClearActiveAbilityActivation`, `IsDelayedImpactTargetValid`, `ResumeAttackAfterDelay`, `HandleStealthBreaking`, `GetResumeAttackTarget`, `ApplyRequirementEffects`, the six telegraph members; the resume list (new) | `ClearAbilityActivationIdleSnapshots`, `ClearActiveAbilityActivation`, `IsDelayedImpactTargetValid`, `ResumeAttackAfterDelay`, `ResumeAttack` (the loop over the listeners), `RegisterAttackResumeListener`, `HandleStealthBreaking`, `GetResumeAttackTarget`, `ApplyRequirementEffects`, `DisplayActivationTargetingTelegraphs`, `CancelActivationTargetingTelegraphs` | 400 | 9: CombatActivity, CombatQueuedAbilityBonus, AbilityImpactState, Telegraph, CompanionTargetAuthority (typed `ICompanionTargetQuery`), EnmityAttack, CombatRecordAbility, MeleeTechnique, PairedRangedTraits |
| `AIAttackResumeService` (u2, Creatures, part of `AI`) | `ResumeAttack` | `ResumeAttack` (from `IAbilityAttackResumeListener`); the handler `RegisterAttackResume` (`mod_cache_bef`, `Rerun`) on the instance | 80 | 5: CompanionControl, CompanionTargetAuthority, EnmityAttack, Stealth, AbilityActivationSteps |
| `AbilityInterruptionService` (u2, u5) | `InterruptActivationOnDamage`, the four `InterruptAbilityActivation` overloads, the quiesce hook and its seam (u2); `CheckForActivationInterruption` (u5) | `InterruptActivationOnDamage`, `InterruptAbilityActivation` (3 public overloads; from `IAbilityActivationInterruption`), the four-argument `InterruptAbilityActivation(uint, string, CombatRecordInterruptCause, uint)` (public on `IAbilityInterruptionService` from u2: content's `CheckForActivationInterruption` calls it until u5), `CheckForActivationInterruption` (u5); `QuiesceForReload` on the instance | 170 | 9: AbilityImpactState, CombatRecorder, CombatRecordAbility, Messaging, PlayerName, Activity, CombatResources, NamedAnimation, AbilityActivationSteps |
| `AbilityImpactRunService` (u5) | `PlayAbilitySound`, `ExecuteAbilityImpact` | both | 130 | 9: CombatRecorder, Stealth, AbilityImpactLifecycle, CombatRecordAbility, CombatAbilityActivation, CombatAbilityHitRiders, MimicryWitness, CombatResources, MeleeTechnique |
| `AbilityCastPresentationService` (u5) | `ProcessAnimationAndVisualEffects` with its nested `PlayActivationAnimation` | `List<string> ProcessAnimationAndVisualEffects(uint activator, uint target, AbilityDetail ability, Location targetLocation, float delay)` | 160 | 4: NamedAnimation, Stealth, AbilityActivationSteps, AbilityImpactRun |
| `AbilityCastStartService` (u5) | `ActivateAbility`'s declaration, line 626 and lines 960-982 (cut C1); `CalculateActivationDelay` | `ActivateAbility(uint activator, uint target, FeatType feat, AbilityDetail ability, Location targetLocation)` | 120 | 10: CombatAttackTiming, Stat, CombatAbilityBonus, AbilityActivationSteps, AbilityCastPresentation, Telegraph, PairedRangedTraits, AbilityImpactState, AbilityInterruption, AbilityCastCommit |
| `AbilityCastCommitService` (u5) | lines 984-1049 (cut C1) | `CommitActivation` (13 parameters: `activator, target, feat, ability, targetLocation, weaponTraits, activationId, activationDelay, recastDelay, position, resumeAttackTarget, activationTelegraphIds, activationAreaTelegraphs`) | 130 | 9: CombatRecorder, CombatRecordAbility, AbilityActivationSteps, MeleeTechnique, AbilityImpactRun, Recast, Activity, AbilityInterruption, AbilityCastCompletion |
| `AbilityCastCompletionService` (u5) | `CompleteActivation` lines 791-872 without `CancelActivation` (cut C2) | `CompleteActivation` (11 parameters: `activator, target, feat, ability, targetLocation, weaponTraits`, then its own five) | 135 | 9: AbilityActivationSteps, Activity, CombatRecorder, CombatRecordAbility, NamedAnimation, CompanionTargetAuthority (`ICompanionTargetQuery`), Perk, AbilityActivation, AbilityCastImpact |
| `AbilityCastImpactService` (u5) | `CompleteActivation` lines 874-957 (cut C2) with the nested `ResolveImpact`; `CancelActivation` | `ResolveActivationImpact` (the same 11 parameters), `CancelActivation(uint activator, string activationId, List<string> activationTelegraphIds, uint resumeAttackTarget, bool resumeAttack)` | 150 | 9: AbilityActivationSteps, AbilityImpactRun, EnmityAttack, AbilityImpactState, CombatResources, Recast, Activity, CombatRecorder, CombatRecordAbility |
| `AbilityQueuedWeaponHitService` (u4) | `ProcessQueuedWeaponAbility`, `ResolveQueuedWeaponAbilityHit`, `ResolveQueuedWeaponAbilityHitCore` without lines 1569-1576 (cut Q) | `ResolveQueuedWeaponAbilityHit`, `ResolveQueuedWeaponAbilityHitCore` (from `IQueuedWeaponAbilityHitListener`); the handlers `ProcessQueuedWeaponAbility` (`item_on_hit`) and `RegisterQueuedWeaponAbilityHits` (`mod_cache_bef`, `Rerun`) on the instance | 150 | 10: AbilityImpactState, CombatQueuedWeaponAbility, CombatQueries, AbilityActivationSteps, CombatRecorder, CombatRecordAbility, AbilityImpactLifecycle, CombatAbilityActivation, CombatAbilityHitRiders, MimicryWitness |
| `AbilityWeaponQueueService` (u4) | `QueueWeaponAbility` | `QueueWeaponAbility` | 100 | 10: CombatRecorder, CombatRecordAbility, AbilityImpactState, AbilityActivationSteps, CombatQueuedWeaponAbility, CombatWeaponAbilityDequeue, QueuedAttackAnimation, PairedRangedTraits, CombatAbilityBonus, Recast |
| `AbilityWeaponUseService` (u4) | `TryUseAbility` lines 415-436 (cut U) | `bool QueueReadiedWeaponAbility(uint activator, uint target, FeatType feat, Location targetLocation, AbilityDetail ability)` | 65 | 6: CombatQueuedAbilityBonus, AbilityActivationSteps, Messaging, PlayerName, AbilityWeaponQueue, CombatAbilityActivation |
| `AbilityUseService` (u6) | `TryUseAbility` (the rest), `HoldForHostileAbilityDelay`, `ResolveAbilityTarget`, `HeldHostileAbilityPressName`; from `QuickCastService`: `TryCast` and the seams `HasCastingBlockingEffect`, `GetQueuedAttackTarget`, `UseAbility` | `TryUseAbility`, `TryCast` | 240 | 10: AbilityCatalog, Perk, AbilityActivation, CombatRecorder, CombatRecordAbility, Messaging, PlayerName, AbilityWeaponUse, AbilityCastStart, QuickCast |

Nothing is over 1,000 lines; the largest part is the steps part (about 400). Four parts sit at 10 services (cast start, queued hit, weapon queue,
use); each has a named fallback (Risks). Later P5-12 additions (D9 of that map's limits): the steps part gains the ability requirement checker in
P5-12h (9 -> 10), the queued weapon ability part gains `IWeaponDamageService` in P5-12o (8 -> 9), the cast presentation part gains
`IPistolAnimationService` in P5-12o's fold (4 -> 5).

### Ports and other new types

- **`Domain/Combat/IAbilityActivationInterruption.cs`** (u2): `bool InterruptActivationOnDamage(uint creature, uint damagedBy);`,
  `bool InterruptAbilityActivation(uint activator);`, `bool InterruptAbilityActivation(uint activator, string expectedActivationId);`,
  `bool InterruptAbilityActivation(uint activator, string expectedActivationId, CombatRecordInterruptCause cause);`. `IAbilityInterruptionService`
  extends it; `ServiceRegistrations` aliases it (`services.AddSingleton<IAbilityActivationInterruption>(provider =>
  provider.GetRequiredService<IAbilityInterruptionService>());`, the `ILeadershipWeaponHitRecording` form).
- **`Domain/Combat/IQueuedWeaponAbilityHitListener.cs`** (u4): `void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item);`,
  `void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item, string expectedAbilityId, AbilityQueuedWeaponAttack
  expectedReservation, Action beforeImpact);`. `IAbilityQueuedWeaponHitService` extends it; aliased the same way.
- **`Domain/Combat/IQueuedWeaponAbilityClearing.cs`** (u3): `void ClearQueuedAbility(uint player);`. `ICombatQueuedWeaponAbilityService` extends
  it; aliased the same way.
- **`Domain/Abilities/IAbilityAttackResumeListener.cs`** (u2): `void ResumeAttack(uint activator, uint target, bool clearActions = true);`.
  `IAIAttackResumeService` extends it. Not registered as a service of its own: the Creatures part registers its instance with the steps part.
- **`Domain/Combat/ActivationStatus.cs`** (u2): the enum, public, its four members and values unchanged.
- **Type moves** (u2, `tools/Refactor/DomainOrderTypeMoves.json`, the type move tool): `AbilityActiveActivation` and `AbilityQueuedWeaponAttack`
  from `Domain/Abilities` to `Domain/Combat` (whole files; the store and the Combat ports name them). Master has neither type (P5-3 made them on the
  branch), so no master code moves with them.
- **`ICompanionTargetQuery`** (u2): gains `bool IsHostileAbilityTargetAuthorized(uint companion, AbilityDetail ability, uint selectedTarget);`, the
  declaration moved from `ICompanionTargetAuthorityService` (which extends the port, so its callers keep their text).
- **`IQuickCastService`** (u6): loses `TryCast`; gains `PlayerSettings GetSettings(uint player);` (the private member made public).
- **`IAIService`** (u6): gains `void RandomWalk(uint creature);` (D8).

### What stays in `Feature/UsePerkFeat.cs`

The `UseFeat` handler and `InterruptAbilityActivationFromHit` (D9), about 80 lines with the usings. After u6 they call `AbilityUse.TryCast`,
`AbilityUse.TryUseAbility`, `GameServices.Performance.IsModeFeat`, `GameServices.Performance.HandleInput`, `AbilityInterruption.InterruptAbilityActivation`
and `Messaging.FloatTextNearbyToPlayers`: 4 services and 6 lookup uses. Its `ServicesPerType.txt`, `LargeTypes.txt` and `LongMethods.txt` lines go;
its `StaticLookups.txt` line stays at 6 for P5-14.

### How `ActivateAbility` splits

The method is 432 lines because four local functions live inside it. Each becomes a method of the part that owns its step, taking the values it
captured as leading parameters in the order `activator, target, feat, ability, targetLocation, weaponTraits` (those it uses), then its own
parameters. `weaponTraits` is assigned once (line 971) before any captured use, so passing it by value gives every reader the same object.

| Piece | Lines | Home | Method lines |
|---|---|---|---:|
| `CalculateActivationDelay` | 627-643 | cast start (private) | 20 |
| the start of the main body (activation id, delay, recast, position, resume target, presentation, geometry, traits, status marker, state, movement check) and the call that hands over | 626, 960-982 | cast start `ActivateAbility` (cut C1) | 45 |
| `ProcessAnimationAndVisualEffects` with `PlayActivationAnimation` | 645-766 | cast presentation | 125 |
| `CheckForActivationInterruption` | 768-789 | interruption part | 25 |
| the rest of the main body (activation action, toggle-off, technique hold, record, timing bar, channel, synchronous interruption check, busy, completion schedule) | 984-1049 | cast commit `CommitActivation` (cut C1) | 80 |
| `CompleteActivation` up to the stealth break, then the hand-over | 791-801, 811-872 | cast completion `CompleteActivation` (cut C2) | 90 |
| `CancelActivation` | 802-810 | cast impact | 12 |
| `ResolveImpact` and the impact-delay branch | 874-957 | cast impact `ResolveActivationImpact` (cut C2) | 95 |

Every piece is under 150 lines; `LongMethods.txt` loses the line. The order of statements does not change: cut C1 ends `ActivateAbility` with
`_castCommit.CommitActivation(...)` where line 984 began, and cut C2 ends `CompleteActivation` with `_castImpact.ResolveActivationImpact(...)` where
line 874 began. No piece calls a piece of a higher layer (the part graph in "Dependencies").

## Dependencies

Checked against the order (bottom to top: Platform, Foundation, Character, UI, Gameplay, Items, Administration, Combat, Abilities, Creatures,
Crafting, World, Companions, Quests, Space, Economy, Social; content above all logic).

| New or moved | Domain | Uses (highest) | Callers (lowest) |
|---|---|---|---|
| `AbilityImpactStore` additions, `ActivationStatus`, the two moved types, the three Combat ports | Combat | Combat, Character | the Combat attack parts, `MeleeTechniqueService` |
| `CombatQueuedWeaponAbilityService`, `CombatWeaponAbilityDequeueService` | Combat | Combat (`TwinPistolEquipment`, `QueuedAttackAnimation`, `CombatQueuedAbilityBonus`, `CombatResources`), Character (`IAbilityCatalog`, `Perk`, `PerkGrantedFeat`, `PlayerName`), Foundation | the Combat attack parts, `DeathService` (listener), Abilities parts, `CompanionControlService`, content |
| The twelve Abilities parts, `IAbilityAttackResumeListener` | Abilities | Abilities, Combat (the ports, `ICompanionTargetQuery`, `EnmityAttack`, ...), Character, Foundation | each other, Combat (through the ports), `TwinPistolAbilityService`, Creatures, Social, content |
| `AIAttackResumeService` | Creatures | Creatures (`CompanionControl`, `CompanionTargetAuthority`), Abilities (the steps part), Combat | the steps part, through its registered list (no constructor edge) |
| `AIService.RandomWalk`, `QuickCastService` change | Creatures, Abilities | unchanged | `AIActionService`; the use part |

**Upward edges.** None added: Combat code names only Combat ports, the steps part names its own listener, and the Creatures part names Abilities
(down). `UpwardEdges.txt` holds no `UsePerkFeat` line and gains none. **Domain cycles.** No new pair: nothing in Combat names Abilities, and nothing
in Abilities names Creatures. `DomainCycles.txt` is not expected to change (its `Abilities <-> Combat` line has other sources); each PR regenerates
and states the result. **Logic to content.** The 20 lines go (u2 5, u3 9, u4 2, u5 1, u6 3) and none is added: no logic file names
`Feature.UsePerkFeat` or another content type after its PR.

**Part graph (no cycle).** Bottom to top: the store; the queued weapon ability part; the dequeue part; the steps part; the interruption part, the impact
run; the cast presentation, the queued hit part, the weapon queue; the weapon use step, the cast impact; the cast completion; the cast commit; the cast
start; the use part. The Creatures part sits on the steps part and companion control; the steps part reaches it only through the list.

### Cycles

The constructor graph with the planned edges shows three loops. Each has a step; with the steps the graph has none.

| Loop | Where | Step | PR |
|---|---|---|---|
| Attack resume and companion control | `ResumeAttack` calls `CompanionControl` (`TryProcessPendingDefensiveReaction`, `ResumeModePosition`); `CompanionControlService` takes `AIActionService`, whose `TryUseAbility` reaches the cast and the resume; `CompanionControlService` also interrupts casts, and the interruption resumes the attack | supply rule 3 (D4): `ResumeAttack` moves to `AIAttackResumeService`, which registers with the steps part from `RegisterAttackResume` (`[BootPhase(BootReload.Rerun)]`, `mod_cache_bef`); the steps part's `ResumeAttack` calls `RequireAttackResumeListeners()` and loops the list | u2 |
| The queued hit and the queued state | `CaptureQueuedWeaponAbilityHit` (Combat, the paired shot part needs it with `HasQueuedWeaponAbility` from one service) returns a closure that runs `ResolveQueuedWeaponAbilityHitCore` (Abilities); the core calls `TryGetQueuedWeaponAbility` and the teardown in the Combat part | supply rule 3: the Combat part keeps a `Runtime` list of `IQueuedWeaponAbilityHitListener`, filled by `AbilityQueuedWeaponHitService.RegisterQueuedWeaponAbilityHits` (`Rerun`, `mod_cache_bef`); the closure calls `RequireHitListeners()` and loops it. The core is a notice (void) | u4 |
| Quick cast and the use entry | `QuickCastService.TryCast` calls `TryUseAbility`; the use entry's activation checks reach `PerkGrantedFeatService` and `MimicryService`, which take `IQuickCastService` | rule 2: `TryCast` and its three seams move to the use part, which takes `IQuickCastService`; `QuickCastService` no longer reaches the use entry | u6 |

Also checked, no cycle: every caller at its new edges (the attack parts and `MeleeTechniqueService` to the store or the queued part; the five listener
consumers of D6 to their implementers; `AIActionService` and `ExtraHotbarsService` to the use part; `CompanionControlService` to the dequeue part).
The interruption part reaches none of `CombatDamageTakenEffectsService`, `TwinPistolAbilityService` or `CompanionControlService`, and the queued
hit part does not reach `CombatOffHandCycleService`, so the listener form adds no loop.

### Limits

The callers of moved members, with their services before and after (constructor services; the listener form is not counted, D6):

| Caller | Now | After | How | PR |
|---|---:|---:|---|---|
| `CombatAttackAccuracyService` | 7 | 8 | takes `IAbilityImpactState` | u2 |
| `MeleeTechniqueService` | 7 | 8 | takes `IAbilityImpactState` | u2 |
| `TwinPistolAbilityService` | 10 | 10 | its reads go to the `IAbilityImpactState` it holds; the interrupt through `IEnumerable<IAbilityActivationInterruption>` | u2 |
| `CombatDamageTakenEffectsService` | 10 | 10 | `IEnumerable<IAbilityActivationInterruption>` | u2 |
| `CompanionControlService` | 9 | 10 | the interrupt through `IEnumerable<IAbilityActivationInterruption>` (u2); takes the dequeue part (u3) | u2, u3 |
| `CombatAttackCriticalService`, `CombatAttackDefenseService` | 8 | 9 | take the queued part | u3 |
| `CombatAttackFeedbackService`, `CombatForceConversionStanceService`, `CombatWeaponDamageTargetService` | 2, 1, 7 | 3, 2, 8 | take the queued part | u3 |
| `CombatAttackRollService`, `CombatAttackSettlementService` | 9 | 10 | take the queued part (every member they call is on it) | u3 |
| `CombatPairedRangedShotService` | 9 | 10 | takes the queued part for `HasQueuedWeaponAbility` (u3) and `CaptureQueuedWeaponAbilityHit` (u4) | u3, u4 |
| `DeathService` | 10 | 10 | `IEnumerable<IQueuedWeaponAbilityClearing>` | u3 |
| `CombatOffHandCycleService` | 10 | 10 | `IEnumerable<IQueuedWeaponAbilityHitListener>` | u4 |
| `CombatAttackActionService` | 8 | 9 | takes `IAbilityImpactState` | u5 |
| `AIActionService` | 10 | 10 | loses `IWalkmeshService` (D8), takes the use part | u6 |
| `ExtraHotbarsService` | 7 | 8 | takes the use part (`TryUseAbility`, `TryCast`) | u6 |
| `QuickCastService` | 2 | 2 | loses `TryCast` and its seams | u6 |
| `TwinPistolCombatLifecycle` (content) | 8 | 10 | lookups `AbilityImpactState` (u2), `CombatQueuedWeaponAbility` (u3) | u2, u3 |
| `CreatureDeathAnimation` (content) | 2 | 3 | lookup `CombatQueuedWeaponAbility` | u3 |

No `ServicesPerType.txt` or `LargeTypes.txt` line is added. Two holders P5-12 grows later stay inside the limit: `MeleeTechniqueService` 8 -> 10
(P5-12m `TemporaryHitPointEffects`, P5-12o `WeaponDamage`) and `CombatAttackActionService` 9 -> 10 (P5-12o `TwinPistolEquipmentErrors`).

## How a moved body reaches its code

- **Thread and timing.** Every body runs on the engine thread at the same moment as before: the activation still starts in the feat event or the
  caller's call, the completion in the same `DelayCommand`, the queued hit in `item_on_hit` or the caller's call. The listener loops and the two
  registered lists call their one member at the old call site, with the same arguments. The closures that read a static service now capture `this`
  in the closure object they already allocate; the local functions that became methods capture the same values as parameters.
- **Services.** Each part takes its services through its constructor (`DependencyInjection.md`); no moved body uses `GameServices`. The receiver
  of a moved call becomes the injected field named after the property in camel case (`_combatRecorder`, `_impactState`, `_queuedWeaponAbility`,
  `_activationSteps`, ...). The queued local names are read bare in the Abilities parts and the dequeue part through `using static
  SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;` (the P5-16b9 form for constants).
- **Hot paths.** The attack roll parts call the queued part once or twice per swing; a static content call becomes an interface call on a field,
  with no allocation. The store reads stay allocation free (`AbilityFacadeAllocationTests` pins them under their new receivers).
- **Hot reload.** Every part is built by each generation's container and dies with it. The quiesce hook moves (D12); the two lists refill from
  `Rerun` handlers; the `ClearTemporaryQueuedVariables` restore step runs on the queued part for players who stay online. Delayed actions of the
  old build are dropped as today (`HotReload.md`, "What a reload keeps and loses": casts are interrupted at quiescence, queued abilities are
  cleared by the restore step).

## Named rewrites

Every difference the token comparison may report, by PR. Anything else is a defect.

- **Everywhere:** the receiver of a service call (`GameServices.X.` or `X.` under `using static GameServices`) becomes the injected field; a call
  to a member that moved to another part gains that part's field; a call to a member of the same part loses its receiver. `static` is dropped,
  `private` becomes `public` where another part calls the member (the table's interface members). The moved files carry no `using static
  SWLOR.Game.Server.Composition.GameServices;`. Content keeps calling through properties: `UsePerkFeat.<member>` becomes `<Property>.<member>`.
- **u2:** the nine store members move into `AbilityImpactStore` and `IAbilityImpactState` verbatim; `GetActiveAbilityActivators()` is new.
  `QuiesceForReload`'s loop source `_activeAbilityActivations.Keys.ToArray()` becomes `_impactState.GetActiveAbilityActivators()`, and
  `InterruptActivationForReload`'s body `UsePerkFeat.InterruptAbilityActivation(activator)` becomes `InterruptAbilityActivation(activator)`. The
  steps part's `ResumeAttack` is new (`RequireAttackResumeListeners(); foreach (var listener in _attackResumeListeners)
  listener.ResumeAttack(activator, target, clearActions);`), with `RegisterAttackResumeListener` (the `Contains` check of `StealthService`) and
  `RequireAttackResumeListeners` (throws `InvalidOperationException("No attack resume listener is registered with the activation steps.")`);
  the old `ResumeAttack` body moves to `AIAttackResumeService` verbatim. `ICompanionTargetQuery` gains `IsHostileAbilityTargetAuthorized` (D5).
  Callers: `TwinPistolAbilityService`'s two read seams `UsePerkFeat.` -> `_impactState.` and its interrupt seam body becomes `var interrupted =
  false; foreach (var interruption in _activationInterruptions) interrupted |= interruption.InterruptAbilityActivation(actor, activationId, cause);
  return interrupted;`; `CompanionControlService.InterruptAbilityActivation` the same form with `(activator)`; `CombatDamageTakenEffectsService`'s
  `Feature.UsePerkFeat.InterruptActivationOnDamage(defender, attacker);` becomes the loop `foreach (var interruption in _activationInterruptions)
  interruption.InterruptActivationOnDamage(defender, attacker);`; `MeleeTechniqueService` and `CombatAttackAccuracyService` `UsePerkFeat.` ->
  `_impactState.`. Each listener consumer takes `IEnumerable<IAbilityActivationInterruption> activationInterruptions` last in its constructor
  and keeps `_activationInterruptions = activationInterruptions.ToArray();`. Content: the members left in `UsePerkFeat.cs` call
  `AbilityActivationSteps.`, `AbilityInterruption.` and `AbilityImpactState.` (for `AbilityActivationState.`); its `CheckForActivationInterruption`
  calls `AbilityInterruption.InterruptAbilityActivation(activator, activationId, CombatRecordInterruptCause.Moved, OBJECT_INVALID)` until u5;
  `ActivationStatus` resolves to the Combat enum through the file's existing `using SWLOR.Game.Server.Domain.Combat;`; `TwinPistolCombatLifecycle`
  `UsePerkFeat.GetActiveAbilityActivationId(` -> `AbilityImpactState.GetActiveAbilityActivationId(` (3 sites).
- **u3:** the queued members move verbatim; `SuppressQueuedAbilityFeedback`, `RestoreQueuedAbilityFeedback` and
  `RestoreQueuedAbilityFeedbackIfNoQueuedAbility` become public (content's `QueueWeaponAbility` and hit core call them until u4). Callers: the
  attack parts `UsePerkFeat.X(` -> `_queuedWeaponAbility.X(`; `DeathService.ClearQueuedAbility`'s body becomes `foreach (var clearing in
  _queuedAbilityClearings) clearing.ClearQueuedAbility(player);` with `IEnumerable<IQueuedWeaponAbilityClearing>`; `CompanionControlService`'s
  `UsePerkFeat.DequeueWeaponAbility(creature, false)` -> `_weaponAbilityDequeue.DequeueWeaponAbility(creature, false)`; content
  `CreatureDeathAnimation` and `TwinPistolCombatLifecycle` -> `CombatQueuedWeaponAbility.`; `UsePerkFeat.cs` gains `using static
  SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;` so its remaining code reads the constants bare.
- **u4:** **cut Q:** lines 1569-1576 of the hit core's `finally` (the stamina context, the two store removals, `QueuedAttackAnimation.Stop`, the
  three `Delete*` calls and the delayed feedback restore) move unchanged into `CombatQueuedWeaponAbilityService.CompleteQueuedWeaponAbilityHit(uint
  activator, AbilityDetail abilityDetail)`; the `finally` ends with `_queuedWeaponAbility.CompleteQueuedWeaponAbilityHit(activator,
  abilityDetail);` after the abort. `CaptureQueuedWeaponAbilityHit`'s closure line `ResolveQueuedWeaponAbilityHitCore(activator, target, item,
  abilityId, reservation, beforeImpact);` becomes `RequireHitListeners(); foreach (var listener in _hitListeners)
  listener.ResolveQueuedWeaponAbilityHitCore(activator, target, item, abilityId, reservation, beforeImpact);`. The hit core becomes public.
  **Cut U:** lines 415-436 of `TryUseAbility` move unchanged into `AbilityWeaponUseService.QueueReadiedWeaponAbility`, which returns `true` as the
  block did; content's `TryUseAbility` ends the block with `return AbilityWeaponUse.QueueReadiedWeaponAbility(activator, target, feat, targetLocation,
  ability);`. `QueueWeaponAbility`'s `DequeueWeaponAbility(` -> `_weaponAbilityDequeue.DequeueWeaponAbility(`. Callers:
  `CombatOffHandCycleService`'s `UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, pending.Target, glove);` becomes the loop over
  `_queuedHitListeners`; `CombatPairedRangedShotService`'s `UsePerkFeat.CaptureQueuedWeaponAbilityHit(` -> `_queuedWeaponAbility.`.
  `RestoreQueuedAbilityFeedbackIfNoQueuedAbility` leaves the interface (only the queued part calls it now).
- **u5:** `ActivateAbility`'s local functions become methods (section "How `ActivateAbility` splits"): each call gains the captured arguments
  (`CalculateActivationDelay()` -> `CalculateActivationDelay(activator, target, ability)`, `ProcessAnimationAndVisualEffects(activationDelay)` ->
  `_castPresentation.ProcessAnimationAndVisualEffects(activator, target, ability, targetLocation, activationDelay)`,
  `CheckForActivationInterruption(activationId, position)` -> `_interruption.CheckForActivationInterruption(activator, activationId, position)`, the
  recursive call inside it gains `activator`, `CancelActivation(false)` -> `_castImpact.CancelActivation(activator, activationId,
  activationTelegraphIds, resumeAttackTarget, false)`, `CompleteActivation(...)` -> `_castCompletion.CompleteActivation(activator, target, feat,
  ability, targetLocation, weaponTraits, ...)`). **Cut C1** at line 984, **cut C2** at line 874 (above). The `PlayActivationAnimation` doc
  comment inside a method keeps its `///` text. Callers: `CombatAttackActionService`'s `UsePerkFeat.SuppressesAutoAttacks(` -> `_impactState.`;
  content's `TryUseAbility` `ActivateAbility(activator, target, feat, ability, targetLocation);` -> `AbilityCastStart.ActivateAbility(...)`.
- **u6:** `TryUseAbility`, `HoldForHostileAbilityDelay` and `ResolveAbilityTarget` move verbatim. From `QuickCastService`: `TryCast`'s
  `GetSettings(`, `GetOriginalFeat(`, `KnowsFeat(` and `IsEnabled(` -> `_quickCast.`; the seam `UseAbility`'s body `UsePerkFeat.TryUseAbility(player,
  target, feat, GetLocation(target))` -> `TryUseAbility(player, target, feat, GetLocation(target))`; `HasCastingBlockingEffect` and
  `GetQueuedAttackTarget` unchanged. `AIActionService`'s `RandomWalk` case body `AssignCommand(context.Self, () => { ClearAllActions();
  _walkmesh.ActionRandomWalkInBounds(_ai.GetAIFlag(context.Self).HasFlag(AIFlag.ReturnHome)); });` moves into `AIService.RandomWalk(uint creature)`
  with `context.Self` -> `creature` and `_ai.GetAIFlag(` -> `GetAIFlag(`; the case becomes `_ai.RandomWalk(context.Self);`. Callers:
  `AIActionService` and `ExtraHotbarsService` `UsePerkFeat.TryUseAbility(` -> `_abilityUse.TryUseAbility(`, `ExtraHotbarsService`
  `_quickCast.TryCast(` -> `_abilityUse.TryCast(`; content `UseFeat` `QuickCast.TryCast(` -> `AbilityUse.TryCast(` and `TryUseAbility(` ->
  `AbilityUse.TryUseAbility(`; engine tests `UsePerkFeat.TryUseAbility(` -> `AbilityUse.TryUseAbility(` (91 sites, by script).

## Tests

- **Source readers.** 17 test files read `UsePerkFeat.cs` by path ("Callers"), plus `AbilitySource`'s file list (`AbilityActivationStateService.cs`).
  **P5-16u1** adds `UsePerkFeatSource` (Tests/Support, the model is P5-12b's `StaticHelperSource` and P5-16b1's `NativeCombatSource`): a homes
  table with one key per `UsePerkFeat` member, each home `Feature/UsePerkFeat.cs` today; it finds a member in any of its homes (a local function
  of `ActivateAbility` by its name, wherever it is), and drops the receivers the moves change in code only (`UsePerkFeat.`, the new properties'
  names, `GameServices.`, the injected fields of this map). Every needle in the 16 files it edits is rewritten receiver-free and shown to match at the
  base. Later PRs add the part files to the homes of the members they move and edit no needle. `PistolAnimationRemapTests.cs` is the one
  exception: while P5-2o runs it is that item's file, so u1 leaves it and u5 repoints its one `UsePerkFeat.cs` read. Before it starts, u1 checks
  P5-2o's open diff; if P5-2o edits another of the 16 files (`AbilityImpactAnimationAuditTests.cs` and `ReworkedAbilityAnimationTests.cs` hold
  `PistolAnimationRemap` needles), u1 leaves that file as well and u5 repoints it.
- **Unit tests that call moved members** follow the receivers in the PR that moves the member, with fixture properties of the same name read from
  the container (P5-12 D5, owner decision 9): `AbilityActivationPathTests`, `AbilityActivationStateTests` (its store tests go to the store, its hook
  test to the interruption part), `AbilityDamageQueueTests`, `AbilityFacadeAllocationTests` (the pins keep their zero under `AbilityImpactState.`
  and `CombatQueuedWeaponAbility.`), `CombatDamageTests`, `GeneratedWeaponPerkBehaviorTests`, `ForceConversionStanceTests` (its harness declares
  the queued part's name), `TelegraphTests`, `AIModelTests`, `WeaponDeflectionTests`, `DestroyedOwnerCleanupTests`. The doubles that answer the
  seams of `TwinPistolAbilityService`, `CompanionControlService`, `DeathService` and `QuickCastService` keep their seam signatures; the
  `QuickCastService` double's three seams move to the use part's double. `AbilityBench` builds the real store and parts.
- **New tests.** u2: the store's three reads and `GetActiveAbilityActivators` (u5 adds `SuppressesAutoAttacks`); the steps part's resume list (one listener called once with the same
  arguments, an empty list throws); the interruption part's hook; the listener consumers call their one implementer once. u3: the queued part's
  handlers and the `IQueuedWeaponAbilityClearing` consumer. u4: the hit list (an empty list throws), cut Q's order, the cut U block returns `true`.
  u5: each cast method's order of calls against the base (a call-order transcript of the cast through the engine fake, recorded at the base). u6:
  `AIService.RandomWalk`, `TryCast` on the use part. `ConvertedServiceContainerTests` lists each new part with its `GameServices` property (its
  `Combat_lists_its_sixty_six_parts...` count becomes sixty-eight in u3; `Ability` and `AI` have no count test).
- **Coverage** (D14): `check_coverage.py` per PR; `Domain/Abilities` 95, `Domain/Combat` 96, `Domain/Creatures` 93, `Feature` 67 unchanged.

**Per PR** (build once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test <project> --no-build --filter`):

- **Unit filters** (`FullyQualifiedName~`), always: `UsePerkFeatSource`, `AbilitySource`, `ConvertedService`, `LazyDependencyCycle`,
  `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerSessionClassification`, `HandlerRename`, `ReloadHooks`, `ReloadStateCarrier`,
  `ReloadAdoption`, `ReloadDigest`, `ClockSeamSourceGuard`, `PlayerMessageAudit`, `GameServicesAllocation`, `AbilityFacadeAllocation`;
  `SWLOR.Architecture.Tests` with the baselines regenerated (`SWLOR_UPDATE_SNAPSHOTS=1`, every changed line explained);
  `SWLOR.Game.Server.CharacterizationTests` with no expectation changed. Per PR as well: u1 every reader file above; u2 `AbilityActivation`,
  `AbilityAttackResume`, `AbilityLineOfSight`, `ActiveAttackTargetAbility`, `TwinPistolAbility`, `CompanionControl`, `CombatDamageTaken`,
  `MeleeTechnique`, `CombatAttack`, `Telegraph`, `PlayerFacingNameBroadcast`; u3 `AbilityActivation`, `AbilityDamageQueue`, `CombatAttack`,
  `CombatDamage`, `ForceConversionStance`, `WeaponDeflection`, `GeneratedWeaponPerkBehavior`, `CrossSkillPerkInteractionSafety`, `Death`,
  `CompanionControl`, `DestroyedOwnerCleanup`, `CombatPairedRanged`; u4 `AbilityActivation`, `AbilityDamageQueue`, `CombatOffHandCycle`,
  `CombatPairedRanged`, `TwinPistol`, `PowerGlove`, `DestroyedOwnerCleanup`; u5 `AbilityActivation`, `AbilityImpactAnimationAudit`,
  `ReworkedAbilityAnimation`, `EquipmentAnimationPlayback`, `AuthoredCombatAnimation`, `PistolAnimationRemap`, `Telegraph`, `AbilityLineOfSight`,
  `ForceSensitiveEspionage`, `CombatAttack`; u6 `AbilityActivation`, `QuickCast`, `ExtraHotbars`, `AIModel`, `AIAction`, `AIService`,
  `HostileAbilityDelay`, `BeastmasterCombatUpgrade`. A filter that matches no test is reported in the PR, not dropped.
- **Roslyn token comparison** of every moved member, old against new, with modifiers, receivers and the namespace ignored (the P5-7 and P5-16b
  form); every difference is a row of "Named rewrites".
- **CombatSim** on u2 to u6: `team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire` and `solo-boss` (seed 1, 50 runs, Markdown and JSON) and
  the ability table (`abilities`), built at the base and at the head: all nine files byte-identical. u1 changes no production code and skips it.
- **Engine tests, base against head** (both entries, `-Entry host` and `-Entry native`; the same module and haks; per-test outcomes identical),
  by category. Ability activation: `Ability`, `AbilityBehavior`, `TelegraphedAbility`, `ForceLeap`, `Slam`, `HostileAbilityDelay`. Queued weapon
  abilities: `WeaponAbilityDamageType`, `WeaponCrossSkill`, `TwinPistol`, `TwinPistolCompanionArrival`, `DualWield`, `DoubleWeapon`,
  `PowerGlovePair`, `MeleeTechnique`. Interruption: `TwinPistolCancellation`, `TwinPistolFocusedBurst`, `Revive`, `AbilityAttackResume`. Quick
  cast: `QuickCast`, `MimicryLoadouts`. Characterization: every `Characterization` scenario (the ability tables run the real pipeline), none
  changed.

| PR | Engine categories |
|---|---|
| u2 | interruption, ability activation, `MeleeTechnique`, `DroidCombat` (companion control), characterization |
| u3 | queued weapon abilities, `Death`, `DroidCombat`, `Ability`, `AbilityBehavior`, characterization |
| u4 | queued weapon abilities, `AbilityBehavior`, characterization |
| u5 | ability activation, interruption, `MeleeTechnique`, `StatusEffect`, characterization |
| u6 | ability activation, quick cast, `TwinPistolHostileDelay`, `TankEnmity`, `DroidCombat`, characterization |

- **Hot reload check** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`) on u2 (the quiesce hook
  moves, the three dictionaries change class, the resume registration), u3 (the restore step and four handlers move) and u4 (the `item_on_hit`
  handler and the hit registration). u1, u5 and u6 move no handler or reload state and skip it with that reason.
- **Client evidence**, one NWN client at the base and at the head, same module, haks, character and steps, no waivers (the owner rule); a second
  client where a scene needs an observer. Message kinds and counts match; random numbers are compared by range. u1 has no in-game surface and
  says so in the handoff.

| PR | Client scene |
|---|---|
| u2 | An interruption by damage: Resuscitation I cast on a downed player (a second client, or a headless player as the P5-2h driver built one) and broken by an NPC hit ("...'s ability has been interrupted.", the timing bar stops, the caster is free). An interruption by movement: Force Lightning I started, then a step (the same message). Interrupting Sweep I landing on a casting NPC ("Interrupted!" floats). The attack resuming after a cast mid-fight, for the player and for a companion; a companion's cast stopped by an explicit order. Focused Burst cancelled by moving. A dev-stack reload during a cast (the caster is free afterwards, and the next cast resumes its attack). |
| u3 | Rending Strike I queued ("... queues Rending Strike I for the next attack.") and landing on the next hit, with the attack log's critical and defense lines; a second queue left to expire after 30 seconds ("... no longer has weapon ability Rending Strike I readied."); a queued ability cleared by an equipment change, by resting, by death and by a relog; a companion's queued ability dequeued when its abilities are disabled ("Abilities disabled; basic attacks only."); a twin pistol weapon ability reserved on the right roll. |
| u4 | Queued weapon abilities landing: melee (Rending Strike I), ranged through the ammunition's on-hit, the twin pistol companion shot on arrival, a Power Glove pair's off-hand roll; a weapon ability whose activation action refuses it (bonuses cleared, nothing queued). |
| u5 | A cast with its delay bar: Force Lightning I (timing bar, target telegraph, cast animation, sound, impact). A concentration ability: Shield Wall I (the channel's effects at once, released when the channel ends, ended early when the channel is interrupted). A delayed impact: Force Leap landing on a target that moves away mid-leap. A stance toggled off (the activation ends at once: no timing bar, the attack resumes). A cast refused at completion because a requirement failed during the cast (the denial, nothing spent). |
| u6 | A feat used from the hotbar (Force Lightning I on a target). Quick cast: Provoke I through its automatic-targeting alias against the current enemy, and without one ("Attack a living enemy first to use current-enemy targeting."). The refusal messages: an unknown alias ("You do not know this ability."), a recast or resource denial, the hostile ability delay holding a second press until 0.5 seconds pass. An NPC using an ability in combat; an NPC's random walk; an ability used from an extra hotbar. |

## Order

One pull request per row; one Sonnet agent builds and proves each (the P5-16b PRs are the yardstick: 95 to 800 moved lines). Lines are member lines
moved.

| PR | Contents | Lines | Other files touched | Waits for |
|---|---|---:|---|---|
| P5-16u0 | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - |
| P5-16u1 | Test groundwork: `UsePerkFeatSource`, 16 of the 17 readers repointed receiver-free (not `PistolAnimationRemapTests.cs`). No production code | 0 | tests only | u0 |
| P5-16u2 | The store fold (D2) and three of the four store reads (`SuppressesAutoAttacks` moves in u5 with its caller); `ActivationStatus`; the two type moves; the steps part; the attack resume part with its registration; the interruption part with the hook; `IAbilityActivationInterruption`, `IAbilityAttackResumeListener`, `ICompanionTargetQuery`'s member | 500 | `AbilityImpactStore.cs`, `IAbilityImpactState.cs`, `ICompanionTargetQuery.cs`, `ICompanionTargetAuthorityService.cs`, `TwinPistolAbilityService.cs`, `CompanionControlService.cs`, `CombatDamageTakenEffectsService.cs`, `MeleeTechniqueService.cs`, `CombatAttackAccuracyService.cs`, `Feature/TwinPistolCombatLifecycle.cs`; deletes `AbilityActivationStateService.cs`, `IAbilityActivationStateService.cs` | u1 |
| P5-16u3 | The queued weapon ability part (state, queries, reservation, clearing, feedback, four handlers), the dequeue part, `IQueuedWeaponAbilityClearing` | 270 | the seven attack parts (critical, defense, feedback, roll, settlement, force conversion, damage target), `CombatPairedRangedShotService.cs`, `DeathService.cs`, `CompanionControlService.cs`, `Feature/CreatureDeathAnimation.cs`, `Feature/TwinPistolCombatLifecycle.cs` | u2 |
| P5-16u4 | The queued hit part with its registration; capture and cut Q on the queued part; the weapon queue part; the weapon use step (cut U); `IQueuedWeaponAbilityHitListener` | 190 | `CombatOffHandCycleService.cs`, `CombatPairedRangedShotService.cs` | u3 |
| P5-16u5 | The cast: impact run, presentation, start, commit, completion and impact parts; `CheckForActivationInterruption` to the interruption part; `SuppressesAutoAttacks` to the store | 525 | `AbilityInterruptionService.cs`, `AbilityImpactStore.cs`, `IAbilityImpactState.cs`, `CombatAttackActionService.cs`, `PistolAnimationRemapTests.cs` | u2; P5-2o |
| P5-16u6 | The use part (`TryUseAbility`, the hostile delay hold, `TryCast` from quick cast); the random walk into `AIService`; close-out (this guide's Progress, the README line, stale comments in this map's files) | 180 | `QuickCastService.cs`, `IQuickCastService.cs`, `AIActionService.cs`, `AIService.cs`, `IAIService.cs`, `ExtraHotbarsService.cs`, 50 engine test files (by script) | u4, u5 |

Every PR edits `Feature/UsePerkFeat.cs` (it deletes what it moves), `ServiceRegistrations.cs`, `GameServices.<Domain>.cs`, `ConvertedServices.json`,
`RemovedFacades.json`, the `UsePerkFeatSource` homes table and the baselines; u2 to u4 also `ScriptHandlerOrder.txt`, `HandlerRenames.txt` and the
classification snapshots; u2, u3, u4 and u6 `PlayerMessageAudit.json` rows; engine and unit test files follow the members each moves.

**Parallel lanes** (at most three agents; two never on the same files; every PR rebases and regenerates the baselines; the shared registration files
`ServiceRegistrations.cs`, `GameServices.*.cs`, `ConvertedServices.json`, `RemovedFacades.json`, `HandlerRenames.txt`, `ScriptHandlerOrder.txt`,
the homes table and the test container setup take appends only; `UsePerkFeat.cs` is edited in disjoint member ranges, the form P5-7 used for its
four scripted edits of this file):

- **Now:** u1, beside P5-2o and P5-12f3 (no shared file; the reader files P5-2o may touch are left to u5, "Tests").
- **Then:** u2 alone (it creates the store fold and the steps part every later PR uses).
- **After u2:** u3, and u5 once P5-2o has merged; they share no code file but `UsePerkFeat.cs` (u3 the queued members, u5 `ActivateAbility`,
  `ExecuteAbilityImpact`, `PlayAbilitySound` and `SuppressesAutoAttacks`). P5-12h may run beside them: after u2 its one `UsePerkFeat` call is in
  the steps part, which no later PR of this map edits.
- **After u3:** u4 (it may overlap u5: u4 edits `TryUseAbility` lines 415-436, u5 line 462).
- **Last:** u6 after u4 and u5.

With three agents: u1; u2; u3 and u5 (and P5-12h); u4; u6. **Unblocks:** P5-12h after u2 (it edits `AbilityActivationStepsService.cs` in place of
`UsePerkFeat.cs`); P5-12e after u3 (`DeathService`'s seam is the listener loop); P5-12o after u3 and u5 (its `WeaponDamage` conversion edits the queued
part and its `PistolAnimationRemap` fold the presentation part, in place of `UsePerkFeat.cs`) and after P5-16's other lines ("Conflicts").

### Baseline lines each PR changes

- **`LogicToContent.txt`** (20 lines, none added): u2 `AbilityActivationStateService.cs` (the file goes), `TwinPistolAbilityService.cs`,
  `CombatDamageTakenEffectsService.cs` (its `UsePerkFeat` line; its `StatusEffectDefinition` line is P5-2's), `MeleeTechniqueService.cs`,
  `CombatAttackAccuracyService.cs`; u3 `CombatAttackCriticalService.cs`, `CombatAttackDefenseService.cs`, `CombatAttackFeedbackService.cs`,
  `CombatAttackRollService.cs`, `CombatAttackSettlementService.cs`, `CombatForceConversionStanceService.cs`, `CombatWeaponDamageTargetService.cs`,
  `DeathService.cs`, `CompanionControlService.cs`; u4 `CombatPairedRangedShotService.cs`, `CombatOffHandCycleService.cs`; u5
  `CombatAttackActionService.cs` (its `TwinPistolEquipmentValidation` line is P5-2o's); u6 `QuickCastService.cs`, `AIActionService.cs`,
  `ExtraHotbarsService.cs`.
- **`StaticLookups.txt`:** `Feature/UsePerkFeat.cs` 174 is expected to shrink in every PR (the calls between members that stay and members that
  moved become property calls, but the moved members take more lookups with them), to 6 after u6; each PR states its count. Lines grow where content
  and engine tests switch from a static content call to a property: `TwinPistolCombatLifecycle.cs` +3 (u2) and +1 (u3); `CreatureDeathAnimation.cs`
  +1 (u3); the engine test files by their sites (u2 `InterruptAbilityActivation` 12 and `GetActiveAbilityActivationId` 13 and
  `GetQueuedWeaponTraitAccuracy` 2; u3 `HasQueuedWeaponAbility` 25, `ClearQueuedAbility` 12, `IsWeaponAbilityQueued` 7,
  `TryGetQueuedWeaponAbility` 3, `BeginWeaponAttackRoll` 1; u4 `ResolveQueuedWeaponAbilityHit` 1; u6 `TryUseAbility` 91), each file listed in its
  PR. Unit tests gain none (fixture properties). No `Domain/` line appears.
- **`LargeTypes.txt`:** `Feature.UsePerkFeat` 1689 shrinks in u2 and goes in whichever of u3 and u5 lands first (the file falls under 1,000
  lines); the other does not touch it. No line added (`AbilityImpactStore` about 245, the largest part about 400).
- **`LongMethods.txt`:** u5 removes `Feature.UsePerkFeat.ActivateAbility | 432`. No line added.
- **`ServicesPerType.txt`:** `Feature.UsePerkFeat` 35 does not grow (u2 drops `CompanionControl` and `CombatActivity` and adds the steps and
  interruption parts: 35; about 34 after u3, 30 after u4, 12 after u3 to u5) and goes in u6 (4); each PR states its count. No line added: no part
  over 10, and every caller at or under 10 ("Limits").
- **`UpwardEdges.txt`, `DomainCycles.txt`, `StaticState.txt`, `DeferredResolution.txt`:** no change expected; each PR regenerates and states it.
- **`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`:** the `Domain/Abilities`, `Domain/Combat`, `Domain/Creatures` and `Domain/Social ->
  Feature.UsePerkFeat` edges go with their last caller (u6, u5, u6, u6); the `Feature.UsePerkFeat ->` lines lose members; new edges into the parts
  appear only where a domain did not reach the other before. Regenerate, keep only real edge changes, put back count-only changes, and explain each
  line (the P5-16b14 practice).
- **Snapshots and lists:** `ScriptHandlerOrder.txt` (u2 one new line after `AbilityCatalogService.CacheData`; u3 five lines renamed in place:
  `item_eqp_bef`, `item_uneqp_bef`, `mod_enter`, `object_destroyed`, `rest_started`; u4 `item_on_hit` renamed in place and one new line after the
  u2 line); `HandlerRenames.txt` (u2 and u4 extend the `Service.Ability.CacheData` line; u3 four lines, u4 one); `BootHandlerClassification.txt` (u2
  and u4, one `Rerun` line each); `PlayerSessionClassification.txt` (u3, the restore line changes class); `ReloadAdoption.txt` and
  `ReloadCarryHistory.txt` unchanged; `PlayerMessageAudit.json` (u2 the interrupt row to `AbilityInterruptionService.cs`; u3 the two dequeue rows to
  `CombatWeaponAbilityDequeueService.cs`; u4 the queue message row to `AbilityWeaponUseService.cs`; u6 the two "readies" rows to
  `AbilityUseService.cs`; each row's `Call` text names the injected fields; the `UseFeat` row stays); `CoverageFloors.json` unchanged;
  `DomainOrderTypeMoves.json` (u2, two entries); `DebtReport.md` regenerated with each.

## Conflicts

**With in-flight and queued items.**

- **P5-2o (in flight).** It owns `CombatAttackActionService.cs`, `NamedAnimationService.cs`, `AbilityActivationService.cs`, `AbilityService.cs` and
  the move of `PistolAnimationRemap` into `Domain.Combat`. u5 waits for it: it edits `CombatAttackActionService.cs`, and moving
  `ProcessAnimationAndVisualEffects` into `Domain/Abilities` before the move would add a `Domain/Abilities -> Feature.PistolAnimationRemap` line. No
  other PR of this map edits a P5-2o file. P5-2o's type move does not edit `UsePerkFeat.cs` (it imports `Domain.Combat` already).
- **P5-12f3 (in flight).** No shared file.
- **P5-12e** (`DeathService`). It waited for this split because it rewrites the file whose `ClearQueuedAbility` seam u3 changes; it runs after u3,
  and its own `IPlayerDeathListener` is a second listener list beside `_queuedAbilityClearings`. `DeathService` stays at 10 under e's plan
  (`DeathDyingService` takes `ICombatDamageTakenService`; `PlayerTemporaryEffectsService` joins).
- **P5-12h** (requirement checkers). Its one `UsePerkFeat.cs` call (`req.AfterActivationAction`, today line 521) is in
  `AbilityActivationStepsService.ApplyRequirementEffects` after u2; h edits that file instead, and the steps part goes from 9 to 10 services. No
  later PR of this map edits the steps part, so h may run beside u3 to u6.
- **P5-12o.** Its "`UsePerkFeat.cs` +1 lookup line" becomes constructor parameters: the queued part takes `IWeaponDamageService`
  (`ReserveQueuedWeaponAbilityAttack`'s two `WeaponDamage` calls; 8 -> 9) and the cast presentation part `IPistolAnimationService` (the fold; 4 ->
  5). o also waits for P5-16's `AbilityImpactLifecycleService` line (11 services), which is not part of this split (the P5-16 lines this split does
  not own: `AbilityDamageInputService` 13, `AbilityDamageStageService` 11, `AbilityImpactLifecycleService` 11,
  `HeavyVibrobladeActiveAbilityDefinitionBase` 12). Finding for P5-12o: its `CombatShotProfileService` goes to `TwinPistolAbilityService`, which sits
  at 10 before and after this split, so o needs an overflow step there that its limits table does not list.
- **P5-12m, P5-12n** (`CombatDamageTakenEffectsService`). u2 adds the interruption listener list to that file; m and n come after this split and cut
  their parts from the other members. The listener list stays in the stay-part.
- **P5-14.** The two members left in `UsePerkFeat.cs` keep their lookups for the content waves; the content and engine-test lookups this map adds
  (D13) are converted with their waves (C8 for the ability definitions, C9 for engine tests). `WeaponAbilityHitRiders` keeps its static
  `UsePerkFeat.InterruptAbilityActivationFromHit` call (the weapon ability map's question 3 gives it to that part's later conversion).
- **P5-15.** No `Lazy<>` is added or removed. The two registrations are rule 3 notices made at boot (its guard checks that); the listener form is
  constructor injection.
- **P5-16 (other lines).** The remaining P5-16 work (`WeaponAbilityProfile`, the static content state, the Ability part lines above,
  `ShipManagementViewModel` after the space revamp) touches none of this map's files except through scripted receivers; the P5-16 row records them.
- **Within P5-16u.** "Order" serializes the shared code files (`CompanionControlService.cs`: u2, u3; `CombatPairedRangedShotService.cs`: u3, u4;
  `AbilityInterruptionService.cs`: u2, u5; the store: u2, u5; `TwinPistolCombatLifecycle.cs`: u2, u3).

**With master.** Master holds `Feature/UsePerkFeat.cs` (1,706 lines, the same members with master's call text) and the activation state inside
`Service/Ability.cs`. Commits since 2026-10-01 to `UsePerkFeat.cs`: 41; since 2026-11-01: 3 (#2873, #3249, #3599), all synced (the last sync,
`e56baac1cc`, contains #3599). No master freeze is needed; every edit is ported by the table below.

## Master porting

From the PR that moves a member, the daily sync ports master's edits to it by hand into the file this table names, with a Port log row in the
status file's form: `| <master sha> (#<PR>) | Feature/UsePerkFeat.cs (<member or region>) | Domain/<Domain>/<Part>.cs (<member>) | #<sync PR> |`.
Master's callers of a moved public member are rewritten by `Apply-FacadeRemoval.ps1` from the `UsePerkFeat` entry of `RemovedFacades.json` (D13);
a master logic file that calls one is ported by hand as for every converted service.

| Master member or region (`Feature/UsePerkFeat.cs`) | Branch file after P5-16u |
|---|---|
| `ActivationStatus` | `Domain/Combat/ActivationStatus.cs` |
| the five queued local names; `HeldHostileAbilityPressName` | `CombatQueuedWeaponAbilityService`; `AbilityUseService` |
| `GetActiveWeaponTraits`, `GetQueuedWeaponTraitAccuracy`, `GetActiveAbilityActivationId`, `SuppressesAutoAttacks` | `AbilityImpactStore` |
| `GetResumeAttackTarget`, `ResumeAttackAfterDelay`, `ClearAbilityActivationIdleSnapshots`, `ClearActiveAbilityActivation`, `IsDelayedImpactTargetValid`, `HandleStealthBreaking`, `ApplyRequirementEffects`, the telegraph members | `AbilityActivationStepsService` |
| `ResumeAttack` | `Domain/Creatures/AIAttackResumeService.cs` |
| `InterruptActivationOnDamage`, the four `InterruptAbilityActivation` | `AbilityInterruptionService` |
| `UseFeat`, `InterruptAbilityActivationFromHit` | `Feature/UsePerkFeat.cs` (unchanged; merges as today) |
| `TryUseAbility` (all but the weapon block), `HoldForHostileAbilityDelay`, `ResolveAbilityTarget` | `AbilityUseService` |
| `TryUseAbility`: the weapon block after the hostile delay hold | `AbilityWeaponUseService.QueueReadiedWeaponAbility` |
| `QueueWeaponAbility` | `AbilityWeaponQueueService` |
| `DequeueWeaponAbility` | `CombatWeaponAbilityDequeueService` |
| `PlayAbilitySound`, `ExecuteAbilityImpact` | `AbilityImpactRunService` |
| `ActivateAbility`: `CalculateActivationDelay`; the main body to the movement check | `AbilityCastStartService` |
| `ActivateAbility`: `ProcessAnimationAndVisualEffects`, `PlayActivationAnimation` | `AbilityCastPresentationService` |
| `ActivateAbility`: `CheckForActivationInterruption` | `AbilityInterruptionService` |
| `ActivateAbility`: the main body from the activation action to the completion schedule | `AbilityCastCommitService.CommitActivation` |
| `ActivateAbility`: `CompleteActivation` to the stealth break | `AbilityCastCompletionService.CompleteActivation` |
| `ActivateAbility`: `CancelActivation`; `ResolveImpact` and the impact-delay branch | `AbilityCastImpactService` (`CancelActivation`, `ResolveActivationImpact`) |
| `IsWeaponAbilityQueued`, both `HasQueuedWeaponAbility`, both `TryGetQueuedWeaponAbility`, `IsQueuedWeaponAbilityStillAvailable`, `ReserveQueuedWeaponAbilityAttack`, `GetAttackProjectile`, `BeginWeaponAttackRoll`, `CaptureQueuedWeaponAbilityHit`, `ClearQueuedAbility`, the three feedback members, `ForgetDestroyedQueuedWeaponAbility`, the three `ClearTemporaryQueuedVariables*` handlers and `ClearTemporaryQueuedVariablesFor` | `CombatQueuedWeaponAbilityService` |
| `ResolveQueuedWeaponAbilityHitCore`: the `finally` block's state teardown; the rest | `CombatQueuedWeaponAbilityService.CompleteQueuedWeaponAbilityHit`; `AbilityQueuedWeaponHitService` |
| `ProcessQueuedWeaponAbility`, `ResolveQueuedWeaponAbilityHit` | `AbilityQueuedWeaponHitService` |
| (`Service/Ability.cs`) the activation and queued-attack dictionaries and their nine members | `AbilityImpactStore` |
| (`Service/QuickCast.cs`) `TryCast` and its three seams | `AbilityUseService` |
| (`Service/AIService/NPCAI.cs`) `ExecuteAction`'s random walk case | `AIService.RandomWalk` (the branch's case already passes the return-home flag) |

A master edit inside `ActivateAbility` maps by the piece it touches (the table of "How `ActivateAbility` splits"); one that crosses a cut is ported
to both sides at the same statements, and the next PR's token comparison shows the ported lines.

## Settled questions

1. **Where the activation state goes:** into the Combat ability state store (D2), not a second Combat service, because `TwinPistolAbilityService`
   reads it at 10 services through the store it holds.
2. **Interruption in Abilities, reached by Combat through a port** (D5): it uses `AbilityAnimationBinding` and the attack resume, and its one Combat
   caller discards its result.
3. **The attack resume in Creatures behind a boot registration** (D4): the only notice in the companion control loop.
4. **The queued weapon ability in Combat, its impact in Abilities** (D1, "Cycles"): the attack parts read the queue per swing; the impact needs the
   lifecycle and Mimicry.
5. **Callers at 10:** the listener form for the five notices (D6), one overflow cut for the one query (D8).
6. **Quick cast:** `TryCast` moves to the use part (D8), not a registration.
7. **What content keeps:** `UseFeat` and `InterruptAbilityActivationFromHit` (D9).
8. **`ActivateAbility`:** split at its local functions and two cuts, with plain parameters (D10).
9. **Handlers and the hook:** moved onto their parts, positions kept, the hook still first (D11, D12).

## Open questions for the owner

None. No decision here changes player-visible behaviour or stored data: every moved body is token-identical apart from the named rewrites, the
cuts keep every call and draw in order, the listener loops and the registered lists call their one implementer at the old call site, the creature
local names do not change, handlers keep their events and positions, and the characterization label stays.

## Risks

- **Parts at 10 services.** The cast start, the queued hit part, the weapon queue and the use part. Fallbacks, each a contiguous move: the cast
  start hands `CalculateActivationDelay` (CombatAttackTiming, Stat) to the presentation part and calls it there for the delay (cast start 8,
  presentation 6); the queued hit core's checks before `beforeImpact` (the reservation match, the armor check and `CanItemTriggerWeaponAbility`)
  move to the queued part as one member (queued part 9 with CombatQueries, queued hit part 8); the weapon queue's expiry timer reaches the dequeue
  through `IEnumerable` of a Combat dequeue port (the D6 form; weapon queue 9); the use part's `TryCast` and its seams go to a quick cast part of
  their own (`QuickCastCastService`: QuickCast, AbilityCatalog, AbilityUse; the use part 9). Callers at
  10 after this map (`CombatAttackRollService`, `CombatAttackSettlementService`, `CombatPairedRangedShotService`, `CompanionControlService`,
  `AIActionService`, `TwinPistolCombatLifecycle`): a reviewer regenerates `ServicesPerType.txt` in u2 to u6 to confirm none appears.
- **The listener form.** Five callers use `IEnumerable<T>` to call one implementer (D6). It is the accepted form today; if P5-15's final guards
  count it, those callers need the overflow cuts P5-12 plans for three of them (m, n, e, o) and two of their own.
- **Order of effects in the cuts and the loops.** Cut C1, C2, Q and U are contiguous runs moved whole; the loops call one implementer. The
  call-order transcript of u5 and the engine characterization show the outcomes unchanged; an empty registered list throws instead of skipping.
- **Closures.** Local functions that became methods can change how many closure objects a cast allocates (no allocation pin covers the cast
  path). u5 reports the allocations of one cast at the base and the head with the allocation helper of `GameServicesAllocationTests`; an increase
  is a finding to fix, not to accept.
- **Engine test churn.** 167 call sites in 50 engine test files change receiver, 91 of them in u6; the rewrite is scripted and the engine runs on
  both entries prove it. The characterization label must not change (D13).
- **Coverage.** `Domain/Combat` (96) and `Domain/Abilities` (95) floors are high; each PR measures before it opens (D14).
- **Master edits during the chain.** `ActivateAbility` maps to five parts; a sync between u2 and u6 ports by piece, and the master table is the map.

## Progress

P5-16u0: this guide (2026-12-03). P5-16u1: the test groundwork, `UsePerkFeatSource` and 16 of the 17 readers repointed receiver-free (2026-12-03, "P5-16u1 as built" below; merged as #3672). P5-16u2: the store fold, the shared steps, the attack resume and the interruption (2026-12-04, "P5-16u2 as built" below; the hot reload check and the client evidence are recorded there). P5-16u5: the cast, its impact run and the two members the map gives it (2026-12-04, "P5-16u5 as built" below; the client evidence is left to the evidence agent).

### P5-16u1 as built (2026-12-03)

Tests only; no production file changed. Every later P5-16u PR runs the reader files below unchanged: none edits a needle or a reader test. What a PR may still touch is `UsePerkFeatSource.Homes`
(it adds the part files a move creates to the end of the lists of the members that move, and `path#Name` entries for a cut that becomes a method of its own) and `UsePerkFeatSource.SplitReceivers`
(only if a part is named differently from the map). **No in-game surface:** the PR changes no production code, so no CombatSim run, engine test, hot reload check or client run applies (this guide's
"Tests" section skips them for u1); the handoff says so.

- **Reader** (`Tests/Support/UsePerkFeatReader.cs`, instance, given a repository folder, a table of homes and the receiver names, so its tests run on a small folder; `Tests/Support/UsePerkFeatSource.cs`,
  the static entry with the real table `Homes`, 64 keys: the 57 member names of the class (the enum and the six constants included; overloads are one key) and the seven local functions of
  `ActivateAbility`). A home is a file that holds the code of a member: `Feature/UsePerkFeat.cs` for every key today, later the parts of "Homes"; a home that does not exist is skipped. `Read()` (every
  home, in table order), `Member(name)`, `Members(names)`, `Overload(name, declaration)` (one overload of a name, by the start of its declaration without modifiers), `DeclarationsOf(name)` (the syntax
  nodes, for a test that looks at the calls inside), `HomeOf(name)`, `Require(needles)`, `NodesOf<T>()`, `Paths()`, `Keys()`, `HomesOf(name)`, `Normalise`, `Flatten` and `WithoutModifiers`. `Member`
  finds a method, a local function of the cast (by its name, wherever it is), a constructor, property, field or enum in the homes of its key; overloads read together; a member the split cuts across
  two parts reads as its pieces in the order of the homes (the table lists both files under the one key; a part that holds a cut under another name is listed as `path#Name`). `Normalise` drops the
  receivers the moves change from the code (never from a string, a character or a comment): `UsePerkFeat.`, a `GameServices` property (`GameServices.X.`, or `X.` under `using static`; the names come
  from the type by reflection and `SplitReceivers` adds the 15 parts' properties, `AbilityImpactState` and the removed `AbilityActivationState`), the same with a `Service` suffix, and the injected
  field of a part (`_x.`, in camel case, with and without the domain word the part leaves out: `AbilityImpactState` is held as `_impactState`, `CombatQueuedWeaponAbility` as `_queuedWeaponAbility`,
  `AIAttackResume` as `_aiAttackResume` or `_attackResume`). Nothing else is rewritten. `Flatten` reads every run of whitespace as one space for a needle that spans lines, and `WithoutModifiers`
  leaves out `public`, `private`, `static` and the like from a declaration needle: a move drops `static` and raises `private`, and a move changes the indentation.
- **Needles** (the old test names and the meaning of every assertion are kept; a needle lost a receiver, never a member name or the code it checks): 49 receiver-free needles and 7 declaration needles
  without modifiers, and each shown to match at the base because the test reads the receiver-free text and passes. `AIModelTests` 5, `AbilityDamageQueueTests` 10 and 2 declarations (one needle that
  spans lines is flattened), `AbilityLineOfSightTests` 2, `ActiveAttackTargetAbilityTests` 1, `DestroyedOwnerCleanupTests` 2 (the ability handler is read by `Member`, the other two files as before),
  `PlayerFacingNameBroadcastTests` 1 (the ability code is searched for `SendMessageNearbyToPlayers`; the other files keep their two receivers), `CrossSkillPerkInteractionSafetyTests` 2,
  `ForceSensitiveEspionageTests` 2 (one flattened), `GeneratedWeaponPerkBehaviorTests` 9 and 1 declaration, `CombatDamageTests` 10 and 4, `EquipmentAnimationPlaybackTests` 2 (`"Play"` and `"Queue"` in
  place of `"NamedAnimation.Play"` and `"NamedAnimation.Queue"` on the invocation), `PlayerMessageAuditTests` 1, `ReworkedAbilityAnimationTests` 1 (a pattern), `TelegraphTests` 1;
  `AbilityImpactAnimationAuditTests` and `AbilityAttackResumeTests` had none to change (the first keeps its `AbilityAnimationBinding` pattern, a static class that stays). Every read of
  `Feature/UsePerkFeat.cs` by path in these 16 files (25 sites) goes through the reader, and a text that is not the ability file but names an ability receiver is read through
  `UsePerkFeatSource.Normalise` (the attack roll and damage roll texts of `CombatDamageTests` and `GeneratedWeaponPerkBehaviorTests`, whose `UsePerkFeat.HasQueuedWeaponAbility(`,
  `UsePerkFeat.TryGetQueuedWeaponAbility(` and `UsePerkFeat.ReserveQueuedWeaponAbilityAttack(` needles u3 changes to `_queuedWeaponAbility.`). The text between two member declarations that
  tests cut with `IndexOf` of a modifier, a doc comment or a comment (`// Begin the main process`, `/// Handles casting abilities.`) is now the member itself, so a move of a neighbour does not move the
  slice: `Member("CompleteActivation")`, `Member("ResolveImpact")`, `Member("ProcessAnimationAndVisualEffects")`, `Member("ExecuteAbilityImpact")`, `Member("ResumeAttack")`,
  `Member("ResumeAttackAfterDelay")`, `Member("IsDelayedImpactTargetValid")`, `Members("TryUseAbility", "HoldForHostileAbilityDelay")`, `Overload("TryGetQueuedWeaponAbility", ...)` and the queued hit
  members. The block after `if (!executeQueue)` ends at its `return true;` in place of a fixed 400 characters, and the else of the delayed impact branch is found by its shape, so neither depends on
  indentation or receiver length. `AbilityAttackResumeTests` compiles the text of `GetResumeAttackTarget` into a harness: it reads it receiver-free through `Member`, declares it `static`, and the
  harness supplies `IsRegisteredCompanion`, `PeekAuthorizedTarget` and `GetHighestEnmityAttackTarget` as bare functions in place of two static classes. `EquipmentAnimationPlaybackTests` read the file
  with its own parser helper, which is removed.
- **New tests** (`Tests/Service/UsePerkFeatSourceTests.cs`, 45 cases): a member is found in the file it is declared in today, in the part it moved to, a local function of the cast is found by name in the
  file and as a method of a part, a member cut across two parts reads as both pieces in order, a `path#Name` home holds the member under another name, overloads read together and one is found by its
  declaration, a field, an enum and a property are members, a missing member and an unlisted member are errors, a missing home is skipped and the homes read once in order, a needle that matches nothing
  fails with the needle; the receivers: 14 forms dropped (`UsePerkFeat.`, `GameServices.X.`, `X.`, `XService.`, `_x.`, `_impactState.`, `_attackResume.` and the others), 10 texts that stay as they are
  (strings, comments, `Other.X.`, `xX.`, `XRules.`, `attacker._x.`, a file name, `AbilityAnimationBinding.`), a call before and after a move reading the same, nodes and declarations with the
  receivers dropped, `Flatten` and `WithoutModifiers`; the table: every member and local function of the real file has a key and every key is found, the first home of each key is the file itself, and
  the real source reads the cast with its receivers dropped.
- **Left to u5:** `PistolAnimationRemapTests.cs` (its one `UsePerkFeat.cs` read; P5-2o owns it). P5-2o's open diff against the feature branch was empty when u1 started and again before its last push, so
  no other reader file was left to it.
- **Findings for later PRs** (nothing changed for them here). `CombatWeaponDamageRollServiceTests` is not one of the 17 readers, but its `The_target_damage_keeps_the_order_of_its_calls...` test lists the call
  `"UsePerkFeat.HasQueuedWeaponAbility"`, which u3 changes (`_queuedWeaponAbility.HasQueuedWeaponAbility`), so u3 edits it. `AbilityDamageQueueTests` reads `Domain/Abilities/AbilityActiveActivation.cs`
  by path, which u2's type move relocates (the type move tool or u2 repoints it). `PlayerMessageAuditTests.AbilityStateChanges_RemainVisibleToNearbyPlayers` counts three
  `SendMessageNearbyToPlayers` calls in `TryUseAbility`: u4 adds `Domain/Abilities/AbilityWeaponUseService.cs#QueueReadiedWeaponAbility` to the homes of `TryUseAbility`, and u5 lists the cast parts
  under `CompleteActivation`, `ResolveImpact`, `CancelActivation` and the others. `ForceConversionStanceTests` compiles the force conversion part into a harness that declares a static class
  `UsePerkFeat`, which u3 changes with the part (listed in "Tests"). `AbilitySource.PartFiles` still names `AbilityActivationStateService.cs` (u2 changes it, as this guide says).
- **Verification.** `dotnet build SWLOR.Game.Server.Tests` once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test --no-build`: the 16 reader files by class name plus `UsePerkFeatSource`,
  `AbilitySource`, `StaticHelperSource`, `NativeCombatSource`, `PlayerMessageAudit` and `ClockSeamSourceGuard`; `SWLOR.Architecture.Tests` (300 passed, no baseline changed) and
  `SWLOR.Game.Server.CharacterizationTests` (148 passed, no expectation changed). The unfiltered run of `SWLOR.Game.Server.Tests` is in the handoff.

### P5-16u2 as built (2026-12-04)

The store fold, the shared activation steps, the attack resume and the interruption. Base `be12eb590f` (the feature branch head `bc1de84718` plus P5-16u1); head the branch tip. `Feature/UsePerkFeat.cs` goes from 1,689 to 1,219 lines (470 moved out); three parts and four ports are new, two types moved, two files are deleted.

- **Code.** `AbilityImpactStore` (188 to 232 lines, 0 services) takes the three dictionaries with `[ReloadState(ReloadStateKind.Runtime)]` and the nine members of `AbilityActivationStateService` verbatim, the three reads `GetActiveWeaponTraits`, `GetQueuedWeaponTraitAccuracy` and `GetActiveAbilityActivationId`, and the new `GetActiveAbilityActivators()` (`uint[]`, `_activeAbilityActivations.Keys.ToArray()`); `IAbilityImpactState` lists them (90 to 129 lines). `AbilityActivationStateService.cs` (68 lines) and `IAbilityActivationStateService.cs` (39) are deleted with the `GameServices.AbilityActivationState` property; `ActivationStatus` is a public enum in `Domain/Combat/ActivationStatus.cs`; `AbilityActiveActivation` and `AbilityQueuedWeaponAttack` moved to `Domain/Combat` with the type move tool (two entries in `DomainOrderTypeMoves.json`; the tool also repointed the one by-path read in `AbilityDamageQueueTests`). `Domain/Abilities/AbilityActivationStepsService.cs` (410 lines, 9 services: `ICombatActivityService`, `ICombatQueuedAbilityBonusService`, `IAbilityImpactState`, `ITelegraphService`, `ICompanionTargetQuery`, `IEnmityAttackService`, `ICombatRecordAbilityService`, `IMeleeTechniqueService`, `IPairedRangedTraitsService`) holds `GetResumeAttackTarget`, `ClearAbilityActivationIdleSnapshots`, `ClearActiveAbilityActivation`, `IsDelayedImpactTargetValid`, `ResumeAttackAfterDelay`, `HandleStealthBreaking`, `ApplyRequirementEffects`, the six telegraph members and the new resume list (`RegisterAttackResumeListener`, `ResumeAttack`, `RequireAttackResumeListeners`; the list is `[ReloadState(ReloadStateKind.Runtime)]`); `IAbilityActivationStepsService` is 50 lines. `Domain/Abilities/AbilityInterruptionService.cs` (144 lines, 9 services: the store, `ICombatRecorderService`, `ICombatRecordAbilityService`, `IMessagingService`, `IPlayerNameService`, `IActivityService`, `ICombatResourcesService`, `INamedAnimationService`, the steps part) holds `InterruptActivationOnDamage`, the four `InterruptAbilityActivation` overloads (the four-argument one public on `IAbilityInterruptionService`, 18 lines), and the `[ReloadHook(Quiesce)]` `QuiesceForReload` with its seam `InterruptActivationForReload`. `Domain/Creatures/AIAttackResumeService.cs` (93 lines, 5 services: `ICompanionControlService`, `ICompanionTargetAuthorityService`, `IEnmityAttackService`, `IStealthService`, the steps part) holds `ResumeAttack` and the `Rerun` handler `RegisterAttackResume` (`mod_cache_bef`); `IAIAttackResumeService` is 13 lines. Ports: `Domain/Combat/IAbilityActivationInterruption.cs` (22 lines), `Domain/Abilities/IAbilityAttackResumeListener.cs` (12), and `ICompanionTargetQuery` gains `IsHostileAbilityTargetAuthorized` (removed from `ICompanionTargetAuthorityService`, which extends it). Callers: `CombatAttackAccuracyService` (7 to 8 services) and `MeleeTechniqueService` (7 to 8) take `IAbilityImpactState`; `TwinPistolAbilityService` (stays 10), `CombatDamageTakenEffectsService` (stays 10) and `CompanionControlService` (stays 9) take `IEnumerable<IAbilityActivationInterruption>` last in their constructors; `TwinPistolAbilityService` reads `_impactState`; `Feature/TwinPistolCombatLifecycle.cs` reads `AbilityImpactState` (3 sites). `UsePerkFeat.cs` calls `AbilityActivationSteps.`, `AbilityInterruption.` and `AbilityImpactState.` for what moved. Registered in `ServiceRegistrations` (the interruption port by the alias form), `GameServices.AbilityActivationSteps`, `GameServices.AbilityInterruption` and `GameServices.AIAttackResume`, `ConvertedServices.json` (`AbilityActivationState` replaced by `AbilityActivationSteps`, `AbilityInterruption` added; `AIAttackResume` added), `HandlerRenames.txt` (the `Service.Ability.CacheData` line gains the new handler), `ScriptHandlerOrder.txt` (the handler stands right after `AbilityCatalogService.CacheData`), `RemovedFacades.json` (a `UsePerkFeat` entry for the five public members that moved and the `AbilityActivationState` owner merged into `AbilityImpactState`), `PlayerMessageAudit.json` (the interrupt row now in `AbilityInterruptionService.cs`; the other rows moved lines). No `Lazy<>`, `Func<>` or late lookup; no new upward edge or domain cycle; no type over 10 services or 1,000 lines.
- **Departures from the map.** (1) `ConvertedServices.json`: only the `AbilityActivationState` part is replaced (by `AbilityActivationSteps`); `AbilityActivation` stays. (2) `GetActiveAbilityActivators` returns `uint[]`. (3) `AIAttackResumeService` takes `ICompanionTargetAuthorityService` (the moved body is verbatim); the steps part takes the `ICompanionTargetQuery` port. (4) `DomainMap.json`, `upward.py` and `ClockSeamFiles.txt` need no change (the parts are `extras`, no moved body reads the clock). (5) `CrossDomainEdges.txt` loses only `Feature.UsePerkFeat -> Domain/Creatures` (its header 2 edges to 1); every count-only change was put back and `EdgesIntoCoreAndPlatform.txt` is unchanged. `LogicToContent.txt` loses its 5 lines, `LargeTypes.txt` 1,689 to 1,219, `StaticLookups.txt` `UsePerkFeat.cs` 174 to 169, `TwinPistolCombatLifecycle.cs` +3 and the engine test files by their sites (the two unit fixtures read the moved members through fixture properties, so they gain none). (6) Tests: `AbilityBench` and `AbilityServiceTestBase` lose `ActivationState` (the store is the bench's `ImpactState`); `AbilitySource` drops the deleted file; `AbilityActivationPathTests` registers the attack resume listener in `SetUp` (what the boot handler does); `ReloadHooksTests` names `AbilityInterruptionService.QuiesceForReload`; `ConvertedServiceContainerTests` lists the port as no service; `CombatAttackRollServiceTests` lists the store for the accuracy part; the seam doubles of `TwinPistolAbilityService`, `CompanionControlService`, `MeleeTechniqueService` and the damage taken bench take the new constructor argument; `UsePerkFeatSource.Homes` gains the part files, no needle changed.
- **Roslyn token comparison** (base `be12eb590f` against head; modifiers, receivers, `GameServices` property names and `_fields` ignored; tool kept in `evidence/tokencmp_tool`): 70 members compared, 66 identical and 4 different, each a named rewrite. Of the 34 moved members (`ActivationStatus`, the three reads, the 13 steps members, `ResumeAttack`, `InterruptActivationOnDamage`, the four `InterruptAbilityActivation`, the nine store members, the hook and its seam) 33 are identical; `QuiesceForReload` differs by its loop source (`Keys.ToArray()` to `GetActiveAbilityActivators()`). The three listener consumers (`TwinPistolAbilityService`, `CompanionControlService`, `CombatDamageTakenEffectsService`) differ by the loops of the map. Every member left in `UsePerkFeat.cs` that calls moved code, `MeleeTechniqueService`, `CombatAttackAccuracyService` and `TwinPistolCombatLifecycle` is identical.
- **Tests.** New: store reads and `GetActiveAbilityActivators` (4), the steps part's resume list (4), the interruption hook (2), the listener consumers (3 plus the damage taken interruption through the port), the Creatures registration (2). Filters run (`--no-build`): the map's "always" list plus `AbilityActivation`, `AbilityAttackResume`, `AbilityLineOfSight`, `ActiveAttackTargetAbility`, `TwinPistolAbility`, `CompanionControl`, `CombatDamageTaken`, `MeleeTechnique`, `CombatAttack`, `Telegraph`, `PlayerFacingNameBroadcast`: 1,897 passed, 2 failed (`FillTiming_MatchesTheShaderProtocol` and `ShaderPalette_MatchesTheServerColorProtocol` read `SWLOR_Haks/sw_shader`, which is not checked out; the same at the base). `SWLOR.Architecture.Tests` 300 passed after regeneration. The whole of `SWLOR.Game.Server.Tests` unfiltered once (the three hak folders copied in): 21,833 tests, 130 failed; 128 name a path under `SWLOR_Haks` the run did not have (models, walkmeshes, areas), and the other two were this PR's own (the split-handler list lacked the new `Service.Ability.CacheData` split, and a shared fixture list in the new damage taken case) and are fixed (the two classes pass: 375 tests). The same suite was not run at the base. `check_coverage.py` (it needs the Release coverage run of `scripts/ci/run-unit-tests.sh`), `SWLOR.Game.Server.CharacterizationTests`, `SWLOR.Game.NativeHooks.Tests` and `SWLOR.Game.Host.Tests` were not run. Facade removal `-Check` (run through `dotnet run` of `SWLOR.FacadeRemoval`): clean, 0 files would change.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`; Release builds at the base and the head): all nine files byte-identical (`cmp`).
- **Engine tests** (categories `Characterization`, `AbilityBehavior`, `MeleeTechnique`, `DroidCombat`, `TwinPistolCancellation`, `TwinPistolFocusedBurst`, `Revive`, `AbilityAttackResume`, `TelegraphedAbility`, `ForceLeap`, `Slam`, `HostileAbilityDelay` and the eight tests of category `Ability`: 161 tests per run; a module packed from this tree, the deployed haks of the main checkout and the current TLK, a scratch home per side and entry): host entry base 159 passed 2 failed, head 160 passed 1 failed; native entry base 161 passed, head 160 passed 1 failed. The failures are the two timing tests of the hostile ability delay (`A player's Rib Breaker and Slam pressed a frame apart...` 0.341 s at the base and 0.194 s at the head on the host, `...used through the feat event...` 0.400 s at the head on native) and the base host's `Characterization: abilities - Vibroblade` snapshot (`CoveringStrike1`'s player HP columns), all four on a machine loaded by other stacks; rerun alone on both sides and both entries, `Characterization: abilities - Vibroblade` passes at the base and the head, and the `pressed a frame apart` Slam test fails on all four (0.141 s and 0.157 s at the head, 0.190 s and 0.300 s at the base): it fails alike at the base, so it is a timing failure of this loaded machine, not of the change. Every other test has the same outcome on both sides of both entries (compared by name with `node`), and no snapshot changed. No script handler was added.
- **Hot reload check** (head `b817f5f16e`, 2026-12-04, `scripts/run-hot-reload-check.sh` from a scratch copy with the repository root set, its own Compose project and a 2,400 s digest wait, a server home packed from this tree with the deployed haks): `--reloads 2`: both applied (pauses 197.5 s and 209.5 s on a loaded machine), cache digests 251 of 251 and adopted state and world 87 of 87 matched in each generation, the server still running, "Hot reload check passed". `--engine-filter HotReloadPlayers --reloads 2`: both applied (pauses 202.8 s and 193.6 s), digests 253 of 253 and 87 of 87 in each generation, `HotReloadPlayers` 17 of 17 in each of the 3 generations (`total=17 passed=17 failed=0`). No digest mismatched, so nothing was rerun. Logs are under `evidence/head/hotreload/`.
- **Client evidence** (2026-12-04, host entry with `SWLOR_HOT_RELOAD=true` and `SWLOR_ENVIRONMENT=test`, base `be12eb590f` and head `b817f5f16e`, one client per side on the live-stack tool, the module packed from this tree, the deployed haks and TLK, `agantarn.bic` copied to the vault; a temporary env-gated driver built into the server outside the repository, `evidence/driver/ZzP516u2Driver.cs`, the same text on both sides except the one read under a base define; it sets up skills, perks, gear, a beast record, a held or paralyzed hostile and an NPC that casts, and reads state back; every ability use, attack, target and step is a real left click in the client, except that a companion's long cast is started by the driver, because no companion ability has a cast long enough for an order to land (the AI chooses the short ones itself, scene 5), and an NPC's cast is started by the driver, which stands in for the NPC's own AI; captures, the driver's lines and the client chat log per scene are under `evidence/{base,head}/`, files `<side>-<scene>*`). Two traps in the earlier attempt are gone: Resuscitation needs a downed real player, and no long cast was reachable, so the scenes use Revive Beast I (4 s, breaks on damage, self cast), Tame (18 s, a click on a beast-typed creature, breaks on movement) and the NPC Rupturing Quake (3 s) and Inferno Blast (2.5 s); the damage and movement interruption are generic to any cast with an activation delay.
  1. **Interruption by damage (A).** Agan Tarn (no plot flag) clicks the hotbar slot of Revive Beast I with a dead beast on record; a held mynock one metre away is released as the cast starts. Head: "readies Revive Beast I", the timing bar fills (`head-A-01-cast.png`), a mynock hit for 1 damage lands, "Agan Tarn's ability has been interrupted." appears, the bar is gone (`head-A-02-after.png`) and the driver reads `act=''`, `busy=False` at the next 0.5 s sample, so the caster is free. Base: the same lines (`base-A-damage-interrupt.txt`, `base-A-07-cast.png`); two earlier base tries were not the scene (the mynock took 5 s to hit, then the 90 s recast refused the cast) and are in the same text file.
  2. **Interruption by movement (B).** Tame on a paralyzed beast-typed mynock 3 m ahead: hotbar click, target click, "readies Tame on Mynock", the bar (`*-B-05-cast.png`), then a click on the ground. Head: interrupted about 6 s into the 18 s cast, `act=''` and `busy=False` while the character walks (`head-B-movement.txt`). Base: the same, interrupted at 07:24:20 after the step (`base-B-movement.txt`).
  3. **Interrupting Sweep I landing on a casting NPC (C).** Katar rank 1 (rank 50 killed the 40 HP mynock in one hit and never overlapped its cast), a mynock that casts Rupturing Quake is spawned beside the character, then a real click on Interrupting Sweep I one second later. Head: "readies Rupturing Quake", the Sweep hits for 27, "Mynock's ability has been interrupted.", and the "Interrupted!" text floats over the target (`head-C-13-hit.png`; the red area is the NPC's cast telegraph). Base: the same, 38 damage with a critical hit (`base-C-13-hit.png`). Two earlier head attempts hit before the NPC's cast (one cast Sonic Shriek on its own) and show nothing; the text files keep them. The telegraph itself is shown in scene 11.
  4. **The attack resumes after a cast, player (D).** A paralyzed mynock 3 m ahead, one click to attack it, then Revive Beast I mid-fight. Head: the driver's 1 s samples read `attackTarget=Mynock`, then `attackTarget=-` and `busy=True` for the 4 s cast, then `queued=Mynock` the sample after it ends and `attackTarget=Mynock` the next one; the chat log shows "Agan Tarn attacks Mynock" again at once, and the revived "Driver Beast" joins. Base: identical (`*-D-player-resume.txt`, `*-D-0[123]-*.png`).
  5. **The attack resumes after a cast, companion (E, P).** The revived beast fights beside the player. The driver starts Rupturing Quake or Inferno Blast on it and samples it every 0.5 s: `act` set and `attackTarget=-` for the cast, then `attackTarget=Mynock`, `action=AttackObject` 1.5 s after the cast ends (head Inferno Blast once and Rupturing Quake twice, base Inferno Blast once and Rupturing Quake twice; the first base Rupturing Quake took 4 s, with the target's knockdown ending at the moment the attack resumed, and the second took 1.5 s like the others). A beast with the Pounce perk used Pounce I on its own at both sides (the AI's choice, an impact delay, so `IsDelayedImpactTargetValid` and `ResumeAttackAfterDelay` run) and went on attacking (`*-P-companion-pounce-impact.txt`).
  6. **A companion's cast stopped by an explicit order (F).** Typing `/order` in the client's talk box, then Return and a click on the hostile target while the beast casts Inferno Blast or Rupturing Quake. Head: "Driver Beast readies Inferno Blast on Mynock", "Please click on a target for this chat command.", "Driver Beast's ability has been interrupted." in the same second (`head-F-companion-order.txt`, `head-F-04-after.png`). Base: the same with Rupturing Quake (`base-F-companion-order.txt`). The two small buttons beside the companion portrait are not the command buttons; the commands are in the companion's radial menu (scene 9).
  7. **Focused Burst cancelled by moving (G).** `Basic Twin Pistols`, Twin Pistol rank 50, Focused Burst I (a 1.5 s channel and three volleys): hotbar click, target click, then a ground click inside the volleys (one container call, since two tool clicks are 2 s apart and the first attempt finished the burst). Head: "uses Focused Burst I" volleys, then "Agan Tarn's ability has been interrupted." as the character moves (`head-G-focused-burst.txt`). Base: the same (`base-G-focused-burst.txt`). The chat lines of all volleys are logged at once, so the capture (`*-G-02-after.png`) shows the end, not a bar.
  8. **A real hot reload during a cast (R).** Tame started on the beast-typed mynock, then `SWLOR.CLI --reload` from a scratch home of two junctions (the live tool keeps `dotnet/` and `reload/` apart) while the bar runs. Head: reload Applied, pause 192.9 s, the driver's last sample before the pause shows `act` set and `busy=True` 6 s into the cast; after it the client chat reads "Agan Tarn's ability has been interrupted." and the driver reads `act=''`, `busy=False` (`head-R-07-after-reload.png`, `head-R-reload-midcast.txt`). The next cast: one click to attack the mynock, Revive Beast I, and the attack resumed the sample after the cast ended, the beast joined (`head-R-08..10`, `head-R-after-reload-resume.txt`). Base to base (the base build reloaded to itself, pause 236.9 s): the same interruption and the same resume (`base-R-*`). The quiesce hook is therefore not new behavior: the base has it in `AbilityActivationStateService` and the head in `AbilityInterruptionService`, and both left the caster free.
  9. **The companion's radial menu commands stop a cast (gap evidence, 2026-12-04, files `evidence/{base,head}/gaps/`).** Same module, haks, character and steps on a second pair of stacks (base `be12eb590f`, head `d82b877790`; driver additions `traitfast`, `telewatch`, `hurt`, `trans`, `jumpxy`, `hp=`). The associate commands are in the companion's radial menu, not in the two small buttons beside its portrait: a right click on the portrait opens a ring of Heal Me (top), Follow (lower right), Stand Your Ground (bottom), Guard Me (lower left), Special Abilities (left), Cast Spell, More Actions (upper left; it opens Examine, Toggle Search Mode, Pick Lock, Toggle Stealth Mode, Remove From Party, Handle Trap and Toggle Spell-Casting) and Attack Nearest (right, under the party bar at about 1228,209; the label shows on hover, `head-g1-radial-attack-nearest-label.png`, `head-g1-radial-main.png`, `head-g1-radial-more-actions.png`). Each run: Revive Beast I brings the beast to fight beside the player, the radial is opened and the pointer rests on one entry, the driver starts the beast's cast (Rupturing Quake 3 s or Inferno Blast 2.5 s, which the AI does not choose), and the pointer presses and releases on the entry at once; the order reaches the server 1 to 3 s later on this loaded machine, so each cast was stopped by a click that landed inside it (one head Guard Me try lost the race, Inferno Blast ended first, and was repeated with Rupturing Quake). Results, base and head identical (cast start, `interrupted`, the response line; `<side>-g1-<command>.txt` holds the driver samples every 0.25 s and the chat log, `-1..4.png` the frames):

     | Command (entry) | Base | Head |
     |---|---|---|
     | Attack Nearest (`AttackNearest`) | cast 08:53:06.9, interrupted 08:53:08, "Attacking Mynock, then returning to Follow." | cast 08:58:45.7, interrupted 08:58:46, same line |
     | Heal Me (`HealMaster`, hit points taken down 60 first) | cast 08:56:20.6, interrupted 08:56:22, "Unable to heal you: no compatible healing ability is ready." | cast 08:59:33.0, interrupted 08:59:34, same line |
     | Guard Me (`SetMode`) | cast 08:57:04.7, interrupted :05, "Guarding you." | cast 09:01:24.6, interrupted :25, same line |
     | More Actions, Toggle Spell-Casting (`ToggleAbilities`) | cast 09:18:24.8, interrupted :26, "Abilities disabled; basic attacks only." | cast 09:18:24.7, interrupted :26, same line |

     `ResetToFollow` on an area change: the mynock room has one transition trigger (`czs220_down_to_up`, a polygon 3.5 m by 2.7 m south-west of its point 46.97, 86.05); the player stands 5 m north of it, clicks the ground inside it, and the driver starts the beast's Rupturing Quake the moment the log shows the player moving, so the cast is running when the player enters the trigger (`areachange` runs, `<side>-g1-areachange.txt`, `-1..5.png`). Head: cast at 09:12:44.3 (`act` set), `act=''` and `action=Follow` at the next 0.25 s sample (09:12:44.8), the beast then follows through the loading screen (no "uses Rupturing Quake" line, the cast ended 2.5 s early). Base: cast 09:14:37.5, `act=''` and `action=Follow` by 09:14:38.0. The "interrupted" line is not in the client chat for this case (the client was loading the next area), so the driver samples are the evidence. Two earlier head tries had the transition land after the cast (the walk to the polygon was too long) and are not counted.
  10. **Cadence accuracy and a technique's held setup (gap evidence).** *Accuracy read.* `CombatAttackAccuracyService` adds `GetQueuedWeaponTraitAccuracy` to a queued weapon ability's roll. The character has Katar rank 1, Twin Pistol rank 1, the Cadence, Changing Angles and Lead Shot perks, Basic Twin Pistols in hand, and a paralyzed plot-flagged mynock 3 m ahead; the player clicks the mynock, then Interrupting Sweep I alone (control), about 50 s later Lead Shot I (hotbar click, target click: a landed hit grants Cadence, which arms Changing Angles' +5 Accuracy for 8 s) and 6 s later Interrupting Sweep I. Base and head, identical: control "uses Interrupting Sweep I on Mynock: *hit* : (79% chance to hit)" (base 11:04:52, head 11:04:52), armed "readies Interrupting Sweep I", "uses Interrupting Sweep I on Mynock: ... (82% chance to hit)" (base 11:05:49, head 11:05:49; `<side>-g2a-accuracy.txt`, frames `<side>-g2a-1..3`). `traitfast` (the driver samples the store on every server frame) reads `GetActiveWeaponTraits` as `set(committed=False,accuracy=5)` with the activation id at that Sweep (head 11:05:49.929, base 11:05:49.938) and `accuracy=0` for the control and for Lead Shot (`GetActiveWeaponTraits` is the `TwinPistolAbilityService` read, set from the Lead Shot activation). `GetQueuedWeaponTraitAccuracy` itself reads 0 at every frame sample: the queued entry lives only inside the attack roll, so no readout isolates it; the 3-point rise of the roll line, equal at base and head, is what shows the read still returns the snapshot. *Technique.* `MeleeTechniqueService` does not read `GetActiveWeaponTraits`; it reads `GetActiveAbilityActivationId` (in `IsSetupHeld`, which keeps a setup valid for the cast that started with it). Perfect Form I (Unarmed, Martial Artist line, 2 s cast, needs a Finish stage) has that dependence. Control: "Perfect Form requires your Finish against this enemy." (head 11:15:59, base 11:18:18). Chain by real clicks in one container call (ability click, target click): Jab I (opens), Palm Strike I (sequenced, creates the 4 s Finish stage), a 1 s pause, Perfect Form I. Head: Jab 11:16:16.7, Palm 11:16:18.9 (Finish ends about 11:16:22.9), "readies Perfect Form" and the store's activation id set at 11:16:22.076, "uses Perfect Form on Mynock: *hit*" at 11:16:24.127, with the id cleared; base: Jab 11:18:35.1, Palm 11:18:37.2 (Finish ends about 11:18:41.2), Perfect Form readied 11:18:40.388, lands 11:18:42.424. The setup ran out during the cast at both sides and the technique still landed (`<side>-g2b-technique.txt`, frames `<side>-g2b-1..3`).
  11. **The NPC's cast telegraph is removed by the interruption.** A mynock that casts Rupturing Quake is created behind the player; the player clicks Interrupting Sweep I and then the mynock (the driver reads the telegraph map of the area, `telewatch`, every 0.2 s). Head: "Mynock readies Rupturing Quake" 09:54:40.9 with telegraph `61b45` listed from 09:54:41.0 (frame `head-g3-2-cast-with-telegraph.png`: the red ring), the Sweep hits 09:54:42 ("Mynock's ability has been interrupted."), and the samples from 09:54:42.3 no longer list `61b45` (two new ids `61b51`, `61b5e`, then `61b5e` alone: the Sweep's blue ring, which the frame shows with "Interrupted!", and the ring of the mynock's next cast, Disorienting Screech, readied in the same second). Base: `49490` from 09:56:42.2, hit 09:56:43, gone from 09:56:43.9 (`494aa`, `4949d`, then `494aa`). Frames `<side>-g3-1-before-cast`, `-2-cast-with-telegraph`, `-3-after-sweep`, `-4-later`; text `<side>-g3-telegraph.txt`. The red ring in `-3` is the next cast's, not the cancelled one's; the readout tells them apart. Earlier runs of this scene clicked late (the click script waited for a log line that never came, so the Sweep landed after the cast) and one Sweep missed (78%); they are not counted.
  Changed members against scenes: `GetResumeAttackTarget`, `ClearAbilityActivationIdleSnapshots`, `ClearActiveAbilityActivation`, `HandleStealthBreaking`, `ApplyRequirementEffects`, `ResumeAttackAfterDelay` and `ResumeAttack` run in scenes 1 to 8 (every cast starts and ends through them); `RegisterAttackResumeListener`, `RegisterAttackResume` and `RequireAttackResumeListeners` run at every boot and reload, and the resume in scenes 4 and 5 and after the reload in 8 would fail without them; `IsDelayedImpactTargetValid` runs in scene 5 (Pounce); `DisplayActivationTargetingTelegraphs`, `AddActivationTargetingTelegraph` and the three `ResolveActivationTargeting*` members run in scene 3 (the NPC's Quake draws its telegraph) and `CancelActivationTargetingTelegraphs` when the interruption ends it; `InterruptActivationOnDamage` and the `InterruptAbilityActivation` overloads run in scenes 1, 2, 3, 6, 7 and 8; `QuiesceForReload` and `InterruptActivationForReload` in scene 8; `GetActiveAbilityActivators` in scene 8; the store's three reads and the nine moved members run through all of them; `AIAttackResumeService.ResumeAttack` runs in scene 4 (player branch), scene 5 (companion branch, `TryProcessPendingDefensiveReaction` and `PeekAuthorizedTarget`) and scene 3 (the NPC branch, after the interrupted mynock); `CompanionControlService.BeginExplicitOrder` and its `InterruptAbilityActivation` in scene 6; `TwinPistolAbilityService.Cancel` and `TwinPistolCombatLifecycle` in scene 7; `CombatDamageTakenEffectsService` in scene 1; `CombatAttackAccuracyService` and `MeleeTechniqueService` (the active ability's accuracy and technique reads) sit on the attack roll path of scene 3's Sweep hit and scene 7's volleys, with no read-back that isolates them; `IsHostileAbilityTargetAuthorized` in scenes 5 and 6 (a companion's hostile cast reaches the check). `CompanionControlService.InterruptAndClear` runs in scene 9 through `SetMode` (Guard Me), `AttackNearest`, `HealMaster`, `ToggleAbilities` and `ResetToFollow` (the master leaving the area, `ResetOwnerCompanionToFollow` from `OnAreaExit`); `CancelActivationTargetingTelegraphs` is read back in scene 11; `CombatAttackAccuracyService` is on the roll line of scene 10 (79% to 82%, base and head the same, the queued read itself not isolated); `MeleeTechniqueService`'s `IsSetupHeld` through `GetActiveAbilityActivationId` is scene 10's Perfect Form (it does not read `GetActiveWeaponTraits`; `TwinPistolAbilityService` does, in scenes 7 and 10). Every changed method has a client scene. Not distinguished: the `ProcessHeartbeat` branch of `ResetToFollow` (the last master area changing) from the `OnAreaExit` one, which fire in the same transition.
- **Not done.** (1) Resuscitation I on a downed player (needs a second real client; the interruption it shares with every other cast is shown by the other scenes). (2) Done in scene 9 (the radial menu). (3) The head scenes B and G ran on a first head stack whose driver lacked three commands added later; the scenes and their steps are the same. (4) The head client dropped once when a reload paused the server for 313 s (past the 300 s UDP window) and was restarted with the tool's `play`; no scene depended on that connection. (5) Cleanup of the generated files is listed in the handoff, not here.
- **Coverage of the new parts (tests only, 2026-12-04).** The gate at `a33c2717bc` measured `Domain/Abilities` at 93.28% (4,468 of 4,790 lines, floor 95%), because the telegraph, impact target, stealth, requirement and resume members of `AbilityActivationStepsService` and the interrupt path of `AbilityInterruptionService` ran only through the engine tests. 57 unit tests in five classes over the part's public members, scripted neighbours (`Support/AbilityStepsHarness.cs` for the steps) and the fake engine: `AbilityActivationStepsResumeTests` (6), `AbilityActivationStepsBookkeepingTests` (9), `AbilityActivationStepsImpactTargetTests` (12), `AbilityActivationStepsTelegraphTests` (15), `AbilityInterruptionServiceInterruptTests` (15). `scripts/ci/run-unit-tests.sh` after: `Domain/Abilities` 4,587 of 4,790 (95.8%), no area below its floor. Left uncovered: the non-companion branch of `GetResumeAttackTarget` (13 lines), which reads the creature's native action queue through `ActionInterruption.GetQueuedAttackTarget` and needs the engine; the engine tests cover it.

### P5-16u5 as built (2026-12-04)

The cast. Base `b3c1088eae` (the feature branch head, which includes the P5-16u2 merge record); head the branch tip. `Feature/UsePerkFeat.cs` goes from 1,219 to 690 lines (529 moved out: `ActivateAbility` with its four local functions, `ExecuteAbilityImpact`, `PlayAbilitySound` and `SuppressesAutoAttacks`); six parts and their six interfaces are new, and `LargeTypes.txt` and `LongMethods.txt` lose their `UsePerkFeat` lines.

- **Code.** Six parts in `Domain/Abilities` (each a `public class` behind its own interface and a part of `Ability`; none over 10 services or 1,000 lines): `AbilityImpactRunService` (129 lines, 9 services; `PlayAbilitySound` and `ExecuteAbilityImpact`, both public), `AbilityCastPresentationService` (160, 4: `ProcessAnimationAndVisualEffects` with its nested `PlayActivationAnimation`), `AbilityCastStartService` (115, 10: `ActivateAbility` and the private `CalculateActivationDelay`; cut C1 hands over with `CommitActivation`), `AbilityCastCommitService` (133, 9: `CommitActivation`, the 13 parameters of the map), `AbilityCastCompletionService` (132, 9: `CompleteActivation`, 11 parameters; cut C2 hands over with `ResolveActivationImpact`) and `AbilityCastImpactService` (156, 9: `CancelActivation` and `ResolveActivationImpact` with the nested `ResolveImpact`). `AbilityInterruptionService` (144 to 168 lines, still 9 services) takes `CheckForActivationInterruption(uint activator, string activationId, Vector3 originalPosition, bool repeat = true)`, public on `IAbilityInterruptionService` (19 lines). `AbilityImpactStore` (232 to 237 lines, 0 services) takes `SuppressesAutoAttacks`, listed on `IAbilityImpactState` (129 to 132). `CombatAttackActionService` (271 to 273 lines) takes `IAbilityImpactState` last in its constructor (8 to 9 services) and its `UsePerkFeat.SuppressesAutoAttacks(` becomes `_impactState.SuppressesAutoAttacks(`; its `Feature` using goes. Content: `TryUseAbility` ends the use path with `AbilityCastStart.ActivateAbility(activator, target, feat, ability, targetLocation);`. Registered in `ServiceRegistrations`, `GameServices.Abilities.cs` (`AbilityCastCommit`, `AbilityCastCompletion`, `AbilityCastImpact`, `AbilityCastPresentation`, `AbilityCastStart`, `AbilityImpactRun`), `ConvertedServices.json` (six parts of `Ability`, sorted) and `RemovedFacades.json` (`SuppressesAutoAttacks` under `AbilityImpactState` in the `UsePerkFeat` entry; the facade removal `--check`: 0 files would change). No handler moved, so `HandlerRenames.txt`, `ScriptHandlerOrder.txt` and the classification snapshots do not change; no moved body reads the clock, so `ClockSeamFiles.txt` does not change. No `Lazy<>`, `Func<>` or late lookup; no new upward edge or domain cycle (`UpwardEdges.txt`, `DomainCycles.txt`, `StaticState.txt` and `DeferredResolution.txt` unchanged).
- **Departures from the map.** (1) `IAbilityInterruptionService` no longer lists the four-argument `InterruptAbilityActivation` (its only reason was content's `CheckForActivationInterruption`, which is gone); it lists the movement check instead. The class keeps the overload public (the damage and movement interruptions and a unit test call it). (2) `DomainMap.json` and `upward.py` need no change: the parts are `extras` of `Ability`. (3) Every change in the two edge files was a member count (the `Feature.UsePerkFeat` edges lose members, `Abilities -> Combat` gains some), so `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` were put back; `Domain/Combat -> Feature.UsePerkFeat` stays through the other callers (u3, u4) and `Domain/Abilities -> Feature.UsePerkFeat` through `QuickCastService` (u6). (4) `PlayerMessageAudit.json` changes only in the line numbers of 8 rows; no cast part holds a player message call, so `PlayerMessageAuditTests` needs no new count. The cast parts are listed in the `UsePerkFeatSource.Homes` of `ActivateAbility`, `CalculateActivationDelay`, `ProcessAnimationAndVisualEffects`, `PlayActivationAnimation`, `CheckForActivationInterruption`, `CompleteActivation`, `CancelActivation`, `ResolveImpact`, `PlayAbilitySound`, `ExecuteAbilityImpact` and `SuppressesAutoAttacks` (`CompleteActivation` reads as the completion part then `AbilityCastImpactService.cs#ResolveActivationImpact`; `ActivateAbility` as the start part then `AbilityCastCommitService.cs#CommitActivation`); no needle changed. Two tests of u1 followed the move: `EveryMemberOfTheRealFileHasAKeyAndEveryKeyIsFound` (the file has no local function left, so it checks their keys only when there is one) and `TheRealSourceReadsTheCastWithItsReceiversDropped` (it reads the cast from its parts). (5) `PistolAnimationRemapTests.ExplicitThrows_ArePreservedAcrossSharedAnimationPipelines` reads the presentation through `UsePerkFeatSource.Member("ProcessAnimationAndVisualEffects")` (u1 left it to u5), and `CombatAttackActionPartsTests` lists the new constructor assignment. (6) New in tests and data: `AbilityCastTranscriptTests` with its golden `Fixtures/CastTranscripts/AbilityCast.txt` (recorded at the base, see Tests) and a `.gitattributes` line that keeps the golden LF. (7) Stale text: `Readmes/PlayerFeedback.md` and `Domain/Combat/README.md` named `UsePerkFeat` for the cast sound and the telegraph.
- **Baselines.** `LargeTypes.txt` loses `Feature.UsePerkFeat | 1219` (690 lines now), `LongMethods.txt` loses `ActivateAbility | 432`, `LogicToContent.txt` loses `CombatAttackActionService.cs -> Feature.UsePerkFeat`, `ServicesPerType.txt` `Feature.UsePerkFeat` goes from 35 to 27, `StaticLookups.txt` `Feature/UsePerkFeat.cs` from 169 to 86 (no other line moved) and `DebtReport.md` is regenerated; the two edge files are unchanged (departure 3). `SWLOR.Architecture.Tests`: 300 passed after regeneration and again in the full run.
- **Roslyn token comparison** (base `b3c1088eae` against head; modifiers, receivers, `GameServices` property names and `_fields` ignored; the tool and its result are kept in `evidence/tokencmp_tool` and `evidence/tokencmp_result.txt`): 14 comparisons, 11 identical and 3 different, each a named rewrite. Identical: `PlayAbilitySound` (137 tokens), `ExecuteAbilityImpact` (191), `SuppressesAutoAttacks` (38), the body of `CalculateActivationDelay` (107), the body of `ProcessAnimationAndVisualEffects` with `PlayActivationAnimation` (528), the body of `CancelActivation` (32), `UseFeat`, `TryUseAbility`, `InterruptAbilityActivationFromHit`, `HoldForHostileAbilityDelay` and `AttackObject`. Different: the body of `CheckForActivationInterruption` (105 to 107 tokens: the recursive call gains `activator ,`); `CompleteActivation` (the base body without `CancelActivation` against the completion body without its hand-over and then the impact body, 616 to 672: the 7 `CancelActivation(...)` calls gain `activator, activationId, activationTelegraphIds, resumeAttackTarget,`); `ActivateAbility` (the base body without its four local functions against the start body without its hand-over and then the commit body, 444 to 473: the calls gain `activator, target, ability` for `CalculateActivationDelay`, `activator, target, ability, targetLocation,` for `ProcessAnimationAndVisualEffects`, `activator,` twice for the two `CheckForActivationInterruption` calls and `activator, target, feat, ability, targetLocation, weaponTraits,` for `CompleteActivation`). The two hand-overs (cuts C1 and C2) are new statements and the tool prints them.
- **Tests.** New: the call-order transcript of the cast through the engine fake (`AbilityCastTranscriptTests`: one test over 11 scenarios and 622 lines: instant, casted, channelled, an activation action that declines, delayed impact, delayed impact whose target moved, delayed impact released first, interrupted mid-cast, refused at completion, caster died, companion no longer authorized; every engine call in order with the activation ids and the clock masked, then the neighbour calls; **recorded at the base** with the same test file in a detached base worktree, and unchanged at the head); 81 unit tests over the new parts (`AbilityImpactRunServiceTests` 11, `AbilityCastPresentationServiceTests` 16, `AbilityCastStartServiceTests` 7, `AbilityCastCommitServiceTests` 11, `AbilityCastCompletionServiceTests` 12, `AbilityCastImpactServiceTests` 15, `AbilityInterruptionMovementTests` 8) and one store test for `SuppressesAutoAttacks`. Filters run (`--no-build`; each of the 28 terms below matches tests, none is empty): `UsePerkFeatSource` 45, `AbilitySource` 8, `ConvertedService` 1,012, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `HandlerRename` 345, `ReloadHooks` 5, `ReloadStateCarrier` 50, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `GameServicesAllocation` 8, `AbilityFacadeAllocation` 10, `AbilityActivation` 105, `AbilityImpactAnimationAudit` 5, `ReworkedAbilityAnimation` 5, `EquipmentAnimationPlayback` 12, `AuthoredCombatAnimation` 15, `PistolAnimationRemap` 33, `Telegraph` 203, `AbilityLineOfSight` 5, `ForceSensitiveEspionage` 45, `CombatAttack` 179, `FacadeRemovalData` 7 and `WeaponAbilityCallTrace` 1 (its golden is unchanged: the weapon ability call trace does not differ, so `WeaponAbilityTraceBench` needed no change): all passed (the hak folders `sw_2da`, `sw_ability`, `sw_tlk`, `sw_shader` and `tools` copied in). The whole run, `scripts/ci/run-unit-tests.sh --configuration Release` (all ten projects, coverage on): `SWLOR.Game.Server.Tests` 21,923 passed (3 skipped), `SWLOR.Game.Server.CharacterizationTests` 148 (no expectation changed), `SWLOR.Architecture.Tests` 300, `SWLOR.NWN.API.Tests` 341, `SWLOR.CombatSim.Tests` 893, `SWLOR.CLI.Tests` 54, `SWLOR.NWN.Formats.Tests` 95 (1 skipped), `SWLOR.CraftSim.Tests` 1,098 (1 skipped), `SWLOR.Game.Host.Tests` 155 and `SWLOR.Game.NativeHooks.Tests` 220: 0 failed.
- **CombatSim** (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`; Release builds at the base and at the head): all nine files byte-identical (`cmp`).
- **Engine tests** (categories `Characterization`, `AbilityBehavior`, `MeleeTechnique`, `StatusEffect`, `TwinPistolCancellation`, `TwinPistolFocusedBurst`, `Revive`, `AbilityAttackResume`, `TelegraphedAbility`, `ForceLeap`, `Slam`, `HostileAbilityDelay` and the eight tests of category `Ability`: 178 tests per run; a module packed from this tree with `SWLOR.CLI -p`, the deployed haks of the main checkout and its TLK, a scratch home per side): host entry: base 178 of 178 passed, head 178 of 178 passed; native entry: base 178 of 178 passed, head 176 of 178 on the first run. The two that failed were `StatusEffect` tests that read the clock, on a machine running four other engine stacks: `Force Convergence restores 40% of maximum FP over 20 seconds...` (`FP starts empty and nothing else restores it: expected '0' but was '136'`) and `Hobble re-applied by the same source restarts in place...` (`Timed out after 0.6s waiting for: the refreshed Hobble to expire together with the fresh one`); rerun alone on both sides of the native entry they pass (2 of 2 at the base and at the head). Every test has the same outcome on both sides of both entries (compared by name with `node`; reports under `evidence/{base,head}/engine-{host,native,native-rerun}/`), no snapshot changed, and no script handler was added. `run-engine-tests.sh` ends with "jq is required" (jq is not installed); the reports were read with node.
- **Hot reload check** (head `e510346b73`, `scripts/run-hot-reload-check.sh` from a scratch copy with the repository root set, its own Compose project and a 2,400 s digest wait, a scratch home with the packed module and the deployed haks): `--reloads 2`: both applied (pauses 472.1 s and 471.0 s on a loaded machine), cache digests 251 of 251 and adopted state and world 87 of 87 matched in each generation, the server still running, "Hot reload check passed". `--engine-filter HotReloadPlayers --reloads 2`: both applied (pauses 254.9 s and 309.8 s), digests 253 of 253 and 87 of 87 in each generation, `HotReloadPlayers` 17 of 17 in each of the 3 generations (`total=17 passed=17 failed=0`). No digest mismatched, so nothing was rerun. The first attempt of the second check logged no boot digest in 2,400 s (the machine was running four other engine stacks; the log is kept as `reload2-players-attempt1-no-boot-digest.log`) and was repeated with a 5,400 s wait. Logs are under `evidence/head/hotreload/`
- **Client evidence** (2026-12-05, NWN client against a live server). Every scene was run at the base (`b3c1088eae`) and at the head (`28a780035b`, the same code as the branch tip at the time of the runs) with one client, the same module (packed once from this tree; nothing in this item touches `Module/`), the same deployed haks and TLK, and the same character (a copy of Agan Tarn); each side had its own stack (host entry, `SWLOR_HOT_RELOAD=true`, `SWLOR_ENVIRONMENT=test`), both run side by side. A temporary driver compiled from outside the repository (`CustomAfterMicrosoftCommonTargets`, never committed) only set up state and read it back (ranks, perks, hotbar, items, a companion record, an NPC that casts, a stealth state, a hostile that holds still or runs, the activation id and FP); every ability use, attack, step, menu click and Respawn was a real client click. Captures: `C:/Temp/mr-p5-16u5/evidence/{base,head}/client/` (frames `<side>-<scene>-<moment>.png`, the driver and chat text `<side>-<scene>.txt`, the reload logs `<side>-s15-reload-cli.log`); the driver and scene scripts are kept in `C:/Temp/mr-p5-16u5/evidence/driver` and `scenes`. Result: every scene has the same outcome at the base and at the head (the same chat lines, the same driver readouts of the activation id, busy flag, items, FP and positions); the few differences are the random hit rolls (Haymaker I, Force Leap I and Frag Grenade I missed on one side and hit on the other, Revive Beast I was interrupted at once on one side and a second try was needed on the other because a mynock missed). Nothing differed in the code under test.

  | Scene (brief number) | Evidence name | What the client showed, base and head alike |
  |---|---|---|
  | 1 Force Lightning I, standing still | `s1a-still` | "readies" line, the timing bar and the blue target telegraph for 1.5 s, the shock at the impact; the activation id is set for the whole bar and cleared at the impact |
  | 1 while stealthed | `s1b-stealth` | stealth is on at the start (driver readout), off at the cast start (the cast breaks it), the cast lands |
  | 1 an instant ability | `s1c-instant` | Force Push I (activation delay 0): no bar, "readies" and "uses" in the same second |
  | 1 with a second client nearby | not run | see below |
  | 2 Shield Wall I, concentration | `s2a-channel`, `s2b-interrupt` | the effect and its HUD icon at the click, "worn off" when the 30 s channel ends; with a real step at +5 s the channel ends at once ("ability has been interrupted") |
  | 3 Force Leap I | `s3a-leap-stays`, `s3b-leap-moves`, `s3c-leap-target-gone` | the target stays: the leap lands; the target runs 6 m during the leap (driver readout of its position): the leap still lands (a moved target does not cancel a committed impact); the target killed 0.3 s into the leap: "readies" and no "uses", no impact |
  | 4 A stance toggled off | `s4-stance-on`, `s4b-stance-off` | Fury Stance I on (cast, then the effect); the second click: "Fury Stance I deactivated.", no timing bar, no activation id left |
  | 5 Refused at completion | `s5-refused` | FP set to 0 0.6 s into the cast: "Not enough FP. (Required: 4)" at the end, nothing spent |
  | 6 Frag Grenade I, item cost | `s6a-frag`, `s6b-frag-last` | explosives 2 to 1 to 0 ("Lost Item: Explosives"); with none left the click gives "Requires Explosives." and no cast |
  | 7 A telegraphed cast whose target dodges | `s7-dodge`, `s7b-dodge-frag` | the target runs 8 m during the cast: Frag Grenade I (an area at the warned spot) "hits no targets"; Force Lightning I (a target ability) still hits its target at the base and the head alike |
  | 8 A companion's cast | `comp-land`, `comp-killed` | a revived beast casts Inferno Blast on the mynock the player attacks and the cast lands, the beast resumes its attack; with the mynock killed 0.9 s into the cast the beast finishes with no impact and goes back to following |
  | 9 Broken by a step | `s9-step` | Tame (18 s): a real click on the ground at +5 s gives "ability has been interrupted." |
  | 10 Broken by damage; Interrupting Sweep I on an NPC | `s10a-damage`, `s10b-sweep-npc` | Revive Beast I (4 s) hit by a mynock released 0.3 s into the cast: interrupted; a mynock's Rupturing Quake (telegraph ring) hit by the player's Interrupting Sweep I: "Mynock's ability has been interrupted." |
  | 11 The caster killed mid-cast | `s11-caster-dies` | killed 0.5 s into Force Lightning I: the activation id is cleared at the end of the bar with no impact; the death panel's Respawn was clicked |
  | 12 Cloud Mind I while stealthed | `s12-cloudmind-stealth` | stealth stays on through the whole activation and the cast lands (the clouded-mind line) |
  | 13 Focused Burst I during an auto-attack | `s13-burst-autoattack` | the auto-attack lines stop for the channel (6 shots) and resume after it |
  | 14 An NPC cast | `s14-npc-clip` | an Outlaw casts Covering Strike I on the player (telegraph, "readies", "uses", the effect), its attacks resume; the Outlaw's gear was not read back (the gap scenes below do) |
  | 14 The NPC authored-clip branch (gap run, below) | `s14a-no-shield`, `s14b-sword-shield`, `s14c-twin-pistols`, `s14d-rending-strike`, `s14e-clip-stationary`, `s14f-no-shield-stationary` | a fresh `looter_1` whose hands the driver strips and fills (`CreateItemOnObject`, then `AssignCommand(npc, ActionEquipItem)`, then the slots read back) casts at the player. Sword only: `IsCompatible` false, `ActivationClip` null, `ActivationType` Invalid, "no clip" branch, the cast lands and the creature keeps its pose (`s14f`). Sword and shield: true, clip set, `PointForward`, "clip and not a PC" branch, the cast lands and the creature plays the clip (`s14e`: shield raised at +0.8 s and +1.3 s, rest pose at +0.3 s and +2.0 s). Twin pistols (`b_pistol` and `twp_companion`), Focused Burst I: true, clip set, the 1.4 s activation id then 3 shots. Sword only, Rending Strike I: true, clip set |
  | 1 The next-cast delay reduction (gap run, below) | `s2-delay-reduction`, `s2b-delay-reduction-80` | Force Lightning I clicked twice (hotbar, then the target); the driver arms the reduction after the first cast starts. First bar 1.56 and 1.64 s (base, head), second 1.34 and 0.99 s at 50 percent, and 0.33 and 0.32 s at 80 percent; the armed stats read back before the second cast and are consumed after it |
  | 15 A real hot reload mid-cast | `s15-reload`, `s15b-next-cast` | Tame running, `SWLOR.CLI --reload` applied (pause 240 s and 257 s at the base, 197 s at the head on a machine running other stacks), the driver re-armed, the caster has no activation and is not busy ("ability has been interrupted" shows when the new generation runs), and the next Force Lightning I lands |
  | 16 The cast animation branches | see below | |

  Scene 16, read from the code and checked with the driver's read-only `animbranch` over all 752 feats the ability definitions name: native animation (a Frag Grenade I cast, scenes 6 and 7); queued authored clip (Focused Burst I, scene 13); immediate authored gesture without fitting the cast window (Force Push I scene 1, Fury Stance I scene 4, Revive Beast I scene 10); immediate gesture fitted to the cast window (Haymaker I, `s16-immediate-fit`); the gesture fallback (Gambler Stance I with twin pistols in hand, `s16-gesture-fallback`). Not reached by any ability in this catalog, so by no client action: the immediate gesture with a zero window (`ReleaseForNativePlayback`: the only two fitted abilities, Haymaker I and Perfect Form I, have a 2 s delay) and the replacement-name branch (no ability definition sets the source and replacement names, and the binding data skip an ability that has them); the transcript and `AbilityCastPresentationServiceTests` run both. Force Lightning I and Cloud Mind I take no cast animation (their activation type is Invalid, so the nested function is never called).

  **Gap run (2026-12-05): scene 14's NPC clip branch and the next-cast delay reduction.** Same procedure as the scenes above (base `b3c1088eae`, head `d2232bc2bd`, the same module packed from the head tree, the deployed haks and TLK, a copy of Agan Tarn, one stack per side, run side by side, each ability use a real client click, frames from a capture loop in the client container), with a driver rebuilt for the run (new read-only or set-up commands: `npcnew`, `npcstrip`, `npcequip`, `npcattack`, `npcslots`, `npcclip`, `npccastlast`, `npcwatch`, `armdelay`, `delaystate`, `castwatch`; hot reloaded into the running servers). Captures: `C:/Temp/mr-p5-16u5/evidence/{base,head}/gaps/` (frames `<side>-<scene>-<moment>.png`, driver and chat text `<side>-<scene>.txt`; `t03` to `t30` are tenths of a second after the NPC cast, `cast1-bar`, `cast1-end`, `cast2-bar`, `cast2-end` are the player's two casts; `cmp-both-sides-*.png` put base over head).
  - **Scene 14, the NPC clip branch** (`ResolveImpact`'s "clip and not a PC" test, `AbilityAnimationBinding.ActivationClip(ability, creature) != null && !GetIsPC(creature)`): read back at both sides with the same text. Covering Strike I (`WeaponAndShield`): sword only `compatible=False ActivationClip=null ActivationType=Invalid`; sword and Argos Shield `compatible=True ActivationClip=set ActivationType=PointForward`. Focused Burst I (`TwinPistol`): `b_pistol` and `twp_companion` `compatible=True ActivationClip=set`; the NPC's activation id lasts 1.4 s, then 3 "uses" lines. Rending Strike I (`OneHandedWithOffHand`): sword only `compatible=True ActivationClip=set`. Frames: the shielded NPC raises its shield and strikes during the cast and returns to rest; the sword-only NPC does not move (`cmp-both-sides-s14e-clip-stationary.png` against `cmp-both-sides-s14f-no-shield-stationary.png`). One thing the scenes do not show: after a driver-made cast neither branch resumed an attack in 14 s at either side (`npcwatch`: `action=Invalid attackTarget=-` and no "attacks" line, while the same creature attacked before the cast), so the delayed `ResumeAttackAfterDelay`'s effect is not visible; the outcome is the same at the base and the head. Shield Wall I and Savage Cleave I were not cast by an NPC (their requirements are the ones read back above).
  - **Next-cast delay reduction** (`CalculateActivationDelay` through `ConsumeNextAbilityDelayReductionPercent`): no player source can be forced by a click (the sources are chance-based reactions to damage taken or a critical hit of Dead Man's Hand, which only reduces weapon abilities), so the driver armed it as a real source does (`TemporaryStatModifier.Replace` of `NextAttackNoDelay` = the Force skill and of `NextAttackDelayReductionPercent`, grouped on `NextAttackNoDelay`), 5 s after the first cast started. Force Lightning I clicked twice: base first bar 1.56 s, second 1.34 s at 50 percent; head 1.64 s and 0.99 s at 50 percent (the server was running four other stacks; a 50 percent cut should read 0.75 s, so these two bars carry load jitter); at 80 percent base 1.56 s then 0.33 s, head 1.53 s then 0.32 s. `delaystate` before the first cast `0/0`, before the second `NextAttackNoDelay=5 NextAttackDelayReductionPercent=50` (80), after it `0/0`: consumed by the second cast. The second bar is shorter than the first in all four pairs.

  **Not done.** (1) Scene 1 with a second client nearby (the nearby-player messages and the cast sound for a second player): it needs a second character, a `client2` service and the owner's key file in its `profile2` folder, which the owner places after being told the path; this run could not wait for that reply, so it is unverified and `AbilityImpactRunService.PlayAbilitySound`'s walk over nearby players is covered by unit tests only. (2) `CommitActivation`'s synchronous-interruption branch: unreachable by a client, as the brief accepted. The gap run did not reach the other delay sources (the `WeaponAttackNoDelay` stat of Dead Man's Hand and limited haste) or the fixed-delay skip with an NPC.

  | Changed method | Scenes that reached it (checked against the runs) |
  |---|---|
  | `AbilityCastStartService.ActivateAbility`, `CalculateActivationDelay` | every scene; the delay branches: a fixed delay (Shield Wall I scene 2, Focused Burst I scene 13), a computed delay (Force Lightning I scene 1, Frag Grenade I scene 6), an instant ability (Force Push I scene 1); the next-cast reduction branch: the gap run (Force Lightning I, second bar shorter after the driver armed the reduction) |
  | `AbilityCastPresentationService.ProcessAnimationAndVisualEffects` | 1, 6, 7, 8, 12, 14, 16 |
  | `AbilityCastPresentationService.PlayActivationAnimation` (nested) | native: 6 and 7 (not 1: Force Lightning I has no cast animation); queued clip: 13; immediate gesture: 1 (Force Push I), 4, 10, 16 (fitted); gesture fallback: 16; not the zero-window and replacement-name branches |
  | `AbilityCastCommitService.CommitActivation` | 1, 2 (the channel branch), 4 (the toggle-off branch), 8; not the synchronous-interruption branch |
  | `AbilityCastCompletionService.CompleteActivation` | 1; 2 (channel end); 5 (denied); 8 (the companion check, authorized and not); 9, 10 and 2 (the already-interrupted marker); 11 (the caster died) |
  | `AbilityCastImpactService.ResolveActivationImpact`, `ResolveImpact`, `CancelActivation` | 1 (no impact delay); 3 (the delayed impact landing, the target moved, the target gone); 8; the NPC-with-clip branch of `ResolveImpact` and its sibling without a clip: the gap run (scene 14: Covering Strike I with and without a shield, Focused Burst I, Rending Strike I, each with the creature's gear and `ActivationClip` read back) |
  | `AbilityImpactRunService.PlayAbilitySound`, `ExecuteAbilityImpact` | 1, 2 (the channel's impact at the commit), 8, 12 (a hidden caster: no casting effect); not the nearby-player walk with a second client |
  | `AbilityInterruptionService.CheckForActivationInterruption` | 1 (standing still: the check repeats over the bar), 9 (a step), 2 (a step during a channel) |
  | `AbilityImpactStore.SuppressesAutoAttacks`, `CombatAttackActionService.AttackObject` | 13 (the true branch: the auto-attack lines stop for the channel and resume); every auto-attack of scenes 8, 10 and 13 (the false branch) |
  | `UsePerkFeat.TryUseAbility` (its last call) | every scene |
- **Coverage.** The first coverage run of `SWLOR.Game.Server.Tests`, before the new unit tests, measured `Domain/Abilities` at 94.88% (4,895 of 5,159 lines, floor 95%) and `Domain/Combat` at 96.2%: the 69 lines of the new parts that only engine tests reach (the animation branches, the denial and companion cancellations, the ends of the delayed impact, the sound walk, the movement check) were the gap. With the 82 new unit tests (the full run): `Domain/Abilities` 96.2% (4,961 of 5,159), `Domain/Combat` 96.3% (15,762 of 16,365), `Feature` 71.1%; no area below its floor (the floor table has no BELOW or NOT MEASURED line). `CoverageFloors.json` is unchanged.
