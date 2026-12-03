# Maintainability Refactor: Static Helpers and Logic Types off the Lookup (P5-12 map)

The plan for taking `Domain/`, `Core/`, `Native/` and `NativeSinks/` off the static service lookup (`Composition/GameServices`, `FacadeAccessor`):
P5-12 in [MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) (Items), applying the P5-13 design
([MaintainabilityRefactorContentInjection.md](MaintainabilityRefactorContentInjection.md), "Domain code (P5-12)", "Cycles" and "Changes this design
asks of other items"). Status lives in [MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-12). The format follows the
[Character and Companions split](MaintainabilityRefactorCharacterCompanionsSplit.md). The neighbouring maps are the
[native hooks map](MaintainabilityRefactorNativeHooks.md) (P5-16b, which owns `Native/` and `NativeSinks/` until P5-16b14) and the
[logic-to-content map](MaintainabilityRefactorLogicToContent.md) (P5-2, whose P5-2o is still to land). This file goes away at cutover.

Measured on `feature/maintainability-refactor` at `70b55afca8` (2026-12-02, after P5-2p) with `wc -l`, the Phase 5 baselines
(`StaticLookups.txt`, `StaticState.txt`, `UpwardEdges.txt`, `ServicesPerType.txt`, `LargeTypes.txt`, `LogicToContent.txt`, `DomainCycles.txt`), a
scan of member spans (strings and comments blanked, brace matching), a name search of every project for callers, and a scan of the container's
constructor graph (`ServiceRegistrations`, `ContentRegistrations` and `NativeSinkRegistrations` with their aliases, plain parameters only, as
`LazyDependencyCycleTests` reads them). Caller counts are files that name the type, so they are an upper bound (a nested type named `Entry` inflates
`AnimationPreviewCatalog`'s). Service counts per caller are constructor services; projected counts are about 10% and each PR re-measures. Master
facts come from `origin/master` at `e56baac1cc`. Nothing was built for the measurements; the architecture tests were run once at the end to show
this guide changes no baseline.

The design's counts are older (79 `Domain` files, 30 helpers, 33 rule objects, 26 creation sites, 22 saved-character objects, 7 `Native` classes).
Since then P5-1e, P5-2 and P5-11d moved content helpers into `Domain`, and P5-16b took the lookups out of most of `Native/`. Today's numbers are
below; where they differ from the design, these are the ones to use.

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. Five shapes, by what the type is.**
  - *Service*: a static helper that still reaches a service becomes `<Name>Service : I<Name>Service` (DependencyInjection.md, "The pattern").
  - *Static*: a helper whose only service calls are one-line forwards to a pure rule (D3) stays a static class, off the lookup.
  - *Data plus checker*: a rule object (requirement, objective, prerequisite, reward, `QuestDetail`) keeps its values; its checks move to a
    checker in the owning service (design, "Made service-free instead").
  - *Private collaborator*: an object a service creates for its own work (world, lifecycle, scope, profile, `AIContext`) takes the services its
    creator passes (design, decision 1).
  - *Singleton*: a `Native/` hook-install class becomes a container-built sealed class under its own name; `ManagedEntryDepth` is bound at
    composition (D16, D17).
- **D2. A helper that becomes a service.** The class `Domain.<D>.<Name>` becomes `Domain.<D>.<Name>Service` in `Domain/<D>/<Name>Service.cs` (the old
  file is deleted) behind `I<Name>Service` in `Domain/<D>/I<Name>Service.cs`, one line in `Composition/ServiceRegistrations.cs` (in its domain's
  group), the temporary property `public static I<Name>Service <Name> => FacadeAccessor.Resolve<I<Name>Service>();` in
  `Composition/GameServices.<D>.cs`, an entry in `SWLOR.Architecture.Tests/ConvertedServices.json` and in its domain's `services` list in
  `DomainMap.json`, both sorted. The class name changes because a type and an imported static property of one name in scope is error CS0229
  (MaintainabilityRefactorFacadeRemoval.md, "Access pattern"); the property keeps the old name so unconverted callers keep their text until C11.
- **D3. Pure redirects.** A lookup whose member is exactly a one-line forward to a public static member of a pure rule class, with the same
  arguments, is replaced by that call (P5-10 D6, and the design's `CreatureStatusEffect` line). The forwards that qualify, all non-virtual:
  `IStatService.AggregateStatAdjustment`, `GetStatTypeAggregation`, `GetStatTypeCategory`, `GetStatTypeDeflectionSource`,
  `GetGrantedDeflectionStatType`, `IsBeneficialStatAdjustment` (to `StatRules`); `ICombatRatingService.GetAttack`, `GetAccuracy`, `GetEvasion`,
  `CalculateDefense` (to `StatRules`); `ISkillXPService.GetDeltaXP` (to `SkillXPChart`); `IResistanceService.DecodeItemPropertyCostTableValue` and
  `EncodeItemPropertyCostTableValue` (to `ResistanceRules`). Nothing else counts as pure: a member that reads instance state (`Item.IsAttackWeaponType`,
  `Resistance.IsValidResistanceType`, `CombatDamageCatalog.GetDefenseDamageTypes`) is a real dependency.
- **D4. Which members become instance members.** A member that reaches a service (directly, or through another member of its class, solved to a
  fixed point) or that reads or writes static state becomes an instance member of `I<Name>Service`; its callers keep their text through the property
  or take the interface (D5). Every other member stays `static` on `<Name>Service`: `const` fields (DependencyInjection.md: callers name the class),
  pure methods and immutable tables. Their callers respell the receiver `<Name>.` to `<Name>Service.`. Pure members stay static because CombatSim,
  CraftSim, the Toolset and many unit tests call them with no container (CraftSim alone has 22 files on `CraftRankMilestones`), and because a
  container-built caller of a pure member then needs no new dependency. Precedent: P5-16b's static members on parts
  (`CombatOffHandCycleService.CompanionDelaySeconds`, `CombatSwingAnimationService.CalculateSwingDuration`).
- **D5. Callers.**
  - Every container-built caller (service, part, content singleton, native sink or hook class) of an instance member takes `I<Name>Service`
    through its constructor in the same PR: a service as `private readonly I<Name>Service _<camelName>;` with the call `_<camelName>.X(...)`, a
    content singleton as `private I<Name>Service <Name> { get; }` with the call text unchanged. A registered class never uses `GameServices`
    (`ConvertedServicesTests`).
  - A `Domain/` or `Core/` static class that calls an instance member would gain a lookup, so it converts in the same PR (it joins the PR's
    scope; the joiners are named per PR).
  - Content not converted yet keeps its text through the temporary property; its `StaticLookups.txt` line grows by the calls that were static
    calls before, and the PR lists each line (precedent: P5-16b, `TwinPistolCombatLifecycle.cs` 16 -> 19).
  - Unit tests: a fixture with a container declares a property of the same name read from it
    (`private IWeaponDamageService WeaponDamage => _container.Get<IWeaponDamageService>();`, owner decision 9), so a test gains no `GameServices`
    use; a fixture without one builds the service with fakes. Engine tests keep their text through the property (the global import), their lines
    grow and C9 converts them (P5-16b D10 did the same).
- **D6. The sync keeps master's callers compiling.** Each converted helper gets a `tools/Refactor/RemovedFacades.json` entry (sorted): `facade` is
  the master type relative to `SWLOR.Game.Server.Service` (`CombatService.WeaponDamage`) or the bare name for a type master keeps outside
  `Service/` (`TemporaryHitPointEffects`); `constants` lists every member that stays static, with `<Name>Service`'s full name as owner (the tool
  rewrites the receiver of any listed member name, methods included). `Apply-FacadeRemoval.ps1 -Check` is clean after each PR. A fold (D8) lists
  the moved members under `members` with the new owner property.
- **D7. Homes follow the domain order.** A new service sits in the domain of the helper, except `EquipmentPredicates`, which moves up to Combat
  (it names two Combat services and every caller is Combat or content; P5-16b D3's rule: the lowest domain at or above what the code names). No
  upward edge is added. Each upward reference the converted code makes today is removed by a lower-owned port (P5-15a precedent) and the
  `UpwardEdges.txt` line goes: `EquipmentPredicates` (Items -> Combat), `KeyItemIcon` (Items -> Companions, Items -> World),
  `PerkRequirementBeastRole` (Character -> Companions), `PerkRequirementQuest` (Character -> Quests), `QuestRewards` and `GuildTaskXpReward`
  (Quests -> Economy), `StructureChangedAction` (World -> Space), `EquipmentStatTotals` (Character -> Combat, Character -> Items).
- **D8. Folds.** A helper folds into an existing service instead of becoming one when that service already wraps it or is its only container-built
  caller's dependency, so no caller gains a dependency:
  - `CombatAreaPulses.ApplyCombatPulse` (a 33-line forward to `Ability.ApplyTelegraphedCombatImpact`) into `AbilityService` (933 -> about 966 lines);
    `TrapsService` already holds `IAbilityService`.
  - `EquippedItemAppearance` into the adapter `ItemAppearanceRefreshService`, and `HelmetModelRenderer.SetHeadScale`'s adapter `HeadScaleAppearance`
    into `HelmetModelRendererService` (P5-2's "Adapter services" risk names both).
  - `PistolAnimationRemap` (arriving in `Domain.Combat` with P5-2o) into the adapter `PistolAnimationService`.
  - `QuestContractFactory` becomes a private collaborator of its one container-built caller, `QuestContractBoardService` (D12), and
    `StructureChangedAction` a service that registers its actions with its one caller, `PropertyCatalogService` ("Cycles"); neither caller gains a
    dependency.
  A fold keeps the old name as a temporary `GameServices` property returning the host's interface where content calls it, with one reasoned
  line in the allow-list of `ConvertedServiceContainerTests.GameServices_has_a_property_for_each_class_static_code_reaches_and_nothing_else`.
- **D9. No caller over the limits.** Each PR keeps every type at or under 10 services and 1,000 lines and no method over 150. Where making a hidden
  dependency explicit would push a caller over, the PR names the part that takes the overflow ("Limits and overflow parts"). No
  `ServicesPerType.txt` or `LargeTypes.txt` line is added.
- **D10. No construction cycle, no deferred resolution.** No `Lazy<>`, `Func<>`, `IServiceProvider` or late lookup is added. The six loops the
  conversion exposes are broken by the named hand steps of "Cycles" (a moved member, a supply-rule-3 registration, or a private collaborator).
- **D11. Rule objects become data; the checks move to checkers.** The family interface keeps only its data members; the behaviour members leave it.
  Each rule type keeps its constructor (so the 611 builder creations in content do not change) and exposes the values the checker reads as public
  get-only properties. The checker is a method set on the owning service or a part of it, taking the rule first
  (`string CheckRequirements(IPerkRequirement requirement, uint player)`), dispatching with a `switch` on the concrete type; each case body is the old
  method body, token-identical except that the rule's fields gain the receiver `requirement.` and lookups become injected fields. The `default` arm
  throws `ArgumentOutOfRangeException` with the type name. A family whose types need services in a higher domain gets a lower-owned check port that
  the higher domain registers at boot (supply rule 3, the `IMusicReplacedListener` precedent of P5-15b). Test doubles that implemented a family
  interface become fakes of the checker's interface. The one content implementation, `EshanDailySupplyPrerequisite`, moves into `Domain.Quests`
  under its own name (type move, `DomainOrderTypeMoves.json`), so the checker never names content.
- **D12. Collaborators take what their creator passes.** A type a service creates with `new` takes, as leading constructor parameters, the
  services its body used through the lookup, passed by the creator from its own fields (design, decision 1; the guard allows "a creator passing
  its own services to a private collaborator"). A creator that lacks one gains it (counted in D9). Static accessors that read a collaborator
  through the lookup (`NwnCraftSessionWorld.Instance`, `NwnQuickCraftWorld.Instance`, `NwnProspectingWorld.Instance`, `NwnScavengeWorld.Instance`)
  are deleted; their callers read the creator's property (`ICraftService.SessionWorld`), taking the creator through their constructor.
  A static reader of a table a service holds (`WeaponImpactProfile.Get`) is replaced at its call lines by a read of that table's holder.
- **D13. Saved-character file objects become data with a Foundation service.** As P5-2j decided: `StoredObjectData` splits into a Foundation
  reader and writer (the 473-line core) and a content class holding the nine migration partials; the record effects and the cache warm-up reach
  content through Foundation-owned ports (`ISavedEquipmentStatEffects`, `ISavedCharacterCacheWarmup`) that the two content classes implement.
- **D14. Moved code stays verbatim** except the named rewrites: receivers (a property or a static class becomes an injected field, a static member
  is respelled `<Name>Service.`, a rule field gains `requirement.`), `static` dropped where a member becomes instance, the D3 redirects, the
  `IsSingleWeaponType` move, the folds, the overflow cuts and the cycle steps. Every moved body is compared token by token ("Tests").
- **D15. Handlers move onto the instance and keep their events and positions.** A `[NWNEventHandler]` on a converted helper becomes a public
  parameterless instance method of the service; its `Core/ScriptHandlerOrder.txt` line is renamed in place and `tools/Refactor/HandlerRenames.txt`
  gains (or updates) the line `<master full name> <branch full name>`. The boot and session classification snapshots follow.
- **D16. `Native/` hook installs become singletons under their own names.** The 18 hook files whose install handler reads
  `Composition/NativeHookAccess.Hooks` become `public sealed (unsafe) class` registered as themselves in `Composition/NativeSinkRegistrations.cs`,
  taking `IHookControl` through their constructor; the install becomes an instance method of the same name, so the manifest line and the
  `SWLOR.Game.Server.Native.<HookFile>` rule of `NativeSinkBindingTests` hold. Every other member keeps `static` and its text (glue, labels,
  counters), so no caller changes and no state moves. `NativeHookAccess` is deleted with the last one, which C11 needs before it deletes
  `FacadeAccessor`.
- **D17. `ManagedEntryDepth` is bound at composition.** It runs on the unmanaged entry points (`NativeInteropManager`'s `UnmanagedCallersOnly`
  callbacks exist before the container on the native entry), so it cannot take a constructor. The composition step that binds the native sinks
  (`BindNativeSinks`, both entries) also binds the container's `ICombatRecordingState` into it (`internal static void Bind(ICombatRecordingState)`),
  and `GameGeneration.DisposeAsync` unbinds it, as for the sinks (P5-16b D2). `Enter()` reads the bound state instead of the property. No entry
  point can run before the binding (the engine calls back only after `Bootstrap` returns), so behaviour is unchanged. The static field dies with its
  build (HotReload.md rule 7). `StaticState.txt` `Core.ManagedEntryDepth` goes 1 -> 2; the line already waits for the owner's P5-0
  classification, and the reason is the same.
- **D18. Made-content bases stay with their waves.** `StatusEffectBase` (11 uses) waits for C7, which moves its recorder calls into
  `StatusEffectService`; `GuiViewModelBase` (4) for C3, which gives it `IGuiService` through its constructor. P5-12 takes the two builders the
  design gave to other items and left undone: `GuiWindowBuilder` records its element events on the constructed window and `GuiService` registers
  them when it caches the window (design, P5-11's line), and `SpaceObjectBuilder` leaves its two `Space` checks to the space service (after P5-6).
- **D19. Engine-test files on `Native/` statics.** 17 engine-test files call `Native/` statics today. Those that call a member P5-16b moves
  (the twin pistol, dual-wield, double weapon, Power Glove katar and paired ranged tests) switch to the four temporary properties of that map's
  D10 in the P5-16b PR that moves each member, and P5-14 removes the properties; the rest call glue that stays static (`AppliedEffects`, the client
  JSON counters, `LegacyItemProperties.ConvertedVariable`, `PlayerSlotAssignment`, `ReadAnimationReplacements`, `HasQueuedAttack`). P5-12 converts
  none of them, and D16 changes no static member they call. The design's "16 engine-test files that call `Native/` singletons" therefore leave
  P5-12: the singletons they would have called became P5-16b's Combat parts.
- **D20. Order.** P5-12 starts after this map merges. A PR runs only when no in-flight item owns a file it edits ("Order"): P5-16b7 to b14 own
  `Native/`, `NativeSinks/OnAIActionAttackObjectSink.cs` and the Combat parts they create or edit; P5-2o owns `PistolAnimationRemap`,
  `TwinPistolEquipmentValidation`, `NamedAnimationService.cs`, `AbilityActivationService.cs`, `AbilityService.cs` and `Native/LegacyItemProperties.cs`;
  P5-16 owns `UsePerkFeat.cs` (its split is the open part); P5-6 owns `SpaceService.cs`; P5-9 owns `ItemService.cs`.

## What the code is

The lookup in scope: `Domain/` 94 files (13,245 lines, 588 uses), `Core/` 1 (`ManagedEntryDepth`, 33 lines, 2), `Composition/NativeHookAccess` (17
lines, 1 `FacadeAccessor` use, read by 18 `Native/` hook installs), `Native/` 14 files (2,304 lines, 141 uses) and `NativeSinks/` 1 (923 lines, 29).

| Kind | Files | Lines | Uses | Caller files (server, unit tests, engine tests, other) | Shape |
|---|--:|--:|--:|---|---|
| Static helpers that become services | 36 | 5,287 | 260 | 345, 147, 83, 108 | service, fold or collaborator |
| Static helpers made service-free | 7 | 428 | 19 | 11, 18, 0, 19 | static |
| Rule objects (35 types) | 26 | 2,112 | 162 | 115, 205, 24, 19 | data plus checker |
| Collaborators | 17 | 2,978 | 111 | 75, 97, 14, 5 | private collaborator |
| Saved-character file objects | 3 | 776 | 10 | 13, 7, 2, 0 | data plus Foundation service |
| Made-content bases and builders | 5 | 1,664 | 26 | 1,110, 186, 18, 12 | C7, C3, P5-12 |
| `Core`, `Composition` | 2 | 50 | 3 | 24, 5, 0, 1 | bound, deleted |
| `Native/`, `NativeSinks/` with lookups | 15 | 3,227 | 170 | - | P5-16b (b7 to b14) |

**Joiners.** Static `Domain/` classes with no lookup today that call an instance member of a converted helper; each converts in its helper's PR (D5):
`TintMapModelResolver` (599 lines), `TintMapColorResolver` (375), `ArmorPartAppearance` (167), `NeckAppearance` (47), `RobeAppearance` (40),
`NeckAppearanceSerializationHook` (59, static hook of P5-16b4), `PlayerFileCheckpointHook` (130, static hook of P5-16b4); the collaborators
`DroidControllerReader` (221), `CraftSessionLifecycle` (485) and `IncubationProjection` (251) take what their creators pass. P5-2o adds
`PistolAnimationRemap` (380 lines, 5 handlers) and `TwinPistolEquipmentErrors` to `Domain.Combat`, still on the lookup (P5-2 settled question 4).

### Static helpers

Services named in the "Uses" column are the `GameServices` properties after D3. "Inst" and "Static" count the public members of D4. "Into" lists
the container-built callers that take the service (service count now -> after); "Respell" the files whose static calls change receiver.

| Helper (domain) | Lines | Uses | Services | Inst | Static | Into | Respell | Master file | PR |
|---|--:|--:|---|--:|--:|---|--:|---|---|
| `AnimationPreviewCatalog` (Abilities) | 134 | 6 | AbilityCatalog, Authorization, NamedAnimation, Perk | 5 | 8 | - | 7 | `Service/AnimationService/AnimationPreviewCatalog.cs` | d1 |
| `CombatAreaPulses` (Abilities) | 152 | 2 | Ability | 1 (fold, D8) | 5 | `TrapsService` none (holds `IAbilityService`) | 7 | `Feature/AbilityDefinition/CombatAreaPulses.cs` | c |
| `DMActions` (Administration) | 112 | 4 | DB, Gui | 1 + 4 handlers | 2 | - | 4 | `Feature/DMActions.cs` | d1 |
| `PlayerTemporaryEffects` (Character) | 124 | 6 | CraftStyleEffects (`ICraftStyleRestore`), CreatureStat, DB, HeadScaleAppearance | 3 + 2 handlers | 0 | `DeathService` (overflow) | 3 | `Feature/PlayerTemporaryEffects.cs` | e |
| `RobeModelRenderer` (Character) | 15 | 2 | AppearanceRenderState | 3 | 0 | `AppearanceTintEditorService` 2 -> 3, `TintMapApplyService` | 0 | `Feature/AppearanceDefinition/TintMap/RobeModelRenderer.cs` | k |
| `TemporaryHitPointEffects` (Character) | 655 | 15 | `ITemporaryHitPointRecording`, `ICharacterRecording`, StatusEffect | 10 | 12 | `CreatureStatService` 5 -> 6, `StatusEffectService` (cycle), `CombatAbilityCostEffectsService` 8 -> 9, `CombatAbilityWeaponActivationService` (overflow), `CombatDamageTakenEffectsService` (overflow), `CombatDamageTakenService` 8 -> 9, `WeaponAbilityFriendlyTargets` 5 -> 6 | 27 | `Feature/AbilityDefinition/TemporaryHitPointEffects.cs` | m |
| `AbilityEffectScaling` (Combat) | 174 | 10 | CombatAbilityMagnitude, CombatResources, TemporaryHitPointEffects | 8 | 4 | `CombatDamageTakenEffectsService` (overflow), `CombatDamageTakenService` 9 -> 10 | 14 | `Feature/AbilityDefinition/AbilityEffectScaling.cs` | m |
| `AbilityTargeting` (Combat) | 213 | 3 | `IPartyRoster` | 2 | 4 | `CombatAbilityDefenseEffectsService` 7 -> 8, `CombatAbilityStatusAppliedService` 8 -> 9, `CombatAbilityWeaponActivationService` (overflow), `CombatDamageTakenEffectsService` (overflow) | 53 | `Feature/AbilityDefinition/AbilityTargeting.cs` | n |
| `LeadershipCommandScaling` (Combat) | 38 | 4 | Stat | 3 | 0 | `CombatAbilityStatusAppliedService` 9 -> 10 | 0 | branch only (P5-2h) | n |
| `LightsaberAudio` (Combat) | 154 | 3 | Stealth | 2 handlers | 3 | - (`StealthService` calls statics only) | 3 | `Feature/LightsaberAudio.cs` | d1 |
| `ReviveRules` (Combat) | 176 | 13 | CombatActivity, PartyRoster, PvpCombat, ReviveHistory | 5 | 10 | `DeathService` (overflow), `BeastEventService` 7 -> 8 | 4 | `Feature/AbilityDefinition/ReviveRules.cs` | e |
| `WeaponAttackTiming` (Combat) | 70 | 13 | CombatAttackTiming, CombatQueries, Skill, StatusEffect, StatusEffectCombatEvent, EquipmentPredicates | 4 | 0 | `CharacterSheetWeaponTiming` 4 -> 6 (with predicates), the attack parts of P5-16b7/b8 (re-measured) | 0 | `Service/CombatService/WeaponAttackTiming.cs` | o |
| `WeaponDamage` (Combat) | 123 | 10 | CompanionQuery, Item, PowerGloveEquipment, Stat, EquipmentPredicates | 5 | 6 | `AbilityImpactLifecycleService` (overflow), `CombatQueriesService` 8 -> 9, `MeleeTechniqueService` 7 -> 8, `CharacterSheetDamageEstimate` 8 -> 9, `CharacterSheetDamageRows` 3 -> 5 (with predicates), the damage roll parts of P5-16b10/b11 | 16 | `Service/CombatService/WeaponDamage.cs` | o |
| `BeastResistanceCalculator` (Companions) | 207 | 8 | CombatDamageCatalog, Resistance | 7 | 8 | `BeastIncubationService` 8 -> 9, `IncubatorJobService` 6 -> 7 | 7 | `Service/BeastMasteryService/BeastResistanceCalculator.cs` | d2 |
| `BeastStableCapacity` (Companions) | 47 | 3 | DB, Perk | 1 | 4 | - | 2 | `Service/BeastMasteryService/BeastStableCapacity.cs` | d2 |
| `DroidInstructions` (Companions) | 91 | 5 | Perk | 5 | 0 | `DroidControllerReader` (collaborator) | 0 | `Service/DroidService/DroidInstructions.cs` | d2 |
| `EquippedItemAppearance` (Companions) | 313 | 5 | Droid, TintMapApply | 3 (fold, D8) | 1 | `TintMapApplyService` (cycle), `TintMapService` 4 -> 5, `AppearanceColorService` 4 -> 5, `AppearancePartEditService` 3 -> 4, `AppearancePartListService` (overflow) | 20 | `Feature/AppearanceDefinition/ItemAppearance/EquippedItemAppearance.cs` | l |
| `HelmetModelRenderer` (Companions) | 238 | 9 | AppearanceRenderState | 3 | 9 | `TintMapApplyService`, `AppearanceSettingsService` 3 -> 4, the Space part (after P5-6, through `IHeadScaleAppearance`) | 8 | `Feature/AppearanceDefinition/TintMap/HelmetModelRenderer.cs` | k |
| `NeckModelRenderer` (Companions) | 80 | 6 | AppearanceRenderState | 3 | 0 | `TintMapApplyService` | 0 | `Feature/AppearanceDefinition/TintMap/NeckModelRenderer.cs` | k |
| `PartSkinModelRenderer` (Companions) | 72 | 8 | AppearanceRenderState | 2 | 1 | `TintMapApplyService` | 2 | `Feature/AppearanceDefinition/TintMap/PartSkinModelRenderer.cs` | k |
| `ShoulderModelRenderer` (Companions) | 86 | 7 | AppearanceRenderState | 3 | 0 | `TintMapApplyService` | 0 | `Feature/AppearanceDefinition/TintMap/ShoulderModelRenderer.cs` | k |
| `TintMapMaterialRegistry` (Companions) | 91 | 5 | TintMapState | 4 | 5 | `TintMapItemColorService` 4 -> 5 | 23 (6 in the Toolset) | `Feature/AppearanceDefinition/TintMap/TintMapMaterialRegistry.cs` | k |
| `CraftRankMilestones` (Crafting) | 169 | 6 | Skill | 12 | 21 | `CraftDeviceService` 5 -> 6, `CraftService` 6 -> 7, `DroidAssemblyStatsService` 1 -> 2 | 49 (22 in CraftSim) | `Service/CraftService/CraftRankMilestones.cs` | f1 |
| `CircuitStyles` (Crafting) | 127 | 10 | CraftStyleEffects, Perk, StatusEffect, StatusEffectApplication | 5 | 8 | - | 12 | `Service/CraftService/Minigame/Circuit/CircuitStyles.cs` | f1 |
| `ForgeStyles` (Crafting) | 158 | 10 | the same | 5 | 9 | - | 13 | `Service/CraftService/Minigame/Forge/ForgeStyles.cs` | f1 |
| `GatheringStyles` (Crafting) | 149 | 10 | the same | 5 | 11 | - | 18 | `Service/CraftService/Minigame/Gathering/GatheringStyles.cs` | f1 |
| `CraftEnhancementReader` (Crafting) | 57 | 3 | CraftEnhancementProperty | 1 | 0 | `NwnCraftSessionWorld` (collaborator) | 0 | `Service/CraftService/Minigame/CraftEnhancementReader.cs` | f2 |
| `CraftMinigameXp` (Crafting) | 89 | 3 | Craft, CraftMinigameRouting | 1 | 7 | `CraftSessionLifecycle` (collaborator) | 37 (21 in CraftSim) | `Service/CraftService/Minigame/CraftMinigameXp.cs` | f2 |
| `AIScore` (Creatures) | 154 | 7 | Enmity, StatusEffect, StatusEffectCatalog | 4 | 7 | - | 7 | `Service/AIService/AIScore.cs` | d2 |
| `AITarget` (Creatures) | 144 | 4 | Enmity, Stealth | 3 | 6 | `AIActionService` 9 -> 10 | 14 | `Service/AIService/AITarget.cs` | d2 |
| `ServerRestart` (Gameplay) | 26 | 2 | StatusEffectSession | 1 + state | 0 | `DroidDespawnService` 5 -> 6 | 0 | `Service/ServerRestart.cs` | d1 |
| `EquipmentPredicates` (Items -> Combat) | 131 | 23 | Item, PowerGloveEquipment, TwinPistolEquipment | 18 (with `IsSingleWeaponType`) | 1 | `CombatAttackTimingService` 8 -> 9, `CombatOffHandCycleService` (overflow), `PairedRangedTraitsService` 8 -> 9, `TwinPistolMasteryService` 3 -> 4, `CharacterSheetDamageRows`, `CharacterSheetWeaponTiming`, the attack parts | 3 | `Service/PerkService/EquipmentPredicates.cs` | o |
| `KeyItemIcon` (Items) | 153 | 3 | IncubationFieldNote, Music (both through Items ports, D7) | 1 | 23 | - | 3 | `Service/KeyItemService/KeyItemIcon.cs` | d1 |
| `QuestContractFactory` (Quests) | 114 | 8 | DB, Item, QuestContractBoard | 1 (collaborator) | 1 | `QuestContractBoardService` (cycle) | 0 | `Service/QuestContractService/QuestContractFactory.cs` | i2 |
| `PlayerShipAccess` (Space) | 157 | 6 | DB | 4 | 0 | - | 0 | `Service/SpaceService/PlayerShipAccess.cs` | d1 |
| `StructureChangedAction` (World) | 294 | 18 | Area, DB, Property, PropertyMaintenance, Space (port) | 1 | 0 | `PropertyCatalogService` (cycle) | 0 | `Service/PropertyService/StructureChangedAction.cs` | p |

**Made service-free (D3), all in c:** `StatusEffectSelectors` (Character, 55 lines, `Stat.IsBeneficialStatAdjustment`), `BeastCombatStatCalculator`
(Companions, 63, `CombatRating.GetAttack`, `GetAccuracy`, `GetEvasion`, `CalculateDefense`), `GatheringLevels` (Crafting, 40, `SkillXP.GetDeltaXP`),
`CircuitPerkLines`, `ForgePerkLines`, `GatheringPerkLines` (Crafting, 77, 79, 78, `Stat.AggregateStatAdjustment`), `ResearchXpRules` (Crafting, 36,
`SkillXP.GetDeltaXP`). Their callers do not change.

**State in the helpers.** `ServerRestart.IsRestarting` (written by `BootAllPlayers`, read by `DroidDespawnService`) becomes an instance property of
`ServerRestartService` marked `[ReloadState(ReloadStateKind.Runtime)]`: a new build starts it `false`, as a new build's static does today, and no reload
runs during a planned restart (the restart boots every player and stops). `AnimationPreviewCatalog.Clips` is a table built once and stays static (its
`StaticState.txt` line stays for the P5-0 classification). `ReviveRules.MidFightReviveLockout` is `static readonly TimeSpan` (deeply immutable) and
stays static. No other helper holds a static field. No helper field is carried.

### Rule objects

| Family (interface, domain) | Types with lookups | Behaviour that leaves the interface | Callers of the behaviour | Checker home | Services of the checker |
|---|---|---|---|---|---|
| Ability requirements (`IAbilityActivationRequirement`, Character) | `AbilityRequirementFP`, `AbilityRequirementItem`, `AbilityRequirementStamina` (Abilities) | `CheckRequirements(uint, AbilityDetail)`, `AfterActivationAction(uint, AbilityDetail)` | `AbilityTargetCheckService`, `UsePerkFeat` (`:521`), 2 test doubles | new part `AbilityRequirementCheckService` (Abilities, part of `Ability`) | CombatQueries, CombatResources, Stat, Cache, Item, CombatAbilityBonus, MeleeTechnique, PairedRangedTraits (8) |
| Perk requirements (`IPerkRequirement`, Character) | `PerkRequirementBeastLevel`, `BeastRole`, `CannotHavePerk`, `CharacterType`, `MustHavePerk`, `Quest`, `Skill`, `Unlock` | `CheckRequirements(uint)`, `CheckRequirements(Player, Beast)`, `RequirementText` | `PerkService` (`:545`, `:603`), `PerkListBuilder`, `PerkPurchaseService`, `DMPlayerExamineViewModel`, `PerkBench.ScriptedPerkRequirement` | `PerkService` members (652 -> about 900 lines); `BeastRole` through the Companions check and `Quest` through the Quests check (D11 ports) | DB, CompanionLookup, Skill (3) plus the registered checks |
| Recipe requirements (`IRecipeRequirement`, Crafting) | `RecipePerkRequirement`, `RecipeUnlockRequirement` | `CheckRequirements(uint)`, `RequirementText` | `CraftService` (`:475`, `:476`, `:574`), `ResearchViewModel`, 1 test double | `CraftService` members (770 -> about 820) | + Perk (`CraftService`: 6 today, 7 after f1, 9 after f2, 10 after h) |
| Mutation requirements (`IMutationRequirement`, Companions) | `MutationRequirementDayOfWeek` (and the service-free `Enzyme`, `MinimumChance`, which become data too) | `CheckRequirements(IncubationJob)`, `GetRequirementDescription()` | `IncubationProjection`, `IncubationFieldNoteService`, 1 test double | `BeastIncubationService` members (299 -> about 360) | unchanged (it owns `GetIncubationServerDay`) |
| Quest objectives (`IQuestObjective`, Quests) | `CollectItemObjective`, `KillTargetObjective`, `CombatObjective`, `BeastAssistedKillObjective`, `CapstoneProofKillObjective`, `TwinPistolTrialObjective` | `Initialize`, `Advance`, `IsComplete`, `GetCurrentStateText` | `QuestDetail`, `QuestService`, `QuestStateDetail`, `QuestEncounterService`, `QuestsViewModel` | new part `QuestObjectiveService` (Quests, part of `Quest`) | DB, Cache, Item, Quest (catalog reads; "Cycles"), NPCGroup, CapstoneProof, KeyItem (7) |
| Quest prerequisites (`IQuestPrerequisite`, Quests) | `RequiredQuestPrerequisite`, `RequiredKeyItemPrerequisite`, `RequiredSkillRankPrerequisite`, `RequiredFactionStandingPrerequisite`, `QuestContractPrerequisite`, and `EshanDailySupplyPrerequisite` (moved from content) | `MeetsPrerequisite(uint)` | `QuestDetail` | the lifecycle part (i2) | DB, KeyItem |
| Quest rewards (`IQuestReward`, Quests) | `GoldReward`, `XPReward`, `ItemReward`, `KeyItemReward`, `GPReward`, `FactionStandingReward`, `FactionPointsReward`, `GuildTaskXpReward`, `QuestContractReward` | `GiveReward(uint)` (`IsSelectable`, `MenuName` stay where they read no service) | `QuestDetail`, `GuildTasksViewModel`, `QuestRewardSelectionDialog` | new part `QuestRewardService` (Quests); `GPReward` and `GuildTaskXpReward` through an Economy giver registered at boot (D7) | DB, Cache, KeyItem, Quest, Faction, CraftSessions, QuestContractBoard, Gui (8) |
| `QuestDetail` behaviour (Quests) | `QuestDetail` (576 lines, 29 uses) | `CanAccept`, `CanComplete`, `GetRewards`, `GiveRewards`, `Abandon`, `Accept`, `Advance`, `ForceComplete`, `Complete`, `RequestRewardSelectionFromPC` | `QuestService`, `GuildService`, `QuestContractFactory`, 40 quest definitions (through the builder's delegates) | new part `QuestLifecycleService` (Quests) | DB, Gui, KeyItem, QuestEncounter, ConversationMenu, QuestObjective, QuestReward (7) |

### Collaborators

| Type | Lines | Uses | Created by | Takes (D12) | PR |
|---|--:|--:|---|---|---|
| `CombatRecordAbilityCostScope` | 41 | 2 | `CombatRecordAbilityService:172` | `ICombatRecordAbilityService` (the creator itself) | g |
| `CombatRecordAttributionScope` | 23 | 2 | `CombatRecorderService:497` | `ICombatRecording` | g |
| `CombatRecordHealingReactionScope` | 23 | 2 | `CombatRecorderService:408` | `ICombatRecording` | g |
| `WeaponImpactProfile` | 40 | 4 | `TwinPistolAbilityService:241` (a `using` scope) | the profile table and `Set`, `Get`, `RemoveWeaponImpactProfile` move from `CombatQueriesService` to the ability impact store behind the Combat-owned `IAbilityImpactState`, which the creator and four of the six readers hold already (`AbilityDamageInputService`, `AbilityDamageStageService`, `AbilityHostileImpactService`, `CombatAbilityHitService`); the scope takes `IAbilityImpactState` from its creator; the static `Get` is replaced at its 8 call lines by `_impactState.GetWeaponImpactProfile(...)`; `CombatHitEffectsService` takes the store (8 -> 9) and `CombatAbilityImpactService` takes the overflow step | o |
| `WeaponShotProfile` | 45 | 3 | `WeaponShotProfile.Capture` (static factory), called by `CombatOffHandCycleService`, `TwinPistolAbilityService`, `Native/RangedWeaponAttackContext` (b14 moves it into `CombatAttackWeaponService`) | `Capture` becomes `CombatShotProfileService.Capture`; the record stays data (`CombatRating.GetAccuracy` redirected in c) | c, o |
| `NwnCraftSessionWorld` | 468 | 23 | `CraftService.SessionWorld { get; } = new();` | `ICraftEnhancementPropertyService`, `IDBService`, `IItemService`, `INamedAnimationService`, `ISkillXPService`, `ICraftEnhancementReaderService`, the craft service itself; `Instance` deleted | f2 |
| `NwnQuickCraftWorld` | 177 | 2 | `CraftService.QuickCraftWorld` | the craft service; `Instance` deleted; `CountComponent` stays static | f2 |
| `NwnPayoutWorld` | 27 | 5 | `CraftResearchExperimentService:104` | `ICraftResearchExperimentService` (itself), `ICraftSessionsService`, `IDBService` | f2 |
| `FabricatorSetup` | 259 | 2 | its static `ForRecipe` (`:57`; callers `FabricatorCraftViewModel:127`, CraftSim's `FabricatorScenario:74`) | `ForRecipe` becomes the instance member `CreateFabricatorSetup` of `CraftService` (the `Craft.GetRecipeLevelDetail` read at `:72` becomes `GetRecipeLevelDetail`); the constructor stays public data; the view model calls `Craft.CreateFabricatorSetup(...)`, CraftSim calls it on the craft service it resolves from its container | f2 |
| `NwnProspectingWorld` | 347 | 19 | `ProspectingService` constructor | Activity, Gui, Loot, NamedAnimation, Skill, the craft service (for the session world); `Instance` deleted | f3 |
| `NwnScavengeWorld` | 375 | 12 | `ScavengeService` constructor | Cache, Gui, Loot, SkillXP, the craft service; `Instance` deleted | f3 |
| `NwnFishingFightWorld` | 103 | 15 | `FishingFightsService` constructor | Activity, Gui, Messaging, NamedAnimation, SkillXP | f3 |
| `FishingFightLifecycle` | 333 | 2 | `FishingFightsService:24` | `GetDeltaXP` redirected (D3); none | c |
| `AIContext` | 196 | 8 | `AIDecisionService:94` | CompanionTargetAuthority, Enmity, EnmityAttack, Stealth from the creator (AIDecisionService gains what it lacks) | d2 |
| `EquipmentStatTotals` | 143 | 4 | `StatRecordService:82` | two Character ports (`IAttackWeaponTypes` answered by `ItemService`, `IResistanceTypes` answered by `ResistanceService`), D7 | g |
| `CreatureStatusEffect` | 291 | 4 | `StatusEffectService:131`, `:141` | nothing: its `Stat` calls are D3 redirects | c |
| `ServerMigrationProgress` | 87 | 2 | 3 content migrations | data; its one `DB.SearchCount` moves to `MigrationService` | j |

## Homes

New interfaces sit beside their classes. "Members" lists the interface (instance) members; everything else stays static on the class (D4).

### Services

| Service (domain, file) | Interface members | Services (final) | Property | Notes |
|---|---|---|---|---|
| `AnimationPreviewCatalogService` (Abilities) | `Entries`, `CacheCategories`, `Search`, `CanUse`, `Play` | 4: `IAbilityCatalog`, `IAuthorizationService`, `INamedAnimationService`, `IPerkService` | `AnimationPreviewCatalog` | its own service, not a part of `Ability` (it reads the catalog, it does not hold it); `Clips` stays a static table |
| `DMActionsService` (Administration) | `GrantRPXPViaDMCommand`; the 4 handlers on the instance | 2: DB, Gui | `DMActions` | `MakeInventoryUndroppable`, `MarkDMSpawnedPlaceable` stay static (`DMBlueprintCatalogService` respells); the handler allow-list entry for `Domain.Administration.DMActions` goes |
| `PlayerTemporaryEffectsService` (Character) | `ApplyTemporaryEffects`, `RestoreGhostAfterRevive`, `RestoreGhostForReload`; its 2 handlers | 4: `ICraftStyleRestore`, `ICreatureStatService`, DB, `IHeadScaleAppearance` | `PlayerTemporaryEffects` | the two ports are Character's (P5-2i), so no upward edge |
| `RobeModelRendererService` (Character) | `Catalog`, `GetBasePhenotype`, `SupportsRgb` | 1: `IAppearanceRenderStateService` | `RobeModelRenderer` | |
| `TemporaryHitPointEffectsService` (Character) | the 10 of the table | 3: `ITemporaryHitPointRecording`, `ICharacterRecording`, `IStatusEffectService` | `TemporaryHitPointEffects` | ports keep it below Combat; `StatusEffectService` cycle in "Cycles" |
| `AbilityEffectScalingService` (Combat) | the 8 of the table | 3: `ICombatAbilityMagnitudeService`, `ICombatResourcesService`, `ITemporaryHitPointEffectsService` | `AbilityEffectScaling` | the unused `Feature.AbilityDefinition` import goes |
| `AbilityTargetingService` (Combat) | `GetFriendlyTargets`, `GetFriendlyTargetsNearLocation` | 1: `IPartyRoster` | `AbilityTargeting` | the `IPartyRoster PartyRoster` allow-list line stays for content |
| `LeadershipCommandScalingService` (Combat) | `GetLeadershipCommandRadius`, `ApplyLeadershipCommandRadiusBonus`, `ApplyLeadershipCommandDurationBonus` | 1: Stat | `LeadershipCommandScaling` | |
| `LightsaberAudioService` (Combat) | its 2 handlers | 1: `IStealthService` | `LightsaberAudio` | `SilenceWhileHidden`, `RestoreAfterHidden`, `RemoveHum` stay static, so `StealthService` takes nothing and the P5-2 loop never forms |
| `ReviveRulesService` (Combat) | the 5 of the table; implements `IPlayerDeathListener` | 4: `ICombatActivityService`, `IPartyRoster`, `IPvpCombatService`, `IReviveHistoryService` | `ReviveRules` | |
| `WeaponAttackTimingService` (Combat) | the 4 | 6: CombatAttackTiming, CombatQueries, Skill, StatusEffect, StatusEffectCombatEvent, EquipmentPredicates | `WeaponAttackTiming` | |
| `WeaponDamageService` (Combat) | the 5 | 5: `ICompanionLookup`, Item, PowerGloveEquipment, Stat, EquipmentPredicates | `WeaponDamage` | it cannot hold `WeaponShotProfile.Capture`: `CombatQueriesService` takes it, and `Capture` reads `CombatQueries` |
| `CombatShotProfileService` (Combat, part of `Combat`) | `Capture` (the former `WeaponShotProfile.Capture`, same signature) | 2: CombatQueries, WeaponDamage | - (part) | taken by the paired-ranged cycle part, `TwinPistolAbilityService` and `CombatAttackWeaponService` (P5-16b14) |
| `EquipmentPredicatesService` (Combat) | the 18 | 3: Item, PowerGloveEquipment, TwinPistolEquipment | `EquipmentPredicates` | moves from `Domain/Items` (D7); `HasUnarmedGrip` stays static |
| `TwinPistolEquipmentErrorsService` (Combat) | `GetUnusableEquipmentError` | 2: TwinPistolEquipment, Item | `TwinPistolEquipmentErrors` | after P5-2o; no cycle (`ItemService` reaches the equipment through `Lazy<>`, not this) |
| `PistolAnimationService` (Combat, existing adapter) | `IExplicitThrowAnimation` and the remap members P5-2o leaves | Item, NamedAnimation, TwinPistolEquipment | `PistolAnimationRemap` (temporary alias, D8) | fold (D8); 5 handlers move (D15) |
| `BeastResistanceCalculatorService` (Companions) | the 7 | 2: CombatDamageCatalog, Resistance | `BeastResistanceCalculator` | |
| `BeastStableCapacityService` (Companions) | `GetCapacity` | 2: DB, Perk | `BeastStableCapacity` | |
| `DroidInstructionsService` (Companions) | the 5 | 1: Perk | `DroidInstructions` | |
| `ItemAppearanceRefreshService` (Companions, existing) | `Refresh` (with its optional `resetShaderOverrides`), `ApplyOutfit`, `ApplyHelmet`; registers the phenotype cloak refresh (Cycles) | 2: `IDroidService`, `ITintMapApplyService` | `EquippedItemAppearance` (temporary alias) | fold of `EquippedItemAppearance` (15 -> about 330 lines); `Set` stays static as `ItemAppearanceRefreshService.Set` |
| `HelmetModelRendererService` (Companions) | `Apply`, `GetHeadScale`, `SetHeadScale`; implements `IHeadScaleAppearance` | 1: AppearanceRenderState | `HelmetModelRenderer` | `HeadScaleAppearance.cs` deleted; `IHeadScaleAppearance` becomes an alias of `IHelmetModelRendererService` |
| `NeckModelRendererService`, `PartSkinModelRendererService`, `ShoulderModelRendererService` (Companions) | `Apply`, `GetItemProjection` (and `GetAuthoredStyle` for neck and shoulder) | 1 each | their old names | `PartSkinModelRenderer.Parts` stays static |
| `TintMapMaterialRegistryService` (Companions) | the 4 | 1: TintMapState | `TintMapMaterialRegistry` | the Toolset respells 6 files |
| `TintMapModelResolverService`, `TintMapColorResolverService` (Companions, joiners) | the members that call converted members (the PR lists them) | the renderers and registry they call | their old names | static classes today with no lookup |
| `ArmorPartAppearanceService`, `NeckAppearanceService`, `RobeAppearanceService` (Companions, joiners) | the members that call converted members | the renderers and `IItemAppearanceRefreshService` | their old names | |
| `CraftRankMilestonesService` (Crafting) | the 12 `Get*(uint)` | 1: Skill | `CraftRankMilestones` | |
| `CircuitStylesService`, `ForgeStylesService`, `GatheringStylesService` (Crafting) | `IsOwned`, `Owned`, `Active`, `Select`, `RemoveUnowned` | 4 each: CraftStyleEffects, Perk, StatusEffect, StatusEffectApplication | their old names | |
| `CraftEnhancementReaderService` (Crafting) | `Read` | 1: CraftEnhancementProperty | `CraftEnhancementReader` | |
| `CraftMinigameXpService` (Crafting) | `BaseXp` | 2: Craft, CraftMinigameRouting | `CraftMinigameXp` | |
| `AIScoreService`, `AITargetService` (Creatures) | the 4, the 3 | 3, 2 | their old names | |
| `ServerRestartService` (Gameplay) | `BootAllPlayers`, `IsRestarting` | 1: StatusEffectSession | `ServerRestart` | state above |
| `KeyItemIconService` (Items) | `GetIconResref` | 2: `IKeyItemFieldNoteLookup`, `IKeyItemSongLookup` (new Items ports that `IIncubationFieldNoteService` and `IMusicService` extend, aliased like `IDisplayNameLookup`) | `KeyItemIcon` | 2 `UpwardEdges.txt` lines go |
| `PlayerShipAccessService` (Space) | `GetOwnedShips`, `GetSharedPropertyIds`, `GetSharedShipsPage`, `RemoveSharedAccess` | 1: DB | `PlayerShipAccess` | `ShipManagementViewModel` (P5-16's) needs no edit |
| `StructureChangedActionService` (World) | `BuildSpawnActions` | 5: Area, DB, Property, PropertyMaintenance, `ILandingPointRemoval` (World port the Space part answers) | `StructureChangedAction` | after P5-6; cycle step below |
| `AbilityRequirementCheckService` (Abilities, part of `Ability`) | `CheckRequirements`, `AfterActivationAction` | 8 (table) | - (part) | |
| `QuestObjectiveService`, `QuestRewardService`, `QuestLifecycleService` (Quests, parts of `Quest`) | the family members of the table | 7, 8, 7 | `QuestObjective`, `QuestReward`, `QuestLifecycle` where content calls them (`QuestsViewModel` the state text, `GuildTasksViewModel` and `QuestRewardSelectionDialog` the rewards; the PR lists every caller) | each a `class` extra of `Quest` in `ConvertedServices.json`, so it has its property |
| `SavedCharacterDataService` (Foundation, part of `Migration`) | the store's members and the record effects | `ISavedEquipmentStatEffects`, `ISavedCharacterCacheWarmup` (ports), DB | `SavedCharacterData` (temporary, the static class's name) | j |

Shapes of the other kinds:

- **Rule objects** keep their files, names and constructors; private fields the checker reads become public get-only properties named in
  PascalCase (`_requiredRank` becomes `RequiredRank` where it is not one already); the behaviour members are deleted from the type and the
  interface. The `RequiredFP` and `RequiredSTM` reads of CombatSim and the reflection reads of `PerkCatalog` (`PerkRequirementCannotHavePerk`,
  `PerkRequirementMustHavePerk` private fields) change to the new properties in the same PR.
- **Collaborators** keep their names and files; the creator passes its own fields; `new X()` sites change text (D12). No collaborator is
  registered.
- **The `Native/` singletons** keep their names and files (D16).

## Cycles

The constructor graph, with each new service's dependencies against its container-built callers, shows six loops. Each has a hand step in the PR
that meets it.

| Loop | Where | Step | PR |
|---|---|---|---|
| `EquipmentPredicates` and `WeaponDamage` | `HasSingleWeapon` calls `WeaponDamage.IsSingleWeaponType`; `GetEffectiveDMG` calls `HasSingleWeapon` | move `IsSingleWeaponType` (8 lines, `Item` only) into `EquipmentPredicates` while both are static; callers (`ExamineItemViewModel`, `SingleWeaponEngineTests`, `SingleWeaponDamageTests`) respell | c (first) |
| `TemporaryHitPointEffects` and `StatusEffectService` | the service needs `IStatusEffectService` (`GetCapacity`, the trim pass); `StatusEffectService.ScheduleTemporaryHitPointLimitCheck` (`:996`) calls `ScheduleLimitCheck` | supply rule 3: the seam's body calls a Character port `ITemporaryHitPointLimitCheck` (`void ScheduleLimitCheck(uint target)`) that `StatusEffectService` receives through `RegisterTemporaryHitPointLimitCheck`, called by `TemporaryHitPointEffectsService` from an `OnModuleCacheBefore` Rerun handler listed right after `StatusEffectService`'s handlers. The seam keeps its name, position and argument, so the call happens at the same point with the same target. `StatusEffectService` is at 998 lines: the field and the register member (5 lines) are paid for by moving `ScheduleTemporaryHitPointLimitCheckForVitality` (`:990` to `:994`) into `TemporaryHitPointEffectsService` (its one caller, `:747`, calls it through the port, which gains that member) | m |
| The quest parts and `QuestService`, `QuestEncounterService` | the objective, reward and lifecycle bodies read `Quest.GetQuestById` and `QuestEncounter.RefreshVisibilityForPlayer`; `QuestService` (`:294` to `:353`, `:531`, `:825`) and `QuestEncounterService` (`:275`, `:280`) call their behaviour | supply rule 3: `QuestService` and `QuestEncounterService` keep their constructors; they reach the three parts through a Quests port `IQuestRules` (the lifecycle's members they call) registered by `QuestLifecycleService` from a Rerun handler listed right after `QuestService.CacheData`. The parts take `IQuestService` and `IQuestEncounterService` through their constructors. Each call site changes receiver only (`_quests[questId].Accept(...)` becomes `_rules.Accept(_quests[questId], ...)`) | i1, i2 |
| `EquippedItemAppearance` and `TintMapApply` | `Refresh` calls `TintMapApply.ApplyCurrentColors`; `TintMapApplyService:160` refreshes the cloak after a phenotype change | `TintMapApplyService` keeps a list of the Companions notice `IPhenotypeCloakRefresh` (`void RefreshCloak(uint creature, uint cloak)`); `ItemAppearanceRefreshService` registers itself in an `OnModuleCacheBefore` Rerun handler; the delayed call becomes a loop over the list (one listener, same delay, same arguments) | l |
| `QuestContractFactory` and `QuestContractBoardService` | `BuildQuest` reaches the board; the board calls `BuildQuest` | the factory becomes a private collaborator the board creates in its constructor (`new QuestContractFactory(_db, _item, this)`); `BuildQuestId` stays static (`QuestContractBoardViewModel` keeps its text); the engine tests build it with their bare names | i2 |
| `StructureChangedAction` and `PropertyCatalogService` | the actions reach Property, PropertyMaintenance and Space, which reach the catalog | the actions register with the catalog: `StructureChangedActionService` hands its table to `PropertyCatalogService.RegisterStructureChangedActions` from a Rerun handler right after the catalog's cache handler; the catalog stops calling `BuildSpawnActions` | p |

Also checked, no cycle: every other helper of the tables (`EquipmentPredicates` with its 6 callers, `WeaponDamage` with its 5, `AITarget` with
`AIActionService`, `ReviveRules` with `DeathService` and `BeastEventService`, `CraftRankMilestones` with the craft services, the renderers with
`TintMapApplyService`). `LightsaberAudio` and `StealthService` (P5-2's risk) do not loop because `StealthService` calls only the static members.
`TwinPistolEquipmentErrors` does not loop because `ItemService` reaches the twin pistol equipment through `Lazy<>` and never calls the errors.
The perk checks do not loop: the Companions and Quests checks register with `PerkService` (supply rule 3), so `PerkService` takes neither
`IBeastMasteryService` (which takes `IPerkService`) nor `IQuestService`.

## Limits and overflow parts

Making the hidden dependencies explicit pushes these callers over 10 services; each takes the named step in the PR that converts the helper.

| Caller (now) | Pushed by | Overflow step | After |
|---|---|---|---|
| `CombatDamageTakenEffectsService` (10, 600 lines) | TemporaryHitPointEffects, AbilityEffectScaling, AbilityTargeting | two parts leave it: `CombatMeleeDamageTakenEffectsService` (`ApplyMeleeDamageTakenEffects`, `ApplyMeleeDamageTakenPoisonDamage`; resources, stat, temporary stat modifier, recorder, triggered damage, AbilityEffectScaling: 6) in m, and `CombatDeflectionAllyGuardService` (`TrackDeflection`, `ApplyDeflectionNearbyAllyGuard`; defense memory, stat, temporary stat modifier, AbilityTargeting: 4) in n. Neither group is called from the members that stay. The stay-part loses triggered damage and defense memory and gains TemporaryHitPointEffects. The callers of the moved public members take the new part in place of, or beside, the stay-part: `CombatWeaponDamageMitigationService` (P5-16b11, `ApplyMeleeDamageTakenEffects`) and `CombatDeflectionReactionService` (`TrackDeflection`), re-measured | 9 |
| `CombatAbilityWeaponActivationService` (9) | TemporaryHitPointEffects, AbilityTargeting | `CombatHeavyVibrobladeActivationService` (`ApplyHeavyVibrobladeActivatedEffects`, `ApplyGuardiansResolve`; offense effects, queries, recorder, resources, stat, status application, TemporaryHitPointEffects: 7) leaves it in m; the stay-part loses offense effects and the recorder and takes the new part and AbilityTargeting | 9 |
| `DeathService` (10) | ReviveRules, PlayerTemporaryEffects | `OnPlayerDying` and its seam move to a new part `DeathDyingService` (1 service: `ICombatDamageTakenService`; HandlerRenames line); `ReviveRules.RecordPlayerDeath` is raised through a Combat-owned `IEnumerable<IPlayerDeathListener>` (the `ICreatureRevivedListener` form, not counted) that `ReviveRulesService` implements | 10 |
| `TrapsService` (10) | CombatAreaPulses | fold (D8): `_ability.ApplyCombatPulse` | 10 |
| `AppearancePartListService` (10, content singleton) | EquippedItemAppearance | its one call (`:382`) goes through a new one-line member `AppearancePartEditService.RefreshItem(uint target, uint item)`; the edit service holds `IItemAppearanceRefreshService` after l | 10 |
| `CombatOffHandCycleService` (10 after P5-16b12) | EquipmentPredicates (`GetOffhandAttackWeapon`, 2 calls) | P5-16b's named fallback: the cycle splits into a dual-wield part and a paired-ranged part; only the dual-wield part takes `IEquipmentPredicatesService` | 9 and 8 (re-measured in o) |
| `AbilityImpactLifecycleService` (11 today, P5-16's line) | WeaponDamage (`GetAbilityDMG` seam) | o runs only after P5-16 removes the line; if the part is then at 10, its two weapon-damage seams (`GetAbilityDMG`, `GetWeaponDamageType`, `:420`, `:422`) and their one caller move to a new part `AbilityImpactWeaponDamageService` | at most 10 |
| the Space part that calls `SetHeadScale` (after P5-6) | HelmetModelRenderer | it takes `IHeadScaleAppearance` (Character port, the same instance) | re-measured in k |
| `CombatAbilityImpactService` (10) | the impact profile store (`WeaponImpactProfile.Get` at `:74`) | its one read gates the hit riders: `ApplyCombatImpact`'s rider block (the `TryHitRiders` check and the call it guards) moves into `CombatAbilityHitRidersService`, which the impact service already holds; the riders part takes `IAbilityImpactState` (re-measured in o) | 10 |
| `StatusEffectService` (998 lines) | the limit-check seam | the cycle step above keeps it at 998 or fewer | 998 |

Every other caller stays at or under 10 (the "Into" column). The largest new services: `ItemAppearanceRefreshService` about 330 lines,
`TemporaryHitPointEffectsService` about 680, `QuestLifecycleService` about 450, `SavedCharacterDataService` about 550. `AbilityService` grows to
about 966, `PerkService` to about 900, `CraftService` to about 830.

## Dependencies

Checked against the order (bottom to top: Platform, Foundation, Character, UI, Gameplay, Items, Administration, Combat, Abilities, Creatures,
Crafting, World, Companions, Quests, Space, Economy, Social; content above all logic).

| New or changed | Domain | Uses (highest) | Ports added |
|---|---|---|---|
| Character services (`TemporaryHitPointEffects`, `PlayerTemporaryEffects`, `RobeModelRenderer`, the perk checks) | Character | Character through `ITemporaryHitPointRecording`, `ICharacterRecording`, `ICraftStyleRestore`, `IHeadScaleAppearance` | `ITemporaryHitPointLimitCheck`, `IPerkRequirementCheck` (registered by Companions and Quests) |
| `EquipmentStatTotals` (collaborator) | Character | Character ports | `IAttackWeaponTypes` (Items answers), `IResistanceTypes` (Combat answers) |
| `KeyItemIconService` | Items | Items ports | `IKeyItemFieldNoteLookup` (Companions answers), `IKeyItemSongLookup` (World answers) |
| Combat services | Combat | Combat, Items, Character | `IPlayerDeathListener` |
| `StructureChangedActionService` | World | World, the Space answer | `ILandingPointRemoval` (Space answers) |
| Quest parts | Quests | Quests, Crafting (`CraftSessions`), Foundation | `IQuestRewardGiver` (Economy registers), `IQuestRules` (the lifecycle registers with `QuestService` and `QuestEncounterService`) |
| Appearance services | Companions | Companions, Character (`IHeadScaleAppearance`) | `IPhenotypeCloakRefresh` (the refresh service registers with `TintMapApplyService`) |
| `SavedCharacterDataService` | Foundation | Foundation, Platform | `ISavedEquipmentStatEffects`, `ISavedCharacterCacheWarmup` (content answers) |

**Upward edges.** `UpwardEdges.txt` loses its 9 lines from these files (D7) and gains none. **Logic to content.** `LogicToContent.txt` loses
`SavedCharacter.cs`, `SavedCharacterDataStore.cs` and `SavedItem.cs` (j, 3 lines, as P5-2j decided); `AbilityEffectScaling`'s unused content import
names no member, so no line exists for it. **Domain cycles.** The two-way pairs whose upward half comes only from these files are expected to go:
`Combat <-> Items` (o), `Companions <-> Items` and `Items <-> World` (d1), `Character <-> Companions` and `Character <-> Quests` (h), `Economy <-> Quests`
(i1), `Space <-> World` (p), `Character <-> Items` (g); each PR regenerates and states the result.

## How a moved body reaches its code

- **Thread and timing.** No body changes thread or moment. Delayed actions (`TemporaryHitPointEffects`' pending removals, `ScheduleLimitCheck`)
  are scheduled by the same lines; a closure that read a static service now captures `this` in the closure it already allocates.
- **Hot reload.** Every new service, part and singleton is built by each generation's container and released with it. The one state field that moves
  (`ServerRestart.IsRestarting`) is `Runtime`; no carried field moves, so `ReloadCarryHistory.txt` and `ReloadAdoption.txt` do not change. The
  registrations of the cycle steps are Rerun handlers, so a reload registers again into the new build's instances. `ManagedEntryDepth` is bound
  per generation (D17).
- **Hot paths.** Per-swing code (`EquipmentPredicates`, `WeaponDamage`, `WeaponAttackTiming`) changes from a static call that resolved a property
  per lookup to an injected field: one fewer slot read per call, no allocation.

## Tests

- **Source readers by name.** 39 test files read a helper, rule or collaborator source by file name (`ClockSeamSourceGuardTests`,
  `TemporaryHitPointRecordingTests`, `QuestLifecycleTests`, `AIModelTests`, `ScavengePointSourceTests`, `CraftFileSequenceReaderTests`,
  `PlayerMessageAuditTests` and the perk upgrade tests, among others). **P5-12b** adds `StaticHelperSource` (Tests/Support, the model is P5-16b1's
  `NativeCombatSource`): it finds a member in any home of its old file (the old file, the service, a fold host, a part) and drops the receivers the
  moves change (`<Name>.`, `<Name>Service.`, `_<camelName>.`, `requirement.`); every needle is rewritten receiver-free and shown to match at the base.
  No later P5-12 PR edits a needle; each adds its homes to the table.
- **Unit tests of the helpers** (`EquipmentPredicatesTests`, `SingleWeaponDamageTests`, `TemporaryHitPointGrantTests`, `TemporaryHitPointLimitTests`,
  `ReviveRulesDecisionTests`, `CraftRankMilestonesTests`, `CraftMinigameXpTests`, `KeyItemIconTests`, `LeadershipCommandScalingTests`,
  `CombatAreaPulsesTests`, `DMActionsTests`, `PlayerTemporaryEffectsTests`, `LightsaberAudioTests`, `BeastResistanceCalculatorTests`,
  `DroidInstructionsTests`, `AIModelTests`, `QuestContractFactoryTests` and the rest) follow D5: container fixtures declare the property; others build
  the service with fakes; static calls respell. Rule-object tests move to the checker (`CheckRequirements(requirement, player)`).
- **New tests.** b: the reader's own tests. c: each D3 redirect's forward is pinned (`StatService.AggregateStatAdjustment(x) ==
  StatRules.AggregateStatAdjustment(x)` over every `StatType`), so a later change to a forward fails. h, i1: a checker test per family that every
  concrete rule type has a case (reflection over the family interface's implementations). m, l, p: the registration of each cycle step is in
  place after boot and after a reload. q: `ManagedEntryDepth` is bound after `BindNativeSinks` and unbound on dispose (the b2 test form). r, s: every
  `Native/` install class is registered and `NativeHookAccess` is gone.
- **Coverage.** Each new service reaches its area's floor in its PR (`CoverageFloors.json`); engine-only code (the native readers in the appearance
  services, the craft worlds) counts in `Engine-only code` as D12 of the native hooks map allows, with an `areaFiles` line per file.

**Per PR** (build once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test <project> --no-build --filter`):

- **Unit filters** (`FullyQualifiedName~`), always: `ConvertedService`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`,
  `PlayerSessionClassification`, `ReloadCarryHistory`, `ReloadStateCarrier`, `ReloadAdoption`, `ReloadDigest`, `ClockSeamSourceGuard`,
  `PlayerMessageAudit`, `ContentFactory`, `StaticHelperSource`; `SWLOR.Architecture.Tests` with the baselines regenerated
  (`SWLOR_UPDATE_SNAPSHOTS=1`, every changed line explained); `SWLOR.Game.Server.CharacterizationTests` with no expectation changed;
  `tools/Refactor/Apply-FacadeRemoval.ps1 -Check` clean. Per PR as well, the names of every class it converts and: c `StatusEffectSelector`,
  `BeastCombatStat`, `GatheringLevel`, `PerkLine`, `ResearchXp`, `CreatureStatusEffect`, `SingleWeapon`, `CombatAreaPulses`, `Traps`, `AbilityService`,
  `FishingFightLifecycle`, `WeaponShotProfile`, `EquipmentStatTotals`; d1 `DMActions`, `LightsaberAudio`, `Stealth`, `ServerRestart`, `DroidDespawn`,
  `KeyItemIcon`, `KeyItemsWindow`, `Music`, `IncubationFieldNote`, `PlayerShipAccess`, `AnimationPreview`, `AnimationDebug`; d2 `BeastResistance`,
  `BeastStable`, `BeastIncubation`, `Incubator`, `DroidInstructions`, `DroidController`, `AIModel`, `AIProfile`, `AIService`, `AIAction`, `AIDecision`,
  `AllyTargetSelection`, `HiddenEnemyArea`; e `ReviveRules`, `Death`, `PlayerTemporaryEffects`, `PlayerGhost`, `BeastEvent`; f1 `CraftRankMilestones`,
  `CraftingStyle`, `GatheringStyle`, `Smithery`, `EngineeringPerk`, `GatheringPerk`, `Prospecting`, `Search`, `Refinery`, `CraftDevice`, `Craft`;
  f2 `CraftSession`, `CraftMinigameXp`, `CircuitXp`, `Fabricator`, `Kitchen`, `Reaction`, `ForgeSession`, `CraftFileSequence`, `CraftEnhancement`,
  `PlayerFileCheckpoint`, `Research`; f3 `Prospecting`, `Scavenge`, `Fishing`, `Line`; g `CombatRecord`, `CombatRecorder`, `StatRecord`,
  `EquipmentStat`; h `AbilityActivation`, `AbilityTargetCheck`, `Perk`, `CraftService`, `Recipe`, `Mutation`, `Incubation`; i1 `QuestLifecycle`,
  `QuestObjective`, `CombatObjective`, `GuildTaskXp`, `QuestReward`, `DeadPlayerXP`; i2 `QuestDetail`, `QuestContract`, `QuestJournal`,
  `QuestEncounter`, `Guild`; j `SavedCharacter`, `SavedItem`, `StoredObjectData`, `CharacterFileUpgrade`, `Migration`, `SavedData`,
  `ServerMigrationProgress`; k `TintMap`, `HelmetModelRenderer`, `HelmetTint`, `PartSkin`, `NeckAppearance`, `Shoulder`, `ArmorPart`, `HeadScale`;
  l `EquippedItemAppearance`, `ItemAppearanceRefresh`, `AppearanceEditor`, `AppearancePart`, `Wardrobe`; m `TemporaryHitPoint`,
  `AbilityEffectScaling`, `CombatDamageTaken`, `CombatAbilityWeaponActivation`, `StatusEffectService`, `CreatureStat`, `HealingBudget`; n
  `AbilityTargeting`, `LeadershipCommand`, `CombatAbilityStatusApplied`, `CombatAbilityDefenseEffects`, `CombatDeflection`; o `EquipmentPredicates`,
  `WeaponDamage`, `WeaponAttackTiming`, `WeaponImpactProfile`, `WeaponShotProfile`, `TwinPistol`, `PistolAnimation`, `CombatQueries`,
  `MeleeTechnique`, `CharacterSheet`, `CombatAttackDelay`, `CombatDamage`; p `GuiWindowBuilder`, `GuiService`, `GuiLayout`, `StructureChangedAction`,
  `PropertyCatalog`, `SpaceObject`; q `ManagedEntryDepth`, `ServerBootstrapper`, `GameGeneration`, `CombatRecordDamageEffectHooks`,
  `SWLOR.Game.Host.Tests` (`RealBuildReload`); r, s `NativeSink`, `NativeHook`, `NativeCombatSource`, each hook's name, `SWLOR.Game.NativeHooks.Tests`,
  `SWLOR.Game.Host.Tests`. A filter that matches no test is reported in the PR, not dropped.
- **Roslyn token comparison** of every moved or rewritten member, base against head, with modifiers, receivers, the namespace and the named rewrites
  ignored (the P5-7 and P5-10 form); every other difference is a row of the PR's rewrite list (D14).
- **CombatSim** on c, e, m, n, o (Combat code moves): `team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire` and `solo-boss` (seed 1, 50 runs,
  Markdown and JSON) and the ability table (`abilities`), at the base and the head: all nine files byte-identical. **CraftSim** on f1 and f2 (it calls
  the crafting statics): its gates and the progression report byte-identical at base and head.
- **Engine tests, base against head** (host entry, same module and haks; per-test outcomes identical), and the engine characterization
  (`Update-EngineCharacterization.ps1`, no snapshot changed) on c, e, m, n, o:

| PR | Engine tests |
|---|---|
| c | `SingleWeaponEngineTests`, `CreepingTerrorAreaEngineTests`, `HoloComHologramEngineTests`, `TrapEngineTests` (every trap test), `CraftingStyleStatusEngineTests`, `BeastPurityEngineTests` |
| d1 | `HotReloadPlayerEffectsEngineTests`, `WeatherEngineTests`, `ShipManagementAccessEngineTests`, `DMToolbarEngineTests`, `KeyItemEngineTests`, the animation preview tests |
| d2 | `TankEnmityEngineTests`, `PlayerBeastAbilityEngineTests`, `IncubatorCompleteJobEngineTests`, `DroidInventoryEngineTests`, the AI ally and hidden-enemy tests |
| e | `ReviveRulesEngineTests`, `HotReloadReviveHistoryEngineTests`, `PlayerGhostEngineTests`, `CraftingStyleSelectionEngineTests`, `SmitheryStyleSelectionEngineTests`, death and respawn tests |
| f1, f2, f3 | `CraftingStyleSelectionEngineTests`, `SmitheryStyleSelectionEngineTests`, `CraftEnhancementMergeEngineTests`, `PlayerFileCheckpointEngineTests`, the prospecting, scavenge and fishing engine tests |
| g | `CombatRecorderEngineTests`, `TemporaryHitPointDisplayEngineTests`, the worn-gear stat tests |
| h | `BaggedSupplyRequirementEngineTests`, `StaminaRecoveryEngineTests`, `WeaponAbilityCrossSkillTraitEngineTests`, `PerkSweepEngineTests`, `PerkLevelBehaviorEngineTests`, `IncubatorCompleteJobEngineTests` |
| i1, i2 | `QuestContractEscrowEngineTests`, `QuestContractQuantityEngineTests`, every quest engine test, `CapstoneProofEngineTests` |
| j | `PlayerFileMigrationEngineTests`, `MigrationEngineTests`, `StoredItemUpdateEngineTests`, `PlayerItemMigrationEngineTests`, `SavedDataItemSweep` tests |
| k, l | `TintMapEngineTests`, `EquippedItemAppearanceEngineTests`, `NeckAppearanceEngineTests`, `PartSkinAppearanceEngineTests`, `ShoulderAppearanceEngineTests`, `PowerGloveFitEngineTests`, `WeaponHandFitEngineTests`, `AppearanceEditorEngineTests`, `AppearanceEditorDmEngineTests`, `HotReloadItemAppearanceEngineTests`, `WardrobeEngineTests` |
| m, n | `HitPointLimitEngineTests`, `TemporaryHitPointCapEngineTests`, `TemporaryHitPointDisplayEngineTests`, `CombatHealingBudgetEngineTests`, `MaxHitPointShieldEngineTests`, `HealingReceivedStaminaRestoreEngineTests`, `PlayerHealingBudgetEngineTests`, `AngerShieldEngineTests`, `MeleeTechniqueEngineTests`, `PerkTrackerRegressionEngineTests`, `CombatPerkRegressionEngineTests` |
| o | `SingleWeaponEngineTests`, `DualWieldEngineTests`, `DoubleWeaponEngineTests`, `PowerGlovePairEngineTests`, `PowerGloveKatarParityEngineTests`, `MeleeTechniqueEngineTests`, the twin pistol set of the native hooks map's b6, `WeaponRotationBalanceEngineTests`, `WeaponAbilityDamageTypeEngineTests` |
| p | `GuiLayout` tests, the window-open engine tests, `PropertyEngineTests`, the space object tests |
| q | `CombatRecorderEngineTests` on both entries (`-Entry host` and `-Entry native`) |
| r, s | the b2 set of the native hooks map on both entries: every hook bound |

- **Hot reload check** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`) on every PR that adds a
  service, part or singleton, moves a handler or touches a `[ReloadState]` field (all but b), with the scenario that shows the moved code works
  after each reload: c a trap pulse after the reload; d1 the lightsaber hum after re-equip, a DM spawn, `IsRestarting` false after the reload;
  d2 an NPC picks a target; e a death, respawn and resuscitation after the reload; f1 to f3 a craft, a prospect, a search and a cast after the
  reload, and the craft file sequence carried by the character file; g a recording after the reload; h a perk purchase and an ability use;
  i1, i2 a quest accepted before the reload completes after it; j a login with a character upgrade; k, l a dye and an equip after the reload; m, n a
  temporary HP grant whose limit check runs after the reload; o weapon swings after the reload; p a window opened after the reload (its element
  events registered again); q a recording after the reload marks engine hits (`engine_applied`); r, s every hook enabled again after the reload.
- **Client evidence**, one NWN client at the base and at the head, same module, haks and steps, no waivers (the owner rule); a second client where the
  scene needs an observer. Message kinds and counts match; random numbers are compared by range. b has no in-game surface and says so.

| PR | Client scene (real input path) |
|---|---|
| c | A Creeping Terror pulse and a trap triggered by walking into it (hits, status, log); a single-weapon character's sheet and examine window (single-weapon line); a craft style chosen at a station (its stats); a beast's sheet; fishing a catch (XP message) |
| d1 | `/dm` spawn of a placeable (undroppable inventory), DM RP XP grant; equip and unequip a lightsaber while hidden and seen (hum); the Key Items window icons; the ship management window's owned and shared ships; the animation preview chat command; a planned restart countdown with a droid out |
| d2 | Tame a beast, the stables window capacity, an incubator job's purities; the droid AI window instructions; an NPC fight with a beast ability (AI scores and targets) |
| e | A player dies and respawns; Resuscitation on a downed party member in a fight (the lockout message), Revive Beast; ghost restored after revive |
| f1 | The Recipes, Research, Refinery, Search and Prospecting windows' rank lines; choose a Circuit, Forge and Gathering style; a harvester and a scavenge point by rank |
| f2 | A full craft at a Forge, a Fabricator and a Circuit station, a quick craft, a research payout; log out and in (the craft file sequence) |
| f3 | A prospecting session, a scavenge search, a fishing fight to the end |
| g | A combat recording with an ability cost, a heal reaction and a shield; the character sheet's equipment totals |
| h | Buy a perk with each requirement kind (locked text in the Perks window), use an FP and an STM ability and an item-cost ability, a recipe locked by a perk, an incubation on a restricted day |
| i1 | Accept, advance and turn in a collect quest, a kill quest and a guild task (rewards, GP and guild XP); a reward-selection quest |
| i2 | A contract from the contract board to completion; abandon and re-accept a repeatable quest (Eshan supply wait) |
| j | Log in an old character that needs an upgrade (items, record effects, overflow bag) |
| k | Dye armor in the appearance editor, a helmet and a head scale, neck and shoulders seen by a second client |
| l | Equip and unequip armor, a robe phenotype change with a cloak, a saved outfit applied, the appearance editor part list |
| m | A shield ability, a Medkit heal, a low-HP temporary HP proc, a heavy vibroblade Guardian's Resolve; the HP bar and the log |
| n | A Leadership command's radius and duration, a friendly-target heal, a deflection ally guard |
| o | Single, dual-wield, Power Glove pair and twin pistol rounds against an NPC (damage numbers, delays, off-hand), a twin pistol ability, an unusable-equipment refusal, the character sheet's damage and timing |
| p | Open five windows and use their buttons (element events), place a structure in a property (spawn actions), a space object in space |
| q | A combat recording on the native entry: script damage and weapon hits marked as today |
| r, s | The b2 scene of the native hooks map on both entries |

## Order

One pull request per row; one Sonnet agent builds and proves each (the P5-10 and P5-2 rows are the yardstick: 170 to 850 moved lines). Lines are
member lines moved or rewritten in place.

| PR | Contents | Lines | Other files touched | Waits for |
|---|---|--:|---|---|
| P5-12a | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - |
| P5-12b | Test groundwork: `StaticHelperSource`, the 39 readers repointed receiver-free. No production code | 0 | tests only | a |
| P5-12c | The 7 D3 helpers, `CreatureStatusEffect`, `FishingFightLifecycle`'s redirect, `WeaponShotProfile`'s and `EquipmentStatTotals`' redirects, `AbilityDetail`'s unused import; the loop break (`IsSingleWeaponType`); the `ApplyCombatPulse` fold | about 120 | `AbilityService.cs`, `IAbilityService.cs`, `TrapsService.cs`, `ExamineItemViewModel.cs` | b; P5-2o (it owns `AbilityService.cs`) |
| P5-12d1 | `DMActions`, `LightsaberAudio`, `ServerRestart`, `KeyItemIcon` (with 2 ports), `PlayerShipAccess`, `AnimationPreviewCatalog` | about 740 | `StealthService.cs`, `DroidDespawnService.cs`, `DMBlueprintCatalogService.cs`, `IIncubationFieldNoteService.cs`, `IMusicService.cs`, 6 content files | b |
| P5-12d2 | `BeastStableCapacity`, `BeastResistanceCalculator`, `DroidInstructions` (with `DroidControllerReader`), `AIScore`, `AITarget`, `AIContext` | about 840 | `BeastIncubationService.cs`, `IncubatorJobService.cs`, `AIActionService.cs`, `AIDecisionService.cs`, about 25 content files | b |
| P5-12e | `ReviveRules`, `PlayerTemporaryEffects`, `DeathDyingService`, `IPlayerDeathListener` | about 350 | `DeathService.cs`, `BeastEventService.cs`, `NwnCraftSessionWorld.cs` (one respell), 4 content files | b; P5-16's `UsePerkFeat` split (it rewrites `DeathService`'s `ClearQueuedAbility` seam) |
| P5-12f1 | `CraftRankMilestones`, `CircuitStyles`, `ForgeStyles`, `GatheringStyles` | about 600 | `CraftService.cs`, `CraftDeviceService.cs`, `DroidAssemblyStatsService.cs`, CraftSim (22 files), about 15 content files | b |
| P5-12f2 | `NwnCraftSessionWorld`, `NwnQuickCraftWorld`, `NwnPayoutWorld`, `CraftEnhancementReader`, `CraftMinigameXp` (with `CraftSessionLifecycle`), `FabricatorSetup`, `PlayerFileCheckpointHook` (static -> instance hook) | about 1,000, most in place | `CraftService.cs`, `CraftResearchExperimentService.cs`, `CraftSessionsService.cs`, `NativeSinks/PlayerFileCheckpointSink.cs`, `NativeSinkRegistrations.cs`, CraftSim | f1 (both edit `CraftService.cs`) |
| P5-12f3 | `NwnProspectingWorld`, `NwnScavengeWorld`, `NwnFishingFightWorld` | about 830, in place | `ProspectingService.cs`, `ScavengeService.cs`, `FishingFightsService.cs`, `CraftingInterruptions.cs`, `ScavengePoint.cs` | f2 (the session world they read) |
| P5-12g | The three recorder scopes; `EquipmentStatTotals` with its 2 ports | about 230 | `CombatRecorderService.cs`, `CombatRecordAbilityService.cs`, `StatRecordService.cs`, `IItemService.cs` (one inherited port), `IResistanceService.cs` | b; P5-9's `ItemService` (one interface line; whichever lands second rebases) |
| P5-12h | Requirement checkers: ability, perk (with the Companions and Quests checks), recipe, mutation | about 650 | `AbilityTargetCheckService.cs`, `PerkService.cs`, `CraftService.cs`, `BeastIncubationService.cs`, `IncubationProjection.cs`, `IncubationFieldNoteService.cs`, `BeastMasteryService.cs` (the check registration), `QuestService.cs` (the same), `UsePerkFeat.cs` (one call), CombatSim (`AbilityCatalog`, `PerkCatalog`), 4 content files | f2 (`CraftService.cs`); P5-16's `UsePerkFeat` split |
| P5-12i1 | Quest objectives, prerequisites and rewards to data; `QuestObjectiveService`, `QuestRewardService`, the Economy giver; `EshanDailySupplyPrerequisite` moved to `Domain.Quests` | about 700 | `QuestDetail.cs` (callers only), `QuestService.cs`, `QuestStateDetail.cs`, `QuestEncounterService.cs`, `GuildService.cs`, 4 content files, `DomainOrderTypeMoves.json` | h (`QuestService.cs`) |
| P5-12i2 | `QuestDetail` behaviour to `QuestLifecycleService`; `QuestContractFactory` collaborator; `QuestContractReward`, `QuestContractPrerequisite` | about 600 | `QuestService.cs`, `GuildService.cs`, `QuestContractBoardService.cs`, `QuestBuilder.cs`, 2 view models | i1 |
| P5-12j | Saved-character family: `SavedCharacterDataService`, `SavedCharacter`, `SavedCharacterDataStore`, the `StoredObjectData` split, the two Foundation ports, `ServerMigrationProgress` | about 900 | `MigrationService.cs`, `CharacterFileUpgrade.cs`, `SavedItem.cs`, 10 `StoredObjectData*.cs`, `SavedEquipmentStatEffects.cs`, `SavedCharacterGameRules.cs`, 3 migrations | b; P5-2o (it edits `SaberRecalibration.cs`, which j must not touch) |
| P5-12k | Renderers (robe, helmet, neck, part skin, shoulder), `TintMapMaterialRegistry`, the joiners `TintMapModelResolver`, `TintMapColorResolver`, `NeckAppearanceSerializationHook` (static -> instance hook); the `HeadScaleAppearance` fold | about 1,000, most in place | `TintMapApplyService.cs`, `TintMapItemColorService.cs`, `TintMapService.cs`, `DroidInventoryService.cs`, the Space part, `NativeSinks/NeckAppearanceSerializationSink.cs`, `NativeSinkRegistrations.cs`, the Toolset (6 files), about 8 content files | b; P5-6 (the Space part) |
| P5-12l | `EquippedItemAppearance` fold; the joiners `ArmorPartAppearance`, `NeckAppearance`, `RobeAppearance`; the `TintMapApply` cycle step; the part list route | about 600 | `TintMapApplyService.cs`, `TintMapService.cs`, `ItemAppearanceRefreshService.cs`, 5 appearance-editing content singletons, about 6 content files | k |
| P5-12m | `TemporaryHitPointEffects`, `AbilityEffectScaling`; the `StatusEffectService` cycle step; `CombatMeleeDamageTakenEffectsService`, `CombatHeavyVibrobladeActivationService` | about 1,000 | `StatusEffectService.cs`, `CreatureStatService.cs`, `CombatDamageTakenEffectsService.cs`, `CombatAbilityWeaponActivationService.cs`, `CombatAbilityCostEffectsService.cs`, `CombatDamageTakenService.cs`, `CombatRecordHitPointReads.cs`, the mitigation part of P5-16b11, about 35 content files | b; P5-16b14; P5-16 (`HeavyVibrobladeActiveAbilityDefinitionBase`, the content files it owns) |
| P5-12n | `AbilityTargeting`, `LeadershipCommandScaling`; `CombatDeflectionAllyGuardService` | about 400 | `CombatAbilityStatusAppliedService.cs`, `CombatAbilityDefenseEffectsService.cs`, `CombatAbilityWeaponActivationService.cs`, `CombatDamageTakenEffectsService.cs`, `CombatDeflectionReactionService.cs`, `CombatAbilityAreaImpactService.cs`, about 60 content files | m |
| P5-12o | `EquipmentPredicates` (to Combat), `WeaponDamage`, `WeaponAttackTiming`, `CombatShotProfileService` (`WeaponShotProfile.Capture`), `WeaponImpactProfile` (its table to the impact store), `TwinPistolEquipmentErrors`, the `PistolAnimationRemap` fold; the off-hand cycle split; the `CombatAbilityImpactService` rider gate | about 1,000 | the P5-16b parts that call them, `CombatQueriesService.cs`, `AbilityImpactStore.cs`, `IAbilityImpactState.cs`, `MeleeTechniqueService.cs`, `AbilityImpactLifecycleService.cs`, `PairedRangedTraitsService.cs`, `TwinPistolMasteryService.cs`, `CombatAttackTimingService.cs`, `TwinPistolAbilityService.cs`, `AbilityActivationService.cs`, `CombatAbilityHitRidersService.cs`, the six readers of `WeaponImpactProfile.Get`, CombatSim, about 10 content files | c (it moves `IsSingleWeaponType`, the cycle step o needs); P5-16b14; P5-2o; P5-16 (`UsePerkFeat` and `AbilityImpactLifecycleService`'s line) |
| P5-12p | `GuiWindowBuilder` events recorded for `GuiService`; `SpaceObjectBuilder`'s checks; `StructureChangedAction` (service, port, registration) | about 450 | `GuiService.cs`, `GuiConstructedWindow.cs`, `PropertyCatalogService.cs`, the Space part, the 2 space object definitions | b; P5-6 |
| P5-12q | `ManagedEntryDepth` binding (D17) | about 40 | `ServerBootstrapper.cs`, `GameGeneration.cs`, `CombatRecordDamageEffectHooksService.cs` (none: it reads `Current`), `CoreSystems.md` | b |
| P5-12r | Native singletons, wave 1: the 13 free install classes (D16) | about 300, in place | `NativeSinkRegistrations.cs`, `ScriptHandlerOrder.txt` (no line changes; checked), `BootHandlerClassification.txt` | b |
| P5-12s | Native singletons, wave 2: `GetDamageRoll`, `ResolveAttackRoll`, `OnAIActionAttackObject`, `WeaponAttackAnimation`, `LegacyItemProperties`; `NativeHookAccess` deleted; re-inventory of `Native/` and `NativeSinks/` (expected: no lookup left); close-out (DependencyInjection.md "Reaching a service from static code", CoreSystems.md, HotReload.md rule 8, this guide's Progress, the README line) | about 200 | `NativeSinkRegistrations.cs`, `Readmes` | r; P5-16b14; P5-2o |

**Parallel lanes** (at most three agents, never two on the same files; every PR rebases and regenerates the baselines; the shared registration
files `ServiceRegistrations.cs`, `ContentRegistrations.cs`, `NativeSinkRegistrations.cs`, `GameServices.*.cs`, `ConvertedServices.json`,
`DomainMap.json`, `RemovedFacades.json`, `HandlerRenames.txt` and the allow-list of `ConvertedServiceContainerTests` take appends only):

- **Start:** a, then b alone (every later PR adds homes to its table).
- **Lane A (free now):** d1, d2, g, q, r in any order; they share no code file.
- **Lane B (crafting, serial):** f1, f2, f3.
- **Lane C (rules, serial):** h (after f2 and P5-16's `UsePerkFeat` split), i1, i2; j at any time after P5-2o.
- **After P5-2o:** c. **After P5-6:** k, l (serial), p. **After P5-16b14 and P5-16:** e, m, n (serial), o (also after c), then s.

With three agents and the in-flight items as today: b; then d1, d2, f1; then g, f2, q; then r, f3, j (after P5-2o); then c, h; then i1, e; then
i2, m; then n, o; then k, l, p (after P5-6); then s.

### Baseline lines each PR changes

- **`StaticLookups.txt`.** Each converted `Domain/` and `Core/` file's line goes in its PR (c: 7 helpers, `CreatureStatusEffect`, `AbilityDetail`,
  `CombatAreaPulses`, `FishingFightLifecycle`; `WeaponShotProfile` 3 -> 2, `EquipmentStatTotals` 4 -> 3; d1: 6 lines; d2: 6; e: 2; f1: 4; f2: 6; f3: 3;
  g: 4; h: 14; i1: 9; i2: 4; j: 4; k: 6; l: 1; m: 2; n: 2; o: 5 and P5-2o's 2; p: 3; q: 1; s: `Composition/NativeHookAccess.cs`; 92 of the 94
  `Domain/` lines in all). Lines grow where content and engine tests switch from a static call to a temporary property (D5): each PR lists them
  (for example `UsePerkFeat.cs` +1 in o,
  `HitPointLimitEngineTests.cs` +41 in m, `SingleWeaponEngineTests.cs` +21 in o, `EquippedItemAppearanceEngineTests.cs` +5 in l). Unit tests gain
  none (fixture properties). Expected after s: no `Domain/`, `Core/`, `Native/` or `NativeSinks/` line, except `StatusEffectBase.cs` (C7),
  `GuiViewModelBase.cs` (C3) and the lines P5-16b's D10 added to content and engine tests (P5-14).
- **`StaticState.txt`:** d1 `Domain.Gameplay.ServerRestart` 1 goes; q `Core.ManagedEntryDepth` 1 -> 2 (D17); s `Composition.NativeHookAccess` 1 goes.
  The `Native.*` lines of the install classes do not change (D16).
- **`UpwardEdges.txt`:** d1 `KeyItemIcon.cs` (2 lines); g `EquipmentStatTotals.cs` (2); h `PerkRequirementBeastRole.cs`, `PerkRequirementQuest.cs`;
  i1 `QuestRewards.cs`, `GuildTaskXpReward.cs`; o `EquipmentPredicates.cs`; p `StructureChangedAction.cs`. None added.
- **`LogicToContent.txt`:** j removes `SavedCharacter.cs`, `SavedCharacterDataStore.cs`, `SavedItem.cs`. o re-keys nothing (P5-2o's lines are
  P5-2o's). None added: the checkers and services name no content (D11 moves the one content rule type down).
- **`DomainCycles.txt`:** the pairs of "Dependencies" go where their last upward half goes; each PR states the result.
- **`ServicesPerType.txt`, `LargeTypes.txt`, `LongMethods.txt`, `DeferredResolution.txt`:** no line added (D9, D10); o may let
  `AbilityImpactLifecycleService` leave only if P5-16 has not already removed it (it is P5-16's line).
- **`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`:** member counts change and new edges into the ports appear; regenerate and explain each
  line (`EquipmentPredicates` moves its edges from `Domain/Items` to `Domain/Combat` in o).
- **Also per PR:** `ServiceRegistrations.cs`, `GameServices.<Domain>.cs`, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`,
  `HandlerRenames.txt` and `ScriptHandlerOrder.txt` (d1 `DMActions` 4, `LightsaberAudio` 2; e `PlayerTemporaryEffects` 2, `OnPlayerDying` 1; o
  `PistolAnimationRemap` 5; the cycle steps' new Rerun handlers in l, m, p and h), `ClockSeamFiles.txt` where a renamed file reads the clock
  (`TemporaryHitPointEffects`, `ReviveRules`, the craft worlds), `PlayerMessageAudit.json` rows keyed by a renamed file, `CoverageFloors.json`
  (`areaFiles` for engine-only code), the allow-list of `ConvertedServiceContainerTests` (the fold aliases), and `DebtReport.md` regenerated.

## Conflicts

**With in-flight and queued items.**

- **P5-16b (b7 to b14).** Until b14 merges, P5-12 edits no `Native/` file that b7 to b14 edit, no `NativeSinks/OnAIActionAttackObjectSink.cs` and no Combat part P5-16b creates or edits
  (`CombatOffHandCycleService`, `CombatPairedRangedShotService`, `TwinPistolAbilityService`, `Feature/TwinPistolCombatLifecycle.cs`,
  `Feature/PistolAnimationRemap.cs` and the parts of b7 to b14). The static helpers those files call stay static until then
  (P5-16b D9): c moves `IsSingleWeaponType` and redirects `WeaponShotProfile`'s accuracy read, neither of which a P5-16b file calls. The free
  `Native/` install classes of r (b3 and b4 moved their bodies; b5's recorder install keeps only `Install`) are edited by no later P5-16b PR, so r is the one P5-12 PR that edits `Native/` files before b14, and only those 13.
- **P5-2o.** It moves `PistolAnimationRemap` and `TwinPistolEquipmentErrors` into `Domain.Combat` (o converts them), and edits `AbilityService.cs`,
  `AbilityActivationService.cs`, `NamedAnimationService.cs`, `SaberRecalibration.cs` and `Native/LegacyItemProperties.cs`. c waits for it
  (`AbilityService.cs`), j waits for it (`SaberRecalibration.cs` is in `Feature/MigrationDefinition`), s waits for it (`LegacyItemProperties`).
- **P5-16 (`UsePerkFeat`).** e, h and o edit `UsePerkFeat.cs` or call sites its split rewrites, so they wait for that split. `ShipManagementViewModel`
  (P5-16, after the space revamp) is not edited: `PlayerShipAccess`'s members it calls become instance members.
- **P5-9 (`ItemService`).** P5-12 reads `IItemService` and adds one inherited port to `IItemService.cs` (g, `IAttackWeaponTypes`). If P5-9 moves
  `IsAttackWeaponType` or the `*BaseItemTypes` lists to a part, whichever lands second changes those receivers by script, as P5-16b recorded.
- **P5-6 (`SpaceService`).** k (the head scale call), p (the landing points port, the space object checks) edit the Space part that owns each
  member after P5-6, so they wait for it.
- **P5-14.** P5-12 keeps call text through temporary properties (D2), which C11 deletes with `GameServices`; content and engine tests convert in their
  waves. C2 shrinks by `EshanDailySupplyPrerequisite` (now Domain) and the `StoredObjectData` partials stay C2's. C7 and C3 keep the two bases (D18).
- **P5-15.** No `Lazy<>` is added or removed; the ports are interface extensions and registrations, not construction cycles.
- **Within P5-12.** "Order" serializes every shared code file (`CraftService.cs`: f1, f2, h; `QuestService.cs`: h, i1, i2; `TintMapApplyService.cs`: k, l;
  `CombatDamageTakenEffectsService.cs` and `CombatAbilityWeaponActivationService.cs`: m, n).

**With master.** Master holds these types at the paths of "Master porting". Since the last sync (`e43f6ca484`) master has three commits, and none
touches an in-scope file; #3627 edits `SearchRules.cs` and `ScavengeLifecycle.cs`, two callers whose static calls f1 and f2 respell, so the sync
before f1 carries them. Commits since 2026-10-01 on the busiest master files: `SavedCharacter.cs` 12, `TemporaryHitPointEffects.cs` 12,
`WeaponDamage.cs` 8, `EquippedItemAppearance.cs` 8, `EquipmentPredicates.cs` 7, `HelmetModelRenderer.cs` 7, `NwnCraftSessionWorld.cs` 4,
`QuestDetail.cs` 3, `AbilityTargeting.cs` 2, `CraftRankMilestones.cs` 1; since 2026-11-01, 9 in all (4 of them on `NwnCraftSessionWorld.cs`). No
master freeze is needed; every edit is ported by the table below.

## Master porting

From the PR that converts a type, the daily sync ports master's edits to it by hand into the file this table names, with a Port log row in the
status file's form: `| <master sha> (#<PR>) | <master path> (<member>) | <branch path> (<member>) | #<sync PR> |`. Master's calls into a converted
type are rewritten by `Apply-FacadeRemoval.ps1` from the D6 entries (bare instance calls keep their text and gain the import; static members get
`<Name>Service.`); the sync agent checks `-Check` is clean.

| Master file | Member or region | Branch file after P5-12 |
|---|---|---|
| `Service/AnimationService/AnimationPreviewCatalog.cs` | all | `Domain/Abilities/AnimationPreviewCatalogService.cs` |
| `Feature/AbilityDefinition/CombatAreaPulses.cs` | `ApplyCombatPulse`; the rest | `Domain/Abilities/AbilityService.cs`; `Domain/Abilities/CombatAreaPulses.cs` |
| `Feature/DMActions.cs` | all | `Domain/Administration/DMActionsService.cs` |
| `Feature/PlayerTemporaryEffects.cs` | all | `Domain/Character/PlayerTemporaryEffectsService.cs` |
| `Feature/AppearanceDefinition/TintMap/RobeModelRenderer.cs` | the members P5-2k left | `Domain/Character/RobeModelRendererService.cs` |
| `Feature/AbilityDefinition/TemporaryHitPointEffects.cs` | all | `Domain/Character/TemporaryHitPointEffectsService.cs` |
| `Feature/AbilityDefinition/AbilityEffectScaling.cs` | all | `Domain/Combat/AbilityEffectScalingService.cs` |
| `Feature/AbilityDefinition/AbilityTargeting.cs` | all | `Domain/Combat/AbilityTargetingService.cs` |
| `Feature/LightsaberAudio.cs` | all | `Domain/Combat/LightsaberAudioService.cs` |
| `Feature/AbilityDefinition/ReviveRules.cs` | all | `Domain/Combat/ReviveRulesService.cs` |
| `Service/CombatService/WeaponAttackTiming.cs` | all | `Domain/Combat/WeaponAttackTimingService.cs` |
| `Service/CombatService/WeaponDamage.cs` | `IsSingleWeaponType`; the rest | `Domain/Combat/EquipmentPredicatesService.cs`; `Domain/Combat/WeaponDamageService.cs` |
| `Service/CombatService/WeaponShotProfile.cs` | `Capture`; the record | `Domain/Combat/CombatShotProfileService.cs` (`Capture`); `Domain/Combat/WeaponShotProfile.cs` |
| `Service/CombatService/WeaponImpactProfile.cs` | the scope; the static `Profiles` table and `Get` (the branch moved them into `CombatQueriesService` at P2; P5-12o moves them on) | `Domain/Combat/WeaponImpactProfile.cs`; `Domain/Combat/AbilityImpactStore.cs` (behind `IAbilityImpactState`) |
| `Service/CraftService/Minigame/Fabricator/FabricatorSetup.cs` | `ForRecipe`; the rest | `Domain/Crafting/CraftService.cs` (`CreateFabricatorSetup`); the same file |
| `Service/PerkService/EquipmentPredicates.cs` | all | `Domain/Combat/EquipmentPredicatesService.cs` |
| `Feature/PistolAnimationRemap.cs` | all | `Domain/Combat/PistolAnimationService.cs` |
| `Feature/TwinPistolEquipmentValidation.cs` | `GetUnusableEquipmentError` | `Domain/Combat/TwinPistolEquipmentErrorsService.cs` |
| `Service/BeastMasteryService/BeastResistanceCalculator.cs`, `BeastStableCapacity.cs` | all | `Domain/Companions/<Name>Service.cs` |
| `Service/DroidService/DroidInstructions.cs` | all | `Domain/Companions/DroidInstructionsService.cs` |
| `Feature/AppearanceDefinition/ItemAppearance/EquippedItemAppearance.cs` | all | `Domain/Companions/ItemAppearanceRefreshService.cs` |
| `Feature/AppearanceDefinition/TintMap/HelmetModelRenderer.cs`, `NeckModelRenderer.cs`, `PartSkinModelRenderer.cs`, `ShoulderModelRenderer.cs`, `TintMapMaterialRegistry.cs`, `TintMapModelResolver.cs` | all | `Domain/Companions/<Name>Service.cs` |
| `Feature/AppearanceDefinition/ItemAppearance/ArmorPartAppearance.cs`, `NeckAppearance.cs`, `RobeAppearance.cs` | the members that call converted members; the rest | `Domain/Companions/<Name>Service.cs` |
| `Native/NeckAppearanceSerialization.cs` | the hook body | `Domain/Companions/NeckAppearanceSerializationHook.cs` (instance) |
| `Service/CraftService/CraftRankMilestones.cs`, `Minigame/Circuit/CircuitStyles.cs`, `Minigame/Forge/ForgeStyles.cs`, `Minigame/Gathering/GatheringStyles.cs`, `Minigame/CraftEnhancementReader.cs`, `Minigame/CraftMinigameXp.cs` | all | `Domain/Crafting/.../<Name>Service.cs` (same folders) |
| `Service/CraftService/Minigame/NwnCraftSessionWorld.cs`, `Service/ProspectingService/NwnProspectingWorld.cs`, `Service/ScavengeService/NwnScavengeWorld.cs`, `Service/FishingService/FishingFightLifecycle.cs` | constructors and `Instance`; the rest | the creator's constructor; the same file |
| `Service/AIService/AIScore.cs`, `AITarget.cs` | all | `Domain/Creatures/<Name>Service.cs` |
| `Service/AIService/AIContext.cs` | the constructor | `Domain/Creatures/AIContext.cs` and its creator `AIDecisionService` |
| `Service/ServerRestart.cs` | all | `Domain/Gameplay/ServerRestartService.cs` |
| `Service/KeyItemService/KeyItemIcon.cs` | all | `Domain/Items/KeyItemIconService.cs` |
| `Service/QuestContractService/QuestContractFactory.cs` | all | `Domain/Quests/QuestContractFactory.cs` (collaborator) |
| `Service/QuestService/QuestDetail.cs` | data; `CanAccept` to `Complete` | `Domain/Quests/QuestDetail.cs`; `Domain/Quests/QuestLifecycleService.cs` |
| `Service/QuestService/` objective, prerequisite and reward files | the check bodies; the data | `QuestObjectiveService.cs`, `QuestLifecycleService.cs`, `QuestRewardService.cs`; the same files |
| `Service/PerkService/PerkRequirement*.cs`, `Service/AbilityService/AbilityRequirement*.cs`, `Service/CraftService/Recipe*Requirement.cs`, `MutationRequirementDayOfWeek.cs` | the check bodies; the data | `PerkService.cs` (Companions and Quests checks for `BeastRole`, `Quest`), `AbilityRequirementCheckService.cs`, `CraftService.cs`, `BeastIncubationService.cs`; the same files |
| `Feature/QuestDefinition/EshanDailySupplyPrerequisite.cs` | all | `Domain/Quests/EshanDailySupplyPrerequisite.cs` (data); its check in `QuestLifecycleService.cs` |
| `Service/MigrationService/SavedCharacter.cs`, `SavedCharacterData.cs`; `Feature/MigrationDefinition/StoredObjectData*.cs` | per the j PR's split table | `Domain/Foundation/SavedCharacterDataService.cs`, `SavedCharacter.cs`, the Foundation core and the content partials |
| `Service/SpaceService/PlayerShipAccess.cs` | all | `Domain/Space/PlayerShipAccessService.cs` |
| `Service/PropertyService/StructureChangedAction.cs` | all | `Domain/World/StructureChangedActionService.cs` |
| `Service/GuiService/GuiWindowBuilder.cs` | the event registrations in `Build` | `Domain/UI/GuiWindowBuilder.cs` (recording) and `GuiService.cs` (registering) |
| `Core/ManagedEntryDepth.cs` | `Enter` | the same file |
| `Native/<HookFile>.cs` installs | the install handler | the same file, instance method |

## Settled questions

1. **Pure members stay static on the service class** (D4), not instance members, so tools and container-built callers of pure members need no
   container or dependency.
2. **The helper's class is renamed `<Name>Service`** and the property keeps the old name (D2, CS0229).
3. **Upward calls are removed now, not carried into the constructors** (D7), with the port precedent of P5-15a.
4. **Rule objects: a type switch in the owning service** (D11), not a context parameter (method injection, owner decision 8) and not made
   content (611 builder sites would change).
5. **Over-limit callers are split in the converting PR** (D9), with the cuts named in "Limits and overflow parts".
6. **`Native/` install classes become singletons under their names** (D16), which removes `NativeHookAccess`; `ManagedEntryDepth` is bound (D17).
7. **Engine tests keep the property until C9** (D5, D19), as P5-16b D10 did.
8. **`StatusEffectBase` and `GuiViewModelBase` stay with C7 and C3** (D18).

## Open questions for the owner

None. No decision here changes player-visible behaviour or stored data: every moved body is token-identical apart from the named rewrites, the D3
redirects call the same pure rule the forward called, the cycle steps and listener lists call the same member with the same arguments at the same
point (each with one registered implementation), handlers keep their events and positions, no carried key changes, and the saved-character split
writes the same bytes. The one static field added (`ManagedEntryDepth`'s binding) joins a `StaticState.txt` line that already waits for the owner's P5-0
classification, for the same reason.

## Risks

- **Overflow cuts.** Seven callers are cut to make room (the overflow table). Each cut moves whole members with their order kept; the token
  comparison shows them as moves and the engine tests of m, n, e and o cover the flows. A reviewer regenerates `ServicesPerType.txt` in d2, e, m, n
  and o to confirm no line appears.
- **Registration timing.** The cycle steps register in Rerun handlers right after their host's; a missing or misplaced line would leave a list
  empty, so the call would be skipped. The new tests of m, l, p and h pin that each list holds its one implementation after boot and after a reload.
- **Rule-object dispatch.** A rule type with no checker case throws at the first check. The reflection test of h and i1 lists every implementation
  and fails for a missing case; master adding a rule type is a sync step (add the case).
- **Content call text.** Pure members respell in about 200 content and tool files (mostly `AbilityTargeting`, `CraftRankMilestones`,
  `CraftMinigameXp`). Master's edits to those files merge by the facade tool's `constants` rewrite (D6); a sync that skips the tool fails to build.
- **Temporary properties.** About 45 properties and 4 alias lines are added to `GameServices`; each is a lookup until C11, and `StaticLookups.txt`
  grows for content and engine tests by the calls that were static. The debt report shows the moves; P5-14's waves remove them.
- **`StatusEffectService` headroom.** It is at 998 lines; m must not add a line net. If the port step cannot fit, the fallback is to move the
  vitality limit-check member pair (12 lines) to `StatusEffectNativeService` (part 5 of the status effect split), which takes the port instead.
- **`CraftService` reaches 10 services** after h (7 after f1, 9 after f2). A later master change that gives it another dependency needs a cut;
  the fallback is to move the recipe requirement members (h) into a new Crafting part `CraftRecipeRequirementService` (2 services: DB, Perk).
- **The appearance group.** k and l convert 14 classes of one tight group (the design's loop of 12, P5-11d moved them in); a missed joiner would
  add a lookup to a static class. `StaticLookups.txt` must show no new `Domain/Companions` line after k and l.

## Progress

P5-12a: this guide (2026-12-02). P5-12b: the test groundwork, `StaticHelperSource` and 38 readers repointed (2026-12-02, "P5-12b as built" below). P5-12d1: six static helpers become services (2026-12-02, "P5-12d1 as built" below). P5-12q: `ManagedEntryDepth` bound at composition, D17 (2026-12-02, "P5-12q as built" below). P5-12d2: five static helpers become services and `AIContext` takes its services (2026-12-02, "P5-12d2 as built" below). P5-12g: the three recorder scopes and `EquipmentStatTotals` take what their creator passes (2026-12-03, "P5-12g as built" below). P5-12f1: `CraftRankMilestones` and the three style helpers become services (2026-12-03, "P5-12f1 as built" below). Next: r (gate queue), f2 (building), then the rest of "Order".

### P5-12b as built (2026-12-02)

Tests only; no production file changed (0 lines, so no coverage entry, baseline, registration or handler changed). Base `b80e3a2763` (the feature branch after the P5-12 map). 41 files: 3 new
(`Tests/Support/StaticHelperReader.cs`, `Tests/Support/StaticHelperSource.cs`, `Tests/Service/StaticHelperSourceTests.cs`) and 38 test files changed. Every later P5-12 PR runs the reader files and the 38 tests
unchanged: it edits no needle and no reader test. What a PR may still touch is `StaticHelperSource.Homes` (append the files its moves create to the list of the file they came from), and the four harness tests named
below, whose harness compiles the moved text. **No in-game surface:** the PR changes no production code, so no CombatSim run, engine test, hot reload check or client run applies (the map's "Tests" section skips them
for b); the handoff says so.

- **Reader.** `StaticHelperReader` (instance: a repository folder, a table of homes and receiver names, so its tests run on a small folder) and `StaticHelperSource` (the static entry with the real table `Homes`,
  109 files), the form of P5-16b1's `NativeCombatReader` and `NativeCombatSource`. A home is a file that holds the code of a file the helper started in: the file itself, then the files the map's "Homes" names
  (the service, the fold host, the part), in reading order; a home that does not exist is skipped. `Read(files)` is the combined text with receivers dropped; `Member(file, name)` the text of a method, constructor,
  property or field in any home of that file (overloads of one home read together; a name declared in two homes is an error that names both, so a copy left behind by a move shows); `HomeOf`, `Members`, `PathsOf`,
  `HomesOf`, `NodesOf<T>` (Roslyn nodes of the normalised homes), `Require(file, needles)` (the text, or an error that names the file, the needle and the homes read), `Normalise(text)` (for a caller's text) and
  `WithoutModifiers(declaration)`; `ReadRaw(files)` returns the homes as the files hold them, for the four tests that compile the production text into a harness that supplies the receivers itself (no needle reads it).
  `Normalise` drops, in code only (string and character literals and comments keep their text), the receivers the moves change: `Name.` and `NameService.` for a key of the table and for every property of
  `GameServices` (found by reflection, so a property a PR adds is covered; a moved body reads the other services through injected fields, `DB.Set(` becomes `_db.Set(`), the same behind `GameServices.`,
  `_<camelName>.` (the field a container-built caller holds a service in; both camel forms of a name with a run of capitals, `_aiTarget` and `_aITarget`), and `requirement.` (D11's rule receiver). A file name
  (`AITarget.cs`) keeps its extension, and `Other.Name.`, `xName.` and `NameRules.` are not receivers. Nothing else is rewritten, so a changed condition, a removed or reordered call, or a different argument still
  fails a needle. The type `GameServices` is named by its full name through reflection, not as an identifier, so `StaticLookups.txt` stays.
- **Homes** (today: one home each, the file itself; the table has 109 files, each later PR appends its homes). `Domain/Abilities`: `AbilityRequirementFP`, `AbilityRequirementItem`, `AbilityRequirementStamina`,
  `AnimationPreviewCatalog`, `CombatAreaPulses`. `Domain/Administration`: `DMActions`. `Domain/Character`: `CreatureStatusEffect`, `EquipmentStatTotals`, the nine `PerkRequirement*` files,
  `PlayerTemporaryEffects`, `RobeModelRenderer`, `StatusEffectSelectors`, `TemporaryHitPointEffects`. `Domain/Combat`: `AbilityEffectScaling`, `AbilityTargeting`, `CombatRecordAbilityCostScope`,
  `LeadershipCommandScaling`, `LightsaberAudio`, `ReviveRules`, `WeaponAttackTiming`, `WeaponDamage`, `WeaponImpactProfile`, `WeaponShotProfile`. `Domain/Companions`: the renderers, resolvers and appearance
  helpers (`ArmorPartAppearance`, `BeastCombatStatCalculator`, `BeastResistanceCalculator`, `BeastStableCapacity`, `DroidControllerReader`, `DroidInstructions`, `EquippedItemAppearance`, `HeadScaleAppearance`,
  `HelmetModelRenderer`, `IncubationProjection`, the three `MutationRequirement*`, `NeckAppearance`, `NeckAppearanceSerializationHook`, `NeckModelRenderer`, `PartSkinModelRenderer`, `RobeAppearance`,
  `ShoulderModelRenderer`, `TintMapColorResolver`, `TintMapMaterialRegistry`, `TintMapModelResolver`). `Domain/Crafting`: `CraftRankMilestones`, `GatheringLevels`, `NwnProspectingWorld`, `NwnScavengeWorld`,
  `RecipePerkRequirement`, `RecipeUnlockRequirement`, and under `Minigame/`: `CircuitPerkLines`, `CircuitStyles`, `CraftEnhancementReader`, `CraftMinigameXp`, `CraftSessionLifecycle`, `FabricatorSetup`,
  `ForgePerkLines`, `ForgeStyles`, `GatheringPerkLines`, `GatheringStyles`, `NwnCraftSessionWorld`, `NwnQuickCraftWorld`, `PlayerFileCheckpointHook`, `NwnPayoutWorld` and `ResearchXpRules` (`Research/`).
  `Domain/Creatures`: `AIContext`, `AIScore`, `AITarget`. `Domain/Foundation`: `CombatRecordAttributionScope`, `CombatRecordHealingReactionScope`, `SavedCharacter`, `SavedCharacterData`,
  `SavedCharacterDataStore`, `SavedItem`, `ServerMigrationProgress`. `Domain/Gameplay`: `ServerRestart`. `Domain/Items`: `EquipmentPredicates`, `KeyItemIcon`. `Domain/Quests`: `BeastAssistedKillObjective`,
  `CapstoneProofKillObjective`, `CombatObjective`, `GuildTaskXpReward`, `KillTargetObjective`, `QuestContractFactory`, `QuestContractPrerequisite`, `QuestContractReward`, `QuestDetail`, `QuestRewards`,
  `TwinPistolTrialObjective`. `Domain/Space`: `PlayerShipAccess`, `SpaceObjectBuilder`. `Domain/UI`: `GuiWindowBuilder`. `Domain/World`: `FishingFightLifecycle`, `NwnFishingFightWorld`, `StructureChangedAction`.
  `Feature`: `PistolAnimationRemap`, `TwinPistolEquipmentValidation`, `QuestDefinition/EshanDailySupplyPrerequisite`. `Core`: `ManagedEntryDepth`. `Composition`: `NativeHookAccess`. Rule types the map lists
  that have no file of their own (`GoldReward`, `XPReward` and the other rewards, objectives and prerequisites inside `QuestRewards.cs` and its neighbours) are not keys; a PR that moves one adds a key for the file that
  holds it. The `Native/` install classes of r and s have no key: no test reads one by name, and `NativeCombatSource` reads those P5-16b moves.
- **Readers repointed** (38 test files; 111 needles in 26 of them, the other 12 change only the read). Each keeps its test names and what it asserts. The needles name no receiver and, for a declaration, no modifiers
  (`static` is dropped and `private` raised by the moves); where D11 adds the rule as a first parameter the needle stops at the member name and its open parenthesis (`bool CanComplete(`).
  - `QuestDetail.cs`: `DeadPlayerXPTests` 5 (the three `QuestDetail` methods are extracted by `bool CanComplete(`, `bool Advance(`, `void Complete(`; the guard needles `if (!CanComplete(` and `GiveReward(`),
    `GuildTaskXpRewardTests` 4 (`void Complete(`, `Set(dbPlayer)`, `GiveReward(`), `QuestEncounterTests` 1, `QuestJournalProgressionTests` 0, `QuestLifecycleTests` 0 (`ReadRaw`, harness).
  - `TemporaryHitPointEffects.cs`: `TemporaryHitPointRecordingTests` 3, `TemporaryHitPointCapacityTests` 0, `TemporaryHitPointStackingTests` 0 (the file the scan leaves out is the homes of the helper),
    `ForceLightGuardianTests` 9 (also `AbilityEffectScaling.cs`), `LeadershipCombatUpgradeTests` 6.
  - `AbilityEffectScaling.cs`, `WeaponDamage.cs`: `FirstAidCombatUpgradeTests` 7, `CombatDamageTests` 3 (`AbilityEffectScaling.cs` read added beside its loop, `WeaponDamage.cs` read).
  - `AbilityRequirementFP.cs`, `AbilityRequirementStamina.cs`, `AbilityRequirementItem.cs`: `CrossSkillPerkInteractionSafetyTests` 4 (the order of the cost and the restore: `ReduceStamina(player, ` and
    `ReduceFP(player, ` stop before the argument, which D11 respells `requirement.RequiredSTM`), `ForceDarkManipulatorTests` 3 (the reads are of the stamina requirement; the needles are the creeping terror caller's), `FirstAidCombatUpgradeTests` (above).
  - `PerkRequirementBeastLevel.cs`, `PerkRequirementBeastRole.cs`: `BeastmasterCombatUpgradeTests` 1 (both files, by key).
  - `AITarget.cs`: `AIModelTests` 5 (four declaration needles without modifiers and the constant), `AllyTargetSelectionTests` 0 and `HiddenEnemyAreaAbilityTests` 0 (`ReadRaw`, harness).
  - `LightsaberAudio.cs`: `ForceSensitiveEspionageTests` 1. `AbilityTargeting.cs`: `MimicryTests` 2. `EquipmentPredicates.cs`: `ArmorDualWieldTests` 6. `CombatAreaPulses.cs`: `AbilityAreaVisualEffectTests` 0.
  - `PlayerTemporaryEffects.cs`: `PlayerGhostRestoreTests` 1 (the handler regex allows `static` and `public` or neither), `ImmobilizedStatusEffectTests` 1 (also `NwnCraftSessionWorld.cs`).
  - `NwnCraftSessionWorld.cs`: `CraftFileSequenceReaderTests` 2 (the accessor signatures go through `WithoutModifiers`, so the `TestCase` names stay; the owner of the sequence locals is any home), `FoodDurationTextTests` 0.
  - `NwnScavengeWorld.cs`: `ScavengePointSourceTests` 4, `GatheringPerkRegressionTests` 8, `SearchSetupTests` 0 (the scan must reach each home of the world).
  - `CircuitStyles.cs`, `ForgeStyles.cs`, `GatheringStyles.cs`, `PlayerTemporaryEffects.cs`: `CraftingStyleSelectionTests` 16 (the callers' text goes through `Normalise` for needles with a receiver inside, `.TriggerRefund(RemoveUnowned)`).
  - `CraftMinigameXp.cs`: `CraftMinigameXpTests` 1 (the call of `BaseXp` is found by `BaseXp(recipe, rank)` in the normalised text, because the member name alone is also the research payout's; the file that holds the
    pace members is the homes of the helper).
  - `PistolAnimationRemap.cs`: `PistolAnimationRemapTests` 3, `ReworkedAbilityAnimationTests` 2. `StructureChangedAction.cs`: `PropertyOnDemandLoadingTests` 4.
  - `TintMapModelResolver.cs`, `EquippedItemAppearance.cs`: `TintMapReviewTests` 9 (ten reads), `TintMapColorResolver.cs`: `TintMapSavedColorTests` 0 (`ReadRaw`, harness).
  - `KillTargetObjective.cs`: `PlayerMessageAuditTests` 0 (the file of the list becomes its homes). `CreatureStatusEffect.cs`: `ClockSeamSourceGuardTests` 0 (its fixed entry becomes "a home of the file is listed").
  - Needles in these files that name a converted helper as the receiver of a call in a caller (`AbilityEffectScaling.ApplyTemporaryHP(`, `CraftRankMilestones.RequiredRankForTier(`, `EquippedItemAppearance.Refresh(`
    and the like) are receiver-free too; where the receiver sits inside the needle (`if (CraftRankMilestones.GetHarvesterTier(user) < requiredLevel)`) the caller's text goes through `Normalise` first.
- **Left alone, and why.** Native hook code is P5-16b's: `CombatOffHandCycleServiceTests` (reads `OnAIActionAttackObjectSink.cs`), `BareHandedAttackSkillTests`, `CombatAttackDelayTests`, `ForceConversionStanceTests`,
  `WeaponDeflectionTests` (a message names `Native/AttackRollDefense.cs`) and the `NativeHookFamilies` of `ClockSeamSourceGuardTests` already read through `NativeCombatSource`; `PlayerFileCheckpointHookTests` only names
  its file in a comment. No test reads a `Native/` install class of r or s, `ManagedEntryDepth` or `NativeHookAccess` by name. Eight test files read content or callers (not a helper's file) with a needle that names a
  converted receiver, and are not among the 38: `BeastStableQuestTests` (`BeastStableCapacity.`), `CharacterSheetCombatUpgradeTests` (`WeaponAttackTiming.`), `DevicesGrenadierTests` (`AbilityTargeting.`),
  `ForceLightConsularTests` (`CombatAreaPulses.`), `GeneratedWeaponPerkBehaviorTests` (`EquipmentPredicates.`, `AbilityTargeting.`), `GatheringXpTests` (`GatheringLevels.`), `ResearchPerkRegressionTests`
  (`CraftRankMilestones.`, 12 needles) and `ResearchGrantRulesTests` (`CraftRankMilestones.`). They keep their needles: the caller's text only changes where a PR respells a static member (D4), so the PR that does
  (f1 for `CraftRankMilestones`, d2, c, n, o) edits the needle of the member it respells, unless the owner wants these made receiver-free here first.
- **Departures from the map.** (1) The reader is two types, so that its own tests need no production files in other homes (P5-16b1's form). (2) Receivers include every property of `GameServices`, not only the
  converted names: a moved body reads its other services through injected fields, so `DB.Set(` must read as `Set(`. (3) Declaration needles lose their modifiers, and a needle for a member whose parameters D11 changes
  stops at the open parenthesis. (4) Four tests compile the production text into a harness (`QuestLifecycleTests`, `TintMapSavedColorTests`, `AllyTargetSelectionTests`, `HiddenEnemyAreaAbilityTests`); they read through
  `ReadRaw`, which keeps the receivers the harness supplies, and the PR that moves the member (i2, k, d2) owns the harness, as P5-16b1 did for `ForceConversionStanceTests`. (5) `MessageInventory_CoversEveryRuntimeCallSite`
  compares `PlayerMessageAudit.json` by file path and call text, so the PRs that rename a file or change a receiver in a message call keep editing those rows, as the map's "Also per PR" says; the reader cannot
  make a row receiver-free. (6) Needles that name a field the checker reads (`requiredSTM`) cannot be receiver-free (the casing changes with the property), so they stop before it.
- **Proof that each needle matches as before** (a temporary test, kept outside the repository, run at the head with the base text of each test from `git show b80e3a2763:<file>`): every changed string literal of the 38
  files was paired with the literal it replaced (a longest-common-subsequence alignment of the two literal lists), and for the file or files the test reads the old needle was searched in the file as it is and the new
  needle in the text `StaticHelperSource` returns, line by line (needles with a receiver in the middle were compared against the normalised caller text; squashed needles against the squashed text). 111 pairs:
  101 match on exactly the same lines in the file the test reads. The other ten are not differences: the handler regex pair (a regex, one match, the handler at `PlayerTemporaryEffects.cs:96`, before and after), the pistol call (`SynchronizeOnLogin(player);` matched
  the Katar call on the line before, so the test now finds the call that no receiver precedes, in the normalised text, line 40 as before), `Set(` (one match in `SetItemColorInPlace`, where the old needle
  had one; the other files that hold a `Set(` are not read), `BaseXp(` (replaced by `BaseXp(recipe, rank)`, which matches the one line the old needle did, `CraftSessionLifecycle.cs:461`), two `NotContain` needles that
  match nothing in the file the test reads, before or after (`HasMainHandLightsaber`, `HasMainHandVibroblade`), a multi-line needle whose pair the alignment split (`if (Stealth.IsConcealed(player))` ... matched
  line 36 before and `if (IsConcealed(player))` ... matches it now), two pairs where a path became a key (`Domain/Crafting/Minigame/NwnCraftSessionWorld.cs`, `Feature/PistolAnimationRemap.cs`), and a
  `Select(Player,_styleRows[row])` needle compared by hand (one match in the method before and after).
- **Tests.** `StaticHelperSourceTests` (46 cases): a member is found in the old file, in the service and in the fold host; a field and a property are members; overloads in one home read together; a member that moved reads the
  same before and after; a needle with a receiver matches before and after a move; a member found in two homes is reported with both homes; a missing member names the file and the homes read; a needle that matches
  nothing fails with the file, the needle and the homes read; an unlisted file says where to add it; a home that does not exist is skipped; the homes read once, in order; 11 receiver forms are dropped (`Name.`,
  `GameServices.Name.`, `NameService.`, `_name.`, both camel forms, a name with a run of capitals, `requirement.`, a receiver inside an expression); 10 texts stay as they are (string, character, comment, interpolated and
  raw string literals, `Other.Name.`, `xName.`, `NameRules.`, `attacker.requirement.`, a file name); `ReadRaw` keeps the receivers; `NodesOf` reads every home; five declaration needles lose their modifiers; the real
  table: every file has a home that exists, the first home is the file itself, and a real read, member and home are as expected.
- **Runs** (`SWLOR.Game.Server.Tests --no-build`, base `b80e3a2763` plus this PR; the hak submodule is not checked out, and `SWLOR_Haks/sw_2da` was copied from the main checkout into this worktree and into the base
  scratch worktree so the tests whose repository-root search needs `sw_2da/feat.2da` read this worktree and not the main checkout's older files): the 38 repointed classes and `StaticHelperSource`
  (823 tests: 788 passed, 35 failed; each of the 35 also fails at the base, and each reads a hak folder other than `sw_2da`: `sw_tlk`, `sw_shader`, `sw_tint_mtr`, icons and the tools folder, none a file of this PR);
  the always filters `StaticHelperSource` 46, `ConvertedService` 862, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `ReloadCarryHistory` 3,
  `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `ContentFactory` 19 (all pass; every filter matched tests). `SWLOR.Architecture.Tests`: 298
  passed, no baseline changed (a first version of the reader named `GameServices` as an identifier and added a `StaticLookups.txt` line; it now names the type by its full name). `SWLOR.Game.Server.CharacterizationTests`: 148 passed, no expectation changed. The whole of
  `SWLOR.Game.Server.Tests`, unfiltered, once: 21,311 tests, 21,143 passed, 3 skipped, 165 failed. The same suite at the base (`b80e3a2763`) in a scratch worktree outside the main checkout, with the same `sw_2da`:
  21,265 tests (the 46 new ones are the difference), 21,093 passed, 3 skipped, 169 failed. **No test fails at the head that does not fail at the base.** The 165 are the missing hak submodule (544 messages name a path
  under `SWLOR_Haks`: `sw_tlk`, `sw_shader`, `sw_cr_creature`, `sw_t_*` tilesets, `sw_tint_mtr`, `sw_ui` and the model, walkmesh and icon folders); the four that fail only at the base
  (`BaseTlkOverrides_UseCanonicalCombatUpgradeTerminology`, `CustomTlk_UsesCombatUpgradeAttributeAndAccuracyNames`, `Production2das_CustomTlkReferencesResolveOrUseTheDocumentedBlankBiography`,
  `ReopeningAfterWardrobeOrSettingsLoadsThePartPictures`) find the repository root by a hak folder (`DirectoryNotFoundException` at the base), which a worktree inside the main checkout reaches by walking up to the main checkout and the scratch worktree
  outside it cannot; none reads a file of this PR.


### P5-12d1 as built (2026-12-02)

Base `4ffde06a93` (P5-12b). Six static helpers become services: 736 lines before; the six services 820 lines, 6 new interfaces 179 lines, 2 Items ports and their 2 enums 69 lines. Tests: 69 new.

| Helper | Lines (base -> service) | Services taken | Instance members | Stays static |
|---|--:|---|---|---|
| `DMActions` -> `DMActionsService` (Administration) | 112 -> 126 | `IDBService`, `IGuiService` | `GrantRPXPViaDMCommand` (interface), the 4 handlers | `MakeInventoryUndroppable`, `MarkDMSpawnedPlaceable` |
| `LightsaberAudio` -> `LightsaberAudioService` (Combat) | 154 -> 166 | `IStealthService` | the 2 handlers (empty interface) | `SilenceWhileHidden`, `RestoreAfterHidden`, `RemoveHum`, the private counters |
| `ServerRestart` -> `ServerRestartService` (Gameplay) | 26 -> 40 | `IStatusEffectSessionService` | `BootAllPlayers`, `IsRestarting` | none |
| `KeyItemIcon` -> `KeyItemIconService` (Items) | 153 -> 165 | `IKeyItemFieldNoteLookup`, `IKeyItemSongLookup` | `GetIconResref` | the 18 resref constants, the 3 icon tables |
| `PlayerShipAccess` -> `PlayerShipAccessService` (Space) | 157 -> 164 | `IDBService` | the 4 members (`SearchAll` private instance) | none |
| `AnimationPreviewCatalog` -> `AnimationPreviewCatalogService` (Abilities) | 134 -> 159 | `IAbilityCatalog`, `IAuthorizationService`, `INamedAnimationService`, `IPerkService` | `Entries`, `Clips`, `CacheCategories`, `CreateEntries`, `Search`, `CanUse`, `Play` | `OtherCategory`, `Entry`, `CreateClips`, `Matches`, `IsAllowed`, `GetController` |

Other production files: `DroidDespawnService` takes `IServerRestartService` (5 -> 6 services); `StealthService` and `DMBlueprintCatalogService` respell their static calls; `IIncubationFieldNoteService` and `IMusicService` extend the two ports and their services implement them; `AnimationPreviewChatCommand`, `DebuggingChatCommand`, `AnimationDebugViewModel` and `KeyItemsViewModel` respell static members and read the temporary properties; the registration files, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json` (6 entries), `HandlerRenames.txt`, `ScriptHandlerOrder.txt` and `BootHandlerClassification.txt` (renamed in place, no line moved).

- **Departures from the map (the code or a guard disagreed).** (1) `AnimationPreviewCatalog.Clips` cannot stay static: `Converted_services_hold_no_static_mutable_state` rejects a static property of a converted service. `Clips` is an instance property built once per instance by the public static `CreateClips()` (no state), so `CreateEntries`, which reads it, is an instance member too; `AnimationPreviewChatCommand.Clips` returns `CreateClips()`. The `StaticState.txt` line therefore goes (the map kept it). (2) `Entry.Play` reached `NamedAnimation`, so it becomes the service member `Play(entry, creature)`; its two callers change from `entry.Play(x)` to `AnimationPreviewCatalog.Play(entry, x)`. Master's callers of it need that edit at the sync. (3) The ports answer in Items-owned terms, because a port that returned `FieldNoteDetail` or `MusicSong` would keep the two upward edges: `IKeyItemFieldNoteLookup.TryGetFieldNoteAcquisition` and `IKeyItemSongLookup.TryGetSongCategory`, with the enums `KeyItemFieldNoteAcquisition` and `KeyItemSongCategory` that carry the names and values of `FieldNoteAcquisitionType` and `MusicCategoryType` (the services convert by value; `KeyItemIconServiceTests` pins the names and values). The two bodies read `acquisition` and `category` where they read `note.Acquisition` and `song.Category`. (4) `IsRestarting` is a private `[ReloadState(Runtime)]` field behind a get-only property. (5) The two port aliases join the allow-list of `Every_domain_service_in_the_container_is_listed_as_converted`; `TypeMovesDataTests` accepts a moved type that lives in `<Name>Service.cs` (D2 deletes the old file). (6) `LightsaberAudioService` goes to the `Engine-only code` coverage area (its hum count and removal read the native effect list; 40% unit coverage, the rest by engine tests).
- **Token comparison** (Roslyn, base against head, modifiers, injected-service receivers and the namespace ignored; the tool is kept outside the repository, result in the evidence folder): 62 members, 57 identical, 5 different, each a named rewrite: `IsRestarting` and `BootAllPlayers` (departure 4), `GetIconResref` and `GetMusicIconResref` (departure 3), `Entry` (loses `Play`, departure 2; the moved `Play` reads `entry.` for the record's fields and the injected `_namedAnimation`).
- **Baselines.** `StaticLookups.txt`: the 6 helper lines go; engine tests and content grow where a static call became a property read: `HotReloadPlayerEffectsEngineTests` new line 3 (`DMActions`, `LightsaberAudio` binding checks and `ServerRestart`), `ShipManagementAccessEngineTests` 51 -> 62, `AnimationPreviewChatCommand` new line 3, `DMToolsChatCommand` 6 -> 7, `AnimationDebugViewModel` 4 -> 12, `KeyItemsViewModel` 6 -> 7, `ShipManagementViewModel` 111 -> 115, `ServerTasks` 12 -> 13. `StaticState.txt`: `ServerRestart` and `AnimationPreviewCatalog` go. `UpwardEdges.txt`: the 2 `KeyItemIcon.cs` lines go. `DomainCycles.txt`: `Companions <-> Items` and `Items <-> World` go. `CrossDomainEdges.txt`: `Items -> Companions` and `Items -> World` lose their `Domain/Items` line; `EdgesIntoCoreAndPlatform.txt`: `Domain/Administration -> Platform/Composition` goes and `Domain/Gameplay -> Platform/Composition` becomes `Platform/Core` (the reload attribute); member-count-only changes were reverted. `ServicesPerType.txt`, `LargeTypes.txt`, `LongMethods.txt`, `LogicToContent.txt`, `DeferredResolution.txt`: no change.
- **Coverage** (`SWLOR.Game.Server.Tests` alone, head against base, same measure; the whole-solution floors are not reproducible from one project): `DMActionsService` 100%, `KeyItemIconService` 100%, `ServerRestartService` 100%, `PlayerShipAccessService` 97.6%, `AnimationPreviewCatalogService` 99%, `LightsaberAudioService` 39.8% (engine-only area). Areas, base -> head: Abilities 95.53 -> 95.66, Administration 94.66 -> 94.68, Character 86.69 -> 86.69, Combat 94.65 -> 95.04, Companions 84.65 -> 84.68, Gameplay 60.87 -> 100, Items 93.57 -> 93.83, Space 20.98 -> 24.92, Social 96.11 -> 96.09 (an unchanged area, timing noise), the rest equal. No `Domain/` floor changed except the `areaFiles` entry.
- **Tests.** The always filters, with the d1 names, all matched tests: `ConvertedService`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerSessionClassification`, `ReloadCarryHistory`, `ReloadStateCarrier`, `ReloadAdoption`, `ReloadDigest`, `ClockSeamSourceGuard`, `PlayerMessageAudit`, `ContentFactory`, `StaticHelperSource`, `DMActions`, `LightsaberAudio`, `Stealth`, `ServerRestart`, `DroidDespawn`, `KeyItemIcon`, `KeyItemsWindow`, `Music`, `IncubationFieldNote`, `PlayerShipAccess`, `AnimationPreview`, `AnimationDebug`, plus `TypeMoves`, `FacadeRemoval`, `HandlerRename`: 1,661 tests, 1,656 passed; the 5 failures are the two musician hak tests and the two key item icon file tests (all fail at the base: missing hak folders) and `MessageInventory_CoversEveryRuntimeCallSite` (below). `SWLOR.Architecture.Tests` 298 (297 passed, 1 skipped), `SWLOR.Game.Server.CharacterizationTests` 148 passed, no expectation changed. No `StaticHelperSource` needle was edited; the table gained the six service files.
- **Whole `SWLOR.Game.Server.Tests`, once, unfiltered** (with `sw_2da` copied in, the base in a scratch worktree outside the checkout with the same copy): head 21,380 tests, 21,211 passed, 3 skipped, 166 failed; base 21,311 tests, 21,139 passed, 3 skipped, 169 failed. At the head only: `MessageInventory_CoversEveryRuntimeCallSite`, because six `PlayerMessageAudit.json` rows are keyed by `Domain/Administration/DMActions.cs` (now `DMActionsService.cs`; only the file changed, no message text); the owner regenerates it with `ExportPlayerMessageAudit.ps1`, the file is untouched. At the base only: the four tests that find the root through a hak folder (as in P5-12b). The other 165 are the missing hak folders.
- **Engine tests** (host entry, same module, haks and filter `Weather|ShipManagement|DMToolbar|KeyItemActivation|MusicCollection|PlayerItemMigration|Characterization`, base and head): 74 tests each, 74 passed at both, per-test outcomes identical, no characterization snapshot changed. The map's `KeyItemEngineTests` is `KeyItemActivationEngineTests`; no engine test of the animation preview exists (the unit tests `AnimationDebugTests`, `NativeAnimationPreviewTests` and the others cover it). `HotReloadPlayerEffectsEngineTests` also checks each handler's target is this generation's service instance, that the DM-spawn code records a spawned object and that `ServerRestart.IsRestarting` is false.
- **Hot reload** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`, head): 2 reloads applied, 253 to 255 cache digests and 87 adopted-state digests match in each generation; the 16 `HotReloadPlayers` scenarios pass in each generation, including the lightsaber hum restored after re-equip, the 8 handlers bound once each to that generation's instance, the DM spawn record and `IsRestarting` false.
- **Client evidence** (live stacks `p512d1-*`, the Linux client in Docker, base and head built from the same module, haks, character and steps, `SWLOR_ENVIRONMENT=test`; a temporary driver built outside the repository and compiled into both server builds, active only with an environment switch, reads commands from a file in the server home; screenshots, audio and logs under `C:/Temp/mr-p5-12d1/evidence/{base,head}/`). Each scene looked the same at both sides:
  - Key Items window: the Music song icons (through `KeyItemIconService` and the song port). `/animtest ShieldBash`: "Playing ShieldBash (1s)."
  - Lightsaber hum (driver: Force Sensitive, Lightsaber rank 50, Stealth perk, a training saber; real equip, unequip and stealth mode; the client restarted on a throwaway image with PulseAudio and its effects volume on, recorded with ffmpeg from the null sink; per-second levels in `hum-rms-per-second.txt`, the timeline in `audio-timeline.txt`): equip while seen gives an ignition and a steady hum (about -34 dB) until the unequip; in stealth the hum stops (about 5 s after the stealth line, one `saberoff` and one `saberon` reach only the player); equip while hidden plays the ignition to the player and no hum; leaving stealth brings the hum back until the unequip. The driver's hum count read 1, 0, 1, 0, 0, 1, 0 at the same steps on both sides.
  - Ship management window: two owned ships on My Ships (Ghost Runner, Rusty Nail), two shared ships on Other Ships (Borrowed Corvette, Shared Hauler), made through the driver's database writes and opened with the window's real payload.
  - Planned restart with a droid out: the droid in the party bar, then the code of `ServerTasks.ProcessAutoRestart` without its clock gate (the lifecycle notice and `ServerRestart.BootAllPlayers`, called from the driver) booted the player; after the reconnect the droid was gone and the droid controller was not on recast (`onDelay=False`, `restarting=True`) at both sides. The code has no countdown, only the boot message, which the client shows for a moment before the container exits, so the countdown messages and the despawn itself were not captured; the party bar before and the missing droid after are.
  - DM client (`-dmc`, the SWLOR DM toolbar): Creator window, a creature (Riktasha) created at the DM's location, which then fights the shuttle pilot, and a placeable (Female Corpse) created; the DM Placeable Tools window then lists the placeable, which is what `MarkDMSpawnedPlaceable` records. These run through `DMBlueprintCatalogService`, which calls the two static members.
  - Native DM scene, same steps at base and head, with a second (player) client on the same server (the manual two-client recipe): the engine's own Creator panel (`,`) spawned the Custom palette creature "Borka Eth", which reaches `DMActionsService.OnDMSpawnObject`; its inventory held 1 item ("Art's Hood") with droppable=False and nothing was on the floor; a Basket placeable spawned the same way is listed in the DM Placeable Tools window. The DM radial menu (right-click the player, More Actions, Give/Take, Give XP) then granted XP, and the player client showed "A DM has awarded you with 25 roleplay XP." at both sides (`GrantRPXPViaDMCommand`). The base run first granted 2525 by a double entry (the OK button was behind a NUI window); it was redone with Return and gave 25, and both messages are kept.
  - Undroppable inventory: Borka Eth's item was already undroppable on its blueprint, so a second native spawn used a blueprint whose item is droppable (`ext_jawa004`, "Jawa (Faction Hostile CR 5)" under Custom, World Creatures, Tatooine; its `ItemList` entry has `Dropable` 1). After the native Creator spawn the driver read the Water-Filled Capsule in its inventory as droppable=False, at base and at head, so `MakeInventoryUndroppable` ran from `OnDMSpawnObject` in both. The Creator screen with the Jawa spawned is kept at each side. The client view of the inventory and a kill with nothing dropped were not captured (spawned Jawas fight the shuttle pilot and die within seconds, and a dead creature's items leave its inventory), so the flag reading is the evidence.- **Left for the owner:** run `ExportPlayerMessageAudit.ps1` (six rows), `Apply-FacadeRemoval.ps1 -Check`, the content and clock `-Check`s; they were not run here.

### P5-12q as built (2026-12-02)

`ManagedEntryDepth` is bound at composition (D17). Base `0c423801b6` (the feature branch after P5-16b10). Production: three files and the project file, four changed members; tests: one new class, one new support class, seven test files
changed; three baselines, `CoreSystems.md`.

- **Code.** `Core/ManagedEntryDepth.cs`: a private static `ICombatRecordingState _recordingState`, `internal static void Bind(ICombatRecordingState)` (refuses null) and `internal static void Unbind()`; `Enter()` reads the
  bound state, not `GameServices.CombatRecordingState`. `Core/ServerBootstrapper.cs`: `BindNativeSinks` also calls `ManagedEntryDepth.Bind(_container.Resolve<ICombatRecordingState>())` after the sinks are bound, on both entries;
  `UnbindNativeSinks` (a hosted boot that failed after the binding) also unbinds it. `Composition/GameGeneration.cs`: `DisposeAsync` calls `ManagedEntryDepth.Unbind()` beside the sink unbind. No `Lazy<>`, `Func<>` or late lookup.
  `CombatRecordDamageEffectHooksService.cs` is unchanged (it reads `Current`), as is every call site of `Enter` and `Exit`. `CoreSystems.md` has a "Managed entry depth" bullet in "Native hooks and sinks" (the file said nothing of
  `ManagedEntryDepth` before).
- **Departures from the map.** (1) `Enter()` reads the field into a local and returns false when it is null (`state == null || !state.IsRecording`): an entry that runs unbound (after a generation's dispose, or in a test that binds
  nothing) counts nothing instead of throwing inside an `UnmanagedCallersOnly` callback; with the binding in place the result is the map's. (2) `Unbind()` takes no argument: each generation is its own load context with its own
  static, so a retired build's dispose cannot clear the next build's binding (the reload logs below show the order); the sinks' identity check is not needed. (3) `SWLOR.Game.Server.csproj` gains
  `<InternalsVisibleTo Include="SWLOR.Game.Server.Tests" />` (the Host and NativeHooks projects have the same item), so the map's `internal static void Bind` and the existing `internal` `Enter` and `Exit` are tested directly.
  (4) `SWLOR.Architecture.Tests/ContentInjectionRulesTests.cs`, `No_method_or_property_sets_a_service_typed_member` (owner decision 8, constructors only), flags `Bind` and `Unbind`; the test now lists those two assignments with
  the reason, as `A_service_or_content_singleton_is_never_built_outside_composition` lists its two boot exceptions. The map does not mention the rule; the owner may prefer another shape. (5) The five entry-depth test classes
  (`HostedEntryDepthTests`, `HostedClosureManagerTests`, `HostedMainLoopTests`, `HostedScriptDispatcherTests`, `HostedSignalHandlerTests`) bind the fixture container's state in `SetUp`
  (`_container.Get<ICombatRecordingState>()`) and unbind in `TearDown`; they read the container through the fixture, so `StaticLookups.txt` gains no line. (6) The map expects `CrossDomainEdges.txt` and
  `EdgesIntoCoreAndPlatform.txt` member counts to move; a regeneration at this base moves 7 and 32 lines that have nothing to do with the changed files (`Platform/Native` and `Domain/Combat` counts after earlier items landed),
  so both were reverted and are not part of this PR.
- **Baselines.** `StaticState.txt`: `SWLOR.Game.Server.Core.ManagedEntryDepth | 1` becomes `| 2` (the new field joins a line that waits for the owner's P5-0 classification). `StaticLookups.txt`: the line
  `SWLOR.Game.Server/Core/ManagedEntryDepth.cs | 2` goes (the map's "q: 1"); no test line is added. `DebtReport.md` follows (static lookups 1,077 files and 12,765 uses become 1,076 and 12,763; static state 215 members
  becomes 216). No other baseline, registration, handler, `ConvertedServices.json`, `CoverageFloors.json` or `ScriptHandlerOrder.txt` line changed.
- **Moved code** (Roslyn tokens, modifiers ignored, base against head). `Exit` and `Current`: identical. `Enter`: `if ( ! CombatRecordingState . IsRecording )` becomes `var state = _recordingState ; if ( state == null || ! state . IsRecording )`
  (departure 1). `BindNativeSinks`: the statement `ManagedEntryDepth . Bind ( _container . Resolve < ICombatRecordingState > ( ) ) ;` is added at the end. `UnbindNativeSinks`: `ManagedEntryDepth . Unbind ( ) ;` is added at the end.
  `DisposeAsync`: `ManagedEntryDepth . Unbind ( ) ;` is added after the sink unbind. Nothing else differs.
- **Tests.** `ManagedEntryDepthTests` (6): nested entries count and each exit gives one back; a non-recording state counts nothing; the state is read at each entry, not at the bind; an entry with nothing bound counts nothing;
  binding again replaces and `Unbind` lets go; binding null is refused. `ServerBootstrapperOrderTests` (+1, the b2 test form): the native entry's `BindNativeSinks` binds the container's `ICombatRecordingState` (the same
  instance), and nothing is bound before the step. `GameGenerationTests`: activation leaves the boot's state bound and `DisposeAsync` leaves none. `Support/ManagedEntryDepthProbe` reads the private field.
- **Runs.** `SWLOR.Game.Server.Tests --no-build`, the always filters plus `ManagedEntryDepth`, `CombatRecord`, `NativeSinkBinding`, `GameGeneration` and `Bootstrap`: 1,455 tests, 1,455 passed; every filter matched tests
  (`ConvertedService` 904, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `ReloadCarryHistory` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4,
  `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `ContentFactory` 19, `StaticHelperSource` 46, `ManagedEntryDepth` 6, `CombatRecord` 238, `NativeSinkBinding` 44, `GameGeneration` 31, `Bootstrap` 32;
  a test can match several). `SWLOR.Game.Host.Tests` 153 passed (the Release build of the game is built first: the real-build reload tests read it), `SWLOR.Game.NativeHooks.Tests` 220 passed,
  `SWLOR.Game.Server.CharacterizationTests` 148 passed with no expectation changed, `SWLOR.Architecture.Tests` 298 passed after departure 4 (the first run had that one failure). Unfiltered `SWLOR.Game.Server.Tests` (the hak
  submodule is not checked out; `SWLOR_Haks/sw_2da` was copied into this worktree and the base scratch worktree): head 21,403 tests, 21,235 passed, 165 failed, 3 skipped; base 21,396 tests, 21,224 passed, 169 failed, 3 skipped.
  All 165 head failures also fail at the base and each reads a hak folder other than `sw_2da` (89 `DirectoryNotFoundException` on a hak path, 13 `.pwk` scans, icons, tint maps, models, ship sounds); the 4 that fail only at the base
  are the four of "P5-12b as built" (the repository-root search by a hak folder). The 7 extra tests at the head are this PR's.
- **Engine tests** (`CombatRecorder|Characterization`, 50 tests: 9 recorder tests and 41 characterization scenarios; the runner scripts copied to a scratch folder with the repository root overridden, a scratch server home with the
  deployed 2026-11-19 module): native entry base 50 passed, head 50 passed; host entry base 50 passed, head 50 passed; per-test outcomes identical on both entries and no snapshot changed (the characterization tests compare
  with the embedded snapshots). **Reload check at the head.** A temporary probe, compiled into the game from outside the repository, logged per generation the field of `ManagedEntryDepth` and the container's own state:
  `run-hot-reload-check.sh --reloads 2` passed (253 cache digests and 87 adopted-state digests match for each new generation), and `--engine-filter HotReloadPlayers --reloads 2` passed (three generations of 16 tests each,
  failed=0; 255 and 87 digests match). Every generation logged `BOUND field=CombatRecordSessionCore#x container-state=CombatRecordSessionCore#x same=True` after its boot (a different instance each) and
  `UNBOUND field=null` when the next reload disposed it, before the next generation bound. The first `HotReloadPlayers` try timed out at the script's 300 s boot-digest wait on the loaded machine; the scratch copy of the script
  raised it to 1,500 s.
- **Client evidence** (the live stack of `tools/NwnLiveClient.py`, native entry, the same module, haks, character and steps on the base build and the head build; local: `C:/Temp/mr-p5-12q/evidence/{base,head}`). The recording is
  a staff feature: `/combatrecord start`, `status` and `stop` print the file names in the chat, and the damage records go to a server file (`engine_applied` on each damage record). The test character is Admin in the stack's Redis
  for `/combatrecord` and a Player again for `/perks` (Admin cannot use player commands); Blaster Beacon I is bought in the Perks window, the Basic Rifle equipped from the inventory, and in the CZ-220 Maintenance Level the
  character starts a recording, shoots a mynock, uses Blaster Beacon from the hotbar and stops. The base and head recordings hold the same kinds of damage: Blaster Beacon I (script damage, `engine_applied=false`, 4 records each),
  mynock Sonic Shriek or Disorienting Screech (script, false), the character's `Autoattack (Rifle)` (true, 3 records each) and the mynock's autoattack (true); the counts of the rest depend on the fight. Captures: the Perks window and
  the bought perk, the rifle equipped, the fight with the beacon, the `status` and `stop` lines. The first head pass had no rifle equipped (unarmed hits); it is kept as `recording-unarmed-pass` and shows the same kinds.

### P5-12d2 as built (2026-12-02)

Base `0c423801b6` (the feature branch with P5-12b; P5-12d1 not merged). Five static helpers become services and the two collaborators take their services: the five helpers were 643 lines and the services are 730 (their five interfaces 128 lines, the droid registry 14), `DroidControllerReader` 221 -> 228, `AIContext` 196 -> 208. Tests: 7 new unit test files with 53 tests, 2 support types, 1 engine scenario file.

| Helper | Lines (base -> head) | Services taken | Instance members | Stays static |
|---|--:|---|---|---|
| `BeastStableCapacity` -> `BeastStableCapacityService` (Companions) | 47 -> 58 | `IDBService`, `IPerkService` | `GetCapacity` | `BaseCapacity`, `Calculate`, `CountCompletedStableQuests`, `IsStableSlotQuest` |
| `BeastResistanceCalculator` -> `BeastResistanceCalculatorService` (Companions) | 207 -> 221 | `ICombatDamageCatalogService`, `IResistanceService` | `CreateRandomDefensePurities`, `CreateRandomResistancePurities`, `CreateResistancePurities`, `TryGetResistanceType`, `TryGetResistancePurityIncubationStatType`, `GetDefensePurityIncubationStatTypes`, `GetResistancePurityIncubationStatTypes` | `CreateDefensePurities`, `TryGetDefenseType`, `TryGetDefensePurityIncubationStatType`, `CalculateDefenseBonus`, `CalculateResistanceBonus`, `GetResistancePurity`, `GetDefensePurity` (2), `GetMaxResistanceBonus`, the two suffixes |
| `DroidInstructions` -> `DroidInstructionsService` (Companions) | 91 -> 120 | `IPerkService`, `IDroidInstructionsRegistry` | `TryGetLevel`, `TryNormalize`, `GetSlots`, `SelectActive`, `Normalize` (and the private `NormalizeList`), the boot handler `RegisterInstructions` | the private `AreEqual` |
| `AIScore` -> `AIScoreService` (Creatures) | 154 -> 172 | `IEnmityService`, `IStatusEffectService`, `IStatusEffectCatalogService` | `SelfBuff<T>`, `ThreatControl`, `AreaThreatControl`, `Ability` (and the private `DefaultAbility`) | `WithHitPointCostReserve`, `Fixed`, `WithTarget`, `SelfHealthBelow`, `TargetHealthBelow`, `Cluster`, `MinimumHealthAfterHitPointCostPercent` |
| `AITarget` -> `AITargetService` (Creatures) | 144 -> 159 | `IEnmityService`, `IStealthService` | `HostileCluster`, `AllyAttacker`, `InferDefault` | `Self`, `HighestEnmity`, `HighestEnmityWithinRange`, `SelfWithEnemyWithinRange`, `Master`, `LowestHealthAlly`, the private `SelfCenteredHostileArea` |
| `AIContext` (collaborator, Creatures) | 196 -> 208 | `ICompanionTargetAuthorityService`, `IEnmityService`, `IEnmityAttackService`, `IStealthService` as leading constructor parameters, passed by `AIDecisionService` | unchanged | unchanged |
| `DroidControllerReader` (collaborator, Companions) | 221 -> 228 | `IDroidInstructionsService` as its constructor parameter, passed by `DroidService` and by `CompanionLookup` (departure 1) | unchanged | unchanged |

Callers: `AIActionService` takes `IAITargetService` (9 -> 10 services, 462 lines); `AIDecisionService` takes the companion target authority and stealth for its `AIContext` (5 -> 7 services, 304 lines); `BeastIncubationService` takes `IBeastResistanceCalculatorService` (8 -> 9, 302 lines) and the content singleton `IncubatorJobService` the same (6 -> 7, 210 lines); `DroidService` takes `IDroidInstructionsService` (1 -> 2); `CompanionLookup` takes no service and gains `RegisterInstructions`. Content keeps its text through the five temporary `GameServices` properties (`BeastStableCapacity`, `BeastResistanceCalculator`, `DroidInstructions`, `AIScore`, `AITarget`); six Beastmaster ability definitions, `SteelShoulderAbilityDefinition`, `UnnervingRoarAbilityDefinition`, `StablesViewModel`, `BeastEggItemDefinition`, `AIActionDefinition`, `AIProfileBuilder`, `BeastCombatStatCalculator`, `BeastMasteryService` and 8 test files respelled a static member. No type is over 10 services, 1,000 lines or 150 lines per method, so no `ServicesPerType.txt`, `LargeTypes.txt` or `LongMethods.txt` line.

- **Departures from the map (the code or a guard disagreed).**
  1. **A construction cycle the map's "Cycles" does not list.** `DroidControllerReader` needs `DroidInstructions.SelectActive`, which reads the perks, and its creator `CompanionLookup` is the Character-owned lookup that `PerkService` itself takes (`PerkService` -> `ICompanionLookup` -> reader -> `IDroidInstructionsService` -> `IPerkService`). The lookup takes no service by design (supply rule 2), so it cannot pass the rules by constructor. The step is supply rule 3, the form of the map's other cycle steps: `IDroidInstructionsRegistry` (Companions; the lookup implements it), `DroidInstructionsService` takes it and registers itself from the boot handler `RegisterInstructions` (`OnModuleCacheBefore`, `BootReload.Rerun`, listed right after `DroidService.CacheData`, `HandlerRenames.txt` line `Droid.CacheData` gains it as a second part), and the lookup builds `new DroidControllerReader(instructions)` in `RegisterInstructions`. `DroidService` builds its own reader in its constructor with the rules it takes. A reload registers again into the new build's lookup. The lookup is registered under its class with the interface and the registry as aliases of that one instance (a cast of the interface would fail where a test replaces the lookup); `CompanionLookup` and `IDroidInstructionsRegistry` join the allow-list of `Every_domain_service_in_the_container_is_listed_as_converted`, and `SplitBootHandlerTests` lists `Droid.CacheData` among the service splits. `BootHandlerClassification.txt` 52 -> 53 and 92 -> 93, `ScriptHandlerOrder.txt` one line.
  2. **Ten test classes install a container.** The beast, NPC and generated ability definitions call `AIScore.SelfBuff`, `AIScore.ThreatControl`, `AITarget.AllyAttacker` and the others while they build the definition, which now reads the container; the tests that build every definition (`ForceAbilityAnimationTests`, `AbilityBehaviorCoverageTests`, `AbilityTargetingMetadataTests`, `AreaAbilityTargetingTests`, `CategoryAnimationRoutingTests`, `AbilityAnimationEquipmentTests`, `AbilityImpactShapeTests`, `AbilityImpactAnimationAuditTests`, `AbilityAnimationBindingTests`, `PlayerAbilityRadialMenuTests`) took `ContainerNotBuiltException` until they derived from `SkillFacadeFixture`. Nothing else in them changed.
  3. **`SteelShoulderAbilityDefinition` is generated** (`tools/GenerateWeaponArchetypeImplementation.py`): the generator and its test emit `AITargetService.LowestHealthAlly` and `using static ...GameServices` for it, so a regeneration matches.
  4. **`IsDefenseDamageType`, the incubation stat names and `DamageTableDefaults` are pure**, so `TryGetDefenseType`, `TryGetDefensePurityIncubationStatType` and `CreateDefensePurities` stay static (7 instance members, as the map says, but the static count is 9 members with the two `GetDefensePurity` overloads, not 8).
  5. **`StaticHelperSource` homes.** The table gained the five service files. Reader needles were not edited, but four expectations that name a moved file or a respelled member were: `StaticHelperSourceTests.TheRealSourceReadsAFileOfTheTableWithItsReceiversDropped` (`HomeOf` of `SelfCenteredHostileArea` is now `AITargetService.cs`), `BeastStableQuestTests` (the needle `BeastStableCapacity.IsStableSlotQuest(payload.QuestId)` of `StablesViewModel` is `BeastStableCapacityService.IsStableSlotQuest(payload.QuestId)`), and the harnesses of `HiddenEnemyAreaAbilityTests` (the extracted `CountHostilesNearTarget` and `HostileCluster` now read `_stealth.IsHiddenFrom`, so the harness gives them a `StealthHarness` field and `AITargetHarness` becomes an instance class) and `AllyTargetSelectionTests` (the harness class is named `AITargetService`, as the Steel Shoulder text now calls it).
  6. **Snapshots.** `AbilityAISettings.txt` (a unit test snapshot, not the characterization set) names the delegates by closure class, so 28 lines change from `AITarget+<>c__DisplayClass6_0` to `AITargetService+<>c__DisplayClass9_0` and likewise for `AIScore`; the selectors and scores are the same members.
  7. **New engine scenario, no handler.** `HotReloadAIInstructionsEngineTests` (an `[EngineTest]`, category `HotReloadPlayers`, skipped without hot reload) checks in each generation that the registration handler is this build's, that the lookup's reader holds this build's rules, and that an NPC with enmity picks the player through `AIContext`, `AITarget` and `AIScore` of this build.
- **Token comparison** (Roslyn, base against head, modifiers, injected-service receivers and the namespace ignored; the tool is kept outside the repository, output in the evidence folder): the 27 changed production files, 458 members: 449 identical, 3 different, 6 constructors replaced (the old signature gone, the new one added), 35 added. The 3 different are named rewrites: `CompanionLookup._reader` and `DroidService._reader` (`new()` becomes the constructor-built or registered reader, D12) and `AIDecisionService.ProcessProfileTrigger` (its `new AIContext(...)` gains the four services, D12). The 35 added members are the fields, constructors and `RegisterInstructions` of the table.
- **Baselines.** `StaticLookups.txt`: the six lines of the helpers go (`BeastResistanceCalculator`, `BeastStableCapacity`, `DroidInstructions`, `AIContext`, `AIScore`, `AITarget`); content, view models and engine tests grow where a static call became a property read (`DroidAIViewModel` 21 -> 26, `ObsoleteItemMigration` 2 -> 4, `StablesViewModel` 30 -> 32, `TameAbilityDefinition` 14 -> 17, `BeastEggItemDefinition` 10 -> 13, `DNAExtractorItemDefinition` 3 -> 5, the beast ability definitions 2 to 6 lines each, `DefaultAIProfileDefinition` 2 -> 3, `SteelShoulderAbilityDefinition` new, 2; the four engine tests that build an `AIContext` +4 to +16 each, the new `HotReloadAIInstructionsEngineTests` 11; `AIModelTests` 12 -> 25 and `AIProfileValidationTests` 12 -> 14 through the container property, the rest follow `DebtReport.md`). `EdgesIntoCoreAndPlatform.txt`: `Domain/Creatures -> Platform/Composition` goes (6 edges become 5); every other regenerated change in it and in `CrossDomainEdges.txt` is a member count (the counts also moved with the P5-16b10 landing) and was reverted. `StaticState.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `LogicToContent.txt`, `ServicesPerType.txt`, `LargeTypes.txt`, `LongMethods.txt` and `DeferredResolution.txt` do not change. `DebtReport.md` regenerated. `ClockSeamFiles.txt`: the two renamed entries (`AIScoreService.cs`, `AITargetService.cs`).
- **Facade entries.** `RemovedFacades.json` gains `AIService.AIScore`, `AIService.AITarget`, `BeastMasteryService.BeastResistanceCalculator`, `BeastMasteryService.BeastStableCapacity` (each lists its static members with the service as owner) and `DroidService.DroidInstructions`.
- **Coverage** (`SWLOR.Game.Server.Tests` alone, the filter of the d2 classes and their callers, head against base, the same measure; the whole-solution floors are not reproducible from one project, as in P5-12d1). The new services, line coverage at the head (base): `BeastStableCapacityService` 100% (75%), `BeastResistanceCalculatorService` 98.4% (98.3%), `DroidInstructionsService` 100% (100%), `AIScoreService` 100% (84%), `AITargetService` 96.5% (53%), `AIContext` 90.7% (45%), `AIDecisionService` 96.4% (96.3%), `AIActionService` 95.6% (95.6%); every service is above its area's floor (Companions 88, Creatures 93). `DroidControllerReader` 9% and `CompanionLookup` 29% are the native item property readers of the Companions area (the engine tests cover them). Areas under that filter, base -> head: Companions 23.6% -> 24.0%, Creatures 68.3% -> 71.8%; no other `Domain/` area is touched. No `CoverageFloors.json` entry changes (no engine-only file moved).
- **Tests.** The always filters of the map, with the d2 names (`BeastResistance`, `BeastStable`, `BeastIncubation`, `Incubator`, `DroidInstructions`, `DroidController`, `AIModel`, `AIProfile`, `AIService`, `AIAction`, `AIDecision`, `AllyTargetSelection`, `HiddenEnemyArea`) and `TypeMoves`, `FacadeRemoval` and `HandlerRename`: 1,721 tests in the first run, 1,718 passed: `CustomAoePersistentVfx_DefinesCreatureAggroRadius` (reads `sw_2da/vfx_persistent.2da`, which the worktree's missing hak submodule does not have; it fails at the base the same way) and two of this PR's own, an allow-list entry for the registry alias and one wrong assertion in a new test, which were fixed (the whole suite below ran after them). Every filter matched tests. The new unit tests: `BeastStableCapacityServiceTests` 5, `BeastResistanceCalculatorServiceTests` 7, `DroidInstructionsServiceTests` 11, `AIScoreServiceTests` 10, `AITargetServiceTests` 11, `AIContextTests` 6, `CompanionLookupInstructionsTests` 3. `SWLOR.Architecture.Tests` 298 passed (baselines regenerated, every change explained above), `SWLOR.Game.Server.CharacterizationTests` 148 passed, no expectation changed.
- **Whole `SWLOR.Game.Server.Tests`, once, unfiltered** (with `sw_2da` copied in from the main checkout, the base in a scratch worktree outside the checkout with the same copy): head 21,458 tests, 21,286 passed, 165 failed, 7 not run; base 21,400 tests, 21,224 passed, 169 failed, 7 not run. **No test fails at the head that does not fail at the base.** The 165 are the missing hak folders. The four that fail only at the base find the repository root through a hak folder (as in P5-12b). A first unfiltered run of the head, before the container and registration fixes below, had 209 failures: 41 `ContainerNotBuiltException` from the ten ability definition test classes, 2 `InvalidCastException` from the registration cast, 1 split-handler list; each was fixed and the whole suite run again (the numbers above are that second run).
- **Engine tests** (host entry, the base and the head built Release from their own worktrees, same module, haks, home and filter `TankEnmity|PlayerBeastAbility|IncubatorCompleteJob|DroidInventory|LoneTargetAreaAbility|StealthedPlayerAreaAbility|UnnervingRoar|CombatPerkRegression|Characterization`): 96 tests each, 96 passed, per-test outcomes identical (diff of the two sorted outcome lists is empty), no characterization snapshot changed. `IncubatorCompleteJobEngineTests` is category `Incubation`, which that filter does not select, so it ran as `Incubation` on both sides: 3 tests each, 2 passed and 1 skipped (the hot reload scenario, off without reload) at both.
- **Hot reload** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`, head): 2 reloads applied, 253 cache digests and 87 adopted-state digests match in each generation, the server still running. With the filter, the 17 `HotReloadPlayers` scenarios pass in each of the 3 generations (17 of 17 each), including the new `HotReloadAIInstructionsEngineTests`: in each generation the registration handler `DroidInstructionsService.RegisterInstructions` has exactly one registration, is this build's class and is bound to this build's instance; the lookup's reader holds this build's instruction rules; an NPC with enmity picks the player through this build's `AIContext`, `AITarget` and `AIScore` and a taunt scores 751 (threat control 750 + level 1).
- **Client evidence** (live stacks `p512d2-head` and `p512d2-base`, the Linux client in Docker on the GPU renderer, the base and the head built Release from their own worktrees, the same module, haks and character `agantarn.bic` (Agan Tarn, SWLOR_ENVIRONMENT=test), the same steps; no server driver, only the real chat commands of the test environment and real clicks; screenshots and the normalized chat under `C:/Temp/mr-p5-12d2/evidence/{base,head}/`). The window regions of the stables, droid and perk screenshots are pixel-identical between base and head (0 differing pixels in the window region; the one exception is the perk list, where the head run had typed a stray word into the search box).
  - **Stables window capacity:** `/tpwp WP_hut_out_to_qion` to Hutlar Outpost, the Beast Stables Terminal clicked in the world: "Beasts: 0 / 1" and an empty list at both (`BeastStableCapacityService.GetCapacity`).
  - **Taming a beast (the egg path):** `/spawnegg Womprat` twice, double-click on an egg in the inventory: "Perk 'Tame' level 1 is required to use a beast egg."; the Perks window (`/perk`), search Tame, Buy Upgrade, Yes: "You purchase 'Tame' rank 1."; the egg is used again: "Lost Item: Beast Egg: Womprat"; the terminal then shows "Beasts: 1 / 1" with Womprat listed, and its Purities tab shows every purity at 0% (the egg made by `/spawnegg` carries none), at both sides (`GetCapacity`, `CreateDefensePurities`, `CreateResistancePurities`, `GetResistancePurity`).
  - **An NPC fight (AI scores and targets):** the smoke test's `combat` step against the CZ-220 mynocks (a ranged and a melee attack by the client's real attacks): the NPC picks and uses an ability on the player at both sides ("readies Disorienting Screech" then "uses Disorienting Screech on Agan Tarn" at the head; "readies Frost Spit on Agan Tarn" then "uses Frost Spit on Agan Tarn" at the base), and the character's attack and damage lines match in kind. The spawn table gave a different mynock variant on each side, so the two fights show different abilities of the same two selectors and scores, not the same ability.
  - **Second pass with a temporary driver** (a file-polled command driver compiled into both Release builds from outside the repository with `CustomAfterMicrosoftCommonTargets`, active only with `SWLOR_P512D2_DRIVER`, run inside the player's context; the module, haks, character and steps are the same at both sides; captures in `evidence/{base2,head2}/`, the driver's replies in `driver-output.txt`). The driver only seeds state: Beast Mastery rank 50 and the DNA Manipulation, Incubation Management and Stabling perks in the player record (Stabling 0 first, 3 later), an `incubator` placeable with a property id, a Womprat DNA item's incubation properties (Attack 120, Accuracy 80, Physical defense 60, Force defense 40, Fire 90, Ice 50, Mind 30), AI slots on a controller, the job's stage and completion time, and the spawns of a tameable hound and of mynocks. Every player-facing step is a real click or chat command in the client. The window regions of every static capture below are pixel-identical between base and head (0 differing pixels; the screens were compared after cropping to the window).
  - **An incubator job's purities** (`BeastResistanceCalculatorService`, `IncubatorJobService`): the incubator is opened by clicking it; the DNA, then a red hydrolase, a green lyase and a red isomerase are placed through the window's slots and the inventory. The window shows Attack 12.0%, Accuracy 8.0%, Physical defense 6.0%, Force defense 4.0%, Fire resistance 9.0% (and the other resistances through "Show resistances") before the job starts; Start stage 1 and its confirmation write the job, whose purities the driver reads back as 120, 80, 60, 90, 50, 30 at both sides. The driver then sets the job to its third stage and finished, the window reopens with "Stage 3 - done" and Complete job enabled (the same purities), and Complete job and its confirmation give the egg ("Acquired Item: Beast Egg"). Using the egg hatches the beast: its Stables Purities tab shows Attack 12%, Accuracy 8%, Phys. DEF 6%, Force DEF 4%, Fire 9%, Ice 5%, Mind 3% at both sides (a stored purity of 120 shows as 12%; the values are the job's, unchanged by the egg).
  - **The Tame ability on a live creature** (`TameAbilityDefinition`, `BeastStableCapacityService`): the Tame perk bought in the Perks window, a Kath Hound (level 4, driver-spawned, not hostile), Tame from the hotbar, then the hound clicked. The same messages at both sides, in order: "You already have a beast." (the hatched beast is active; it is made inactive in the stables window), "Your stables are full. Release a beast or expand your stables first." (capacity 1, one beast), then the driver raises Stabling to 3 and Tame is used again: "Agan Tarn readies Tame on Kath Hound." and "Successfully tamed Kath Hound!", and the Stables window shows "Beasts: 2 / 4" with Kath Hound (active) and Womprat. A gizka (level 45) was also tried at the head: "You may only tame creatures between levels 0-10. Your target is level 45." (not repeated at the base).
  - **Droid AI instructions** (`DroidInstructionsService`, `DroidControllerReader`, the registry): a Droid Controller from `/spawnitem droid_control` with AI slots 3 from the driver; the radial menu "Use : Reprogram" opens the Droid AI window with "AI Slots 0 / 3"; Upload Instruction, the real disc `id_adrenal1` (`/spawnitem`) clicked: "Instruction disc uploaded to droid successfully." and "Adrenal Stim 1 [1]" in the Available list; selected and moved with ">>": "AI Slots 1 / 3" and the entry in the Active list. Identical at both sides. The droid itself was not summoned (it needs an assembled droid), so the instruction is shown by the window's lists.
  - **An NPC fight with the same enemy at both sides:** the driver spawns the `mynock` blueprint hostile next to the player (one, then two) in the same area at both sides. The client log shows "Mynock readies Disorienting Screech." at both sides, once per spawned mynock, and at the head also "Mynock attacks Agan Tarn: *miss*"; the ability the AI scored highest and its self-centered target are the same. The first mynock of the head run was killed by the active Kath Hound before it used the ability, and no second player or ally was available (one client key), so the choice between targets was not shown: the NPC has one enemy in both runs.
  - Tool notes: `up` was run without `--play` and `play` in the foreground, so no background process sent input; the stack processes were stopped with `down` (clean at both). The public CD key was passed only through an environment variable; the server logs of the run folders contain it, so those folders are deleted and only the screenshots and the normalized client chat (no key) are kept.
  - **Third pass (AI paths in the client), one stack per side, same module, haks and character, the driver now also granting the Stealth perk and hotbar slot, creating an active Kath Hound with the Crushing Slam perk (level 12) and removing it (`dismiss`); it picks no target and no ability.** Area `CZ220_MYNOCKS`, a hostile `mynock` spawned 7 m from the player with extra temporary hit points so the fight lasts. Evidence in `base3/` and `head3/` (frames plus `chat-from-stealth.txt`, trimmed to the scene):
    - **Target choice, stealth then enmity** (`AIContext` stealth, enmity and companion-authority reads): the player pressed the Stealth toggle on the hotbar (F12; "receives the effect of Stealth", stealth icon in the frames) before the mynock appeared. Both sides: the mynock's melee lines name only Kath Hound ("Mynock damages Kath Hound: 1") while the player is hidden; its area abilities still caught the player. The player then attacked ("Agan Tarn attacks Mynock", 1 damage per hit) and the mynock stayed on the hound for another 15 to 35 seconds, because the hound's damage (35 to 50 per hit) keeps its enmity above the player's. Removing the hound (driver `dismiss`) switched the mynock to the player at both sides: first "Mynock attacks Agan Tarn" at 03:25:09 on head and 03:31:50 on base, a few seconds after the hound was gone, with nothing aimed at the player before. So the switch to the player was shown by taking away the higher enmity holder, not by out-damaging it: the player's unarmed or rifle hits cannot.
    - **NPC ability that resolves** (`AITargetService`/`AIScoreService` on the mynock): "Mynock readies Disorienting Screech" then "Mynock uses Disorienting Screech on Agan Tarn: *hit*", "Agan Tarn receives the effect of Disoriented from Mynock", "Mynock damages Agan Tarn: 7 (7 Sonic)", the shockwave effect and the Disoriented icon in the frames (`head-b2.png`, `base-n3.png`). Seven Disoriented applications in each side's trimmed log; the mynock also used Sonic Shriek the same way. The player was not healed by the driver (no keep-alive was needed).
    - **Beast ability chosen by the beast's AI** (`AITargetService.SelfWithEnemyWithinRange(5f)`, `AIScoreService.WithTarget(AreaDamage)`, Crushing Slam I): "Kath Hound readies Crushing Slam I", "Kath Hound uses Crushing Slam I on Mynock: *hit*", "Mynock receives the effect of Dazed from Kath Hound", "Kath Hound deals 34 damage against Mynock's temporary HP", at both sides; three uses on head and four on base in the trimmed logs. The driver only wrote the beast entity (Kath Hound, level 12, perk Crushing Slam rank 1) and called the spawn service; the hound picked the ability and the target.
    - **LowestHealthAlly (Steel Shoulder):** skipped, no creature can use it. `Steel Shoulder` is `FeatType.TwinGuardStance1` (2229); a scan of every `Module/utc/*.utc.json` FeatList for 2229 found none, so no creature AI can pick `LowestHealthAlly(includeSelf: false)` for it (the only creature with feat 3161, Unnerving Roar, is `garkaniandragon`; the mynock covers the same selectors).
    - **Base and head:** identical in every scene (same lines, same abilities, same targets); no code change. Traps: the player's Stealth ends by itself after about 75 seconds (stamina drain), so the mynock must appear within seconds of F12 and F12 is refused in combat; friendly guards in the hangar and village areas kill the spawned mynock within seconds (2000+ damage), so `CZ220_MYNOCKS` was used; a repeating driver heal floods the chat with "Healed" lines and was left off.
- **Left for the owner:** `Apply-FacadeRemoval.ps1 -Check`, the content and clock `-Check`s and `ExportPlayerMessageAudit.ps1` were not run here (no `PlayerMessageAudit.json` row names a moved file: `MessageInventory_CoversEveryRuntimeCallSite` passes at the head). Master's edits to `AIScore.cs`, `AITarget.cs`, `AIContext.cs`, `BeastStableCapacity.cs`, `BeastResistanceCalculator.cs`, `DroidInstructions.cs`, `DroidControllerReader.cs` and the generator `GenerateWeaponArchetypeImplementation.py` are the files to port by hand at the sync.

### P5-12g as built (2026-12-03)

Base `ada8346783` (the P5-12d1 merge; haks `4e1d0dfac8`). Four collaborators stop reaching services through the lookup: 10 production files edited in place (40 lines added, 23 removed: the four collaborators, `StatRecordService`, `CombatRecorderService`, `CombatRecordAbilityService`, `IItemService`, `IResistanceService` and `ServiceRegistrations.cs`), 2 new Character ports (31 lines), 16 new tests.

| Collaborator | Lines (base -> head) | Takes | Created by |
|---|--:|---|---|
| `CombatRecordAbilityCostScope` | 41 -> 43 | `ICombatRecordAbilityService` (its creator, passed as `this`) | `CombatRecordAbilityService.BeginAbilityCost` |
| `CombatRecordAttributionScope` | 23 -> 24 | `ICombatRecording` | `CombatRecorderService.PushAttribution` (`this`) |
| `CombatRecordHealingReactionScope` | 23 -> 24 | `ICombatRecording` | `CombatRecorderService.StartHealingReaction` (`this`) |
| `EquipmentStatTotals` | 143 -> 150 | `IAttackWeaponTypes`, `IResistanceTypes` (constructor) | `StatRecordService.GetEquippedStatTotals`, which gains the same two ports (2 -> 4 services) |

- **The two ports** are Character's (D7), in `Domain/Character/`: `IAttackWeaponTypes` (`IsAttackWeaponType`, answered by `ItemService`) and `IResistanceTypes` (`IsValidResistanceType`, `DecodeItemPropertyCostTableValue`, answered by `ResistanceService`). `IItemService` and `IResistanceService` inherit them (one interface line each); `ServiceRegistrations.cs` registers each as an alias of its service, the form d1 used for `IKeyItemFieldNoteLookup`; both names join the allow-list of `Every_domain_service_in_the_container_is_listed_as_converted`. No new service, so `ConvertedServices.json`, `DomainMap.json` and `RemovedFacades.json` do not change.
- **Departures from the map (the code or a guard disagreed).** (1) The three scopes are `readonly struct`s, so each holds its creator in a private field; the default (inactive) value holds none and never reads it. (2) The members the ports take over left their old interfaces: `IsAttackWeaponType` left `IItemService` and `DecodeItemPropertyCostTableValue` left `IResistanceService`, because a second declaration would hide the port's (CS0108). `IsValidResistanceType` stays declared on `IResistanceService`, as it already hid `IStatusResistance`'s; removing it would make a call through `IResistanceService` ambiguous between the two ports. Callers see the same members. (3) The map said g ends `Character <-> Items` only; `Character <-> Combat` goes too (`EquipmentStatTotals` was the only Character file naming Combat). (4) Callers of `Item.IsAttackWeaponType` now bind to the Character-owned member, so `CrossDomainEdges.txt` moves `Feature/EquipmentStatActions` and `Feature.TwinPistolCombatLifecycle` from the Items edge to the Character edge (see Baselines). (5) No file moved, so `StaticHelperSource` gains no home. (6) The map's "about 230 lines" was an upper bound: 63 production lines changed plus the 31 lines of the two ports.
- **Token comparison** (Roslyn, base against head, modifiers, attributes and the injected receivers `Item.`, `Resistance.`, `CombatRecording.`, `CombatRecordAbility.`, `_attackWeaponTypes.`, `_resistanceTypes.`, `_recording.`, `_recordAbility.` ignored; the tool is kept outside the repository, result in the evidence folder): 9 files, 241 members identical, 22 different (an added or removed member counts singly), each a named rewrite: the new fields and constructors (`EquipmentStatTotals` gains 2 fields and a constructor; `StatRecordService` and the three scopes swap their constructor for a longer one and gain the fields), `StatRecordService.GetEquippedStatTotals` (`new EquipmentStatTotals(_attackWeaponTypes, _resistanceTypes)`), `CombatRecordAbilityService.BeginAbilityCost` (`this` first), `CombatRecorderService.StartHealingReaction` and `PushAttribution` (`this` first), and the two removed interface members. `EquipmentStatTotals.Add`, the one body that read the lookups, is identical once the receivers are ignored.
- **Baselines.** `StaticLookups.txt`: the 4 lines go (`EquipmentStatTotals.cs` 4, the three scopes 2 each); none grows (the tests that built the totals read the ports from their fixture container, and the characterization test from its `FacadeServices`). `UpwardEdges.txt`: the 2 `EquipmentStatTotals.cs` lines go. `DomainCycles.txt`: `Character <-> Combat` and `Character <-> Items` go. `CrossDomainEdges.txt`: the `Domain/Character -> Domain/Combat` and `Domain/Character -> Domain/Items` edges go (their headers drop to 3 and 2 edges); `Feature.TwinPistolCombatLifecycle -> Domain/Character | 1` is new and `Feature/EquipmentStatActions -> Domain/Items | 1` goes (departure 4). The generated files also changed member counts only (base and head regenerated side by side, the difference of the two is what is kept); those were reverted, as were all of `EdgesIntoCoreAndPlatform.txt`'s changes. `DebtReport.md` regenerated. `ServicesPerType.txt`, `LargeTypes.txt`, `LongMethods.txt`, `LogicToContent.txt`, `DeferredResolution.txt`, `StaticState.txt`: no change.
- **Tests.** 16 new: `CombatRecordScopeTests` (11: each scope ends through the service it was given, a default scope ends nothing, no scope source names `GameServices`) and `EquipmentStatTotalsTests` (5: the totals ask the passed ports, Accuracy counts only for a non-weapon, resistances decode through the port, both ports are aliases that answer as the old lookups did for every `BaseItem` and `ResistanceType`). Test support: `StatBench`, `TestStatRecordService`, `StatServiceTestBase`, `StatServiceDefaultSeamsTests`, `EquipmentRecordReconciliationTests` and the characterization test pass the ports from their fixture container. Unit filters (all matched tests): `CombatRecord` 249, `CombatRecorder` 172, `StatRecord` 4, `EquipmentStat` 73, `ConvertedService` 928, `StaticHelperSource` 46, `TemporaryHitPoint` 112, `GearStat` 8 (1 skipped), `PlayerMessageAudit` 54, `MessageInventory` 24, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `ReloadCarryHistory` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `ContentFactory` 19: all passed. `SWLOR.Architecture.Tests` 298 passed, `SWLOR.Game.Server.CharacterizationTests` 148 passed (no expectation changed), `SWLOR.CombatSim.Tests` 895 passed; `SWLOR.CombatSim`, `SWLOR.CraftSim` and `SWLOR.Toolset.Domain` build.
- **Whole `SWLOR.Game.Server.Tests`, once, unfiltered** (with `sw_2da` and `sw_tlk` copied in; the base in a scratch worktree outside the checkout with the same copy): head 21,512 tests, 21,362 passed, 3 skipped, 147 failed; base 21,496 tests, 21,345 passed, 3 skipped, 148 failed. The head's 147 failures are all among the base's 148 (the missing hak folders and the files they hold); the one base-only failure, `ReopeningAfterWardrobeOrSettingsLoadsThePartPictures`, finds the appearance editor source by a path the scratch worktree lacks. The 16 extra head tests are the new ones. One test, `ReportedLeadershipFailPerks_UseDynamicRadiusAndTemporaryHitPoints`, failed once in a first filtered run and passed in the unfiltered run and the final filtered run (an order-dependent static state, not this change).
- **Engine tests** (host entry, same module, haks and filter `CombatRecorder|EquipmentRecordReconciliation|Temporary HP display|Characterization`, base and head): 62 tests each, 62 passed at both, per-test outcomes identical, no characterization snapshot changed. The map's "worn-gear stat engine tests" are the 11 `EquipmentRecordReconciliation` tests; the map's `TemporaryHitPointDisplayEngineTests` is the one `Temporary HP display` test.
- **Hot reload** (head): `scripts/run-hot-reload-check.sh --reloads 2` (2 reloads applied, pauses 103 s and 108 s, 253 cache digests and 87 adopted-state digests matched in each generation); `--engine-filter HotReloadPlayers --reloads 2` (16 tests passed in each of the 3 generations, 255 and 87 digests matched); `--engine-filter CombatRecorder --reloads 2` (the 9 recorder tests passed in each generation, so a combat recording runs, and the three scopes and the recorder's own state work, after each reload; 255 and 87 digests matched). The scripts ran from a scratch copy with the repository root and the Compose project name (`p512g-hot-reload`) overridden; nothing of that is committed.
- **Client evidence** (live stacks `p512g-base` and `p512g-head`, the Linux client in Docker on the WSL2 GPU, base and head built from the same module, haks, TLK, character (Agan Tarn) and steps, `SWLOR_ENVIRONMENT=test`; a temporary driver built outside the repository sets up state and reads it back, active only with an environment switch; every player-facing step is the client's: the chat commands, the hotbar, the targeting click, the attack click, the inventory and the character sheet; screenshots, the recordings, the client log and the driver's output are under `C:/Temp/mr-p5-12g/evidence/{base,head}/`, `COMPARISON.txt` sets the two recordings side by side):
  - Combat recording in `veles_sewers` against a hostile Outlaw: `/combatrecord start`, Guardian Ward (hotbar F1, then a click on the character) for an ability cost and a shield, a click on the enemy for the fight, `Benevolence` (hotbar F2) after the driver lowered HP and stamina and gave the healing-received stamina restore, then `/combatrecord status` and `stop`. Base and head wrote the same records for the three paths: the ability cost (`Guardian Ward I` 2 FP, `Benevolence I` 3 FP, as an `ability_cost` and a `resource` event with reason `ability_cost`), the shield (a `temp_hp_grant` of 7 from Guardian Ward, then a `temp_hp_absorb` of 7 on the first enemy hit, with `temp_hp_absorbed` 7 on its damage record) and the healing reaction (the `heal` of Benevolence, then the stamina restore as a `resource` event with reason `stat_trigger`, `HealingReceivedStaminaRestore`, after it). The numbers that vary with the fight (the enemy's shots, the restored stamina, when the heal landed) differ between the two runs, as two fights do.
  - Equipment totals: with a test ring (Attack, Accuracy, Force Attack, Stealth, Detection, FP and STM regeneration, Physical and Force Defense, Evasion, FP, Fire resistance 10, Ice vulnerability 5) and a blade (Accuracy 9, Attack 3) made by the driver, the character picked each up in the client's inventory and put it on (blade in the right hand, ring on the ring slot), and opened the character sheet (`c`). Before: every resistance 0. After, at base and at head: Fire 10 (90% taken), Ice -5 (105% taken) on the Resistances tab; the server's record read back identical: Evasion 4, Attack 9 (6 from the ring and 3 from the blade), Accuracy 4 (the ring's only: the blade's belongs to the weapon, which is the `IAttackWeaponTypes` path), Force Attack 3, Stealth 5, FP regeneration 2, STM regeneration 1, Detection 2, Defense Physical 12 and Force 7, Resistances Fire 10 and Ice -5.
  - Not captured: the login rebuild (`RefreshPlayerEquipmentStats` on entry) was not exercised in the client (covered by the `Login rebuilds drifted Defense ...` engine test, which passed at base and head); the Poison resistance on the blade did not register at either side (same at both; not looked into). Two earlier base attempts of the fight died to the Outlaw once the plot flag was lifted; the scene was shortened and rerun at both sides with one script (`base4`, `head1`); the first recording is kept as `rec-attempt1.jsonl` and the screenshots of the third attempt as `base3-*`. Both stacks were torn down clean (`cleanup.json`: no key or character copy left).
- No engine-test script handler was added.
- **Left for the owner:** run `Apply-FacadeRemoval.ps1 -Check` and the content and clock `-Check`s (not run here; nothing in this PR touches `RemovedFacades.json`, the clock seam or content factories). `PlayerMessageAudit.json` is untouched (no message line changed).

### P5-12f1 as built (2026-12-03)

Base `ada8346783` (P5-12d1). Four static helpers become services: 603 lines before; the four services 662 lines, 4 new interfaces 135 lines. Tests: 54 new (4 service test classes and one scripted-services harness).

| Helper | Lines (base -> service) | Services taken | Instance members | Stays static |
|---|--:|---|---|---|
| `CraftRankMilestones` -> `CraftRankMilestonesService` (Crafting) | 169 -> 177 | `ISkillService` | the 12 `Get*(uint)` | the 6 constants, the rank tables, the 16 members that take a rank (`TierForRank` ... `SearchSchedule`) |
| `CircuitStyles` -> `CircuitStylesService` (Crafting) | 127 -> 144 | `ICraftStyleEffectsService`, `IPerkService`, `IStatusEffectService`, `IStatusEffectApplicationService` | `IsOwned`, `Owned`, `Active`, `Select`, `RemoveUnowned` (private `Remove`, `StatusEffectTypeOf`) | `All`, `Skill`, `Definitions`, `StatsOf`, `Name`, `Description`, `PerkOf`, `StatusEffectKeyOf` |
| `ForgeStyles` -> `ForgeStylesService` (Crafting) | 158 -> 175 | the same four | the same five, and `Restore` (new, departure 4) | the same eight, and `Describe` |
| `GatheringStyles` -> `GatheringStylesService` (Crafting) | 149 -> 166 | the same four | the same five | the same eight, and `StyleRank`, `ProspectingDescription`, `SearchDescription` |

Other production files: `CraftService` takes `ICraftRankMilestonesService` (6 -> 7 services), `CraftDeviceService` (5 -> 6), `DroidAssemblyStatsService` (a content singleton the container builds: 1 -> 2); `ForgeViewModel` reads `ForgeStyles.Restore` where it read `CraftStyleEffects.Restore`; the three perk definitions refund through a lambda; about 20 content files and `ScavengeLifecycle` respell their static calls (`CraftRankMilestones.X` -> `CraftRankMilestonesService.X`, the style tables the same) and read the temporary properties for the instance members; the CraftSim files respell their static calls; `GameServices.Crafting.cs`, `ServiceRegistrations.cs`, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json` (4 entries, named `CraftService.CraftRankMilestones` and `CraftService.Minigame.<Circuit|Forge|Gathering>.<Name>Styles`, master's namespaces); no handler is renamed, so `HandlerRenames.txt`, `ScriptHandlerOrder.txt` and `BootHandlerClassification.txt` are untouched.

- **Departures from the map (the code or a guard disagreed).** (1) The files already live under `Domain/Crafting/...` (the map's `Service/CraftService/...` is master's path); the three style services stay in their `Minigame/<Circuit|Forge|Gathering>/` folders but take the namespace `SWLOR.Game.Server.Domain.Crafting`, because `ConvertedServiceFixtures` finds `I<Name>Service` and `<Name>Service` in the domain's root namespace; the enums and rule classes keep `Domain.Crafting.Minigame.<...>`. (2) The three perk definitions' `.TriggerRefund(XStyles.RemoveUnowned)` method group becomes `.TriggerRefund(player => GameServices.XStyles.RemoveUnowned(player))`: an instance method group would bind the generation's instance when the definition is built, and `Mimicry` and `Stealth` use the lambda form already. `GatheringPerkLineTests` read the delegate's `DeclaringType`; it now invokes the refund against a recording `IGatheringStylesService` and checks the player it was given, and `CraftingStyleSelectionTests` reads `.TriggerRefund(player=>RemoveUnowned(player))`. (3) The `ResearchPerkRegressionTests` needles change only where a caller's receiver changed: `_craftRankMilestones.GetResearchTier(player)` in `CraftService` and `CraftDeviceService`, `CraftRankMilestonesService.RequiredFabricationRankForResearchTier(` where a static member is respelled. The view models keep `CraftRankMilestones.GetResearchTier(Player)` (the property carries the old class name), so `ResearchGrantRulesTests` and the other needles are unchanged. (4) `ForgeViewModel` read 10 services at the base and would read 11 with `ForgeStyles` (D9; the map's limits table missed it). `IForgeStylesService.Restore` forwards to `ICraftStyleEffectsService.Restore` and the window reads it there, so `ForgeViewModel` stays at 10 and the baseline `ServicesPerType.txt` is unchanged. (5) Two lines are left as they were on purpose: the stale `<see cref="CraftRankMilestones"/>` and a comment in `SearchRules.cs` (master PR #3649 edits that file; only `ScavengeLifecycle`'s one call receiver changes), and the report text in CraftSim (`` `CraftRankMilestones.TierForRank` `` and the like inside strings), which would change the reports. Master's callers need the same respelling at the sync: `CraftRankMilestones.<static member>` -> `CraftRankMilestonesService.<static member>`, `<Name>Styles.<static member>` -> `<Name>StylesService.<static member>`; `Apply-FacadeRemoval.ps1` does it from the 4 entries. (6) `ServerResearchRules` (CraftSim) builds `CraftService` with 7 nulls.
- **Token comparison** (Roslyn, base against head over the 4 helpers and the 60 production and CraftSim files the PR changes: modifiers, injected-service fields, the `GameServices` properties and the helper class names ignored; the tool is kept outside the repository, result in the evidence folder): 1,373 members, 1,362 identical, 11 different and 25 only at the head, each a named row: the new fields, the four constructors and `Restore` (departures 4 and the services' constructors), the four `GameServices` properties, the three constructors that take `ICraftRankMilestonesService`, the new field in `CraftService`, `CraftDeviceService` and the `DroidAssemblyStatsService` property, the `RegisterCompanionsToItems` registrations, the six `TriggerRefund` lambdas (departure 2) and `ServerResearchRules.Predicate` (departure 6). Every moved member is identical, and so is every call that only changed its receiver.
- **Baselines.** `StaticLookups.txt`: the 4 helper lines go (6, 10, 10, 10); the content files grow where a static call became a property read (`CircuitCraftViewModel` 26 -> 32, `ForgeViewModel` 23 -> 29, `ProspectingViewModel` 10 -> 14, `SearchViewModel` 15 -> 19, `RefineryViewModel` 8 -> 10, `ResearchViewModel` 38 -> 42, `RecipesViewModel` 49 -> 50, `DroidAIViewModel` 21 -> 22, `DroidControlItemDefinition` 11 -> 12, `HarvesterItemDefinition` 6 -> 7, `ScavengePoint` 13 -> 14), the three perk definitions gain 2 lines each (the refund lambdas), and the engine tests grow (`CraftingStyleSelectionEngineTests` 12 -> 31, `CraftingStyleStatusEngineTests` 34 -> 48, `SmitheryStyleSelectionEngineTests` 12 -> 31). `DebtReport.md` follows (1,073 -> 1,072 files, 12,768 -> 12,821 uses). `ServicesPerType.txt`, `StaticState.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `LargeTypes.txt`, `LongMethods.txt`, `LogicToContent.txt`, `DeferredResolution.txt`: no change. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed only in member counts (and in counts that are not this PR's: the base's committed counts were already stale) and were reverted.
- **CraftSim.** `progression`, `harvesting`, `search`, `research`, `gathering-perks` and the gates `experiment`, `forge-both` and `circuit-both` (`--gates length,materials,xp` for the last two) at base and head, the same seeds and runs: all 22 outputs (reports, JSON and stdout) are byte-identical once the command line the report echoes (the output and repository paths) is normalised. `SWLOR.CraftSim.Tests`: 1,099 tests, 1,098 passed, 1 skipped.
- **Tests.** The always filters and the f1 names all matched tests and passed at the head: `ConvertedService` 940, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerSessionClassification` 4, `ReloadCarryHistory` 3, `ReloadStateCarrier` 49, `ReloadAdoption` 4, `ReloadDigest` 10, `ClockSeamSourceGuard` 11, `PlayerMessageAudit` 54, `MessageInventory` 24, `ContentFactory` 19, `StaticHelperSource` 46, `CraftRankMilestones` 82, `CraftingStyle` 50, `GatheringStyle` 48, `Smithery` 47, `EngineeringPerk` 20, `GatheringPerk` 61, `Prospecting` 429, `Search` 439, `Refinery` 57, `CraftDevice` 14, `Craft` 949 (947 passed; the two failures, `PlacedCraftingStations_DoNotClipAndKeepTheirUsePointsClear` and `CraftingPerkIcons_KeepTheirUprightPixels`, read hak folders the checkout does not hold, and fail at the base), `ResearchPerkRegression` 5, `ResearchGrantRules` 84, plus `StylesService` 34, `CraftRankMilestonesService` 20, `TypeMoves` 52, `FacadeRemoval` 87, `HandlerRename` 321. `SWLOR.Architecture.Tests` 298 passed, `SWLOR.Game.Server.CharacterizationTests` 148 passed, no expectation changed. `PlayerMessageAudit.json` regenerated with `ExportPlayerMessageAudit.ps1` (4 rows change their call text; 4 rows move 2 lines).
- **Whole `SWLOR.Game.Server.Tests`, once, unfiltered** (with `sw_2da` and `sw_tlk` copied in, the base in a scratch worktree outside the checkout with the same copy): head 21,562 tests, 21,412 passed, 3 skipped, 147 failed; base 21,496 tests, 21,345 passed, 3 skipped, 148 failed. Every head failure also fails at the base (missing hak folders, as in P5-12b and P5-12d1; the two `Craft` filter failures are among them). The one base-only failure is `ReopeningAfterWardrobeOrSettingsLoadsThePartPictures` (the appearance editor, which this PR does not touch; it passes at the head, so the base failure is run-dependent, not a fix). The 66 extra head tests are the 54 new service tests and 12 cases of the parametrised converted-service tests (3 for each new service).
- **Engine tests** (host entry, the module packed from this branch and the debugserver haks, `SWLOR_ENVIRONMENT=test`, filter `CraftingStyle|CraftEnhancement|PlayerFileCheckpoint|Fishing|ScavengeLeftover|Prospect|Characterization|GatheringPerk`, base and head): 64 tests each, 64 passed at both, per-test outcomes identical, no characterization snapshot changed (41 `Characterization`, 10 `CraftingStyle`, 6 `PlayerFileCheckpoint`, 5 `ScavengeLeftoverDespawn`, 1 `CraftEnhancement`, 1 `Fishing`). `Prospect` and `GatheringPerk` match no engine test (no engine test covers Prospecting; the Gathering perk cases are unit tests), and the map's `CraftEnhancementMergeEngineTests` and `SmitheryStyleSelectionEngineTests` run under `CraftEnhancement` and `CraftingStyle`.
- **Hot reload** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`, head; scratch copies of the scripts with their own compose project and server home): 2 reloads applied each time, 253 and 255 cache digests and 87 adopted-state digests match in each generation; the 16 `HotReloadPlayers` scenarios pass in each of the 3 generations. The check runs no craft, prospect or search; the live pass below exercises the gates and windows but not across a reload (the second client pass under the client evidence runs a craft, a prospect and a search after a server restart).
- **Client evidence** (live stacks `swlor-live-p512f1-base` and `-head`, the Linux client in Docker on the WSL2 GPU, base and head built from the same module (packed from this branch), haks, character (Agan Tarn) and steps, `SWLOR_ENVIRONMENT=test`; a temporary driver built outside the repository and compiled into both server builds with `CustomAfterMicrosoftCommonTargets`, active only with `SWLOR_F1_DRIVER=1`, its source text identical at both sides because the head reads the same names through `GameServices`; captures through `NwnLiveClient.py capture` at each step, the client chat log and the driver's read-backs under `C:/Temp/mr-p5-12f1/evidence/{base,head}/client/`). The driver sets the Gathering, Fabrication, Engineering and Smithery ranks (0, then 10, then 30) and creates a Keromber vein, a `v_cox_scav` scavenge site, a research terminal (given a property id), a refinery (`cft_forge`) and an engineering terminal one at a time next to the player, and uses them through the real item and object use paths. Each scene looked the same at both sides (window-area pixel difference at most 0.02 of 255, the chat lines the same in order):
  - Harvester gate: `harvest_r_1` on the vein at Gathering 0: "Your Gathering skill is too low to use this harvester. (Required rank: 10)"; at 10: "A level 4 harvester or higher is required for this resource."
  - Scavenge gate: the site at Gathering 0: "You aren't skilled enough to scavenge through this. (Required Gathering rank: 10)"; at 10 the Search window opens.
  - Research terminal: at Fabrication 0 "Fabrication rank 10 is required to use research terminals."; at 10 the Recipes window opens in research mode.
  - Refinery window at rank 0 and 10, the engineering terminal's Recipes window at 10, and the Prospecting window (harvester IV at Gathering 30).
  - Driver read-backs of every tier and count the 12 `Get*` members return at ranks 0, 10 and 30 (identical at both sides, e.g. rank 30: harvester 4, refinery 4, scavenging 4, hard look 4, searches 6, promising spots 2, chance 39, droid 4, research 3, jobs 2, licensed 1), and of the three style services: after buying both styles of each skill the owned lists, after selecting one style of each skill the active styles and the selections on the player record, after refunding the three perks `RemoveUnowned` clears the effect and the record at once, and a reselect of a refunded style clears.
  - **Second client pass (2026-12-03, closes the first pass's "Not done"):** stacks `swlor-live-p512f1c-base` and `-head` (the same module and haks, the same character with the four skills at rank 30 and the six style perks at level 1, a driver compiled into both builds from one source text, `SWLOR_F1C_DRIVER=1`). The driver placed the stations and the vein and opened each window through the real use paths (`ActionInteractObject` on the terminal, bench or crate, `ActionUseItemOnObject` for the harvester) and read the player record and the style status effects back; every button in the four scenes below was a client click (xdotool in the client container), each logged by the server's NUI event handler with the window and row index. Captures, client chat logs, driver lines and the driver source are in `C:/Temp/mr-p5-12f1/evidence/{base,head}/client2/` and `client2-tools/`.
  - **Style choice by the windows' own buttons:** Circuit (Overclock, then Safe Mode), Forge (Hot Forging, then Cold Working; the window closed and reopened from the Recipes window, so `ForgeViewModel` ran the restore: Cold Working still Selected), Prospecting (Strip Mining, then None) and Search (Careful Hands, then None). After each click the record and the effects read the same at base and head, e.g. after the Forge's second click `recorded=[Engineering:SafeModeStyle,Smithery:ColdWorkingStyle] active=[SafeMode+ColdWorking]`, and after Prospecting's None the Gathering entry is gone from both. Window pixels differ by at most 0.02 of 255 for the Circuit and Forge, 1.1 for Prospecting (camera), 6 for Search (the crate stood elsewhere on the floor); rows, texts and button states are the same.
  - **Refinery and Research with items:** the Refinery with Raw Veldite 3, Raw Scordspar 2 and Raw Keromber 2 (added by clicking Add Item and the inventory icon): outputs 3x, 2x, 2x refined, "1x Power Core Required", the same at both. Research: the Recipes window in research mode, Select Blueprint, a click on the blueprint in the inventory: the Research window for Battlemaster Ring, Level 3, Licensed Runs 3, Price 3200cr, Time 53M 20S, Next Level: Licensed Run +1, the same at both. Not run: Refine Items and Start Job.
  - **After a server restart (container stopped and started, Redis kept; no hot reload on the live stack):** the client reached character select again and Play was clicked; login restored the selections (`Engineering:SafeModeStyle`, `Smithery:ColdWorkingStyle`, both effects active) at both sides. Then, through client clicks: one Forge craft (Battlemaster Ring: Vibro-Hone, three Hydro-Press, "Style: Cold Working" shown in the craft window, "Acquired Item: Battlemaster Ring"), one prospect (a Strike that mines out a tier 4 vein: Raw Keromber at base, a Ruby at head, "You earned Gathering skill experience. (1312)" at both) and one Quick Search (base "Search *success*: (13 vs. DC: 6)", 22 credits; head "Search *failure*: (4 vs. DC: 7)", nothing found: the rolls are random, the path is the same). The base was restarted three times (the driver was rebuilt twice to find why a research terminal placed beside the character did not fire; a terminal placed where the character could reach it did), the head once.
  - **Research tier message, blueprint selection (`RecipesViewModel.ValidateBlueprint`):** Fabrication 10 (tier 1), an Advent Tunic blueprint (recipe level 10, required tier 2), Select Blueprint and a click on the blueprint in the inventory: the chat panel shows "Fabrication rank 20 is required to research this recipe." at base (10:08:06) and at head (10:20:41); the blueprint is refused and no Research window opens.
  - **Research tier message, Start Job (`ResearchViewModel.ValidateJob`):** the Research window opened for the same blueprint at Fabrication 20, the driver dropped the rank to 10, then Start Job and Yes were clicked: the same line, "Fabrication rank 20 is required to research this recipe.", at base (10:09:10) and at head (10:21:18); the window stays on the job details and no job starts. The message shows in the chat log and panel (captures `research-tier-rt-*` in the evidence folders).
  - **Still not covered:** a Circuit craft after the restart (the Forge craft stands in), a refine or a research job run to the end, and the restore's own effect in the Forge window (the selection was already applied when it reopened); those stay with the engine tests and the unit tests above.
- **Left for the owner:** run `Apply-FacadeRemoval.ps1 -Check` and the content and clock `-Check`s; they were not run here. Two things for the gate: `ForgeStylesService.Restore` is the one member added to the interfaces beyond the map (departure 4), and the stale `cref` in `SearchRules.cs` goes with the next master sync of that file.
