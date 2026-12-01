# Maintainability Refactor: Logic That Names Content (P5-2 map)

The plan for removing the `LogicToContent.txt` lines the splits leave: game logic outside `Feature/` (Domain, Native, NativeSinks)
that still names a content type. Status lives in [MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-2).
Targets and rules: [MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) ("Domain order and cycles", target 4); the order
and the supply rule: [MaintainabilityRefactorDomainOrder.md](MaintainabilityRefactorDomainOrder.md) (section 2, "Inversions and how the
lower domain gets the implementation", Appendix D). The format follows the
[Character and Companions split](MaintainabilityRefactorCharacterCompanionsSplit.md). This file goes away at cutover.

Measured on `feature/maintainability-refactor` at `8a6b2df206` (2026-11-30) with the baseline file, a scan of each listed file for the
names of the content unit it names (the per-line counts match the baseline's on all 119 lines), member scans of the content types
named, and a search of the server, the tests and the engine tests for callers. Nothing was built for the measurements; the
architecture tests were run once at the end to show this guide changes no baseline.

## What counts

`SWLOR.Architecture.Tests/Debt/LogicToContentScanner.cs` writes the baseline. A line is `<file> -> <content unit> | <types>`:

- `<file>` is code outside `Feature` (Domain, Native, NativeSinks, Core). `Composition` is exempt (`contentRuleExemptAreas`), so the
  composition root may register content. The native sinks are wiring in the order but stay under this rule.
- `<content unit>` is a `Feature` folder (`Feature/StatusEffectDefinition`) or a type directly in `Feature` (`Feature.UsePerkFeat`).
- `<types>` counts the distinct types of that unit the file names: in code, attributes, `using static`, constants and `nameof`
  included. A file's own domain's content counts.
- Names are bound by the compiler. A content member reached without naming its type (a variable typed by a logic interface, an
  extension method) is not seen. Every fix below removes the name, not only the call: a logic interface that content implements, a
  type that moves into `Domain`, a constant that moves down.

**Target.** "Target 4" is the fourth Phase 5 target ("No `Domain/` or `Native*/` code references a `Feature/` type, its own
domain's included"). Its count is zero: `DebtReport.md` lists the target of measure 6 as "none". No line is meant to stay at the
end of Phase 5. P5-2 removes 93 of the 119 lines; 26 are removed by the items that own their code (P5-16 22, P5-12 3, P5-15 1;
D13 and the last column of "Every line").

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. Three ways out, in this order of preference.** (1) A type that only logic needs, or that has no content dependency, moves
  into `Domain` with the type move tool (`tools/Refactor/SWLOR.TypeMoves`, data `tools/Refactor/DomainOrderTypeMoves.json`),
  whole file, to the lowest domain at or below every logic caller and at or above everything it uses. (2) A member that logic needs
  moves alone into logic when its class cannot move. (3) Otherwise logic owns an interface and content implements it. No call is
  inverted by a `Lazy<>`, `Func<>` or late lookup.
- **D2. Content implementations of logic interfaces are registered like `IWeaponAppearanceCatalog`.** A content class that
  implements a logic-owned interface and takes no services is registered in `Composition/ServiceRegistrations.cs`
  (`services.AddSingleton<ILogicPort, ContentClass>();`, the form of line 57 today). It is not a content singleton
  (`ContentRegistrations.cs` lists only content whose constructor takes registered types), so the content injection tool leaves it
  alone. Each one forwards to static content code or holds a `switch`, so the container builds it with no cycle. Five are added:
  `StatusEffectKeyTable`, `StatusEffectFactory`, `AppearanceFits`, `CapstoneProofCatalog`, `ExamineItemWindowOpener`.
- **D3. Status effects keep their classes and are named by key.** Logic names a status effect it must recognise by a Character-owned
  enum, `StatusEffectKey`, and turns the key into the effect's `Type` through the status services it already holds. The `Type` APIs
  of the status services do not change, so every call receives the same `Type` object it gets today. Moving the effect classes into
  logic was rejected: they use Companions and Abilities services (Bleed uses `Droid`), name other content, carry hot-reload state by
  full type name (`ReloadCarryBinder` writes `Type.FullName`), and are made content that P5-14 C7 converts.
- **D4. No new constructor parameter on a status effect consumer.** The key lookup (`IStatusEffectTypeLookup`) is extended by
  `IStatusEffectService`, `IStatusEffectApplicationService` and `IStatusEffectCatalogService`; the typed creators (`IStatusEffectFactory`)
  are extended by `IStatusEffectApplicationService`. Every consumer holds one of the two services already (checked per file: six hold
  only `IStatusEffectService`, ten only `IStatusEffectApplicationService`), so no consumer changes its constructor. Six consumers sit at
  10 services (`CombatActivityService`, `CombatCriticalHitEffectsService`, `CombatDamageModifiersService`,
  `CombatDamageTakenEffectsService`, `DeathService`, and `TrapsService` in World); a new parameter would push each over the limit.
  `StatusEffectService` is at 997 lines, so it gains one forwarding line only (D5).
- **D5. Where each status member lives.** `StatusEffectCatalogService` takes the content key table and implements
  `GetStatusEffectType(StatusEffectKey)`. `StatusEffectService` and `StatusEffectApplicationService` forward that one member to their
  catalog field. `StatusEffectApplicationService` takes the content factory (8 to 9 parameters), forwards each typed creator to it, and
  implements `CreateStatusEffect(StatusEffectKey)` as `(IStatusEffect)Activator.CreateInstance(GetStatusEffectType(key))`, the exact
  expression the generic `ApplyStatusEffect<T>` uses today (it needs no catalog cache, so it behaves the same at any time). The subclass-inclusive read that
  `GetStatusEffect<T>` does (`OfType<T>().FirstOrDefault()`) becomes the extension method `StatusEffectQueries.FindStatusEffect(this
  IStatusEffectService, uint creature, Type statusEffectClass)` over `TryGetCreatureStatusEffects` (a `TryGetValue` on the same
  dictionary) and a new `CreatureStatusEffect.GetEffect(Type)`, a plain loop over `_allActiveEffects` with `IsInstanceOfType` (no
  LINQ, no delegate, so no allocation is added).
- **D6. Member reads go through capability interfaces owned by the consumer.** Where logic reads a member of one effect class, the
  class implements a small interface: Combat owns `IHostileAbilityForceAttackStatusEffect`, `IInfectionStatusEffect`,
  `IVenomStatusEffect`, `IToxicRushStatusEffect`, `IOrdinaryAttackHasteStatusEffect`; Character owns `IInspiredStatusEffect` (its data
  type `InspiredEffectData` is in Character already). Where the existing member takes the concrete type, the class implements the
  interface member explicitly and calls its own member, so the content body does not change.
- **D7. Type tests keep `is` semantics.** `effect is XStatusEffect` becomes `type.IsInstanceOfType(effect)` and `.OfType<X>()` becomes
  `.Where(type.IsInstanceOfType)` with `type` resolved once before the loop; `x.GetType() == typeof(X)` keeps `==`.
- **D8. Static rule code returns keys.** Static classes that map a value to an effect (`CombatRules.GetSourceStatusStackEffectType`,
  the three crafting style tables) return a `StatusEffectKey`; their callers resolve it. `StatusEffectKey.Invalid` resolves to `null`,
  which is what the tables return for "none" today.
- **D9. Keys are vocabulary, not stored.** `StatusEffectKey` is never persisted (status effects are saved by class name through
  `Player.TogglesToRestore` and carried by full type name; neither changes), so it needs no migration. Members are named after the
  class without the `StatusEffect` suffix, numbered explicitly from 1 in ordinal order, `Invalid = 0`; a later key is appended.
  No existing enum moves or is renamed in P5-2, so no data migration is needed anywhere in this map.
- **D10. Helpers that move keep their call text.** A whole-type move changes only `using` lines and qualified names (the tool's job).
  A member move changes the receiver at each call site and nothing else. Every moved body is token-identical (Tests).
- **D11. Handlers that move keep their event and position.** A moved static class with `[NWNEventHandler]` methods keeps each
  method's name; its line in `SWLOR.Game.Server/Core/ScriptHandlerOrder.txt` changes namespace in place (the tool rewrites names in
  other text) and `tools/Refactor/HandlerRenames.txt` gains one `<master name> <branch name>` line per handler (13 in all: 4 `DMActions`,
  2 `LightsaberAudio`, 2 `PlayerTemporaryEffects`, 5 `PistolAnimationRemap`).
- **D12. Upward edges are not created.** Each move's target is at or below its lowest logic caller. Where a moved type would call up,
  the call goes through a lower-domain port that the upper service interface extends, so the existing call text binds to the lower
  member (the precedent is `ICombatLeash` in the Creatures split: "the scan no longer sees a Creatures member. The call text is
  unchanged."). The three such ports are `ITemporaryHitPointRecording`, `ICraftStyleRestore` and `IExplicitThrowAnimation`.
- **D13. What another item removes anyway is not done twice.** `UsePerkFeat` (19 lines) is P5-16's (order rule 4: content types
  named in P5-16 stay untouched until P5-16 merges). `EmbattledStatusEffect` (3 lines) has static state that P5-16 moves into a
  service. The saved-character record effects (2 lines) are rebuilt by P5-12, which turns the saved-character file objects into data.
  `ConversationService` (1 line) waits for the window host P5-15 decides (`MaintainabilityRefactorDomainOrder.md`, "P5-15b").
- **D14. P5-2 never edits a file P5-16b owns.** Every `Native/` and `NativeSinks/` file on the baseline is P5-16b's (hook logic into
  Combat). A P5-2 move whose tool run would edit one of them waits for the P5-16b pull request that moves that file (Conflicts).

## Inventory

119 lines in 14 content units, naming 235 type names (140 distinct types). By the unit named:

| Content unit | Domain of the unit | Lines | Type names | Distinct types |
|---|---|---:|---:|---:|
| `Feature/StatusEffectDefinition` | Character | 41 | 138 | 94 |
| `Feature.UsePerkFeat` | Gameplay | 19 | 19 | 1 |
| `Feature/AbilityDefinition` | Abilities | 16 | 17 | 6 |
| `Feature/AppearanceDefinition` | Character | 11 | 21 | 8 |
| `Feature/GuiDefinition` | UI | 10 | 13 | 13 |
| `Feature/MigrationDefinition` | Foundation | 7 | 12 | 7 |
| `Feature/QuestDefinition` | Quests | 3 | 3 | 3 |
| `Feature.PistolAnimationRemap` | Gameplay | 3 | 3 | 1 |
| `Feature/DialogDefinition` | Foundation | 2 | 2 | 2 |
| `Feature.TwinPistolEquipmentValidation` | Gameplay | 2 | 2 | 1 |
| `Feature.PlayerTemporaryEffects` | Gameplay | 2 | 2 | 1 |
| `Feature/ItemDefinition` | Items | 1 | 1 | 1 |
| `Feature.LightsaberAudio` | Gameplay | 1 | 1 | 1 |
| `Feature.DMActions` | Gameplay | 1 | 1 | 1 |

By the file's area: `Domain/Combat` 52, `Domain/Companions` 10, `Domain/Social` 8, `Domain/Crafting` 8, `Domain/Abilities` 6,
`Domain/Foundation` 5, `Domain/World` 4, `Domain/Creatures` 3, `Domain/Character` 3, `Domain/Quests` 2, `Domain/UI`, `Domain/Items`,
`Domain/Administration` 1 each, `Native` 13, `NativeSinks` 2.

By what the logic does with the content (a line can do several):

- **Names a status effect as a key** (`typeof(X)`, `HasStatusEffect<X>`, `RemoveStatusEffect<X>`, `ApplyStatusEffect<X>`, `GetStatusEffect<X>`,
  `is`, `as`, `OfType`): 67 types in 33 lines.
- **Builds a status effect** (`new X(...)`): 46 types, 39 with values and 7 parameterless.
- **Reads a member of a status effect** (`as X`, `is X`, `OfType<X>`, a typed seam): 11 types.
- **Calls into a content class** (static members, nested types): `UsePerkFeat` 19 lines, the ability helpers 16, the appearance
  helpers 11, the top-level `Feature` helpers 9, the migration helpers 7, `HarvesterItemDefinition` 1; `EmbattledStatusEffect`,
  `MeleeRepeatedTargetDamageStatusEffect` and `ContainmentNetStatusEffect` static members in 5 of the status lines.
- **Builds a GUI payload or refresh event** (`new ...Payload`, `new ...RefreshEvent`): 8 types in 7 lines.
- **Casts a view model** to call it: 4 view models in 4 lines.
- **Reads content constants or data**: quest IDs, the stable quest list, the capstone proof list, the armor catalog, `nameof` of two
  menus.

### Every line

`Unit` is the content unit; `Names` the type count on the baseline; the last column is the item that removes the line (a `then`
means the line shrinks in the first and goes in the second).

| File | Unit | Names | Types | Use | Fix | Item |
|---|---|---:|---|---|---|---|
| `Domain/Abilities/AbilityActivationService.cs` | `Feature.TwinPistolEquipmentValidation` | 1 | TwinPistolEquipmentValidation | static call (seam) | member to Combat `TwinPistolEquipmentErrors` | P5-2o |
| `Domain/Abilities/AbilityActivationStateService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Abilities/AbilityService.cs` | `Feature.PistolAnimationRemap` | 1 | PistolAnimationRemap | static calls (3) | type to `Domain.Combat` | P5-2o |
| `Domain/Abilities/QuickCastService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Abilities/QuickCastService.cs` | `Feature/AbilityDefinition` | 1 | ActionInterruption | static call (seam) | `ActionInterruption` to `Domain.Combat` | P5-2h |
| `Domain/Abilities/TwinPistolAbilityService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (seams) | UsePerkFeat split | P5-16 |
| `Domain/Administration/DMBlueprintCatalogService.cs` | `Feature.DMActions` | 1 | DMActions | static calls | type to `Domain.Administration` | P5-2i |
| `Domain/Character/CreatureStatService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Character/RobeModelRenderer.cs` | `Feature/AppearanceDefinition` | 1 | EquippedItemAppearance | static call | `Apply` into `TintMapApplyService` | P5-2k |
| `Domain/Character/StatusEffectService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call (seam) | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/AbilityEffectScaling.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatAbilityAreaImpactService.cs` | `Feature/StatusEffectDefinition` | 6 | Bleed, Exposed, FoggyMind, Fragmentation, Poison, SaturationToss | keys, `new` with values | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityBonusService.cs` | `Feature/StatusEffectDefinition` | 6 | CriticalRateStackTracker, ExposeWeakPoint, Exposed, FoggyMind, ForceDisruption, Sunder | keys | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityCostEffectsService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatAbilityCostEffectsService.cs` | `Feature/StatusEffectDefinition` | 3 | DangerSense, ForceConvergence, SoulSacrifice | keys | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityDefenseEffectsService.cs` | `Feature/StatusEffectDefinition` | 4 | EvasiveFootwork, GuardingStep, RangedDeflection, SentinelGuard | `new` with values | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityHitAdjustmentService.cs` | `Feature/StatusEffectDefinition` | 2 | Disoriented, Sunder | keys | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityHitRidersService.cs` | `Feature/StatusEffectDefinition` | 2 | DamageDealtAdjustment, Exposed | key, `new` with values | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityOffenseEffectsService.cs` | `Feature/StatusEffectDefinition` | 2 | ButchersTempo, HostileAbilityForceAttack | key, `as` + member read, `new` | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityStatusAppliedService.cs` | `Feature/AbilityDefinition` | 1 | LeadershipAbilityEffects | static calls | 3 members to Combat `LeadershipCommandScaling` | P5-2h |
| `Domain/Combat/CombatAbilityStatusAppliedService.cs` | `Feature/StatusEffectDefinition` | 2 | ChallengeEnmity, HostileAbilityPartyBuff | `is`, `new` with values | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityWeaponActivationService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static calls | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatAbilityWeaponActivationService.cs` | `Feature/StatusEffectDefinition` | 3 | Centering, EvasiveCombat, GuardiansResolve | `new` with values | status keys and factory | P5-2c |
| `Domain/Combat/CombatAbilityWeaponRidersService.cs` | `Feature/AbilityDefinition` | 1 | ActionInterruption | static call | `ActionInterruption` to `Domain.Combat` | P5-2h |
| `Domain/Combat/CombatAbilityWeaponRidersService.cs` | `Feature/StatusEffectDefinition` | 22 | 22 effects (key list) | keys, `new`, `OfType` | status keys and factory | P5-2c |
| `Domain/Combat/CombatActivityService.cs` | `Feature/StatusEffectDefinition` | 2 | IdleSkillAbilityReady, OpeningAttackReady | keys, parameterless `new` | status keys and factory | P5-2d |
| `Domain/Combat/CombatAutoAttackEffectsService.cs` | `Feature/StatusEffectDefinition` | 3 | Hamstring, Infection, Sunder | keys, `as` + `AddStack`, `new` | status keys and factory | P5-2d |
| `Domain/Combat/CombatCriticalHitEffectsService.cs` | `Feature/StatusEffectDefinition` | 7 | 7 effects (key list) | keys, `new` with values | status keys and factory | P5-2d |
| `Domain/Combat/CombatDamageModifiersService.cs` | `Feature/StatusEffectDefinition` | 9 | 9 effects (key list) | keys | status keys and factory | P5-2d |
| `Domain/Combat/CombatDamageReflectionService.cs` | `Feature/StatusEffectDefinition` | 2 | Embattled, ForceWarding | `new` (ForceWarding); static call (Embattled) | factory; Embattled: static state into a service | P5-2d, then P5-16 |
| `Domain/Combat/CombatDamageTakenEffectsService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Combat/CombatDamageTakenEffectsService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static calls | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatDamageTakenEffectsService.cs` | `Feature/StatusEffectDefinition` | 4 | Embattled, GuardianReflexes, RangedDeflection, Unbreakable | `new` (3); static call (Embattled) | factory; Embattled: static state into a service | P5-2d, then P5-16 |
| `Domain/Combat/CombatDamageTakenService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static calls | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatDealtEffectsService.cs` | `Feature/StatusEffectDefinition` | 10 | 10 effects (key list) | keys (one in a table), generic + `Stacks`, `new` | status keys and factory | P5-2d |
| `Domain/Combat/CombatDefeatedEnemyEffectsService.cs` | `Feature/StatusEffectDefinition` | 4 | Bleed, CruelMomentum, Poison, SoulAscension | keys, `is` | status keys and factory | P5-2d |
| `Domain/Combat/CombatQueuedAbilityBonusService.cs` | `Feature/StatusEffectDefinition` | 1 | OpeningAttackReady | key | status keys and factory | P5-2e |
| `Domain/Combat/CombatRateModifiersService.cs` | `Feature/StatusEffectDefinition` | 2 | AttackCycleTracker, Exposed | key, `new` with values | status keys and factory | P5-2e |
| `Domain/Combat/CombatRecorderService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call (seam) | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/CombatRepeatedTargetService.cs` | `Feature/StatusEffectDefinition` | 3 | MeleeRepeatedTargetDamage, SpottersRhythm, SustainedFire | keys, `new`; static `Refresh` | status keys and factory; `Refresh` moves in | P5-2e |
| `Domain/Combat/CombatResourcesService.cs` | `Feature/StatusEffectDefinition` | 1 | EnergizedFormsHaste | `new` with value | status keys and factory | P5-2e |
| `Domain/Combat/CombatRules.cs` | `Feature/StatusEffectDefinition` | 1 | Infection | key in a static rule | status keys (D8) | P5-2e |
| `Domain/Combat/CombatService.cs` | `Feature/StatusEffectDefinition` | 3 | CriticalRateStackTracker, IdleSkillAbilityReady, OpeningAttackReady | keys | status keys and factory | P5-2e |
| `Domain/Combat/CombatSuppressionService.cs` | `Feature/StatusEffectDefinition` | 3 | ContainmentNet, Overwatch, Suppression | `OfType`, `new`, static rules | status keys and factory; `ContainmentNetRules` | P5-2e |
| `Domain/Combat/DeathService.cs` | `Feature.PlayerTemporaryEffects` | 1 | PlayerTemporaryEffects | static call (seam) | type to `Domain.Character` | P5-2i |
| `Domain/Combat/DeathService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call (seam) | UsePerkFeat split | P5-16 |
| `Domain/Combat/DeathService.cs` | `Feature/AbilityDefinition` | 1 | ReviveRules | static call (seam) | `ReviveRules` to `Domain.Combat` | P5-2h |
| `Domain/Combat/DeathService.cs` | `Feature/StatusEffectDefinition` | 2 | Knockdown, SubdualPenalty | keys | status keys | P5-2f |
| `Domain/Combat/MeleeTechniqueService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Combat/MeleeTechniqueService.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call | `TemporaryHitPointEffects` to `Domain.Character` | P5-2g |
| `Domain/Combat/OrdinaryAttackTraitsService.cs` | `Feature/StatusEffectDefinition` | 1 | OrdinaryAttackHaste | generic + typed members, key, `new` | status keys and factory | P5-2f |
| `Domain/Combat/PairedRangedTraitsService.cs` | `Feature/StatusEffectDefinition` | 5 | Cadence, ChangingAngles, ConvergingFire, CoolUnderFire, TwinSuns | `new` (2 with values, 3 parameterless) | status keys and factory | P5-2f |
| `Domain/Combat/PoisonsService.cs` | `Feature/StatusEffectDefinition` | 1 | Venom | key, `as` + `UpdatePotency`, `new` | status keys and factory | P5-2f |
| `Domain/Combat/PowerGloveEquipmentService.cs` | `Feature/AppearanceDefinition` | 2 | EquippedItemAppearance, PowerGloveFit | static calls (seams) | `IEquippedItemAppearance` (Items); `IAppearanceFits` (Character) | P5-2k, then P5-2l |
| `Domain/Combat/PowerGloveEquipmentService.cs` | `Feature/MigrationDefinition` | 1 | PlayerEquipmentStorage | static call (seam) | `PlayerEquipmentStorage` to `Domain.Items` | P5-2j |
| `Domain/Combat/PvpCombatService.cs` | `Feature/StatusEffectDefinition` | 6 | PvpCombat, PvpHealingReduction1 to 5 | keys in arrays | status keys | P5-2f |
| `Domain/Combat/ResourceRestoredEffectsService.cs` | `Feature/StatusEffectDefinition` | 2 | ForceLensAttack, ForceLensForceAttack | `new` with values | status factory | P5-2f |
| `Domain/Combat/StealthService.cs` | `Feature.LightsaberAudio` | 1 | LightsaberAudio | static calls | type to `Domain.Combat` | P5-2i |
| `Domain/Combat/StealthService.cs` | `Feature/StatusEffectDefinition` | 2 | Rest, Stealth | generic keys | status keys | P5-2f |
| `Domain/Combat/TwinPistolEquipmentService.cs` | `Feature/AppearanceDefinition` | 1 | EquippedItemAppearance | static call (seam) | `IEquippedItemAppearance` (Items) | P5-2k |
| `Domain/Combat/TwinPistolEquipmentService.cs` | `Feature/MigrationDefinition` | 1 | PlayerEquipmentStorage | static call (seam) | `PlayerEquipmentStorage` to `Domain.Items` | P5-2j |
| `Domain/Combat/TwinPistolMasteryService.cs` | `Feature/QuestDefinition` | 1 | TwinPistolCapstoneQuestDefinition | constants | `CapstoneQuestIds` (Character) | P5-2m |
| `Domain/Companions/BeastEventService.cs` | `Feature/AbilityDefinition` | 1 | ReviveRules | static call (seam) | `ReviveRules` to `Domain.Combat` | P5-2h |
| `Domain/Companions/BeastEventService.cs` | `Feature/StatusEffectDefinition` | 1 | Rest | key | status keys | P5-2f |
| `Domain/Companions/BeastStableCapacity.cs` | `Feature/QuestDefinition` | 1 | BeastStableQuestDefinition | static list | list to `Domain.Companions.BeastStableQuestIds` | P5-2m |
| `Domain/Companions/DroidService.cs` | `Feature/StatusEffectDefinition` | 1 | Rest | key | status keys (in `DroidEventService` after P5-10i1) | P5-2p |
| `Domain/Companions/NeckModelRenderer.cs` | `Feature/AppearanceDefinition` | 2 | EquippedItemAppearance, NeckAppearance | static calls | armor appearance group to `Domain.Companions` | P5-2k |
| `Domain/Companions/PartSkinModelRenderer.cs` | `Feature/AppearanceDefinition` | 2 | EquippedItemAppearance, NeckAppearance | static calls | armor appearance group to `Domain.Companions` | P5-2k |
| `Domain/Companions/ShoulderModelRenderer.cs` | `Feature/AppearanceDefinition` | 2 | EquippedItemAppearance, NeckAppearance | static calls | armor appearance group to `Domain.Companions` | P5-2k |
| `Domain/Companions/TintMapApplyService.cs` | `Feature/AppearanceDefinition` | 3 | HornFit, PowerGloveFit, WeaponHandFit | static calls | `IAppearanceFits` (Character) | P5-2l |
| `Domain/Companions/TintMapModelResolver.cs` | `Feature/AppearanceDefinition` | 1 | NeckAppearance | static call | armor appearance group to `Domain.Companions` | P5-2k |
| `Domain/Companions/TintMapService.cs` | `Feature/AppearanceDefinition` | 4 | ArmorPartAppearance, EquippedItemAppearance, NeckAppearance, RobeAppearance | static calls | armor appearance group to `Domain.Companions` | P5-2k |
| `Domain/Crafting/CraftDeviceService.cs` | `Feature/GuiDefinition` | 2 | RecipesPayload, ResearchPayload | payloads (`new`) | payload types to `Domain.Crafting` | P5-2m |
| `Domain/Crafting/Minigame/Circuit/CircuitStyles.cs` | `Feature/StatusEffectDefinition` | 2 | Overclock, SafeMode | keys in a static style table | status keys (D8) | P5-2f |
| `Domain/Crafting/Minigame/Forge/ForgeStyles.cs` | `Feature/StatusEffectDefinition` | 2 | ColdWorking, HotForging | keys in a static style table | status keys (D8) | P5-2f |
| `Domain/Crafting/Minigame/Gathering/GatheringStyles.cs` | `Feature/StatusEffectDefinition` | 2 | CarefulHands, StripMining | keys in a static style table | status keys (D8) | P5-2f |
| `Domain/Crafting/Minigame/NwnCraftSessionWorld.cs` | `Feature.PlayerTemporaryEffects` | 1 | PlayerTemporaryEffects | static call | type to `Domain.Character` | P5-2i |
| `Domain/Crafting/NwnProspectingWorld.cs` | `Feature/GuiDefinition` | 1 | ProspectingPayload | payload (`new`) | payload type to `Domain.Crafting` | P5-2m |
| `Domain/Crafting/NwnProspectingWorld.cs` | `Feature/ItemDefinition` | 1 | HarvesterItemDefinition | static call | `DestroyProp` to `Domain.Crafting.ProspectingResourceProps` | P5-2m |
| `Domain/Crafting/NwnScavengeWorld.cs` | `Feature/GuiDefinition` | 1 | SearchPayload | payload (`new`) | payload type to `Domain.Crafting` | P5-2m |
| `Domain/Creatures/AIActionService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Creatures/CompanionControlService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls | UsePerkFeat split | P5-16 |
| `Domain/Creatures/CompanionControlService.cs` | `Feature/StatusEffectDefinition` | 1 | Rest | key | status keys | P5-2f |
| `Domain/Foundation/ConversationService.cs` | `Feature/GuiDefinition` | 2 | ConversationPayload, ConversationViewModel | payload (`new`), view model cast | the Foundation window host (P5-15b's open row) | P5-15 |
| `Domain/Foundation/NamedAnimationService.cs` | `Feature.PistolAnimationRemap` | 1 | PistolAnimationRemap | static call | Foundation port `IExplicitThrowAnimation` | P5-2o |
| `Domain/Foundation/SavedCharacter.cs` | `Feature/MigrationDefinition` | 4 | Field, Node, SavedEquipmentStatEffects, StoredObjectData | file nodes; record effect | the `StoredObjectData` split ("P5-2j as built") and the record effect, both with P5-12 | P5-12 |
| `Domain/Foundation/SavedCharacterDataStore.cs` | `Feature/MigrationDefinition` | 1 | SavedCharacterGameRules | static call | cache warm-up port with P5-12's saved-character service | P5-12 |
| `Domain/Foundation/SavedItem.cs` | `Feature/MigrationDefinition` | 3 | Field, Node, StoredObjectData | file nodes | the `StoredObjectData` split with P5-12 ("P5-2j as built") | P5-12 |
| `Domain/Items/WardrobeService.cs` | `Feature/AppearanceDefinition` | 2 | ArmorAppearanceCatalog, EquippedItemAppearance | catalog read; static calls (seams) | catalog to `Domain.Items`; `IEquippedItemAppearance` | P5-2k |
| `Domain/Quests/CapstoneProofService.cs` | `Feature/QuestDefinition` | 1 | CapstoneProofDefinitions | static list | Quests port `ICapstoneProofCatalog` | P5-2m |
| `Domain/Quests/QuestDetail.cs` | `Feature/DialogDefinition` | 1 | QuestRewardSelectionDialog | `nameof` | menu name constant in `Domain.Quests` | P5-2m |
| `Domain/Social/ExtraHotbarsEquipService.cs` | `Feature/MigrationDefinition` | 1 | PlayerEquipmentStorage | static call (seam) | `PlayerEquipmentStorage` to `Domain.Items` | P5-2j |
| `Domain/Social/ExtraHotbarsService.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | UsePerkFeat split | P5-16 |
| `Domain/Social/ExtraHotbarsWindowService.cs` | `Feature/GuiDefinition` | 1 | ExtraHotbarViewModel | view model casts and calls | Social capability `IExtraHotbarWindow` | P5-2n |
| `Domain/Social/HostedEventsService.cs` | `Feature/GuiDefinition` | 1 | HostedEventsChangedRefreshEvent | refresh event (`new`) | type to `Domain.Social` | P5-2m |
| `Domain/Social/PerformanceInspiredService.cs` | `Feature/StatusEffectDefinition` | 1 | Inspired | `new`, generic, typed members, key | status keys, factory, `IInspiredStatusEffect` | P5-2p |
| `Domain/Social/PerformanceService.cs` | `Feature/AppearanceDefinition` | 1 | HornFit | static call (seam) | `IAppearanceFits` through `IPerformanceAnimationService` | P5-2l |
| `Domain/Social/PerformanceWindowsService.cs` | `Feature/GuiDefinition` | 1 | PerformanceWatchingViewModel | view model `is` + call | Social capability `IPerformanceWatchingWindow` | P5-2n |
| `Domain/Social/PlayerListService.cs` | `Feature/GuiDefinition` | 1 | PlayerListRefreshEvent | refresh event (`new`) | type to `Domain.Social` | P5-2m |
| `Domain/UI/GuiService.cs` | `Feature/GuiDefinition` | 2 | CharacterSheetViewModel, ExamineItemViewModel | view model `is` + call; static call | UI capability `ICharacterSheetTarget`; UI port `IExamineItemWindowOpener` | P5-2n |
| `Domain/World/NwnFishingFightWorld.cs` | `Feature/GuiDefinition` | 1 | LinePayload | payload (`new`) | payload type to `Domain.World` | P5-2m |
| `Domain/World/PropertyStructurePlacementService.cs` | `Feature/DialogDefinition` | 1 | PlaceCityHallDialog | `nameof` | menu name constant in `Domain.World` | P5-2m |
| `Domain/World/TrapsService.cs` | `Feature/AbilityDefinition` | 2 | CombatAreaPulses, DeviceAbilityEffects | static calls | `CombatAreaPulses` to `Domain.Abilities`; marker members to `Domain.Abilities.FieldEngineerMarkers` | P5-2h |
| `Domain/World/TrapsService.cs` | `Feature/StatusEffectDefinition` | 1 | Bleed | key, generic apply | status keys | P5-2f |
| `Native/AttackRollAccuracy.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/AttackRollCritical.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/AttackRollDefense.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/AttackRollFeedback.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/AttackRollSettlement.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/AttackRollSettlement.cs` | `Feature/StatusEffectDefinition` | 1 | Embattled | static call | lands in Combat with P5-16b; static state into a service | P5-16b, then P5-16 |
| `Native/CombatRecorderEffectHooks.cs` | `Feature/AbilityDefinition` | 1 | TemporaryHitPointEffects | static call | lands in Combat with P5-16b; `TemporaryHitPointEffects` to `Domain.Character` | P5-16b, then P5-2g |
| `Native/GetDamageRoll.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/LegacyItemProperties.cs` | `Feature/MigrationDefinition` | 1 | SaberRecalibration | static call | formula into the file that holds `LegacyItemProperties` after P5-16b | P5-16b, then P5-2o |
| `Native/PairedRangedAttackCycle.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/PairedRangedPresentation.cs` | `Feature.PistolAnimationRemap` | 1 | PistolAnimationRemap | constant | lands in Combat with P5-16b; `PistolAnimationRemap` to `Domain.Combat` | P5-16b, then P5-2o |
| `Native/ResolveAttackRoll.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static calls (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `Native/WeaponAttackCycle.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call (queued weapon ability) | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |
| `NativeSinks/OnAIActionAttackObjectSink.cs` | `Feature.TwinPistolEquipmentValidation` | 1 | TwinPistolEquipmentValidation | static call | lands in Combat with P5-16b; member to `TwinPistolEquipmentErrors` | P5-16b, then P5-2o |
| `NativeSinks/OnAIActionAttackObjectSink.cs` | `Feature.UsePerkFeat` | 1 | UsePerkFeat | static call | lands in Combat with P5-16b; UsePerkFeat split | P5-16b, then P5-16 |

Totals by remover: P5-2 93 lines (P5-2c 10, d 6, e 7, f 13, g 10, h 6, i 4, j 3, k 8, l 3, m 12, n 3, o 6, p 2); P5-16 22
(`UsePerkFeat` 19, `Embattled` 3); P5-12 3 (one from P5-2j, "P5-2j as built"); P5-15 1. Inside P5-2, the status keys and factory remove 38 lines (c to f, p) and the
moves, ports and constants the other 56 (g to o).

## How each unit goes

### `Feature/StatusEffectDefinition` (41 lines, P5-2b to P5-2f and P5-2p)

**New Character types** (all in `SWLOR.Game.Server.Domain.Character`, one per file; P5-2b):

- `StatusEffectKey` (enum, D9). One member per effect that logic identifies (67), builds without values (ChangingAngles,
  ConvergingFire, CoolUnderFire; the other four parameterless builds are identified too) or removes through the moved `Refresh`
  (MeleeRepeatedTargetDamage): 71 keys. In ordinal order, without the suffix: AttackCycleTracker, Bleed, Blind, Breach,
  CarefulHands, ChallengeEnmity, ChangingAngles, ColdWorking, ContainmentNet, ConvergingFire, CoolUnderFire, CrippledDefense,
  CriticalRateStackTracker, CruelMomentum, CrushingBlow, DangerSense, Dazed, Disoriented, DisruptionField, EclipseOfResolve1,
  ExposeWeakPoint, Exposed, FoggyMind, ForceConvergence, ForceDisruption, ForceErosion, ForceSuppression, Forcebane, FracturedFocus,
  Freezing, Hamstring, Hemorrhage, HostileAbilityForceAttack, HotForging, IdleSkillAbilityReady, Infection, Inspired, Knockdown,
  MarkedForDeath, MarkingToss, MeleeRepeatedTargetDamage, NightmareField1, OpeningAttackReady, OrdinaryAttackHaste, Overclock,
  Overwatch, Poison, PredatorsMark1, PvpCombat, PvpHealingReduction1, PvpHealingReduction2, PvpHealingReduction3,
  PvpHealingReduction4, PvpHealingReduction5, Rest, SafeMode, Shock, SoulAscension, SoulSacrifice, SpottersRhythm, Stealth,
  StripMining, SubdualPenalty, Sunder, Suppression, SustainedFire, ToxicRush, Toxin, Tranquilized, Venom, Weakened. `Embattled` gets
  none (D13). The "key list" of the inventory table is this list filtered by the file.
- `IStatusEffectTypeLookup`: `Type GetStatusEffectType(StatusEffectKey key);` (`Invalid` returns `null`).
- `IStatusEffectKeyTable`: `Type GetStatusEffectType(StatusEffectKey key);`, implemented by content.
- `IStatusEffectFactory`: one creator per (type, constructor) logic uses, named `Create` plus the class name without the suffix, with
  the constructor's parameter names and types, returning `IStatusEffect` (except `CreateInspired`, which returns `IInspiredStatusEffect`).
  The creators: AttackCycleTracker(string name, EffectIconType icon), ButchersTempo(int), Cadence(int), Centering(int),
  ChallengeEnmity(int), ContainmentNet(int), CoveringClaws(int), CriticalRateStackTracker(string, EffectIconType),
  DamageDealtAdjustment(the five values of its call site), EnergizedFormsHaste(int), EvasiveCombat(int, int, int), EvasiveFootwork(int),
  Exposed(int), FoggyMind(int), ForceErosion(int, int), ForceLensAttack(int), ForceLensForceAttack(int), ForceWarding(int),
  Fragmentation(int, float), GuardianReflexes(int), GuardiansResolve(int, int), GuardingStep(int, int, int),
  HostileAbilityForceAttack(int), HostileAbilityPartyBuff(int, int, int, EffectIconType), Infection(int), Inspired(InspiredEffectData),
  LimitedHaste(its call site's values), MeleeRepeatedTargetDamage(int, EffectIconType), OrdinaryAttackHaste(int, int), PredatorsMark1(int),
  RangedDeflection(int, EffectIconType), SaturationToss(int, float), SentinelGuard(its three values), Sunder(int), Suppression(int),
  SustainedFire(int, int, int), ToxicRush(int, int, int), TwinSuns(int), Unbreakable(int), Venom(int, int) (40 creators). The seven
  parameterless builds (OpeningAttackReady, IdleSkillAbilityReady, ConvergingFire, ChangingAngles, CoolUnderFire, Overwatch,
  ForceDisruption) use `CreateStatusEffect(StatusEffectKey)` (D5). The builder copies each multi-value signature from the constructor
  the call site binds to today ("its call site's values"); where a constructor has optional parameters the creator keeps them.
- `IInspiredStatusEffect`: `InspiredEffectData Data { get; }`, `void ResetRequiem()`, `void CarryStateFrom(IInspiredStatusEffect existing,
  bool bankedAgain)`, `double GetRemainingDurationSeconds(DateTime nowUtc)`.
- `StatusEffectQueries` (static, extension methods): `FindStatusEffect(this IStatusEffectService statusEffect, uint creature, Type
  statusEffectClass)` (D5).
- Interface changes: `IStatusEffectService : IStatusEffectTypeLookup`; `IStatusEffectApplicationService : IStatusEffectTypeLookup,
  IStatusEffectFactory` plus `IStatusEffect CreateStatusEffect(StatusEffectKey key);`; `IStatusEffectCatalogService :
  IStatusEffectTypeLookup`. `CreatureStatusEffect` gains `IStatusEffect GetEffect(Type type)`.

**New Combat types** (`SWLOR.Game.Server.Domain.Combat`, P5-2b): `IHostileAbilityForceAttackStatusEffect { int ForceAttack { get; } }`,
`IInfectionStatusEffect { void AddStack(int maximumStacks); }`, `IVenomStatusEffect { void UpdatePotency(int baseDamagePerTick, int
damageBonusPercent); }` (the parameter order of `VenomStatusEffect.UpdatePotency`), `IToxicRushStatusEffect { int Stacks { get; } }`,
`IOrdinaryAttackHasteStatusEffect { int Stacks { get; } int HastePerStack { get; } }`; `ContainmentNetRules` (static: the constant
`MaximumDamagePenaltyPercent`, `ShouldRemainActive`, `GetCappedDamageAdjustment`, moved from `ContainmentNetStatusEffect`, bodies
verbatim; the content class calls them there).

**New content** (`Feature/StatusEffectDefinition`, P5-2b): `StatusEffectKeyTable : IStatusEffectKeyTable` (a `switch` from each key to
`typeof(<Key>StatusEffect)`, `Invalid` to `null`, any other value throws `ArgumentOutOfRangeException`); `StatusEffectFactory :
IStatusEffectFactory` (each creator is `new <Name>StatusEffect(<arguments>)`). The five effect classes behind the Combat interfaces of
D6 gain their interface in P5-2b. `CreateInspired` and `InspiredStatusEffect : IInspiredStatusEffect` come in P5-2p (D13: the class has
static state that P5-16 moves); P5-2b adds the other 39 creators. The `IInspiredStatusEffect` file comes with its implementation in P5-2p
(review of P5-2b: an interface no type implements is not shipped ahead of its implementer). Registration: two
`AddSingleton` lines (D2).

**Consumers** (P5-2c to P5-2f, P5-2p), the rewrite per use:

| Today | After |
|---|---|
| `typeof(XStatusEffect)` passed to a status service | `_holder.GetStatusEffectType(StatusEffectKey.X)` on whichever of `_statusEffect` or `_statusEffectApplication` the file holds |
| `HasStatusEffect<X>(c)`, `RemoveStatusEffect<X>(c)` | `HasStatusEffect(c, type)`, `RemoveStatusEffect(type, c)` (the generic bodies forward to these today) |
| `ApplyStatusEffect<X>(s, c, d, ...)` | `ApplyStatusEffect(s, c, _statusEffectApplication.CreateStatusEffect(StatusEffectKey.X), d, ...)` (the generic body today) |
| `GetStatusEffect<X>(c)` | `_statusEffect.FindStatusEffect(c, type)` cast to the D6 interface |
| `new XStatusEffect(values)` | `_statusEffectApplication.CreateX(values)` |
| `new XStatusEffect()` | `_statusEffectApplication.CreateStatusEffect(StatusEffectKey.X)` |
| `e is X`, `.OfType<X>()` | D7 |
| `existing as X` then a member | `as` the D6 interface |
| an instance `Type[]` field of keys (`PvpCombatService`) | built in the constructor from the keys; the arrays are the same length and order |
| a static table with a `Type` (`CombatDealtEffectsService` line 292, the crafting style tables, `CombatRules`) | the table holds `StatusEffectKey`; the use site resolves (D8) |

Special cases: `MeleeRepeatedTargetDamageStatusEffect.Refresh` (static, two callers in `CombatRepeatedTargetService`) moves into
`CombatRepeatedTargetService` as a private method `RefreshMeleeRepeatedTargetDamage`, body verbatim except that `StatusEffect.` and
`StatusEffectApplication.` become the service's own fields, the type is the key and the build is the creator; its constant
`VisualDurationSeconds` moves with it if nothing else reads it. The crafting style tables rename `StatusEffectOf` to
`StatusEffectKeyOf`; `CraftingStyleDefinition` keeps its positional form with `StatusEffectKey StatusEffect` in place of `Type
StatusEffectType`, and `CraftStyleEffectsService` resolves at each use. Inside the three static style classes the resolution goes
through the `StatusEffect` lookup they use today (`StatusEffect.HasEffect(StatusEffect.GetStatusEffectType(StatusEffectKeyOf(style)),
player)`), so their lookup counts do not change. `DeathService` keeps its `ApplyStatusEffect(...Type...)` seam and passes the resolved
type.

### `Feature.UsePerkFeat` (19 lines, P5-16)

Not touched by P5-2 (D13). For P5-16: the members logic calls must land at or below their lowest logic caller. The queued weapon
ability members (`HasQueuedWeaponAbility`, `TryGetQueuedWeaponAbility`, `ReserveQueuedWeaponAbilityAttack`,
`CaptureQueuedWeaponAbilityHit`, `ResolveQueuedWeaponAbilityHit`, `GetQueuedWeaponTraitAccuracy`, `BeginWeaponAttackRoll`,
`SuppressesAutoAttacks`), `InterruptActivationOnDamage`, `ClearQueuedAbility` and `GetActiveAbilityActivationId` are read by Combat
(after P5-16b, the attack roll code is Combat): they go to Combat or a Combat-owned port. `TryUseAbility`,
`InterruptAbilityActivation`, `DequeueWeaponAbility` and `GetActiveWeaponTraits` are read by Abilities, Creatures and Social: Abilities or
lower.

### `Feature/AbilityDefinition` (16 lines, P5-2g, P5-2h)

- **`TemporaryHitPointEffects` to `Domain.Character`** (P5-2g, 656 lines, no handlers, no state). It names no content and only
  Character and Foundation types; its recorder calls (`CombatRecorder.IsRecording` and `CombatRecordDamage.`
  `RecordTemporaryHitPointPoolRemoving`, `RecordTemporaryHitPointsGranted`, `RecordTemporaryHitPointsTrimmed`, five sites) would point up. Character
  gains `ITemporaryHitPointRecording` with the three record members, moved from `ICombatRecordDamageService`, which now extends it;
  the call text stays (D12). `IsRecording` is declared on Core's `ICombatRecordingState` already. Character is the lowest logic
  caller (`CreatureStatService`, `StatusEffectService`); every Combat caller points down.
- **`ActionInterruption` to `Domain.Combat`** (P5-2h, 48 lines, Native types only). Lowest logic caller: `CombatAbilityWeaponRidersService`.
- **`LeadershipAbilityEffects`** (P5-2h): its three members that Combat calls (`GetLeadershipCommandRadius`,
  `ApplyLeadershipCommandRadiusBonus`, `ApplyLeadershipCommandDurationBonus`; `Stat` only) move to a new static
  `Domain/Combat/LeadershipCommandScaling.cs`. The rest names status effects and stays. 11 content files and
  `LeadershipCombatUpgradeTests` change receiver.
- **`ReviveRules` to `Domain.Combat`, with `ReviveHistoryService`** (P5-2h). `ReviveRules` (176 lines) uses `PvpCombat` (Combat),
  `Party.GetAllPartyMembers` (Social's `IPartyService`) and `ReviveHistory` (Abilities). The party read changes receiver to the existing
  `GameServices.PartyRoster` (typed by Combat's `IPartyRoster`): `PartyService.GetAllPartyMembers` is the one line
  `_roster.GetAllPartyMembers(creature)`, so the same roster method runs. `ReviveHistoryService` is a state store
  with no dependencies whose only user is `ReviveRules`, so both move to Combat: `ReviveHistoryService` and `IReviveHistoryService`
  through `DomainOrderTypeMoves.json`, `DomainMap.json` moves `ReviveHistory` from the Abilities services to Combat's,
  `ConvertedServices.json` follows, the `GameServices` property moves from `GameServices.Abilities.cs` to `GameServices.Combat.cs`, and
  both carried fields get `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Abilities.ReviveHistoryService")]`. Callers: `DeathService`
  (Combat), `BeastEventService` (Companions), content.
- **`CombatAreaPulses` to `Domain.Abilities`** (P5-2h, 153 lines, `Ability` only). Caller: `TrapsService` (World).
- **`DeviceAbilityEffects.CreateTemporaryFieldEngineerMarker`** (P5-2h) moves to a new static `Domain/Abilities/FieldEngineerMarkers.cs`
  with every private member of `DeviceAbilityEffects` that only it reaches. If a member it calls is also called elsewhere in
  `DeviceAbilityEffects`, that member moves too and the content calls it in its new place. A moved member may name no content; the
  builder stops and reports if one does.

### `Feature/AppearanceDefinition` (11 lines, P5-2k, P5-2l)

- **Data down to Items** (P5-2k): `ArmorAppearanceCatalog`, `IArmorAppearanceDefinition`, `BaseArmorAppearanceDefinition`,
  `DroidArmorAppearanceDefinition`, `GeneralArmorAppearanceDefinition` (258 lines, no services) to `Domain.Items`. `WardrobeService` is
  the lowest logic reader. Their `StaticState.txt` line (`ArmorAppearanceCatalog | 2`) is re-keyed.
- **Behaviour up to Companions** (P5-2k): `EquippedItemAppearance`, `NeckAppearance`, `RobeAppearance`, `ArmorPartAppearance` (570
  lines, no handlers) to `Domain.Companions`, beside `TintMapService` and the model renderers. Together with the data above they are
  the closure of the four: nothing else in `Feature` is named. They use `Droid` and `TintMapApply` (Companions) and `Domain.UI` types,
  all at or below Companions. `ArmorPartAppearance`'s `StaticState.txt` line is re-keyed.
- **`RobeModelRenderer.Apply`** (P5-2k), the one member of the Character class that names `EquippedItemAppearance`, has one caller,
  `TintMapApplyService.ApplyCurrentColors`. It moves there as a private method `ApplyRobeModel` (body verbatim); `GetBasePhenotype`,
  `SupportsRgb` and `RobeModelCatalog` stay in Character.
- **The callers below Companions** (P5-2k): Items owns `IEquippedItemAppearance` (`void Refresh(uint creature, uint item)`, `void
  ApplyOutfit(uint creature, uint clothes, uint template)`, `void ApplyHelmet(uint creature, uint helmet, uint template)`). Companions
  adds `ItemAppearanceRefreshService : IItemAppearanceRefreshService`, with `IItemAppearanceRefreshService : IEquippedItemAppearance`, no
  constructor parameters, each member one line into the static `EquippedItemAppearance` (the default `resetShaderOverrides` of `Refresh`
  is kept). It is a service, so `DomainMap.json` (Companions services), `ConvertedServices.json`, `ServiceRegistrations.cs` and a
  `GameServices.Companions.cs` property `ItemAppearanceRefresh` follow. The name avoids `EquippedItemAppearance`, which would collide
  with the static class in files that import `GameServices` statically. Holders: `PowerGloveEquipmentService` (2 to 3),
  `TwinPistolEquipmentService` (3 to 4), `WardrobeService` (1 to 2), each through its existing seam.
- **The fits** (P5-2l): Character owns `IAppearanceFits` (`void ApplyPowerGloveFit(uint creature)`, `void ApplyHornFit(uint creature)`,
  `void ApplyWeaponHandFit(uint creature)`, `float GetMirroredPowerGloveTransform(uint main, uint companion, ObjectVisualTransform
  transform, ObjectVisualTransformDataScopeType scope)`); content `Feature/AppearanceDefinition/ItemAppearance/AppearanceFits.cs`
  forwards to `PowerGloveFit.Apply`, `HornFit.Apply`, `WeaponHandFit.Apply` and `PowerGloveFit.GetMirroredTransform` (D2). The fit
  classes stay content: their closure is 34 files and 3,050 lines with 26 handlers. Holders: `TintMapApplyService` (3 to 4; the
  three calls keep their order), `PowerGloveEquipmentService` (3 to 4), and `PerformanceAnimationService` (2 to 3), which gains
  `ApplyHornFit(uint player)` on `IPerformanceAnimationService`; `PerformanceService` (at 10 services) calls `_animation.ApplyHornFit` in
  its seam.

### `Feature/GuiDefinition` (10 lines, P5-2m, P5-2n, P5-15)

- **Payloads and refresh events move to their logic user** (P5-2m, `DomainOrderTypeMoves.json`): `RecipesPayload`, `ResearchPayload`,
  `ProspectingPayload`, `SearchPayload` to `Domain.Crafting`; `LinePayload` to `Domain.World`; `HostedEventsChangedRefreshEvent`,
  `PlayerListRefreshEvent` to `Domain.Social`. Each derives from `GuiPayloadBase` or implements `IGuiRefreshEvent` (UI) and names only
  types at or below its target. The view models that read them are content.
- **View models through capabilities the consumer owns** (P5-2n): Social `IExtraHotbarWindow` (the members `ExtraHotbarsWindowService`
  calls on the cast: `ApplyLockedGeometry`, `KeepClearOfLowerBars` and those used at lines 194 to 222), Social
  `IPerformanceWatchingWindow` (`void ShowView(PerformanceWatchView view)`), UI `ICharacterSheetTarget` (`bool IsViewingTarget(uint
  target)`); each view model implements its interface. The `is`/cast keeps its meaning: each window type holds one view model type.
- **The examine window** (P5-2n): UI owns `IExamineItemWindowOpener` (`void ShowExamineWindow(uint viewer, uint item)`); content
  `Feature/GuiDefinition/ExamineItemWindowOpener.cs` forwards to `ExamineItemViewModel.ShowExamineWindow` (D2). `GuiService` takes it
  (3 to 4). It cannot take a view model service directly: `ShowExamineWindow` uses `Gui` and `Space`.
- **`ConversationService`** (P5-15): left as the P5-15b note says (a window host owned by Foundation plus the payload move).

### `Feature/MigrationDefinition` (7 lines, P5-2j, P5-2o, P5-12)

- **`PlayerEquipmentStorage` to `Domain.Items`** (P5-2j, 125 lines, native item code, no services). Logic callers: Combat (2), Social (1);
  Items is the equipment domain and below both.
- **The obsolete resref lookups to `Domain/Foundation/ObsoleteItemResRefs.cs`** (P5-2j). `IsObsoleteResRef`, `TryGetConversionResRef` and
  their two static tables leave `ObsoleteItemMigration` for a new static class (the tables frozen, so `StaticState.txt` loses the
  `ObsoleteItemMigration | 2` line); the migration and `StoredObjectData` call it there.
- **`StoredObjectData` stays in `Feature/MigrationDefinition`** until P5-12 splits it ("P5-2j as built"): it is a `partial` class of ten
  files, six of which call content, so a whole-type move would add content names instead of removing them. `SavedItem.cs` and
  `SavedCharacter.cs` keep their `StoredObjectData`, `Node` and `Field` lines until then.
- **`SavedEquipmentStatEffects` (from `SavedCharacter`) and `SavedCharacterGameRules` (from `SavedCharacterDataStore`)** (P5-12): both
  reach Items, Combat and Character services and cannot move down. P5-12 turns the saved-character file objects into data with their
  behaviour in a Foundation service; that service takes Foundation-owned ports (`ISavedEquipmentStatEffects`, `ISavedCharacterCacheWarmup`)
  implemented by the two content classes. Doing it now would need two temporary `GameServices` properties that P5-12 removes again.
- **`SaberRecalibration.CalculateLegacyDamageBonus` from `Native/LegacyItemProperties.cs`** (P5-2o, after P5-16b): the 7-line pure
  formula moves into the class that holds `LegacyItemProperties` after P5-16b (in `Native` or in an Items or Combat file), and
  `SaberRecalibration` calls it there (content may name any logic).

### `Feature/QuestDefinition`, `Feature/DialogDefinition`, `Feature/ItemDefinition` (6 lines, P5-2m)

- `TwinPistolMasteryService` names `TwinPistolCapstoneQuestDefinition.TwinSunsMasteryQuestId` and `FinalSalvoMasteryQuestId`, which
  alias `CapstoneQuestIds` (Character) already: the service names `CapstoneQuestIds`.
- `BeastStableQuestDefinition.StableSlotQuestIds` moves to a new static `Domain/Companions/BeastStableQuestIds.cs` (the list and the
  constants it lists that live in the quest file); the quest definition reads it there.
- `CapstoneProofDefinitions.All` names status effects, so it stays content. Quests owns `ICapstoneProofCatalog` (`IReadOnlyList<...> All
  { get; }`, the element type of `All` today); content `CapstoneProofCatalog` returns `CapstoneProofDefinitions.All` (the same list
  object). `CapstoneProofService` takes it (3 to 4).
- `nameof(QuestRewardSelectionDialog)` and `nameof(PlaceCityHallDialog)` become constants with the same strings:
  `Domain/Quests/QuestMenuNames.cs` (`QuestRewardSelection = "QuestRewardSelectionDialog"`) and `Domain/World/PropertyMenuNames.cs`
  (`PlaceCityHall = "PlaceCityHallDialog"`); a test asserts each equals the `nameof` of its dialog.
- `HarvesterItemDefinition.DestroyProp` (9 lines, NWScript only) moves to a new static `Domain/Crafting/ProspectingResourceProps.cs`;
  the item definition calls it there.

### `Feature` top-level types (9 lines, P5-2i, P5-2o)

- **`DMActions` to `Domain.Administration`** (P5-2i, 113 lines, 4 handlers, `DB` and `Gui`). Caller: `DMBlueprintCatalogService`.
- **`LightsaberAudio` to `Domain.Combat`** (P5-2i, 154 lines, 2 handlers, `Stealth`). Caller: `StealthService`. The handlers keep their
  `Stealth` lookup; P5-12 converts the class and must break the `StealthService` and `LightsaberAudio` loop then (Risks).
- **`PlayerTemporaryEffects` to `Domain.Character`** (P5-2i, 127 lines, 2 handlers, `DB`, `CreatureStat`, `CraftStyleEffects`). The one
  upward call, `CraftStyleEffects.Restore`, goes through Character's new `ICraftStyleRestore` (`void Restore(uint creature)`), which
  `ICraftStyleEffectsService` extends; the declaration moves, the call text stays (D12). Callers: `DeathService` (Combat),
  `NwnCraftSessionWorld` (Crafting).
- **`PistolAnimationRemap` to `Domain.Combat`** (P5-2o, 380 lines, 5 handlers, `Item`, `NamedAnimation`, `TwinPistolEquipment`).
  Callers: `AbilityService` (Abilities), `UsePerkFeat` (content; it imports `Domain.Combat` already, so the file does not change),
  `Native/PairedRangedPresentation.cs` (in Combat after P5-16b) and `NamedAnimationService` (Foundation). For Foundation: Foundation owns
  `IExplicitThrowAnimation` with the overload `NamedAnimationService.PlayNativePreview` calls (`void PlayAnimationPreservingExplicitThrow(uint
  creature, Animation animation, float speed, float durationSeconds, bool immediate, bool releaseAuthoredPose)`, named as in
  `PistolAnimationRemap`); Combat adds the service `PistolAnimationService : IPistolAnimationService`, `IPistolAnimationService :
  IExplicitThrowAnimation`, no constructor parameters, forwarding to the static class. `NamedAnimationService` (0 parameters today)
  takes `IExplicitThrowAnimation`. No cycle: the service resolves `NamedAnimation` only at call time through the static class, as
  today. The call keeps its named arguments (`immediate: true, releaseAuthoredPose: false`), so the port keeps the parameter names. The
  tests that build `new NamedAnimationService()` (`NamedAnimationServiceTests`, `NativeAnimationPreviewTests`) pass a
  `PistolAnimationService`, so `PlayNativePreview_of_a_throw_suspends_the_pistol_remap_and_keeps_its_ownership` still runs the real remap.
- **`TwinPistolEquipmentValidation.GetUnusableEquipmentError`** (P5-2o, after P5-16b): the member (15 lines, `TwinPistolEquipment` and
  `Item`) moves to a new static `Domain/Combat/TwinPistolEquipmentErrors.cs`. Its callers are `AbilityActivationService`'s seam and the
  attack-object code P5-16b moves into Combat. It stays static: `TwinPistolEquipmentService` taking `IItemService` would close a
  constructor cycle with `ItemService`, which holds `ITwinPistolEquipmentService`.

## Native and NativeSinks lines (P5-16b)

P5-16b moves the hook logic of `Native/` and `NativeSinks/` into Combat services. A content name moves with its code; it is removed
only by the item that fixes the content side. For each of the 15 lines:

| File | Names | After P5-16b | Removed by |
|---|---|---|---|
| `Native/AttackRollAccuracy.cs` | `UsePerkFeat` | the attack roll accuracy part (Combat) | P5-16 |
| `Native/AttackRollCritical.cs` | `UsePerkFeat` | the critical part (Combat) | P5-16 |
| `Native/AttackRollDefense.cs` | `UsePerkFeat` | the defense part (Combat) | P5-16 |
| `Native/AttackRollFeedback.cs` | `UsePerkFeat` | the feedback part (Combat) | P5-16 |
| `Native/AttackRollSettlement.cs` | `UsePerkFeat`; `EmbattledStatusEffect` | the settlement part (Combat) | P5-16 (both) |
| `Native/GetDamageRoll.cs` | `UsePerkFeat` | the damage roll parts (Combat) | P5-16 |
| `Native/PairedRangedAttackCycle.cs` | `UsePerkFeat` | the paired ranged cycle (Combat) | P5-16 |
| `Native/ResolveAttackRoll.cs` | `UsePerkFeat` | the attack roll (Combat) | P5-16 |
| `Native/WeaponAttackCycle.cs` | `UsePerkFeat` | the weapon attack cycle (Combat) | P5-16 |
| `NativeSinks/OnAIActionAttackObjectSink.cs` | `UsePerkFeat` | the attack-object service (Combat) | P5-16 |
| `NativeSinks/OnAIActionAttackObjectSink.cs` | `TwinPistolEquipmentValidation` | the attack-object service (Combat) | P5-2o |
| `Native/CombatRecorderEffectHooks.cs` | `TemporaryHitPointEffects` | Combat (Appendix C: "same domain once the hook logic moves") | P5-2g |
| `Native/PairedRangedPresentation.cs` | `PistolAnimationRemap` | the paired ranged presentation (Combat) | P5-2o |
| `Native/LegacyItemProperties.cs` | `SaberRecalibration` | where P5-16b puts the item-load conversion (it is not attack logic; it may stay in `Native`) | P5-2o |

None is removed by P5-16b's move itself. P5-16b keeps the names verbatim (`LogicToContent.txt` lines re-keyed to the new files), as
P5-7 did. If P5-16b chooses to name the new Combat members' content calls through the ports above when they exist by then, it may;
the table then shortens.

## Dependencies

Every target is checked against the order (bottom to top: Platform, Foundation, Character, UI, Gameplay, Items, Administration, Combat,
Abilities, Creatures, Crafting, World, Companions, Quests, Space, Economy, Social; content above all logic):

| Moved or new | Target | Uses (highest) | Logic callers (lowest) |
|---|---|---|---|
| `StatusEffectKey`, `IStatusEffectTypeLookup`, `IStatusEffectKeyTable`, `IStatusEffectFactory`, `IInspiredStatusEffect`, `StatusEffectQueries` | Character | Character | Combat, Companions, Creatures, Crafting, Social, World |
| Combat capability interfaces, `ContainmentNetRules`, `LeadershipCommandScaling`, `TwinPistolEquipmentErrors` | Combat | Combat, Items, Character | Combat, Abilities |
| `TemporaryHitPointEffects` (+ `ITemporaryHitPointRecording`) | Character | Character, Foundation | Character |
| `ActionInterruption` | Combat | Platform | Combat |
| `ReviveRules`, `ReviveHistoryService` | Combat | Combat | Combat |
| `CombatAreaPulses`, `FieldEngineerMarkers` | Abilities | Abilities | World |
| `DMActions` | Administration | UI | Administration |
| `LightsaberAudio`, `PistolAnimationRemap`, `PistolAnimationService` | Combat | Combat | Abilities (`IExplicitThrowAnimation` for Foundation) |
| `PlayerTemporaryEffects` (+ `ICraftStyleRestore`) | Character | Character | Combat |
| `PlayerEquipmentStorage`, armor catalog types, `IEquippedItemAppearance` | Items | Platform | Items |
| `ObsoleteItemResRefs`, `IExplicitThrowAnimation` | Foundation | Platform | Foundation |
| Armor appearance behaviour, `ItemAppearanceRefreshService` | Companions | Companions | Companions |
| `IAppearanceFits` | Character | - | Combat |
| Crafting payloads, `ProspectingResourceProps` | Crafting | UI | Crafting |
| `LinePayload`, `PropertyMenuNames` | World | UI | World |
| Social refresh events, `IExtraHotbarWindow`, `IPerformanceWatchingWindow` | Social | UI | Social |
| `ICharacterSheetTarget`, `IExamineItemWindowOpener` | UI | - | UI |
| `ICapstoneProofCatalog`, `QuestMenuNames` | Quests | Quests | Quests |
| `BeastStableQuestIds` | Companions | - | Companions |

No `Lazy<>`, `Func<>` or late lookup is added. Every content implementation (D2) and both adapter services take no constructor
parameters, so no construction cycle can form. `DomainCycles.txt` loses `Gameplay` and content pairs where the last name goes; no pair
is added.

## Tests

**Source readers and doubles.** The status benches (`StatusEffectBench`, `TestStatusEffectCatalogService`,
`TestStatusEffectApplicationService`) build the catalog and the application service; P5-2b gives them a real `StatusEffectKeyTable` and
`StatusEffectFactory` (test code may name content). Tests that call a moved static member by its old class name change receiver with
the move (`LeadershipCombatUpgradeTests`, `CombatRulesTests`, the crafting style tests `GatheringPerkLineTests`, `SmitheryPerkLineTests`,
`CraftingStyleStatusEffectTests`, `GatheringStyleTests`, `ReviveRulesEngineTests`). Tests that override a seam whose type changes
(`OrdinaryAttackTraitsService.GetHasteEffect`, `PerformanceInspiredService.GetInspiredEffect`, `ApplyEffect`) follow it.

**New tests, P5-2b:** every `StatusEffectKey` except `Invalid` maps to the type named `<Key>StatusEffect` and to a registered status
effect; `Invalid` maps to `null`; every `IStatusEffectFactory` creator returns the class it names with the same field values and
`StatGroup` as `new` with the same arguments (a reflection comparison of public properties); `FindStatusEffect` returns what
`GetStatusEffect<T>` returns for a tracked and an untracked creature, with subclasses; `StatusEffectQueries` and the key lookup
allocate 0 bytes (the `StatusEffectFacadeAllocationTests` form).

**Per PR** (build once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test <project> --no-build --filter`):

- **Unit filters** (`FullyQualifiedName~`): every service the PR edits, with `StatusEffect`, `ConvertedServiceContainer`,
  `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`,
  `ReloadCarryHistory`, `ReloadStateCarrier`; `SWLOR.Architecture.Tests` with the baselines regenerated
  (`SWLOR_UPDATE_SNAPSHOTS=1`, every moved line explained); `SWLOR.Game.Server.CharacterizationTests` with no expectation changed.
- **Unit filters per PR** (with the common ones above): b `StatusEffect`, `CreatureStatusEffect`; c the ten `CombatAbility...`
  part names, `CombatTranscript`; d `CombatActivity`, `CombatAutoAttackEffects`, `CombatCriticalHitEffects`, `CombatDamageModifiers`,
  `CombatDamageReflection`, `CombatDamageTakenEffects`, `CombatDealtEffects`, `CombatDefeatedEnemyEffects`, `CombatTranscript`; e
  `CombatQueuedAbilityBonus`, `CombatRateModifiers`, `CombatRepeatedTarget`, `CombatResources`, `CombatRules`, `CombatService`,
  `CombatSuppression`, `ContainmentNet`; f `Death`, `OrdinaryAttackTraits`, `PairedRangedTraits`, `Poisons`, `PvpCombat`,
  `ResourceRestored`, `Stealth`, `BeastEvent`, `CompanionControl`, `Traps`, `CraftingStyle`, `GatheringStyle`, `GatheringPerkLine`,
  `SmitheryPerkLine`, `CraftStyleEffects`; g `TemporaryHitPoint`, `CombatRecordDamage`, `CombatRecorder`, `CreatureStat`; h
  `ActionInterruption`, `QuickCast`, `Leadership`, `ReviveRules`, `ReviveHistory`, `CombatAreaPulses`, `DeviceAbilityEffects`, `Traps`; i
  `DMActions`, `DMBlueprintCatalog`, `LightsaberAudio`, `PlayerTemporaryEffects`, `CraftStyleEffects`, `Death`, `Stealth`; j
  `PlayerEquipmentStorage`, `StoredObjectData`, `ObsoleteItem`, `SavedCharacter`, `SavedItem`, `PowerGloveEquipment`,
  `TwinPistolEquipment`, `ExtraHotbarsEquip`; k `EquippedItemAppearance`, `NeckAppearance`, `RobeAppearance`, `ArmorPartAppearance`,
  `ArmorAppearanceCatalog`, `ItemAppearanceCatalog`, `Wardrobe`, `TintMap`, `PowerGloveEquipment`, `TwinPistolEquipment`; l
  `PowerGloveFit`, `HornFit`, `WeaponHandFit`, `TintMapApply`, `PerformanceAnimation`, `PerformanceService`; m `CapstoneProof`,
  `TwinPistolMastery`, `BeastStable`, `QuestDetail`, `PropertyStructurePlacement`, `CraftDevice`, `Prospecting`, `Scavenge`, `Fishing`,
  `HostedEvents`, `PlayerList`; n `ExtraHotbarsWindow`, `PerformanceWindows`, `GuiService`, `ExamineItem`, `CharacterSheet`; o
  `PistolAnimationRemap`, `NamedAnimation`, `NativeAnimationPreview`, `TwinPistolEquipmentValidation`, `AbilityActivation`,
  `SaberRecalibration`, `LegacyItemProperties`; p `Droid`, `PerformanceInspired`, `Inspired`. A filter that matches no test is reported
  in the PR, not dropped silently.
- **Roslyn token comparison** of every moved member, old against new, with modifiers, receivers, the namespace and the named rewrites
  ignored (the P5-7 tool; `tools/Refactor/CompareCombatSplit.sh` is its text-level ancestor). For P5-2c to P5-2f the comparison runs on
  whole Combat members, and each difference must be one row of the rewrite table above.
- **Engine tests, base against head** (same module and haks; per-test outcomes identical), and **CombatSim** (seed 1, 50 runs)
  byte-identical on P5-2c to P5-2g (it reads `CombatRules`, which P5-2e edits).
- **Hot reload check** (`--reloads 2`, as P5-10 ran it) on P5-2h (`ReviveHistoryService`'s carried fields), P5-2i and P5-2o (moved
  handlers), and P5-2b (the catalog's constructor changes and is rebuilt per generation).
- **Client evidence**, one NWN client at the base and at the head, same module, haks and steps; no waivers. Message kinds and counts
  match; random numbers are compared by range.

| PR | Engine tests | Client scene |
|---|---|---|
| b | `StatusEffectEngineTests`, `StatusEffectRefreshInPlaceEngineTests`, `StatusEffectTickStatEngineTests` | apply and remove Bleed and a stance; the icons and messages |
| c | `CombatPipelineEngineTests`, `WeaponAbilityCrossSkillTraitEngineTests`, `WeaponAbilityDamageTypeEngineTests`, `MarkedForDeathEngineTests`, `HostileAbilityDelayEngineTests`, `BloodFrenzyButcherAbilityEngineTests`, `HitPointCostAbilityEngineTests` | a spear disabler (Sunder, Disoriented, Force Disruption), an area ability that bleeds, Guarding Step, Centering, a Challenge, a hostile ability stacking Force Attack; icons, log lines, durations |
| d | `CombatPipelineEngineTests`, `EmbattledRefreshEngineTests`, `PeriodicDamageMitigationEngineTests`, `CombatPerkRegressionEngineTests` | an auto-attack round with a critical hit (Exposed, Limited Haste), Infection stacking, Toxic Rush stacks, Unbreakable at low HP, Guardian Reflexes, Force Warding |
| e | `RepeatedTargetDamageEngineTests`, `CombatPipelineEngineTests`, `CombatPerkRegressionEngineTests` | Suppression and a Containment Net, Overwatch, Sustained Fire stacks, the melee repeated-target icon, Energized Forms |
| f | `PvpCombatEngineTests`, `GhostProtocolStealthEngineTests`, `StealthRetargetEngineTests`, `TwinPistolEngineTests`, `TwinPistolPresentationEngineTests`, `TrapDamageEngineTests`, `CraftingStyleStatusEngineTests`, `CraftingStyleSelectionEngineTests`, `SmitheryStyleSelectionEngineTests`, `DeathRespawnPointEngineTests` | subdual (Knockdown, Subdual Penalty), Cadence and Twin Suns icons, ordinary attack haste, venom coating, PvP healing reduction, Force Lens, stealth and rest, a beast resting, a bleed trap, the three crafting styles |
| g | `TemporaryHitPointCapEngineTests`, `TemporaryHitPointDisplayEngineTests`, `CombatRecorderEngineTests` | a temporary HP shield, the low HP shield, the cap after a max HP drop; a combat record export with the grant |
| h | `ReviveRulesEngineTests`, `TrapDamageEngineTests`, `TrapPlacementEngineTests`, `AbilityAttackResumeEngineTests`, `PlayerBeastAbilityEngineTests` | a queued attack interrupted by quick cast, Press the Attack radius and duration, a death and a mid-fight revive refusal, a beast revive, a field engineer trap pulse |
| i | `PlayerGhostEngineTests`, `DMToolbarEngineTests`, `StealthedPlayerAreaAbilityEngineTests`, `DeathRespawnPointEngineTests` | a DM spawn (undroppable inventory), DM RP XP, a lightsaber hum silenced in stealth and restored, login height and speed, the ghost after a subdual revive and in a craft session |
| j | `TwinPistolEquipmentRecoveryEngineTests`, `PowerGlovePairEngineTests`, `ExtraHotbarSetupEngineTests`, `PlayerItemMigrationEngineTests`, `SavedPlayerInventoryEngineTests`, `SavedDataItemSweepEngineTests` | twin pistol and power glove unequip into a full inventory (recovery bag), an extra hotbar equip swap, a login that migrates a saved character |
| k | `EquippedItemAppearanceEngineTests`, `NeckAppearanceEngineTests`, `PartSkinAppearanceEngineTests`, `ShoulderAppearanceEngineTests`, `TintMapEngineTests`, `WardrobeEngineTests`, `AppearanceEditorEngineTests`, `TwinPistolAppearanceEngineTests`, `PowerGloveAppearanceEngineTests` | armor equip and unequip (neck, robe, parts), a wardrobe outfit and helmet, the appearance editor neck and robe, a droid's armor |
| l | `PowerGloveFitEngineTests`, `PowerGloveKatarParityEngineTests`, `PerformanceInstrumentEngineTests`, `TintMapEngineTests` | power glove, horn and weapon hand fits on equip; a horn performance |
| m | `CapstoneProofEngineTests`, `TwinPistolMasteryEngineTests`, `ResearchExperimentEngineTests`, `ScavengeLeftoverDespawnEngineTests`, `FishingBaitEngineTests`, `PlayerListEngineTests`, `ManageStructuresSelectionEngineTests` | the stables capacity, a capstone proof, the quest reward menu, city hall placement, the recipes, research, prospecting, search and fishing line windows, the hosted events and player list refresh |
| n | `ExtraHotbarSetupEngineTests`, `ExamineItemEngineTests`, `DMPlayerExamineEngineTests`, `PerformanceAbilityEngineTests` | extra hotbar layout, the watching window view change, the character sheet refresh on a target, the examine window |
| o | `PistolPresentationEngineTests`, `TwinPistolPresentationEngineTests`, `TwinPistolEquipmentEngineTests`, `SavedAnimationMappingsEngineTests` | twin pistol shots (sound and animation), a native throw preview, an ability with an explicit throw, the unusable twin pistol refusal, a legacy saber loaded |
| p | `MigrationDroidEngineTests`, `DroidCombatWeaponEngineTests`, `PerformanceAbilityEngineTests`, `PerformancePerkEngineTests` | a droid resting, an Inspired performance buff with its requiem reset |

## Order

One pull request per row; one Sonnet agent builds and proves each (the P5-10 rows are the yardstick). P5-2b lands every key, creator and
capability at once, so the consumer rows only edit their own files. Lines are `LogicToContent.txt` lines removed.

| PR | Contents | Lines | Files touched | Waits for |
|---|---|---:|---|---|
| P5-2a | This guide; the Phase 5 row links it | 0 | `Readmes` | - |
| P5-2b | Status keys and factory: the Character and Combat types, the content key table and factory, the five Combat capability implementations, `ContainmentNetRules`, the catalog and service changes, registrations, tests. No consumer changes | 0 | 4 status service files, `CreatureStatusEffect.cs`, 6 content files, about 15 new files, test support | P5-2a |
| P5-2c | Consumers: the ten Combat ability parts | 10 | 10 Combat files, their tests | b |
| P5-2d | Consumers: Activity, AutoAttack, CriticalHit, DamageModifiers, DamageReflection, DamageTakenEffects, Dealt, DefeatedEnemy | 6 (2 shrink) | 8 Combat files | b |
| P5-2e | Consumers: QueuedAbilityBonus, RateModifiers, RepeatedTarget (with the `Refresh` move), Resources, `CombatRules`, `CombatService`, Suppression | 7 | 7 Combat files, 1 content file | b |
| P5-2f | Consumers: Death, OrdinaryAttackTraits, PairedRangedTraits, Poisons, PvpCombat, ResourceRestored, Stealth; BeastEvent, CompanionControl, Traps; the three crafting style tables | 13 | 13 logic files, `CraftingStyleDefinition.cs`, `CraftStyleEffectsService.cs`, 4 test files | b |
| P5-2g | `TemporaryHitPointEffects` to Character with `ITemporaryHitPointRecording` | 10 | the type move (53 files name it), `ICombatRecordDamageService.cs` | c, d (shared Combat files); P5-16b's move of `CombatRecorderEffectHooks.cs` |
| P5-2h | `ActionInterruption`, `LeadershipCommandScaling`, `ReviveRules` with `ReviveHistoryService`, `CombatAreaPulses`, `FieldEngineerMarkers` | 6 | 4 type moves (5 types), 2 member moves, `DomainMap.json` | c, f (shared files) |
| P5-2i | `DMActions`, `LightsaberAudio`, `PlayerTemporaryEffects` with `ICraftStyleRestore` (8 handlers) | 4 | 3 type moves, `ICraftStyleEffectsService.cs`, `ScriptHandlerOrder.txt`, `HandlerRenames.txt` | f, h (`DeathService.cs`, `StealthService.cs`) |
| P5-2j | `PlayerEquipmentStorage` to Items; `ObsoleteItemResRefs` to Foundation (`StoredObjectData` stays for P5-12) | 3 | 1 type move, 1 member move | P5-2a |
| P5-2k | Armor appearance: data to Items, behaviour to Companions, `RobeModelRenderer.Apply`, `IEquippedItemAppearance` and `ItemAppearanceRefreshService` | 8 (1 shrinks) | 9 type moves, 3 holders, `TintMapApplyService.cs` | j (`PowerGloveEquipmentService.cs`, `TwinPistolEquipmentService.cs`); P5-10i3 |
| P5-2l | `IAppearanceFits` and `AppearanceFits`; `IPerformanceAnimationService.ApplyHornFit` | 3 | 4 holders, 1 content file | k |
| P5-2m | Payload and event moves, `CapstoneQuestIds`, `BeastStableQuestIds`, `ICapstoneProofCatalog`, the two menu constants, `ProspectingResourceProps` | 12 | 7 type moves, 11 logic files, 4 content files | P5-2a |
| P5-2n | `IExtraHotbarWindow`, `IPerformanceWatchingWindow`, `ICharacterSheetTarget`, `IExamineItemWindowOpener` | 3 | 3 logic files, 3 view models, 1 content file | P5-2a |
| P5-2o | `PistolAnimationRemap` to Combat with `IExplicitThrowAnimation` and `PistolAnimationService` (5 handlers); `TwinPistolEquipmentErrors`; the legacy damage formula | 6 | 1 type move, 2 member moves, `NamedAnimationService.cs`, `AbilityActivationService.cs`, the P5-16b Combat files that hold the moved hook code | P5-16b's moves of `PairedRangedPresentation`, `OnAIActionAttackObjectSink` and `LegacyItemProperties` |
| P5-2p | The two lines that wait for other items: Rest in `DroidEventService` (or wherever P5-10i put it); `Inspired` with `IInspiredStatusEffect` | 2 | 2 logic files, `InspiredStatusEffect.cs` | b; P5-10i3; P5-16's static state PR for `InspiredStatusEffect` (or before it starts) |

Sizes: P5-2b is about 700 new lines, most of them the key table, the factory and its forwarders; c to f rewrite 20 to 90 call sites
each; g moves 656 lines and rewrites usings in 53 files by tool; k moves 828 lines in 9 files by tool with no body change. The P5-10
PRs moved 180 to 670 lines each plus tests.

**Parallel lanes** (at most three agents; two never on the same files; every PR rebases and regenerates the baselines, which all of
them share):

- **Lane A (status):** b, then c, d, e and f, which touch disjoint Combat files and may run two at a time once b merges.
- **Lane B (other moves):** j and m and n from the start (no file in common with lane A or each other); then k after j and P5-10i3, l
  after k.
- **Lane C (after lane A):** g after c and d; h after c and f; i after f and h.
- **Last:** o after P5-16b's three moves; p after b, P5-10i3 and the `Inspired` state move.

With three agents: A (b) with j and m; then two of c to f with n; then the rest of A with k; then g, h, l; then i; o and p when their
items allow.

### Baseline lines each PR changes

- **`LogicToContent.txt`** (lines removed): b none; c 10; d 6, and the `CombatDamageReflectionService` (2 to 1) and
  `CombatDamageTakenEffectsService` `StatusEffectDefinition` (4 to 1) lines shrink to `Embattled`; e 7; f 13; g 10; h 6; i 4; j 4, and
  `SavedCharacter.cs` shrinks 4 to 1; k 8, and `PowerGloveEquipmentService.cs` `AppearanceDefinition` shrinks 2 to 1; l 3; m 12; n 3;
  o 6; p 2. After P5-2: 25 lines (the owners above).
- **`StaticLookups.txt`**: every whole-type move re-keys the moved file's line to its new path with the same count (g, h, i, j, k, o).
  A member move moves its lookups with it (h: `LeadershipCommandScaling`, `FieldEngineerMarkers`; e: the content
  `MeleeRepeatedTargetDamageStatusEffect` line shrinks by its `StatusEffect` and `StatusEffectApplication` uses, which become the
  service's own fields; o: `TwinPistolEquipmentErrors`). The content ports add none (they forward to static code that already counts).
- **`StaticState.txt`**: j removes `ObsoleteItemMigration | 2` (the moved tables are frozen); k re-keys
  `ArmorAppearanceCatalog | 2` and `ArmorPartAppearance | 1`; m re-keys `BeastStableQuestDefinition` if the list is a listed field.
- **`UpwardEdges.txt`**: no line is added (D12). A moved file's lines are re-keyed with its path; g, i, k and o are the PRs where a
  moved type would have pointed up without its port, and each PR's regeneration shows no new direction.
- **`DomainCycles.txt`**: content pairs (`Gameplay content`, `Abilities content` with lower content) may drop when the last name goes;
  none is added.
- **`ServicesPerType.txt`**: no change; no type reaches 11.
- **`LargeTypes.txt`**, **`LongMethods.txt`**, **`DeferredResolution.txt`**, **`SinkWork.txt`**: no change.
- **`CrossDomainEdges.txt`**, **`EdgesIntoCoreAndPlatform.txt`**: member counts only; revert them as P5-5g did unless an edge appears or
  goes.

`DebtReport.md` is regenerated with each. Constructor counts after P5-2: `StatusEffectApplicationService` 9, `StatusEffectCatalogService` 1,
`CapstoneProofService` 4, `GuiService` 4, `NamedAnimationService` 1, `PowerGloveEquipmentService` 4, `TwinPistolEquipmentService` 4,
`WardrobeService` 2, `TintMapApplyService` 4, `PerformanceAnimationService` 3; none reaches 11. `StatusEffectService` grows by one line
(997 to 998) and `StatusEffectApplicationService` by about 100 (494 to about 600). Also with each: `ServiceRegistrations.cs`,
`GameServices.<Domain>.cs`, `ConvertedServices.json` and `DomainMap.json` for the three new services (`ItemAppearanceRefresh`,
`PistolAnimation`) and the moved one (`ReviveHistory`); `DomainOrderTypeMoves.json` for every type move; `HandlerRenames.txt` and
`ScriptHandlerOrder.txt` for i and o; `PlayerMessageAudit.json` rows keyed by a moved file.

## Conflicts

**With in-flight and queued items.**

- **P5-16b (owns every `Native/` and `NativeSinks/` file).** P5-2 edits none of them (D14). Three P5-2 moves name types those files
  name: `TemporaryHitPointEffects` (`CombatRecorderEffectHooks.cs`), `PistolAnimationRemap` (`PairedRangedPresentation.cs`),
  `TwinPistolEquipmentValidation` (`OnAIActionAttackObjectSink.cs`), plus `LegacyItemProperties.cs`'s formula. P5-2g and P5-2o wait for
  the P5-16b pull request that moves each file, then edit the Combat file it became. The P5-16b files: `Native/AttackRollAccuracy.cs`,
  `AttackRollCritical.cs`, `AttackRollDefense.cs`, `AttackRollFeedback.cs`, `AttackRollSettlement.cs`, `CombatRecorderEffectHooks.cs`,
  `GetDamageRoll.cs`, `LegacyItemProperties.cs`, `PairedRangedAttackCycle.cs`, `PairedRangedPresentation.cs`, `ResolveAttackRoll.cs`,
  `WeaponAttackCycle.cs`, `NativeSinks/OnAIActionAttackObjectSink.cs`.
- **P5-10i1 to i3 (`DroidService`).** P5-2 edits no Droid file until P5-10i3 merges: the Rest line is P5-2p's, and P5-2k waits because
  P5-10i2 and i3 each edit one content file that may be `EquippedItemAppearance.cs` (its `Droid.UpdateEquippedItemSnapshot` call).
- **P5-16.** `UsePerkFeat.cs` is untouched: the moves into `Domain.Combat` and `Domain.Character` add no `using` there, because it
  imports both namespaces already; the builders of g, h and o confirm the tool reports no edit to it or to the other P5-16 files
  (`WeaponAbilityProfile.cs`, `ShipManagementViewModel.cs`, `ShipManagementDefinition.cs`). `EmbattledStatusEffect.cs` is
  untouched. `InspiredStatusEffect.cs` gains one interface in P5-2p, timed around P5-16's state move.
- **P5-9 (`ItemService`).** No P5-2 move is named in `ItemService.cs`. `IEquippedItemAppearance` is a new Items file; `WardrobeService`
  is not P5-9's.
- **P5-6 (`SpaceService`).** `ExamineItemViewModel.ShowExamineWindow` calls `Space`; P5-2n does not edit that body.
- **P5-12.** P5-2 moves 13 content classes with code into `Domain` (`TemporaryHitPointEffects`, `ActionInterruption`, `ReviveRules`,
  `CombatAreaPulses`, `DMActions`, `LightsaberAudio`, `PlayerTemporaryEffects`, `PistolAnimationRemap`, `PlayerEquipmentStorage`,
  the four armor appearance classes), five armor catalog data types and seven payload and event types, and adds six
  static classes (`LeadershipCommandScaling`, `TwinPistolEquipmentErrors`, `FieldEngineerMarkers`, `ObsoleteItemResRefs`,
  `ContainmentNetRules`, `ProspectingResourceProps`). Those that use the lookup join P5-12's static helpers; P5-14 C2 and C8 shrink by
  the same. P5-12 starts after P5-2's moves merge or works on other files until then.
- **P5-14 C7.** `StatusEffectFactory` is the one place logic builds status effects. When C7 gives an effect services, the tool rewrites
  that `new` to `Content.Create<...>` there; `StatusEffectFactory` then takes `IContentFactory`, becomes a content singleton
  (`ContentRegistrations.cs`), and its `ServiceRegistrations.cs` line becomes an alias of the singleton.
- **Shared files between P5-2 rows.** `CombatAbilityWeaponRidersService.cs` (c, h), `CombatAbilityStatusAppliedService.cs` (c, h),
  `CombatAbilityCostEffectsService.cs` and `CombatAbilityWeaponActivationService.cs` (c, g), `CombatDamageTakenEffectsService.cs` (d, g),
  `DeathService.cs` (f, h, i), `StealthService.cs` (f, i), `BeastEventService.cs` (f, h), `TrapsService.cs` (f, h),
  `PowerGloveEquipmentService.cs` and `TwinPistolEquipmentService.cs` (j, k, l), `NwnProspectingWorld.cs` (m twice, one PR). The order
  above serialises them.

**With master.** Master still holds this code in the old layout (`Service/Combat.cs`, the `Feature` files). Its edits to a moved
`Feature` file follow the rename when the sync re-runs the type move script; its edits to a moved member or to a rewritten Combat call
site are ported by hand with a Port log row. New master code that writes `typeof(XStatusEffect)` in a `Service/` file reappears as a
`LogicToContent.txt` line at the sync; the sync adds the key (and creator) and rewrites it, as P5-1e's syncs handle new names.

## Master porting

- **Whole-type moves** (`DomainOrderTypeMoves.json`): `TemporaryHitPointEffects`, `ActionInterruption`, `ReviveRules`,
  `ReviveHistoryService`, `IReviveHistoryService`, `CombatAreaPulses`, `DMActions`, `LightsaberAudio`, `PlayerTemporaryEffects`,
  `PistolAnimationRemap`, `PlayerEquipmentStorage`, the five armor catalog types, the four armor appearance classes,
  the seven payload and event types. Git follows each rename on merge.
- **Member moves** (ported by hand): `LeadershipAbilityEffects` (3 members), `DeviceAbilityEffects.CreateTemporaryFieldEngineerMarker`
  and its private helpers, `ContainmentNetStatusEffect` (3), `MeleeRepeatedTargetDamageStatusEffect.Refresh`, `RobeModelRenderer.Apply`,
  `ObsoleteItemMigration` (2 and the tables), `BeastStableQuestDefinition.StableSlotQuestIds`, `HarvesterItemDefinition.DestroyProp`,
  `TwinPistolEquipmentValidation.GetUnusableEquipmentError`, `SaberRecalibration.CalculateLegacyDamageBonus`.
- **Declarations that move to a port** (the implementation does not change): three record members of `ICombatRecordDamageService`,
  `ICraftStyleEffectsService.Restore`.
- **Call sites rewritten in place** (master edits to these lines port by hand): every status effect call site of the 37 consumer
  files, the 19 consumer seams that change receiver.

## Settled questions

1. **Status effects by key, not by moving the classes** (D3). The classes use higher-domain services and are carried by full type name.
2. **No new dependency on a status consumer** (D4). The alternative, a factory port in each consumer's constructor, would push
   `CombatCriticalHitEffectsService` and `CombatDamageTakenEffectsService` to 11 services.
3. **Lines another item removes are left to it** (D13): 25 lines, owners named per line.
4. **Static content helpers move as static `Domain` helpers**, still on the lookup, and P5-12 converts them, as P5-1e did with
   `AbilityEffectScaling` and `AbilityTargeting`.
5. **The fit classes stay content behind `IAppearanceFits`**: their closure (34 files, 26 handlers, the species registry) is not logic.
6. **`ConversationService` waits for P5-15**, which owns the Foundation window host decision.

## Open questions for the owner

None. No decision here changes player-visible behaviour or stored data: no key is persisted (D9), no handler changes event or position
(D11), and every moved body is token-identical.

## Risks

- **`StatusEffectService` has two lines of headroom** (997 of 1,000). P5-2 adds one. A master port that adds lines to it needs a
  member moved out first.
- **A wrong key.** A key that maps to the wrong class fails silently at run time. The P5-2b test pins every key to `<Key>StatusEffect`,
  and the token comparison of c to f shows each rewritten site's key against the `typeof` it replaced.
- **Generic versus `Type` APIs.** `GetStatusEffect<T>` matches subclasses and `GetStatusEffect(c, Type)` does not; D5's
  `FindStatusEffect` keeps the subclass rule. A builder must not swap one for the other.
- **Construction order.** The key table is a `switch` in a container-built object, so it answers from container build on, before
  `OnModuleCacheBefore`; constructors may resolve keys (`PvpCombatService`). `CreateStatusEffect(key)` is `Activator.CreateInstance` on
  the resolved type, as `ApplyStatusEffect<T>` is today, so it needs no catalog cache either. A builder must not route it through
  `IStatusEffectCatalogService.CreateStatusEffect(Type)`, which throws before the cache is filled.
- **Static loops for P5-12.** `StealthService` and `LightsaberAudio`, and `TwinPistolEquipmentErrors` with `ItemService` and
  `TwinPistolEquipmentService`, reach each other through the lookup. When P5-12 turns them into services, each needs a notice or a
  port; the lookup hides the loop until then.
- **Handler renames.** 13 handlers change namespace. A missing `HandlerRenames.txt` line breaks the parity run; the handler order
  tests catch a position change.
- **Adapter services.** `ItemAppearanceRefreshService` and `PistolAnimationService` only forward to static classes until P5-12 folds
  the static code into them.

## Progress

P5-2a: this guide (2026-11-30). P5-2b: the status keys, the typed creators and the capability interfaces built (2026-11-30, "P5-2b as built" below). P5-2m: the payload and event moves, `CapstoneQuestIds`, `BeastStableQuestIds`, `ICapstoneProofCatalog`, the two menu constants and `ProspectingResourceProps` built (2026-11-30, "P5-2m as built" below). P5-2n: the extra hotbar, performance watching and character sheet capabilities and the examine window port built (2026-11-30, "P5-2n as built" below). P5-2j: `PlayerEquipmentStorage` to Items and the obsolete resref lookups to Foundation; `StoredObjectData` stays in Feature (2026-11-30). P5-2c: the ten Combat ability parts name status effects by key (2026-12-01, "P5-2c as built" below). P5-2d: the eight Combat consumer parts name status effects by key (2026-12-01, "P5-2d as built" below). P5-2e: the seven Combat consumer parts name status effects by key (2026-12-01, "P5-2e as built" below). P5-2f: the thirteen Combat, Companions, Creatures, World and crafting style consumers name status effects by key (2026-12-01, "P5-2f as built" below). Next: P5-2g to P5-2i.

### P5-2b as built (2026-11-30)

Branch `claude/mr-p5-2b`, base `4c94d685a3` (the feature branch after the P5-2 map; haks pin `378e4b33`). No consumer changed and no `LogicToContent.txt` line was removed. 14 new production files (494 lines), 14 edited ones (+97 lines), 5 new unit test files (503 lines), 1 new engine test file (195 lines) and 5 edited test files.

- **Character types** (`Domain/Character`, one per file): `StatusEffectKey` (71 keys numbered 1 to 71 in ordinal order, `Invalid = 0`), `IStatusEffectTypeLookup`, `IStatusEffectKeyTable`, `IStatusEffectFactory` (39 creators, no `CreateInspired`) and `StatusEffectQueries.FindStatusEffect`. `IInspiredStatusEffect` was built here and moved to P5-2p after review, so it lands with `InspiredStatusEffect` implementing it (the note below still applies to it there). Interfaces: `IStatusEffectService`, `IStatusEffectApplicationService` and `IStatusEffectCatalogService` extend `IStatusEffectTypeLookup`; `IStatusEffectApplicationService` also extends `IStatusEffectFactory` and gains `CreateStatusEffect(StatusEffectKey)`.
- **Combat types** (`Domain/Combat`): `IHostileAbilityForceAttackStatusEffect`, `IInfectionStatusEffect`, `IVenomStatusEffect`, `IToxicRushStatusEffect`, `IOrdinaryAttackHasteStatusEffect` (each implemented by its effect class with the members it already has, so no body changed) and `ContainmentNetRules` (the constant, `ShouldRemainActive`, `GetCappedDamageAdjustment`, bodies verbatim).
- **Content** (`Feature/StatusEffectDefinition`): `StatusEffectKeyTable` (a switch expression over the 71 keys, `Invalid` to `null`, anything else `ArgumentOutOfRangeException`; 89 lines) and `StatusEffectFactory` (39 creators, each one `new`; 91 lines). Both take no services and are registered in `ServiceRegistrations.cs` before the catalog (D2); `ContentRegistrations.cs` is untouched.
- **Services.** `StatusEffectCatalogService` takes `IStatusEffectKeyTable` (0 to 1 parameter, 146 to 155 lines) and answers `GetStatusEffectType`; `StatusEffectService` forwards that member to its catalog field in one line (997 to 998 lines); `StatusEffectApplicationService` takes `IStatusEffectFactory` (8 to 9 parameters, 494 to 544 lines), forwards `GetStatusEffectType` and the 39 creators, and implements `CreateStatusEffect(key)` as `(IStatusEffect)Activator.CreateInstance(GetStatusEffectType(key))`, the expression the generic apply uses. `CreatureStatusEffect.FindEffect(Type)` is the subclass-inclusive loop (`IsInstanceOfType`, no LINQ). `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `DomainOrderTypeMoves.json`, `ClockSeamFiles.txt`, `ScriptHandlerOrder.txt` and `HandlerRenames.txt` do not change (no service is added, nothing moves, no handler is touched).
- **Departures from the map.**
  - `CreatureStatusEffect.GetEffect(Type)` already exists (exact type, read by `StatusEffectDurationService`), so the subclass-inclusive read is `FindEffect(Type)` and `GetEffect(Type)` is unchanged. `FindStatusEffect` calls `FindEffect`.
  - `ContainmentNetStatusEffect` keeps `MaximumDamagePenaltyPercent`, `ShouldRemainActive` and `GetCappedDamageAdjustment` as one-line forwards to `ContainmentNetRules`: `CombatSuppressionService` and `RifleSuppressionFeedbackTests` still name them, and no consumer changes in this item. P5-2e deletes the forwards when it moves the consumer; the effect's own `Tick` calls the rules.
  - (For P5-2p.) `IInspiredStatusEffect` extends `IStatusEffect` and does not redeclare `GetRemainingDurationSeconds`: the inherited member returns `float`, not the map's `double`, and `CreateInspired` must return something `ApplyStatusEffect` accepts.
  - `CreateVenom(int damageBonusPercent, int baseDamagePerTick = 8)` keeps the constructor's optional parameter. The interface cannot name `VenomStatusEffect.DefaultDamagePerTick`, so the literal is pinned to it by a unit test.
  - The key table is a switch expression: the statement form was 152 lines, over the 150-line long method limit (`LongMethods.txt` would have gained a line).
  - A new engine test, `HotReloadStatusEffectKeysEngineTests` (category `HotReloadPlayers`, constructor-injected, no script handler), because the reload check needs the catalog's key table and the application service's factory shown per generation.
  - `ConvertedServiceContainerTests` lists `IStatusEffectKeyTable` and `IStatusEffectFactory` among the registered types that are not domain services (like `IStatusResistance`).
- **Tests.** Old test names are kept. The status benches (`StatusEffectBench`, `TestStatusEffectCatalogService`, `TestStatusEffectApplicationService`) take a real `StatusEffectKeyTable` and `StatusEffectFactory`; `StatusEffectServiceDefaultSeamsTests` passes the ninth constructor argument. New: `StatusEffectKeyTests` (every key to `<Key>StatusEffect`, registered by the catalog, the same `Type` object from the table and all three services, `Invalid` null, an unknown value throws, `CreateStatusEffect` for every key without the catalog cache, key numbers), `StatusEffectFactoryTests` (every creator through the factory and through the application service against `new` with the same arguments, by reflection over every public property and the stat group; 39 creators; the Venom default), `StatusEffectQueriesTests` (`FindStatusEffect` against `GetStatusEffect<T>` for a tracked and an untracked creature, the subclass rule, one effect of every key, `FindEffect` against `GetEffect`), `StatusEffectKeyAllocationTests` (0 bytes for the three key lookups and for `FindStatusEffect`, read from the container so no static lookup is added) and `ContainmentNetRulesTests`.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): no baseline file keeps a change. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (four lines: `Abilities -> Character` 345 to 357, `Character -> Foundation` 592 to 596, `StatusEffectDefinition -> Combat` 57 to 64 and `-> Foundation` 126 to 128; no edge added or removed) and are put back. `StaticLookups.txt`, `LongMethods.txt`, `LogicToContent.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `ServicesPerType.txt`, `LargeTypes.txt` and `DebtReport.md` do not change. The first run showed the long method (152 lines) and a static lookup line for the allocation test; both were removed in the code, not accepted.
- **Owner runs.** `PlayerMessageAudit.json` needs no change (no message moved). The facade, content and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule).
- **Proof.**
  - *Moved and changed bodies* (Roslyn token comparison, `4c94d685a3` against the head; modifiers and `this.` ignored, no receiver ignored; the 28 changed server files): 350 members at the base, 336 identical, 13 different, 1 missing, 157 new. The 13 different are intended: the registration method (two lines added), the three interface headers (the extended interfaces), the five effect class headers (their capability interface), and the four `ContainmentNetStatusEffect` members (the constant, `Tick` and the two forwards). The missing one is the 8-parameter `StatusEffectApplicationService` constructor, the new one its 9-parameter replacement. A second comparison of the three moved `ContainmentNetStatusEffect` members against `ContainmentNetRules`: 3 of 3 identical. Reports: `evidence/head/token-comparison.txt` and `token-comparison-moved.txt`.
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`: one filter over `StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier`, `ContainmentNet` and `RifleSuppression`: 1,813 tests, 0 failed. `CreatureStatusEffect` matches no test (the class is covered under `StatusEffect`). Whole suite, unfiltered, once, at the head: 20,776 tests, 20,648 passed, 125 failed, 3 skipped (25 minutes 4 seconds). All 125 read hak folders, tilesets or walkmeshes that the sparse `SWLOR_Haks` checkout (`sw_2da`, `sw_tlk`, `sw_ability`) lacks; 120 are on the exclusion list of `scripts/ci/run-unit-tests.sh`, and the other 5 (`ProgFxCoatServiceTests.CoatTextures_MatchTheHakAtlasCellOrder`, `TelegraphTests.FillTiming_MatchesTheShaderProtocol`, three `RepublicBaseTileVisibilityTests`) read `SWLOR_Haks/tools`, `sw_shader` and tileset folders. Run at `4c94d685a3` in a scratch tree with the same sparse folders, the same 125 fail. `SWLOR.Architecture.Tests`: 298 pass. `SWLOR.Game.Server.CharacterizationTests`: 148 pass, no expectation changed. Coverage (`coverlet.runsettings`, the `StatusEffect`, `ContainmentNet`, `RifleSuppression` and `ConvertedServiceContainer` tests): `StatusEffectKeyTable.cs`, `StatusEffectFactory.cs`, `StatusEffectQueries.cs` and `StatusEffectApplicationService.cs` 100%, `StatusEffectService.cs` 99.5%, `StatusEffectCatalogService.cs` 98.8%, `CreatureStatusEffect.cs` 92.8% (the unreached lines are older), floors `Domain/Character` 85 and `Feature` 67; `ContainmentNetRules.cs` was 90% before `ContainmentNetRulesTests` (floor `Domain/Combat` 96) and is exercised line by line by them.
  - *Engine tests*, host entry, a scratch home with this branch's packed module, the deployed haks and TLK of the dev server (built 2026-11-19, the same at both sides), the watchdog kill threshold raised to 120 reports, filter `StatusEffect|Characterization` (the 27 status effect tests and the 41 characterization scenarios) at `4c94d685a3` and at the head: both 68 tests, 68 passed, 0 failed, 0 skipped, and the 68 outcomes are identical; no characterization snapshot changed. Reports: `evidence/{base,head}/engine-test-results.json`.
  - *Hot reload*: `scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2` at the head (a scratch copy with its own project name and longer digest and engine waits): 2 reloads applied (pauses 80.7 and 156.5 seconds, the second on a loaded machine), every digest matched (256 cache and 87 adopted and world digests per reload), all 9 `HotReloadPlayers` tests passed in all three generations. `HotReloadStatusEffectKeysEngineTests` leaves a headless player online and checks in every generation that exactly one `StatusEffectCatalogService` handler is registered for the module cache event, bound to this build's instance; that this build's catalog holds this build's key table and its application service this build's factory; that all 71 keys resolve, through the catalog, the status effect service and the application service, to a class of this build's assembly that the catalog registered when the module cached; and that the effect applied before each reload (Weakened from its key before the first, Sunder from `CreateSunder` before the second) is still on the player, found by its key through `FindStatusEffect`, by its type, and as an instance of this build's class. The log is `evidence/head/hot-reload-check.log`.
  - *Client evidence*, base and head Release builds with a temporary driver kept outside the repository (`P52bDriver`, built with `CustomAfterMicrosoftCommonTargets`; it reads a command file once a second and calls the real services, reaching what exists only at the head by reflection so one file builds at both commits), the same module and haks, character `agantarn.bic`, one client each, `up --play` of `tools/NwnLiveClient.py` with `SWLOR_ENVIRONMENT=test`, GPU client. Identical steps at both builds: (1) the character in the entry area, the driver listing the 71 keys (the base reports no key type); (2) Bleed applied for 40 seconds by type: the red Bleed icon and "Agan Tarn receives the effect of Bleed", Bleed ticks of 8 Physical in the chat, the tracker readout (`BleedStatusEffect`, name Bleed, frequency 6, Debuff and Bleeding); (3) Bleed removed: "Bleed effect has worn off", no effect left; (4) Bleed built and applied again, by its key at the head (`CreateStatusEffect(Bleed)`, found by `FindStatusEffect`) and by its type at the base, with the same message and icon; (5) Bastion Stance applied and removed: the green stance icon, "receives the effect of Bastion Stance", "Bastion Stance effect has worn off". At the head all 71 keys resolve to their classes and are registered by the catalog. The Bleed and stance icons and the portrait area are pixel-identical in 5 of 6 screenshot pairs (the sixth differs only in the health bar). The 20 normalized base chat lines and 24 head ones differ by: one Bleed tick fewer in the first Bleed round at the head (the head's steps ran faster, so the effect was removed after 2 ticks, not 3), and the head-only extra steps (a second Bleed round and a second stance application, added after the first round to show a post-tick capture and the repeated-apply line). The driver readouts match line for line except the two keyed steps for the stance: Bastion Stance has no key (keys exist only for effects the logic identifies), so the head's driver reported `ArgumentException` for those two commands where the base ran them by type; the by-type apply, remove and readouts are identical. **Limits:** the effects are applied by the driver through the service entries the consumers call, not by an ability; the HP at entry and the tick count differ with timing. Screenshots (`s00` to `s06`, and the head-only `s02b`), the normalized chat and driver lines, the token comparison, the engine reports and the reload log are in `C:/Temp/mr-p5-2b/evidence/{base,head}/`.

### P5-2m as built (2026-11-30)

Branch `claude/mr-p5-2m`, base `46ed374b09` (the feature branch after the master sync to `61e47b4c6`; haks pin `2cf00a07aa`). 12 `LogicToContent.txt` lines removed (133 -> 121 lines in the file, 119 -> 107 data lines, 235 -> 222 named content types, 48 -> 40 unit edges, 99 -> 88 logic files naming content). No service is added or split: `CapstoneProofService` goes from 3 to 4 constructor parameters (`ICompanionLookup`, `IAbilityCatalog`, `IStatusEffectService`, `ICapstoneProofCatalog`); no type reaches 11. No `[NWNEventHandler]` method, boot handler or `[ReloadState]` field moves, so `ScriptHandlerOrder.txt`, `HandlerRenames.txt`, `BootHandlerClassification.txt`, `ReloadCarryHistory.txt` and the clock, facade and content lists do not change, and the map's "no reload check" row stands.

- **Type moves (tool).** `tools/Refactor/DomainOrderTypeMoves.json` gains seven entries in their own lines after `HostedEventStatus`; the tool (`SWLOR.TypeMoves`, run after `dotnet restore`) moved seven whole files, bodies unchanged: `RecipesPayload` (18 lines), `ResearchPayload` (19), `ProspectingPayload` (15), `SearchPayload` (15) to `Domain.Crafting`; `LinePayload` (15) to `Domain.World`; `HostedEventsChangedRefreshEvent` (13) and `PlayerListRefreshEvent` (16) to `Domain.Social`. The namespace `Feature.GuiDefinition.RefreshEvent` was left without a type, so the tool removed its `using` from 70 files (76 lines). Two compiled test snippets that spell that `using` in a raw string (`AppearanceEditorSettingsTests`, `SkillXPAwardTests`) lost it by hand (41 tests failed their setup until then). The tool touched no file P5-2b or P5-2j owns; it did touch two P5-10g2 files, one `using` line each (`SkillXPService.cs`, `MimicryLoadoutService.cs`).
- **Logic names the ids and menus.** `TwinPistolMasteryService` names `CapstoneQuestIds` for the two trial quest ids. New static `Domain/Companions/BeastStableQuestIds.cs` (24 lines): the two stablemaster ids and `StableSlotQuestIds`; `BeastStableCapacity` reads it, `BeastStableQuestDefinition` aliases the two ids to it and no longer holds the list. New static `Domain/Quests/QuestMenuNames.cs` (`QuestRewardSelection = "QuestRewardSelectionDialog"`) and `Domain/World/PropertyMenuNames.cs` (`PlaceCityHall = "PlaceCityHallDialog"`) replace the two `nameof` calls; tests assert each equals the `nameof` of its dialog.
- **Port.** `ICapstoneProofCatalog` (`Domain/Quests`, `IReadOnlyList<CapstoneProofDefinition> All { get; }`), content `Feature/QuestDefinition/CapstoneProofCatalog` returning `CapstoneProofDefinitions.All` (the same list object), registered in `Composition/ServiceRegistrations.cs` beside `IWeaponAppearanceCatalog` (D2). `CapstoneProofService` registers `proofs.All` in its constructor in the same order.
- **Props.** `HarvesterItemDefinition.DestroyProp` moved with its body to the new static `Domain/Crafting/ProspectingResourceProps.DestroyProp` (public, so a unit test calls it); the item definition and `NwnProspectingWorld` call it there.
- **Departures from the map.**
  - `TwinPistolMasteryService` also named `TwinPistolCapstoneQuestDefinition.TrialAreaResref` (`"pw_sc_canyonrng"`), which the map does not list; with it the line would stay. The constant is now a private const of the service, and the quest definition's copy (used nowhere else) is removed. That is the fourth content file the map counts besides the catalog, `HarvesterItemDefinition` and `BeastStableQuestDefinition`.
  - `BeastStableQuestIds.StableSlotQuestIds` builds its two-item list on each read (`=> new[] { ... }`) instead of holding a static `{ get; }` list: `Converted_services_hold_no_static_mutable_state` rejects any static state in a type of a converted domain (`Domain.Companions`), even `static readonly`. So `StaticState.txt` loses the `BeastStableQuestDefinition` line and gains none (the map says "re-key"). Behavior is the same (callers read `Count`, `Contains` and enumerate).
  - `ICapstoneProofCatalog` is a lower-domain port a content class answers, so it joins the `notServices` list of `Every_domain_service_in_the_container_is_listed_as_converted` (`ConvertedServiceContainerTests`); `ConvertedServices.json` and `DomainMap.json` do not change (no service is added).
  - `CrossDomainEdges.txt` loses four edges (`Domain/Companions -> Feature/QuestDefinition`, `Domain/Crafting -> Feature/ItemDefinition`, `Domain/Crafting -> Feature/GuiDefinition`, `Domain/World -> Feature/GuiDefinition`); the member counts the regeneration changed on the other lines were put back, as the brief asked. `EdgesIntoCoreAndPlatform.txt` is unchanged after that.
- **Tests.** Old test names are all kept (20,385 names at the base, none missing at the head; 18 new). New: `GuiPayloadHomesTests` (9 cases: each moved type's namespace and base type or interface, constructors and members), `QuestMenuNamesTests`, `PropertyMenuNamesTests`, `ProspectingResourcePropsTests` (the prop is killed and its plot flag cleared; nothing happens without one), `BeastStableQuestTests` (+2: the list is the two trial ids the quest definition builds; `IsStableSlotQuest`), `CapstoneProofDefinitionTests` (+1: the catalog returns the same list object), `CapstoneProofServiceTests` (+1: the constructor registers what its catalog returns; the test subclass takes a catalog), `TwinPistolMasteryServiceTests` (+1: the ids the service names are `CapstoneQuestIds`). The new executable lines are all hit by these tests (BeastStableQuestIds 5 of 5, ProspectingResourceProps 8 of 8, CapstoneProofCatalog 1 of 1, the five payloads and `PlayerListRefreshEvent` 100%; the two menu name classes and the interface have no lines), so no area floor in `CoverageFloors.json` can drop; a whole-suite coverage run was not made.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses the 12 lines (`TwinPistolMasteryService`, `BeastStableCapacity`, `CraftDeviceService` 2 types, `NwnProspectingWorld` twice, `NwnScavengeWorld`, `CapstoneProofService`, `QuestDetail`, `HostedEventsService`, `PlayerListService`, `NwnFishingFightWorld`, `PropertyStructurePlacementService`); `StaticState.txt` loses the `BeastStableQuestDefinition` line (see above); `CrossDomainEdges.txt` as above; `DebtReport.md` regenerated (measure 6: 119 -> 107 lines, 235 -> 222 types; measure 8: 123 -> 122 types, 222 -> 221 members). `StaticLookups.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `ServicesPerType.txt`, `LargeTypes.txt`, `LongMethods.txt`, `DeferredResolution.txt` and `SinkWork.txt` do not change.
- **Owner runs.** `PlayerMessageAudit.json` is not regenerated: the test compares file, member, delivery and call text (all unchanged, 54 audit tests pass), but the `Line` values of rows in files that lost a `using` or changed length (for example `QuestDetail.cs`, `PropertyStructurePlacementService.cs`, `NwnProspectingWorld.cs`, `HostedEventsService.cs`, and the 70 files of the type move) are stale; `tools/ExportPlayerMessageAudit.ps1` refreshes them. The content, facade and clock `-Check` runs (`Apply-ContentInjection.ps1`, `Apply-FacadeRemoval.ps1`, `Apply-ClockSeam.ps1`) were not run (no `powershell.exe -File` tools by rule); this item edits none of their inputs.
- **Proof.**
  - *Moved and changed bodies* (Roslyn token comparison of all 2,867 members of the 111 server `.cs` files the branch changed, `46ed374b09` against the head; modifiers and the receivers `TwinPistolCapstoneQuestDefinition`, `CapstoneQuestIds`, `BeastStableQuestDefinition`, `BeastStableQuestIds`, `HarvesterItemDefinition`, `ProspectingResourceProps`, `QuestMenuNames`, `PropertyMenuNames` ignored): 2,860 identical, 5 different, 2 missing at the head, 14 new. The 5 different: `ServiceRegistrations.RegisterProcessAndCore` (the one `ICapstoneProofCatalog` line), `QuestDetail.RequestRewardSelectionFromPC` and `PropertyStructurePlacementService.PlaceStructure` (`nameof(...)` becomes the constant, the map's rewrite), and the two `BeastStableQuestDefinition` id constants (the literal becomes the alias). The 2 missing: the `CapstoneProofService` constructor (3 to 4 parameters, the registration loop reads `proofs.All`) and `BeastStableQuestDefinition.StableSlotQuestIds` (now `BeastStableQuestIds.StableSlotQuestIds`, per read). The seven moved files, `DestroyProp`, `TrialAreaResref` (moved into the service) and every file that only lost a `using` are identical.
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`: the map's filters in one run (`StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier`, `CapstoneProof`, `TwinPistolMastery`, `BeastStable`, `QuestDetail`, `PropertyStructurePlacement`, `CraftDevice`, `Prospecting`, `Scavenge`, `Fishing`, `HostedEvents`, `PlayerList`, and the new `QuestMenuNames`, `PropertyMenuNames`, `GuiPayloadHomes`, `ProspectingResourceProps`): 2,370 tests (counts per filter from the final run: StatusEffect 517, ConvertedServiceContainer 833, LazyDependencyCycle 4, ScriptHandlerOrder 7, BootHandlerClassification 3, PlayerMessageAudit 54, ClockSeamSourceGuard 6, ReloadCarryHistory 3, ReloadStateCarrier 48, CapstoneProof 57, TwinPistolMastery 14, BeastStable 25, PropertyStructurePlacement 3, CraftDevice 14, Prospecting 429, Scavenge 143, Fishing 151, HostedEvents 39, PlayerList 103, QuestMenuNames 1, PropertyMenuNames 1, GuiPayloadHomes 9, ProspectingResourceProps 2); `QuestDetail` matches no test (the quest reward menu is covered by `QuestMenuNamesTests` and the engine and client runs). 7 failed: the 6 `StatusEffectIconTests` and `PlayerListRulesTests.Flags_ShipTheirIconsInTheUIHak` read `SWLOR_Haks`, which is empty in the worktree, and fail the same way at the base.
  - *Whole suite, unfiltered, once*, at the head: 20,481 tests, 20,223 passed, 255 failed, 3 skipped (16 minutes); at the base in a scratch copy (`git archive` with `Module/`, without the haks submodule): 20,463 tests, 460 failed (the 205 extra are the scratch copy having no repository root marker and no `SWLOR_Haks`: `Could not locate the SWLOR_NWN repository root`, `Could not locate SWLOR_Haks/sw_2da`). Every one of the 255 head failures fails at the base too; none is new. 236 read `SWLOR_Haks` art or 2DA files (122 are in the exclusion list of `scripts/ci/run-unit-tests.sh`, the rest read other hak folders the sparse submodule lacks, such as `sw_pt_robe`, walkmeshes and the `UI` hak icons); 19 read source or art by a root that resolves to the main checkout `C:\Projects\SWLOR_NWN` (`DirectoryNotFoundException: ...\SWLOR.Game.Server\Domain...` or a source needle missing in master's old layout): `ArmorDualWieldTests`, `DevicesFieldEngineerTests`, `DevicesFieldSupportAndAssaultGadgetsTests`, `FirstAidCombatUpgradeTests` (3), `ForceDarkManipulatorTests`, `ForceDarkRavagerTests`, `ForceLightConsularTests`, `LeadershipCombatUpgradeTests`, `MimicryTests` (3), `RepublicBaseTileVisibilityTests` (3, hak walkmeshes) and `SpeederTailRemovalTests` (3, `sw_pt_robe`). The first whole run (before the `RefreshEvent` fix above) had 351 failures; 96 of them were that bug (41 failed their setup, 55 their teardown).
  - `SWLOR.Architecture.Tests`: 298 passed (with the baselines as committed, after a `SWLOR_UPDATE_SNAPSHOTS=1` run); the first run found `Converted_services_hold_no_static_mutable_state` failing on the static list (see the departures). `SWLOR.Game.Server.CharacterizationTests`: 148 passed, no expectation changed.
  - *Engine tests*, host entry, scratch home (the module and TLK of the dev server, hak set shared read-only, watchdog kill threshold 120), filter `CapstoneProof|TwinPistolMastery|Research|ScavengeLeftoverDespawn|Fishing|PlayerList|ManageStructures|Characterization` (67 tests: `CapstoneProofEngineTests` 4, `TwinPistolMasteryEngineTests` 1, `ResearchExperimentEngineTests` 1, `ItemReturnInventorySpaceEngineTests` 1 (its name contains "Research"), `ScavengeLeftoverDespawnEngineTests` 5, `FishingBaitEngineTests` 1, `PlayerListEngineTests` 11, `PlayerListNamePrivacyEngineTests` 1, `ManageStructuresSelectionEngineTests` 1, the `Characterization` category 41): at `46ed374b09` 67 passed. At the head the first run had 66 passed and 1 failed (`Any owned beast can prove all six Beast Mastery lines`: "The master's own hit does not prove primal_overrun", test 1 of 67, right after the walkmesh bake); the same four `CapstoneProof` tests alone passed, and a second full head run passed 67 of 67. Per-test outcomes are identical between the base and that second head run, no characterization snapshot changed. The one-off failure is not explained (no code path of this item reaches that check); it is reported, not argued away.
  - *Hot reload*: not run (the map's row for this item says none; no handler or carried field moves).
  - *Client evidence* (the live stack of `tools/NwnLiveClient.py`, Release builds of the base and the head with a temporary driver kept outside the repository, one client each, the dev server module and haks, character `agantarn.bic`, `up --play`): the same 17 steps at both builds, each with a driver readout and a screenshot: (1) the stables capacity read, 1 with no trial and 3 after both stablemaster trials are completed in the record (readout `capacity`, `completed`, the quest list, `Calculate`); (2) a capstone proof: a Perfect Flurry enemy made to bleed by the player (`bleedApplied=True perfect_flurry=True kill_box=False`, 39 proofs registered, the chat line "Test Crew Technician receives the effect of Bleed from Agan Tarn"); (3) the quest reward selection menu of `the_manda_leader` (14 selectable rewards, the "Please select a reward." conversation window); (4) city hall placement starting its menu (a `structure_5000` used at a location; the window with the land price and "Place City Hall"); (5) the recipes (Smithery), research, prospecting, search and fishing line windows opened through their payloads, each with the bound view model values printed (the payload type name is the only line that differs: `Feature.GuiDefinition.Payload.X` at the base, `Domain.Crafting.X` or `Domain.World.LinePayload` at the head); (6) the hosted events window opened, a test event created (the list gains one row), then refreshed, and the player list opened and refreshed, with the view model printed after each. Driver readouts: 383 lines at each build; with the random draws masked (the prospecting node's yield and seams, the fish's moves and bite values, the event's clock time, the loading screen tip) the readouts and the 24 chat lines are identical; unmasked, they differ only in those draws. The screenshots differ in bytes at every step (clock, animation, random loading text); the windows read the same side by side at the steps compared by eye (reward menu, city hall menu, recipes, prospecting, line, events, player list). The raw captures, the driver status files, the client chat logs and the normalized and masked versions are in `C:/Temp/mr-p5-2m/evidence/{base,head}/` (local, not committed). The hosted events and player list windows were opened by the driver, not by a key press; the stables read has no window of its own (its readout is the evidence).
- **Merge notes.** `tools/Refactor/DomainOrderTypeMoves.json` (seven lines) is shared with P5-2j and `StaticState.txt` with P5-2j; the entries sit in their own lines. `ServiceRegistrations.cs` gains two lines beside the `IWeaponAppearanceCatalog` line (P5-2l, P5-2n and P5-2p add content ports near it). `SkillXPService.cs` and `MimicryLoadoutService.cs` lose one `using` line each (P5-10g2).

### P5-2n as built (2026-11-30)

Branch `claude/mr-p5-2n`, base `a9ee2e8300` (the feature branch after P5-2m; haks pin `2cf00a07aa`). 3 `LogicToContent.txt` lines removed (107 -> 104 data lines, 222 -> 218 named content types, 40 -> 38 unit edges, 88 -> 85 logic files naming content). No service is added or split: `GuiService` goes from 3 to 4 constructor parameters (`IDBService`, `IDMWindowPresence`, `IContentFactory`, `IExamineItemWindowOpener`); no type reaches 11. No `[NWNEventHandler]` method, boot handler or `[ReloadState]` field moves, so `ScriptHandlerOrder.txt`, `HandlerRenames.txt`, `BootHandlerClassification.txt`, `ReloadCarryHistory.txt`, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt` and `DomainOrderTypeMoves.json` do not change, and the map's "no reload check" row stands. 5 new production files (88 lines), 7 edited ones (+19 -16 lines), 1 new unit test file (96 lines) and 3 edited test files.

- **Capabilities** (one type per file). Social: `IExtraHotbarWindow` (extends `IGuiViewModel`, so `Geometry` reads as before; `ApplyLockedGeometry`, `KeepClearOfLowerBars`, `KeepClearOfLowerBarsAfterScreenChange`, `HasScreenChanged`, `FollowScreen()`) and `IPerformanceWatchingWindow` (`ShowView(PerformanceWatchView)`). UI: `ICharacterSheetTarget` (`IsViewingTarget(uint)`) and the port `IExamineItemWindowOpener` (`ShowExamineWindow(uint, uint)`). `ExtraHotbarViewModel`, `PerformanceWatchingViewModel` and `CharacterSheetViewModel` each gain the interface in their base list (the members already existed, bodies untouched). `ExtraHotbarsWindowService` casts to `IExtraHotbarWindow` (five places, one `List<>`), `PerformanceWindowsService.ShowWatching` tests `is IPerformanceWatchingWindow`, `GuiService.PublishCharacterSheetRefreshEvent` tests `is not ICharacterSheetTarget`; the three lose their `Feature.GuiDefinition.ViewModel` using.
- **Examine port.** Content `Feature/GuiDefinition/ExamineItemWindowOpener.cs` forwards to `ExamineItemViewModel.ShowExamineWindow` and is registered in `Composition/ServiceRegistrations.cs` beside the `ICapstoneProofCatalog` line (D2). `GuiService` calls it from the disabled examine panel handler. `DMPlayerExamineViewModel.ShowExamineWindow` is a separate content method no logic file names and is untouched.
- **Departures from the map.** `IExtraHotbarWindow` also names `KeepClearOfLowerBarsAfterScreenChange`, `HasScreenChanged` and `FollowScreen()` (the members used at lines 194 to 222) and extends `IGuiViewModel` for the `Geometry` reads in `SaveLockedPositions`; the map does not spell these out. `IExamineItemWindowOpener` joins the `notServices` list of `Every_domain_service_in_the_container_is_listed_as_converted`, like `ICapstoneProofCatalog`. `TestGuiService` takes the real opener by default and has an overload that takes a recording one.
- **Tests.** Old test names are all kept. New: `GuiWindowCapabilityTests` (9 cases: each view model implements its capability, exactly one class implements each, the opener is registered as a singleton for the port and has a parameterless constructor, the `GuiService` constructor parameter list, and the three logic files name no window view model) and `GuiServiceTests.The_native_examine_panel_goes_to_the_examine_window_opener_with_the_viewer_and_the_item`. The one new executable line is the forward in `ExamineItemWindowOpener`, reached only through the engine (the examine engine tests and the client run), so no floor in `CoverageFloors.json` can drop; a coverage run was not made.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses `ExtraHotbarsWindowService`, `PerformanceWindowsService` and `GuiService` (2 types); `CrossDomainEdges.txt` loses `Domain/Social -> Feature/GuiDefinition | 7` and its header goes from 4 to 3 edges (the member counts the run changed on other lines were put back); `EdgesIntoCoreAndPlatform.txt` changed in member counts only and is put back; `DebtReport.md` regenerated (measure 6: 107 -> 104 lines, 222 -> 218 types). The other baselines do not change.
- **Owner runs.** `PlayerMessageAudit.json` is not regenerated: no message line moved (the 54 audit tests pass), but the `using` removals shift the `Line` values of rows in the three edited services; `tools/ExportPlayerMessageAudit.ps1` refreshes them. The content, facade and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule); this item edits none of their inputs.
- **Proof.**
  - *Moved and changed bodies* (Roslyn token comparison of the 7 edited server files, `a9ee2e8300` against the head; modifiers and `this.` ignored; class headers compared by name and base list): 620 members, 608 identical, 11 different, 1 missing, 2 new. The 11 different are the map's rewrites: the registration method (one line), five `ExtraHotbarsWindowService` methods (the type name in a cast or list), `ShowWatching`, `PublishCharacterSheetRefreshEvent`, `ReplaceNWNGuis` (the static call becomes `_examineOpener`), and the three view model headers (one added interface). The missing one is the 3-parameter `GuiService` constructor; the new ones are its 4-parameter replacement and the new field. Report: `evidence/head/token-comparison.txt`.
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`, one run per filter: `StatusEffect` 865 (6 failed: the `StatusEffectIconTests` that read `SWLOR_Haks`), `ConvertedServiceContainer` 836, `LazyDependencyCycle` 4, `ScriptHandlerOrder` 7, `BootHandlerClassification` 3, `PlayerMessageAudit` 54, `ClockSeamSourceGuard` 6, `ReloadCarryHistory` 3, `ReloadStateCarrier` 49, `ExtraHotbarsWindow` 4, `PerformanceWindows` 24, `GuiService` 50, `ExamineItem` 21, `CharacterSheet` 31, `GuiWindowCapability` 9, and the wider `ExtraHotbar` 97, `PerformanceWindow` 85 and `DMPlayerExamine` 17; all passed except those 6, and no filter matched nothing. Whole suite, unfiltered, once, at the head: 20,862 tests, 20,604 passed, 255 failed, 3 skipped (24 minutes 36 seconds). All 255 fail at the base too (the base built in a scratch worktree and the same 255 names run there: 255 failed, 0 passed). They read `SWLOR_Haks` art, 2DA files, walkmeshes and tilesets or source folders the sparse worktree lacks (`DirectoryNotFoundException` 213), or need a source layout that master's later code no longer has; none touches a file this item edits. `SWLOR.Architecture.Tests`: 298 passed. `SWLOR.Game.Server.CharacterizationTests`: 148 passed, no expectation changed.
  - *Engine tests*, host entry, a scratch home with the dev server's module and TLK and the shared hak set, watchdog kill threshold 120, filter `ExtraHotbars|ItemInspection|DMPlayerExamine|Performance ability behaviors|Characterization` (45 tests: the extra hotbar setup test, the item inspection test, the DM examine test, `Performance ability behaviors` with 8 cases, and the 41 characterization scenarios): at `a9ee2e8300` 45 passed; at the head 45 passed; the 45 outcomes and messages are identical and no characterization snapshot changed. Reports: `evidence/{base,head}/engine-test-results.json` and `outcomes.txt`.
  - *Client evidence* (the live stack of `tools/NwnLiveClient.py`, Release builds of the base and the head with a temporary driver kept outside the repository, one client each, the dev server module and haks, character `agantarn.bic`, `up --play`, `SWLOR_ENVIRONMENT=test`, GPU client): the same steps at both builds, each with a driver readout and a screenshot. (1) The three extra hotbars opened, all moved to the same spot, unlocked (title bars appear and `KeepClearOfLowerBars` stacks the bars clear of each other), locked again (`ApplyLockedGeometry` drops the title bars and saves the geometry), a screen-follow pass, and the bars closed. (2) The performance watching window opened and its view changed twice (header, banked fraction and texts). (3) The character sheet opened, the portrait changed, a refresh for another target (the sheet does not change), then a refresh for the shown target (the portrait updates). (4) The item examine window opened by the driver and through the real route: the examine button of the inventory window clicked on an item, so the disabled native panel event reaches `GuiService` and the opener ("Fresh Bread" with type, charges and properties). (5) A DM examine call by the player (the window stays closed at both builds, the player not being a DM). The 99 driver lines (geometries of every bar, saved geometries, view model texts, open windows) are identical between the base and the head; the client chat differs only by the random loading screen tip and one reboot countdown line. The 19 screenshot pairs differ in at most a few hundred pixels of 921,600 (the loading screen capture 3,016), none inside a window. **Limits:** the hotbar, watching and sheet refresh steps and the first examine call go through a driver, not key presses; the DM examine was not shown from a DM client (that code is not touched by this item). Screenshots, driver readouts, normalized chat, the token comparison, engine reports and the failed-test list are in `C:/Temp/mr-p5-2n/evidence/{base,head}/` (local, not committed).
- **Merge notes.** `ServiceRegistrations.cs` gains one line beside the `ICapstoneProofCatalog` line (P5-2l and P5-2p add content ports near it). `ConvertedServiceContainerTests.cs` gains one entry in its non-service list (P5-2l and P5-2p may add theirs). `GuiFakes.cs` (`TestGuiService`) gains a constructor overload.

### P5-2j as built (2026-11-30)

Branch `claude/mr-p5-2j`, base `4c94d685a3` (the feature branch after the P5-2 map; haks pin `378e4b33`). Two of the three moves are done. The `StoredObjectData` move is not, because the map missed what its file is.

- **`PlayerEquipmentStorage` to `Domain.Items`.** Type move tool, one new line in `tools/Refactor/DomainOrderTypeMoves.json`. The tool edited three content files that named it (`EquipmentTypeMigration`, `HeadgearSlotMigration`, `TwinPistolEquipmentValidation`); the three logic callers (`PowerGloveEquipmentService`, `TwinPistolEquipmentService`, `ExtraHotbarsEquipService`) already import `Domain.Items`, so they changed nothing and their three `LogicToContent.txt` lines are gone. They keep a now unused `using ...Feature.MigrationDefinition;` (the tool's "smallest edit"). No service, handler or reload state is involved, so `ServiceRegistrations`, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt`, `ScriptHandlerOrder.txt` and `HandlerRenames.txt` do not change.
- **`IsObsoleteResRef`, `TryGetConversionResRef` and their two tables to `Domain/Foundation/ObsoleteItemResRefs.cs`** (a public static class, 148 lines with 108 resref literals). `ObsoleteItemMigration` (585 -> 447 lines) and `StoredObjectData` (four call sites) call it; `ObsoleteItemMigration.ConversionResRefs` stays and reads `ObsoleteItemResRefs.Conversions.Values`. `StoredObjectData.cs` gains `using SWLOR.Game.Server.Domain.Foundation;`.
- **Departures from the map.**
  - **`StoredObjectData` is not moved.** The map sized it at 472 lines, the one file. It is a `partial` class of ten files (1,667 lines in all) and a type moves whole. Six of the nine partial files call content: `StoredObjectData.Enzymes.cs` (`BuildingIconMigration`, `EnzymeBaseItemMigration`, `GaderffiiAppearanceMigration`, `RetiredAppearanceMigration`, `HeadgearSlotMigration`), `.EquipmentTypes.cs` (`EquipmentTypeMigration`), `.ForceWeaponEnhancements.cs` (`ForceWeaponEnhancementMigration`), `.FurnitureRenames.cs` (`FurnitureRenameMigration`), `.Headgear.cs` (`HeadgearSlotMigration`) and `.ItemSweep.cs` (seven migration classes). Moving the type to Foundation would put those six files and about ten content names into `LogicToContent.txt` to remove two lines (`SavedItem.cs`, and `SavedCharacter.cs` shrinking 4 to 1), and `UpwardEdges.txt` would gain a Foundation file that reaches UI content (`StoredObjectData.FurnitureRenames.cs`, already listed as `Foundation content -> UI content`). The type move tool also cannot move a type declared in several files (one type name, one file per entry). Left as it is: `SavedItem.cs` (3 types) and `SavedCharacter.cs` (4 types) keep their lines. The way out is to split `StoredObjectData` into a Foundation reader and writer (the 473-line core) and a content class that holds the six migration partials over it (their members use the core's private helpers, so those become internal and every partial caller changes receiver). That changes bodies, so it is a design change, not a move. **Decision (coordinator, 2026-11-30):** P5-12 does the split, with the other saved-character file objects it turns into data (`SavedCharacter`, `SavedCharacterDataStore`); the `SavedItem.cs` line and the three `StoredObjectData` types of `SavedCharacter.cs` are removed there, so P5-12 removes 3 lines, not 2.
  - **Removed lines: 3, not 4** (`LogicToContent.txt` 119 -> 116; types 235 -> 232). Domain cycles lose one `Foundation content <-> Gameplay content` edge (78 -> 77 edges).
  - **The tables are frozen.** The Architecture rule `Converted_services_hold_no_static_mutable_state` covers every type in a domain namespace that a converted service owns, and a static `HashSet` or `Dictionary` fails it (the map moved them as they were). They are `FrozenSet<string>` and `FrozenDictionary<string, string>` built from the same literals with the same `OrdinalIgnoreCase` comparer (108 literals, same order, checked), so `StaticState.txt` loses its `ObsoleteItemMigration | 2` line instead of re-keying it to the new class.
  - **The tables are renamed** `RetiredResRefs` and `Conversions`: a class cannot have a member named like itself, and the class name is fixed by the map.
  - **The class is public**, not internal like its source: the unit tests need it (the server has no `InternalsVisibleTo`).
- **Tests.** `CombatUpgradeBibleSyncTests` re-points its source needle file and its reflection lookup of `IsObsoleteResRef` to `ObsoleteItemResRefs` (the two `id_...` literals it asserts moved with the table). `MigrationEngineTests.Invoke` also looks in `Domain.Items`: `Full inventory retains unequipped gear in a recovery bag` and `Full inventory uses an existing bag for unequipped gear` failed with a null type at the first head run and passed after it. New: `ObsoleteItemResRefsTests` (15 cases: retired, current, blank and case-insensitive lookups, both conversions). No engine-test script handler was added.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` -3 lines (the three Domain callers), `StaticState.txt` -1 line, `DomainCycles.txt` 5 -> 4 for `Foundation content <-> Gameplay content`, `EdgesIntoCoreAndPlatform.txt` loses the edges `Domain/Combat -> Feature/MigrationDefinition`, `Domain/Social -> Feature/MigrationDefinition` and `Feature.TwinPistolEquipmentValidation -> Feature/MigrationDefinition` (their group headers 3 -> 2, 59 -> 58 and 7 -> 6 follow), `DebtReport.md` regenerated. `CrossDomainEdges.txt` changed in member counts only and is put back (its `Abilities -> Character` 345 -> 357 is not from this item). `StaticLookups.txt` and `UpwardEdges.txt` do not change.
- **Coverage floor.** `PlayerEquipmentStorage` is native inventory code (91 lines) that no unit test reaches. In `Feature` it sat under a floor of 67; in `Domain/Items` its 91 uncovered lines take the area from 96.5% to 93.1% in the coverage run of this checkout (floor 97, `check_coverage.py` over `SWLOR.Game.Server.Tests`; this sparse checkout already reads 96.5% without the file, because the hak-reading tests fail). Owner ruling (2026-11-30): engine-only code that moves into a `Domain/` folder counts in its own coverage area, so the `Domain/` floors keep measuring unit-testable logic. `check_coverage.py` gains an `areaFiles` section in `tools/Refactor/CoverageFloors.json` (a path pattern, the area, and the reason; the file still counts in the overall figure), and `PlayerEquipmentStorage.cs` is its first entry, in the new area `Engine-only code` with a floor of 0 (only the in-engine tests `TwinPistolEquipment`, `PowerGlovePair` and `PlayerItemMigration` reach it). The `Domain/Items` floor stays 97. The P5-16b hook moves add their files to the same area (`MaintainabilityRefactorNativeHooks.md` D12). `ObsoleteItemResRefs.cs` is fully covered by its new tests.
- **Owner runs.** None: `PlayerMessageAudit` passes unchanged (no moved line holds a player message), and this item touches no facade, content injection or clock file.
- **Proof.**
  - *Moved and changed bodies* (Roslyn token comparison, `4c94d685a3` against the head; modifiers and the receivers `ObsoleteItemResRefs`, `ObsoleteItemMigration`, `PlayerEquipmentStorage` ignored; 91 members): 88 identical, 3 different. `PlayerEquipmentStorage` 6 of 6 identical. `ObsoleteItemMigration` 21 of its 22 remaining members identical (the other is `ConversionResRefs`, whose table is now `ObsoleteItemResRefs.Conversions`), and the two moved methods are identical to their new copies with only the two table names changed. The 3 different are `ConversionResRefs`, `RetiredResRefs` and `Conversions` (the renames and the frozen initializers above). `StoredObjectData` 34, `EquipmentTypeMigration` 4, `HeadgearSlotMigration` 8 and `TwinPistolEquipmentValidation` 13 members identical.
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`, filter `PlayerEquipmentStorage`, `StoredObjectData`, `ObsoleteItem`, `SavedCharacter`, `SavedItem`, `PowerGloveEquipment`, `TwinPistolEquipment`, `ExtraHotbarsEquip`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier`, `DroidInstructionMigration`, `CombatUpgradeBibleSync`, `SavedDataItemSweep`: 1,335 tests, 5 failed, all reading `SWLOR_Haks` files (`feat.2da`, `iprp_droidperk.2da`, `baseitems.2da`) from the sparse submodule. `PlayerEquipmentStorage` and `StoredObjectData` match no test by name (their callers' tests ran). Whole suite, unfiltered, once: 20,429 tests, 20,173 passed, 253 failed, 3 skipped (26 minutes). 239 failures are `DirectoryNotFound` on `SWLOR_Haks` content, and the other 14 read hak art (`sw_pt_robe` models, walkmeshes) or source files through the main checkout; 115 are on the exclusion list of `scripts/ci/run-unit-tests.sh`, 138 are not (the same class of sparse-checkout failure; none names this item's files). `SWLOR.Architecture.Tests`: 298 pass after the baselines above.
  - *Engine tests*, host entry, the main checkout's deployed module (Nov 19) and haks, scratch home (watchdog kill threshold 120 reports), filter `TwinPistolEquipment|PowerGlovePair|PowerGloveAnimationRoute|ExtraHotbars|PlayerItemMigration|PlayerFileCheckpoint|SavedDataItemSweep|BuildingIcons|Gaderffii|Characterization` (81 tests each) at `4c94d685a3` and at the head: 81 passed at both, the 81 outcomes identical, no characterization snapshot changed. The reports are `evidence/{base,head}/engine-test-results.json`.
  - *Client evidence*, Release builds of the base and the head (native entry) with a temporary driver kept outside the repository (`P52jDriver`, built with `CustomAfterMicrosoftCommonTargets`; it names no moved type, it finds them by name), same module and haks, character `agantarn.bic`, one client each (`tools/NwnLiveClient.py up --play`, GPU client). Identical steps: login of the seeded character; Twin Pistol rank 25, a bag, twin pistols equipped; inventory shrunk to full and the right hand unequipped ("You cannot carry any more items, your inventory is full." twice, then "Lost Item: Basic Twin Pistols (Off Hand)"); the same with a Power Glove (once through the unequip action, once through `PlayerEquipmentStorage.TryUnequip` with the recovery bag allowed); an extra hotbar equip of a lightsaber (refused: "Only Force Sensitive characters may equip that item.") and then of a pistol (equipped); then retired items created and swept (`saber_upg1` and `saberstaff_upg1` become `saber_upg2` and `staff_upg2`, `recipe_staffupg1` is removed; the lookups and a `StoredObjectData.ReadInventory` round trip are logged). The normalized chat (57 lines each) is identical except that two login lines swap order; the driver readouts are identical line for line; the seven screenshots per side show the same panels and messages and differ only in the animated background. Kept in `evidence/{base,head}`: `chat-normalized.txt`, `driver.log`, seven PNGs. Limits: the recovery bag was not created in the client (an owned bag was present); its creation is covered by the two `PlayerItemMigration` engine tests, identical at both sides. The server has no caller of `ObsoleteItemMigration.RemoveObsoleteItemsFromObject` outside tests, so the login itself carries no obsolete-item migration to see; the driver called it directly.

### P5-2c as built (2026-12-01)

Branch `claude/mr-p5-2c`, base `618e767dfe` (the feature branch after P5-2b; haks pin `2cf00a07aa`). The ten `CombatAbility` parts no longer name a `Feature/StatusEffectDefinition` class: 10 `LogicToContent.txt` lines removed (109 lines, 183 type names, 93 logic files remain). 10 production files changed (+73 -75 lines), 8 test files changed and 1 test file added (`StatusEffectKeyAnswers.cs`, 74 lines). No constructor, interface, registration, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt` or handler list changed.

- **Rewrites** (each is a row of the consumer table): 51 `typeof(XStatusEffect)` became `_statusEffect.GetStatusEffectType(StatusEffectKey.X)` or the same call on `_statusEffectApplication`, on whichever of the two the call already used (`AreaImpact`'s extend-duration call, which went to `IStatusEffectDurationService`, uses `_statusEffect`, because the duration service has no lookup); 17 `new XStatusEffect(values)` became `_statusEffectApplication.CreateX(values)`; `new ForceDisruptionStatusEffect()` became `CreateStatusEffect(StatusEffectKey.ForceDisruption)`; `effect is ChallengeEnmityStatusEffect` became `challengeEnmity.IsInstanceOfType(effect)` and `.OfType<SunderStatusEffect>()` became `.Where(sunder.IsInstanceOfType)`, each with the type resolved once before the query (D7); `GetStatusEffect(creature, type) as HostileAbilityForceAttackStatusEffect` became `as IHostileAbilityForceAttackStatusEffect` (D6). The exact-type `GetStatusEffect(creature, Type)` read is kept (it is the `Type` overload, not the generic one, so `FindStatusEffect` does not apply). Four `using ...Feature.StatusEffectDefinition;` lines were removed.
- **Tests.** Old names kept. The scripted status stand-ins of the combat part tests (`CombatAbilityActivationTestBase`, `CombatAbilityBonusTestBase`, `CombatAbilityHitTestBase`, `CombatAbilityImpactTestBase`, `AbilityBench.Neighbours`) and the transcript leaf of `CombatTranscriptBench` answer `GetStatusEffectType`, `CreateStatusEffect` and every typed creator from the real `StatusEffectKeyTable` and `StatusEffectFactory` through `StatusEffectKeyAnswers`; the transcript form silences those members, so the captured transcripts did not change. Three source-reading perk tests (`CrossSkillPerkInteractionSafetyTests.ReportedKatarAndSpearPerks_KeepIndependentTriggerChannelsAndBoundedDamage`, `GeneratedWeaponPerkBehaviorTests.EventDrivenWeaponPromises_AreDeclaredAndConsumedBySharedCombat` and `ReportedFailPerks_WireVisibleEffectsAndCombatFeedback`) assert text of these files; four expected strings moved from `new XStatusEffect(...)` to the creator call. No new test: the map lists none for P5-2c, and the key and creator tests of P5-2b cover every key and creator these files use.
- **Departures from the map.** None in the code. The map's unit filter `CombatTranscript` matches no test (the class is `CombatAbilityTranscriptTests`, matched by `CombatAbility`). None of the files shared with other rows (`CombatAbilityWeaponRidersService.cs`, `CombatAbilityStatusAppliedService.cs`, `CombatAbilityCostEffectsService.cs`, `CombatAbilityWeaponActivationService.cs`) was changed on the feature branch while this item was built.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses the 10 `StatusEffectDefinition` lines (`AreaImpact` 6, `Bonus` 6, `CostEffects` 3, `DefenseEffects` 4, `HitAdjustment` 2, `HitRiders` 2, `OffenseEffects` 2, `StatusApplied` 2, `WeaponActivation` 3, `WeaponRiders` 22; the `AbilityDefinition` lines of `CostEffects`, `StatusApplied`, `WeaponActivation` and `WeaponRiders` stay); `DebtReport.md` follows (119 to 109 lines, 235 to 183 type names, 99 to 93 files; the largest-15 list changes). `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (`Domain/Combat -> Feature/StatusEffectDefinition` 115 to 67; no edge added or removed) and are put back. No other baseline changes.
- **Owner runs.** `PlayerMessageAudit.json` needs no change (no message line moved). The content, facade and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule).
- **Proof.**
  - *Token comparison* (Roslyn, `618e767dfe` against the head; modifiers and `this.` ignored, receivers not ignored; all members of the ten files): 240 members, 193 identical, 47 different, 0 missing, 0 new. Every difference is a row above: a `typeof(X)` replaced by the lookup call and key, a `new X` replaced by its creator, `new ForceDisruptionStatusEffect()` by `CreateStatusEffect(key)`, and the three D7/D6 sites (`ApplyStatusAppliedTargetAttackingAllyEnmity`, `HasSunderPenaltyAtLeast`, `ApplyHostileAbilityForceAttack`). Report: `evidence/head/token-comparison.txt`.
  - *CombatSim* (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and the `abilities` table) built at the base and at the head: all nine files byte-identical (`cmp`).
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`, one filter over the ten part names (`CombatAbility`), `StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier` and the two perk test classes: 2,046 tests, 2,037 passed, 9 failed; all nine also fail at the base (six 2da and icon manifest tests that read the missing hak folders, and three perk tests). `CombatTranscript` matches no test.
  - *Whole suite, unfiltered*, at the head: 20,834 tests, 20,576 passed, 255 failed, 3 skipped (24 minutes). This worktree could not get the haks submodule (the checkout of the shared submodule repository is refused for an isolated agent), so no hak folder is present, not even `sw_2da`, `sw_tlk` and `sw_ability`. 235 failures name `SWLOR_Haks` paths; the other 20 read repository files through the main checkout path or tilesets. The same suite at the base (a scratch worktree) fails 456 tests, a superset of the 255; none of the 255 fails only at the head. A first head run had 258 failures: the three source-reading perk tests above, fixed in the second commit. 122 of the 255 are on the exclusion list of `scripts/ci/run-unit-tests.sh`; the rest need `sw_2da`, `sw_tlk` or `sw_ability`, which the pull request's CI job fetches.
  - `SWLOR.Architecture.Tests`: 298 pass. `SWLOR.Game.Server.CharacterizationTests`: 148 pass, no expectation changed.
  - *Engine tests*, host entry, a scratch home with this branch's packed module and the deployed haks and TLK of the dev server (the same at both sides), filter `A commanded attack against a hostile target|WeaponCrossSkill|WeaponAbilityDamageType|Marked for Death amplifies|HostileAbilityDelay|Blood Frenzy Butcher|HP-cost abilities cannot|An HP cost absorbed|Characterization` (the seven classes of the map's row and the characterization scenarios), at `618e767dfe` and at the head: both 66 tests, 66 passed, 0 failed, 0 skipped, and the 66 outcomes are identical; no characterization snapshot changed. Reports: `evidence/{base,head}/engine-test-results.json`. No engine-test script handler was added.
  - *Client evidence*, base and head Release builds with a temporary driver kept outside the repository (`ZzP52cDriver`, built with `CustomAfterMicrosoftCommonTargets`, one file for both commits because the ten parts keep their interfaces), the same module, haks and character (`agantarn.bic`), one client each, `up --play` of `tools/NwnLiveClient.py` with `SWLOR_ENVIRONMENT=test`, GPU client. The driver sets stats with temporary modifiers and calls the parts' public members (and, for `ApplyLightsaberOffenseCentering` and `ApplyStatusAppliedTargetAttackingAllyEnmity`, which are private, the method by reflection) against two Rats: (1) lightsaber offense riders: Sunder, Disoriented and Force Disruption; (2) spear disabler riders: Force Disruption, Forcebane and Fractured Focus; (3) Poison, then a single-target Katar impact: the Bleed; (4) Bleed by type, then area ability riders with the bleed spread stats; (5) Guarding Step; (6) Centering; (7) Challenge at 50% and again at 30%, which must not replace the stronger one; (8) a hostile ability applied twice for Force Attack. The driver readouts (effect class, name, icon number) are identical at both sides in every step; the remaining seconds differ by timing (the head's steps ran faster, so Sunder and Disoriented were still active at the head in the poison readout). The normalized chat lines ("receives the effect of ...", "effect has worn off") match except one: the base shows "Guarding Step effect has worn off" and the head does not, because the head's scenario ended before it expired. The status icon strip (Guarding Step, Centering, Hostile Ability Force Attack) is the same at both sides; the icon area differs from the first Poison step on only in a 30 by 9 pixel strip at the first icon (its remaining-time bar). Screenshots `s00` to `s08`, the normalized chat and driver lines, the token comparison, the CombatSim reports and the engine reports are in `C:/Temp/mr-p5-2c/evidence/{base,head}/`. **Limits:** the spread of the Bleed to the second Rat did not happen at either side (the nearby-target search found no target for the placed rats); the effects are applied through the services the parts call, not by a real ability; random numbers (the Rats' attack rolls) differ.

### P5-2d as built (2026-12-01)

Branch `claude/mr-p5-2d`, base `e0afd071c5` (the built P5-2c branch on the feature head after P5-2b; haks pin `2cf00a07aa`). The eight Combat consumer parts no longer name a `Feature/StatusEffectDefinition` class except the static `EmbattledStatusEffect` calls: 6 `LogicToContent.txt` lines removed and 2 shrunk to the Embattled name (103 lines, 144 type names, 87 logic files remain). 8 production files changed (+62 -61 lines), 7 test files changed (+48 -13). No constructor, interface, registration, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt` or handler list changed.

- **Rewrites** (each is a row of the consumer table): `typeof(XStatusEffect)` became `_statusEffect.GetStatusEffectType(StatusEffectKey.X)` or the same call on `_statusEffectApplication`, on whichever of the two the call already used (the two `_statusEffectDuration` calls in `CombatCriticalHitEffectsService` use `_statusEffect`, because the duration service has no lookup); `new XStatusEffect(values)` became `_statusEffectApplication.CreateX(values)` (Exposed, CriticalRateStackTracker, LimitedHaste, ForceWarding, Unbreakable, GuardianReflexes, RangedDeflection, PredatorsMark1, ForceErosion, ToxicRush, Infection); `new OpeningAttackReadyStatusEffect()` and `new IdleSkillAbilityReadyStatusEffect()` became `CreateStatusEffect(StatusEffectKey.X)`; `effect is PoisonStatusEffect` became `.Where(poison.IsInstanceOfType)` with `poison` resolved once before the query (D7); `as InfectionStatusEffect` became `as IInfectionStatusEffect` (D6); `GetStatusEffect<ToxicRushStatusEffect>(attacker)?.Stacks` became `(_statusEffect.FindStatusEffect(attacker, <ToxicRush type>) as IToxicRushStatusEffect)?.Stacks` (D5, D6). The table `MimicryTraitProcs` in `CombatDealtEffectsService` (an instance field, not static) holds `StatusEffectKey` (the tuple member `Effect` changed type) and `ApplyDamageDealtMimicryTraitProcs` resolves it at the use site (D8). The comparison `statusEffectType == <Infection type>` in `CombatAutoAttackEffectsService` keeps `GetSourceStatusStackEffectType` (a `CombatRules` member, P5-2e) as it is. The static `EmbattledStatusEffect.Refresh` and `GetStackCount` calls and their `using` stay.
- **Tests.** Old names kept. `CombatHitEffectsTestBase`, `CombatDamageTakenTestBase`, `CombatModifierTestBase` and `CombatActivityServiceTests` call `ScriptKeys()` and `ScriptFactory()` from `StatusEffectKeyAnswers` (P5-2c's support, not duplicated). `CombatHitEffectsTestBase` also answers `TryGetCreatureStatusEffects` for the held Toxic Rush effect, which `FindStatusEffect` reads; `CombatModifierTestBase` is shared with the P5-2e rate and repeated-target tests, which gain only the two answering calls. `TheMimicryProcTableKeepsItsOrderDurationsAndDamageTypes` expects the keys; new `TheMimicryProcTableKeysResolveToTheEffectClassesTheyNamed` shows each key resolves to the class the table named. Six source-reading needles moved from `new X(...)` or `typeof(X)` text to the creator or key text: five in `GeneratedWeaponPerkBehaviorTests` (the Critical Rate and Limited Haste needles of `ReportedFailPerks_WireVisibleEffectsAndCombatFeedback`, the Hamstring needle of `AutoAttackHamstringStats_AreDeclaredAndConsumedBySharedCombat`, a Force Warding needle and a Hemorrhage needle) and one in `CombatDamageTests` (`LowHPGuardTrigger_SendsActivationFeedback`, a file P5-16b1 also edits for other needles).
- **Departures from the map.** None in the code. The map's `CombatTranscript` filter matches no test (as in P5-2c; the class is `CombatAbilityTranscriptTests`). No file shared with another row was changed on the feature branch while this item was built.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses the six lines (`CombatActivityService` 2, `CombatAutoAttackEffectsService` 3, `CombatCriticalHitEffectsService` 7, `CombatDamageModifiersService` 9, `CombatDealtEffectsService` 10, `CombatDefeatedEnemyEffectsService` 4), and the `CombatDamageReflectionService` (2 to 1) and `CombatDamageTakenEffectsService` (4 to 1) lines shrink to Embattled; `DebtReport.md` follows (109 to 103 lines, 183 to 144 type names, 93 to 87 files; the largest-15 list changes). `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (`Domain/Combat -> Feature/StatusEffectDefinition` 115 to 39; no edge added or removed) and are put back. No other baseline changes.
- **Owner runs.** `PlayerMessageAudit.json` needs no change (no message line moved). The content, facade and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule).
- **Proof.**
  - *Token comparison* (Roslyn, `e0afd071c5` against the head; modifiers and `this.` ignored, receivers not ignored; all members of the eight files): 265 members, 236 identical, 29 different, 0 missing, 0 new. Every difference is a row above. Report: `evidence/head/token-comparison.txt`.
  - *CombatSim* (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and the `abilities` table) built at the base and at the head: all nine files byte-identical (`cmp`).
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`: one filter over the eight service names, `StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory` and `ReloadStateCarrier`: 1,956 tests, 1,950 passed, 6 failed (2da and icon manifest tests that read the missing hak folders; they fail at the base too). A second run over `Tests.Domain.Combat`, `Transcript` and `WeaponAbility`: 1,690 tests, 0 failed. `CombatTranscript` matches no test.
  - *Whole suite, unfiltered*, at the head before the source-reading fix: 20,835 tests, 20,573 passed, 259 failed, 3 skipped (28 minutes). The same suite at the base (a scratch worktree, also without hak folders): 20,834 tests, 456 failed (22 minutes). 255 of the head failures also fail at the base (hak, tileset and walkmesh readers; an isolated worktree has no `SWLOR_Haks`). 4 failed only at the head, source readers that asserted the old text: `AutoAttackHamstringStats_AreDeclaredAndConsumedBySharedCombat`, `EventDrivenWeaponPromises_AreDeclaredAndConsumedBySharedCombat`, `ReportedFailPerks_WireVisibleEffectsAndCombatFeedback` and `LowHPGuardTrigger_SendsActivationFeedback`. The second commit fixed them; `Perks`, `GeneratedWeaponPerkBehavior` and `CombatDamageTests` were run again (1,048 tests, 38 failed, all 38 also failing at the base). The unfiltered run was not repeated after that commit. A scan of every single-line `.Contain("...typeof(X)")` and `.Contain("new X(")` needle in the test project against `Domain/Combat` found no other one that these eight files satisfied at the base.
  - `SWLOR.Architecture.Tests`: 298 pass. `SWLOR.Game.Server.CharacterizationTests`: 148 pass, no expectation changed. Coverage floors were not measured separately (the change rewrites existing lines and adds no production logic).
  - *Engine tests*, host entry, a scratch home with the dev server's module, haks and TLK (the same at both sides), filter `A commanded attack against a hostile target|Embattled restarts|Toxin and Shock ticks honor|CombatPerkRegression|Characterization` (the four classes of the map's row and the characterization scenarios), at `e0afd071c5` and at the head: both 60 tests, 60 passed, and the 60 outcomes are identical; no characterization snapshot changed. Reports: `evidence/{base,head}/engine-test-results.json`. No engine-test script handler was added.
  - *Client evidence*, base and head Release builds with a temporary driver kept outside the repository (`ZzP52dDriver`, built with `CustomAfterMicrosoftCommonTargets`, one file for both commits), the same module, haks and character (`agantarn.bic`), one client each, `up --play` of `tools/NwnLiveClient.py` with `SWLOR_ENVIRONMENT=test`, GPU client. The driver sets stats with temporary modifiers on the character and calls the real service entries against a Womprat that cannot act: Opening Attack Ready applied and removed (Activity); a critical hit (Exposed and Limited Haste, then the single-target Exposed); Venom, then Infection stacked three times (Infection, Infection (2), Infection (3)); Poison, then Toxic Rush three times; a hit across the low HP threshold (Unbreakable and Guardian Reflexes); a Force hit (Force Warding); then a real auto-attack round. At both sides the effect classes, names and icon numbers at every step match, the chat lines "receives the effect of" (Exposed x3, Infection, Poison, Venom, Limited Haste x2, Force Warding, Guardian Reflexes, Unbreakable) match in kind and count, the poison damage line counts match (29 each), and the character portrait is pixel-identical in 18 of 19 screenshot pairs (the other differs by 7 by 8 pixels of the health bar). The status icon strip is identical in 6 pairs, differs only in the 9-pixel remaining-time bar in 10, and differs in which icons are present in 3 (s13, s17, s18) because effects expired at different moments. **Limits:** the effects are applied through the service entries the consumers call, not by an ability; the real auto-attack round differs by chance (the base's character made 26 attack lines against 10, so "Opening Attack Ready" shows 27 times against 12), and the head's driver steps ran slightly faster, so Exposed, Limited Haste and the poison effects ended at different steps and "Force Warding has worn off" shows once at the base only. Screenshots (`s00` to `s18`), the normalized chat comparison, the driver readouts and effect comparison, the screenshot region comparison, the token comparison, the CombatSim reports and the engine reports are in `C:/Temp/mr-p5-2d/evidence/{base,head}/`.

### P5-2e as built (2026-12-01)

Branch `claude/mr-p5-2e`, base `8ae654d950` (the built P5-2d branch on P5-2c's; haks pin `2cf00a07aa`). The seven Combat consumer parts no longer name a `Feature/StatusEffectDefinition` class: 7 `LogicToContent.txt` lines removed (96 lines, 130 type names, 80 logic files remain). 11 production files changed (+75 -73 lines: the seven parts, one line of `CombatAutoAttackEffectsService`, the two effect classes `ContainmentNetStatusEffect` and `MeleeRepeatedTargetDamageStatusEffect`, and the new `IContainmentNetStatusEffect`), 10 test files changed (+54 -35). No constructor, registration, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt` or handler list changed.

- **Rewrites** (each is a row of the consumer table): `typeof(XStatusEffect)` became `_statusEffect.GetStatusEffectType(StatusEffectKey.X)` on the one status service each file holds (`CombatResourcesService` holds only the application service, which also has the lookup); `new XStatusEffect(values)` became `_statusEffectApplication.CreateX(values)` (Exposed, AttackCycleTracker, SustainedFire, Suppression, ContainmentNet, EnergizedFormsHaste, and MeleeRepeatedTargetDamage inside the moved refresh); `new OverwatchStatusEffect()` became `CreateStatusEffect(StatusEffectKey.Overwatch)`; `.OfType<SuppressionStatusEffect>()` (four places) became `.Where(suppression.IsInstanceOfType)` and `.OfType<ContainmentNetStatusEffect>()` became `.Where(containmentNet.IsInstanceOfType).Cast<IContainmentNetStatusEffect>()`, each type resolved once before the query (D7). `MeleeRepeatedTargetDamageStatusEffect.Refresh` moved into `CombatRepeatedTargetService` as the private `RefreshMeleeRepeatedTargetDamage` with its constant `VisualDurationSeconds` (nothing else read it), body verbatim except `StatusEffect.` and `StatusEffectApplication.` became the service's own `_statusEffect` and `_statusEffectApplication`, the type became the key and the build the creator; the effect class lost both members and its `using static ...GameServices`. `CombatSuppressionService` reads `ContainmentNetRules` directly, so the three one-line forwards P5-2b left on `ContainmentNetStatusEffect` (`MaximumDamagePenaltyPercent`, `ShouldRemainActive`, `GetCappedDamageAdjustment`) are deleted; the effect's own `Tick` keeps calling the rules. `CombatRules.GetSourceStatusStackEffectType` returns a `StatusEffectKey` (`Infection`, else `Invalid`; D8) and keeps its name; its one caller resolves it.
- **Departures from the map.**
  - New `IContainmentNetStatusEffect : IStatusEffect` (Combat, one file; `int DamageAdjustmentPercent { get; }`), implemented by `ContainmentNetStatusEffect` through its existing property. The map lists no D6 interface for the Containment Net, but `ReconcileContainmentNetStatuses` reads `DamageAdjustmentPercent` of each existing net and the effect class cannot be named, so the interface carries it; it extends `IStatusEffect` so the `Source` reads on the same list stay.
  - `CombatAutoAttackEffectsService` (a P5-2d file) changes one line: the map says P5-2d keeps `GetSourceStatusStackEffectType` as it is, but the member now returns a key, so `ApplySourceStatusStackEffects` resolves it through `_statusEffectApplication.GetStatusEffectType` (`Invalid` resolves to `null`, which the existing null check handles), and the comparison with the Infection type is unchanged.
  - Allocation: `.Where(type.IsInstanceOfType)` (D7) allocates where `OfType<T>()` did not. `CombatSuppressionService.TrackSuppressionAbilityUse` runs on every ability activation, so the five rows of `CombatFacadeAllocationTests.WhileAnAbilityActivatesEachMemberKeepsItsBytesThroughCombat` that track a use are 168 bytes higher than the base (hostile 728 to 896, hostile without summary skill 728 to 896, area 816 to 984, support 368 to 536, queued weapon use 696 to 864; the weapon row stays 32). The test keeps its name and its comment says why. No other allocation test changed.
  - The map's unit filter `CombatTranscript` matches no test (as in P5-2c and P5-2d). No file shared with another row was changed on the feature branch while this item was built.
- **Tests.** Old names kept. The scripted status stand-ins of `CombatSuppressionServiceTests`, `CombatResourcesServiceTests` and `CombatServiceTests` call `ScriptKeys()` or `ScriptFactory()` from `StatusEffectKeyAnswers` (P5-2c's support, not duplicated); the rate and repeated-target tests share `CombatModifierTestBase`, which P5-2d already gave those calls, so it did not change. `CombatResourcesServiceTests` reads the recorded `ApplyStatusEffect` calls through a `StatusApplications` view, because the creators are recorded too. `ContainmentNetRulesTests` loses its three assertions on the deleted forwards and gains `TheEffectShowsItsAdjustmentAndSourceThroughTheCapabilityInterface`. `CombatRulesTests` expects the key. `RifleSuppressionFeedbackTests` calls `ContainmentNetRules`, its source needles moved to the creator and rules text, and its `NotContain("new ContainmentNetStatusEffect(adjustment)")` guard gained `NotContain("CreateContainmentNet(adjustment)")` so it still bites. Source-reading needles moved from `typeof(X)` or `new X(...)` text to the key or creator text in `CrossSkillPerkInteractionSafetyTests` (one), `GeneratedWeaponPerkBehaviorTests` (four: the cycle tracker creator, Energized Forms creator, Spotter's Rhythm key and the Infection rule) and `PerkRefundStatusEffectCleanupTests` (four keys). A scan of the single-line `.Contain` needles of the test project against the seven files found no other one that they satisfied at the base.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses the seven lines (`CombatQueuedAbilityBonusService` 1, `CombatRateModifiersService` 2, `CombatRepeatedTargetService` 3, `CombatResourcesService` 1, `CombatRules` 1, `CombatService` 3, `CombatSuppressionService` 3); `StaticLookups.txt` loses `MeleeRepeatedTargetDamageStatusEffect.cs | 3` (its two `GameServices` lookups and the using went with the moved refresh); `DebtReport.md` follows (103 to 96 lines, 144 to 130 type names, 87 to 80 files; static lookups 1,087 to 1,086 files and 12,823 to 12,820 uses; the largest-15 lists change). `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (`Domain/Combat -> Feature/StatusEffectDefinition` 115 to 19, the others are neighbours' counts; no edge added or removed) and are put back. No other baseline changes.
- **Owner runs.** `PlayerMessageAudit.json` needs no change (no message line moved). The content, facade and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule).
- **Proof.**
  - *Token comparison* (Roslyn, `8ae654d950` against the head; modifiers and `this.` ignored, receivers not ignored; all members of the seven files, `CombatAutoAttackEffectsService` and the two effect classes): 338 members, 313 identical, 20 different, 5 missing, 2 new. The 20 are the rows above (one `CombatQueuedAbilityBonusService`, three `CombatRateModifiersService`, six `CombatRepeatedTargetService`, one `CombatResourcesService`, `GetSourceStatusStackEffectType`, one `CombatService`, six `CombatSuppressionService`, one `CombatAutoAttackEffectsService`). The 5 missing are the three deleted forwards and the moved `Refresh` and `VisualDurationSeconds`; the 2 new are their moved forms (`RefreshMeleeRepeatedTargetDamage`, whose tokens equal the old `Refresh` after the rewrites above, and `VisualDurationSeconds`). Report: `evidence/head/token-comparison.txt`.
  - *CombatSim* (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and the `abilities` table) built at the base and at the head: all nine files byte-identical (`cmp`).
  - *Unit tests*, `SWLOR.Game.Server.Tests --no-build`, one filter over `CombatQueuedAbilityBonus`, `CombatRateModifiers`, `CombatRepeatedTarget`, `CombatResources`, `CombatRules`, `CombatService`, `CombatSuppression`, `ContainmentNet`, `CombatAutoAttackEffects`, `StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier` and the changed source readers (`RifleSuppression`, `PerkRefundStatusEffectCleanup`, `CrossSkillPerkInteractionSafety`, `GeneratedWeaponPerkBehavior`) and `CombatFacadeAllocation`: 2,113 tests, 2,104 passed, 9 failed, all nine reading missing hak folders (`sw_2da` feat, effecticons and icon manifests) and failing at the base too; `RifleSuppression` and `LeadershipCombatUpgrade` were rerun once more after the last needle edit (15 tests, the Leadership Break Morale test fails at the base too and is not P5-2e's). Every filter of the map's row matches tests (18, 11, 16, 30, 56, 73, 19 and 22 for the eight parts and the Containment Net; `StatusEffect` 866; `PlayerMessageAudit` 54; `ConvertedServiceContainer` 836) except `CombatTranscript`, which matches none.
  - *Whole suite, unfiltered*, at the head before the allocation fix: 20,836 tests, 20,577 passed, 256 failed, 3 skipped (32 minutes). The same suite at the base (a scratch worktree, also without hak folders): 20,835 tests, 456 failed (28 minutes). 255 of the head failures also fail at the base (hak, tileset and walkmesh readers; an isolated worktree has no `SWLOR_Haks`); 122 of them are on the exclusion list of `scripts/ci/run-unit-tests.sh`, and the other 133 need `sw_2da`, `sw_tlk` or `sw_ability`, which the pull request's CI job fetches. 1 failed only at the head, `WhileAnAbilityActivatesEachMemberKeepsItsBytesThroughCombat`, the allocation rows above; the fix was rerun with the `Allocation` filter (86 tests, 85 passed; the one failure, `NativeAllocations_MatchGrantedFeatsAbilityLinksSkillAndCompanion`, fails at the base too). The unfiltered run was not repeated after that one test change.
  - `SWLOR.Architecture.Tests`: 298 pass. `SWLOR.Game.Server.CharacterizationTests`: 148 pass, no expectation changed. Coverage floors were not measured separately (the change rewrites existing lines; the one moved member and the new interface are exercised by `CombatRepeatedTargetServiceTests` and `ContainmentNetRulesTests`).
  - *Engine tests*, host entry, a scratch home with the dev server's module, haks and TLK (the same at both sides), filter `A commanded attack against a hostile target|CombatPerkRegression|RepeatedTargetDamage|Characterization` (the three classes of the map's row and the characterization scenarios), at `8ae654d950` and at the head: both 60 tests, 60 passed, and the 60 outcomes are identical; no characterization snapshot changed. Reports: `evidence/{base,head}/engine-test-results.json`. No engine-test script handler was added.
  - *Client evidence*, base and head Release builds with a temporary driver kept outside the repository (`ZzP52eDriver`, built with `CustomAfterMicrosoftCommonTargets`, one file for both commits because the seven parts keep their interfaces), the same module, haks and character (`agantarn.bic`), one client each, `up --play` of `tools/NwnLiveClient.py` with `SWLOR_ENVIRONMENT=test`, GPU client. The driver sets stats with temporary modifiers and calls the parts' public service entries against two Rats that cannot act: (1) three Suppression stacks from the character on Rat 1, which add a Containment Net of -6; (2) three more from Rat 2 (its own stats ask for -8), which give the nets -8 (Rat 2) and -2 (the character), the 10 percent cap shared in source order; (3) an ability use under Suppression, which gives the character Overwatch; (4) removing Suppression, which removes both nets and Overwatch; (5) three Sustained Fire stacks; (6) the melee repeated-target chain, three hits then two (stacks 3, the icon at 10 seconds each time), then a hit with a skill that breaks the chain (the icon is removed); (7) Energized Forms haste. At both sides the effect classes, names, icon numbers (Suppression and Containment Net 422, Overwatch 425, Sustained Fire 409, melee repeated target 379, Energized Forms 468), stacks and damage adjustments are identical at every step (82 driver lines each, remaining seconds masked; 0 differ), and 14 of the 18 normalized chat line kinds match in count ("receives the effect of Suppression" x6, "Sustained Fire N/N (+N DMG)" x3, "Rundown N/N (+N DMG)" x3, the opening lines); the other 4 are the random loading-screen tip and the generated name in "has joined as a player". The screenshots (10 pairs) are pixel-identical in the status icon strip, the portrait and the chat area in 8; in the two melee steps the icon strip differs in about 1,000 pixels because the icon was captured at a different point of its fade (the same icon, checked in a close crop). **Limits:** the effects are applied through the service entries the consumers expose, not by an ability or an auto-attack round (the Rats cannot act, so there are no attack rolls); the cap is shown by the nets' damage adjustments, not by outgoing damage; the durations differ by capture timing. Screenshots (`s00` to `s09`), the normalized chat comparison, the driver readouts and effect comparison, the screenshot region comparison, the token comparison, the CombatSim reports and the engine reports are in `C:/Temp/mr-p5-2e/evidence/{base,head}/`.

### P5-2f as built (2026-12-01)

Branch `claude/mr-p5-2f`, base `8ae654d950` (the built P5-2d branch; haks pin `2cf00a07aa`). The 13 logic files no longer name a `Feature/StatusEffectDefinition` class: 13 `LogicToContent.txt` lines removed (103 to 90 lines, 144 to 116 type names, 87 to 79 logic files). 15 production files changed (+86 -93 lines), 17 test files changed or added. No constructor, interface, registration, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `ClockSeamFiles.txt` or handler list changed.

- **Rewrites** (each a row of the consumer table): `typeof(XStatusEffect)` to `<holder>.GetStatusEffectType(StatusEffectKey.X)` on the status service the file holds (Death, OrdinaryAttackTraits, Poisons, PvpCombat, BeastEvent, CompanionControl, Traps, and Stealth through its `Lazy` fields); generic `HasStatusEffect<X>` and `RemoveStatusEffect<X>` (Stealth, Rest, OrdinaryAttackHaste) to the `Type` calls; `ApplyStatusEffect<X>` (Stealth, Traps Bleed) to `ApplyStatusEffect(..., CreateStatusEffect(StatusEffectKey.X), ...)`; `new X(values)` to `CreateCadence`, `CreateTwinSuns`, `CreateOrdinaryAttackHaste`, `CreateVenom`, `CreateForceLensAttack` and `CreateForceLensForceAttack`; parameterless `new` (ConvergingFire, ChangingAngles, CoolUnderFire) to `CreateStatusEffect(key)`; `GetStatusEffect<OrdinaryAttackHaste>` to `FindStatusEffect(...) as IOrdinaryAttackHasteStatusEffect` (the `GetHasteEffect` seam now returns the interface); Poisons' `as VenomStatusEffect` to `as IVenomStatusEffect`, with the removal flag read from the effect (`existing`); `PvpCombatService`'s two `Type[]` fields are built in the constructor from the keys, same length and order; the three style tables return `StatusEffectKey` from `StatusEffectKeyOf` (`Invalid` for none), `CraftingStyleDefinition` holds `StatusEffectKey StatusEffect`, and `CraftStyleEffectsService` resolves at each use.
- **Departures from the map.** (1) `PairedRangedTraitsService.Refresh` was generic over the effect class, and `Cadence` and `TwinSuns` are not among the 71 keys, so `Refresh` takes the built `IStatusEffect` and uses `desired.GetType()` where it used `typeof(T)` (the same class, because `T` was the built effect's own class); its `GetStatusEffect<T>` and `RemoveStatusEffect<T>` seams became `GetStatusEffect(actor, Type)` and `RemoveStatusEffect(actor, Type)`. No key was added. (2) The map says the style tables' lookup counts do not change; the inline `StatusEffect.GetStatusEffectType(...)` calls add 5 static lookup uses per table (replaced by the follow-up below). (3) No file shared with another row changed on the feature branch while this item was built.
- **Tests.** Old names kept. New `StatusEffectKeyConsumerTests` runs the Stealth, Rest, beast rest, companion rest and Bleed trap bodies (their other tests override those seams) and checks the six style keys against their classes; new support `StatusEffectStandIns.Keys()` and `Factory()` (built on P5-2c's `StatusEffectKeyAnswers`). Re-pointed: the style tests (`CraftingStyleSelectionTests`, `CraftStyleEffectsServiceTests`, `CraftingStyleStatusEffectTests`, `GatheringStyleTests`, `GatheringPerkLineTests`, `SmitheryPerkLineTests`) and the Poisons, OrdinaryAttackTraits, PairedRangedTraits, PvpCombat, ResourceRestored, BeastEvent and `TestDeath` doubles. Source-reading needles changed: `StatusEffectDeliveryTests.SubdualSelfApplication_IsPassedToBothControlBudgetClamps` (the Knockdown key text, plus `NotContain("typeof(KnockdownStatusEffect)")`), `GeneratedWeaponPerkBehaviorTests.EventDrivenWeaponPromises_AreDeclaredAndConsumedBySharedCombat` (the two Force Lens creators, with `NotContain` of the `new` forms) and `EspionageSystemTests.CoatingHits_RefreshSourceOwnedVenomAndCreditEspionageOnlyOnSuccess` (`venomType`, the key lookup, `CreateVenom`, `existing.IsFlaggedForRemoval`, with `NotContain` of `typeof(VenomStatusEffect)` and `new VenomStatusEffect(`). A scan of every needle naming these rewrites found no other.
- **Baselines** (`SWLOR_UPDATE_SNAPSHOTS=1`): `LogicToContent.txt` loses the 13 lines; `StaticLookups.txt` the three style files 9 to 14; `DebtReport.md` follows (lookups 12,823 to 12,838 uses, 103 to 90 lines). `CrossDomainEdges.txt` keeps only the edges that went (`Crafting`, `Creatures` and `World` to `Feature/StatusEffectDefinition`, with their group headers); member-count changes (including unrelated ones) and `EdgesIntoCoreAndPlatform.txt` were put back.
- **Owner runs.** `PlayerMessageAudit.json` needs no change (no message line moved). The content, facade and clock `-Check` runs were not run (no `powershell.exe -File` tools by rule).
- **Proof.**
  - *Token comparison* (Roslyn, base against head, the 13 files plus `CraftingStyleDefinition.cs` and `CraftStyleEffectsService.cs`): 476 members, 435 identical, 35 different, 6 missing, 6 new; every difference is a row above (the 6 missing and 6 new are the renamed PairedRanged `Refresh`, `GetStatusEffect` and `RemoveStatusEffect` and the three `StatusEffectOf` to `StatusEffectKeyOf`). Report: `evidence/head/token-comparison.txt`.
  - *CombatSim* (`team-fight`, `twin-pistol-barrage`, `twin-pistol-crossfire`, `solo-boss`, seed 1, 50 runs, Markdown and JSON, and `abilities`): all nine files byte-identical. CraftSim does not read the style effect mapping; it builds.
  - *Unit tests*, `--no-build`: one filter over the map's P5-2f names plus `StatusEffect`, `ConvertedServiceContainer`, `LazyDependencyCycle`, `ScriptHandlerOrder`, `BootHandlerClassification`, `PlayerMessageAudit`, `ClockSeamSourceGuard`, `ReloadCarryHistory`, `ReloadStateCarrier` and the new fixture: 2,541 tests, 10 failed (3 in tests fixed afterwards and rerun green, 7 hak icon and 2da readers that fail at the base). Every map filter matched tests. `SWLOR.Architecture.Tests` 298 pass; `SWLOR.Game.Server.CharacterizationTests` 148 pass, no expectation changed.
  - *Whole suite, unfiltered*, head 20,840 tests, 257 failed (33 minutes); base in a scratch worktree 20,835 tests, 456 failed (24 minutes; no hak folders at either side). 255 head failures also fail at the base (hak, tileset and walkmesh readers). 2 failed only at the head, source readers of the old text: `EventDrivenWeaponPromises_AreDeclaredAndConsumedBySharedCombat` and `CoatingHits_RefreshSourceOwnedVenomAndCreditEspionageOnlyOnSuccess`; both were fixed afterwards and their classes rerun (`GeneratedWeaponPerkBehaviorTests` keeps 3 hak failures that fail at the base, `EspionageSystemTests` 44 pass). The unfiltered run was not repeated after those fixes. Coverage floors were not measured separately.
  - *Engine tests*, host entry, scratch homes with the dev server's module, haks and TLK (the same at both sides), filter `PvpCombat|GhostProtocolStealth|StealthRetarget|TwinPistol|TrapDamage|CraftingStyle|Respawn uses a registered point|Characterization` (the map's row, by category): base and head both 149 tests, 149 passed, outcomes identical; no snapshot changed; no engine-test script handler added. Reports: `evidence/{base,head}/engine-test-results.json`.
  - *Client evidence*, Release builds with a temporary driver kept outside the repository (`ZzP52fDriver`, one file for both commits), the same module, haks and character (`agantarn.bic`, Survival Knife equipped), one client each, `up --play`. The driver calls the real service entries: Attack Rhythm (OrdinaryAttackHaste) stacks; Cadence, Changing Angles, Converging Fire, Cool Under Fire, Twin Suns; PvP Combat then Healing Reduction III; Force Lens (both); a granted stealth, then Rest applied and engine stealth entered (Rest removed, Stealth applied); a rat resting through `BeastOnRested`; Overclock, Safe Mode, Hot Forging, Cold Working, Strip Mining and Careful Hands selected and cleared; a knife venom coating and a real attack round (Venom on the rat); a kit trap placed; a lethal self-damage. Across 34 steps and 3 creatures (102 effect sets) every effect class, name and icon id matches between base and head; the "receives the effect of" and "worn off" lines for Rest, Stealth and Venom and the PvP lines match in kind and count. Random combat lines differ by chance (rat attack hit and miss counts, one critical). **Limits:** the screenshots show no status icon strip, so icons are compared by the driver's icon ids, and screenshot pairs differ only in pose and health bar pixels; the kit trap's Bleed did not trigger in the scene (the rats cannot move), the subdual death did not occur (the killer must be another player, so Knockdown and Subdual Penalty were not seen; the player died normally at both sides), and the companion control rest release was not reached. Those three paths are covered by unit and engine tests only. Screenshots (`s00` to `s31`), driver readouts, and the normalized chat and effect comparisons are in `C:/Temp/mr-p5-2f/evidence/{base,head}/`.
- **Follow-up (style helper and the three client paths).** Each style table has one private `StatusEffectTypeOf(style)` helper (`StatusEffect.GetStatusEffectType(StatusEffectKeyOf(style))`) used at the five sites, so `StaticLookups.txt` for `CircuitStyles`, `ForgeStyles` and `GatheringStyles` goes 9 to 10 each (not 14) and the lookups total 12,823 to 12,826; this replaces departure (2) above. The style and crafting filters (152 tests) and `SWLOR.Architecture.Tests` (298) pass; the token comparison of the three tables (53 members, 38 identical, 12 different, 3 missing, 6 new) differs only by the renamed `StatusEffectOf`, the new helper and its call sites (`evidence/head/token-comparison-styles.txt`). Three client steps were added with the same driver at base and head: (a) **Bleed trap**: a creature in the commoner faction owns a kit trap, the player uses it and sets it off ("You set the trap off while trying to disarm it."), so `ApplyBleed` runs: Bleed (icon 157) with the chat line "Agan Tarn receives the effect of Bleed from Rat" and "Bleed effect has worn off", identical at both sides (the earlier proximity trigger never fired in the scene, because the kit pulse needs the owner's hit roll). (b) **Subdual**: a headless player (spawned creature with the native player flag, a fake client and a record with subdual mode on, built as `PlayerAbilityFixture` does) kills the player through the real death path: Knockdown (icon 326) and Subdual Penalty (icon 419), "You have been subdued." and "has been subdued by Someone.", identical at both sides; at both sides the first death in a stack that had run the trap steps was an ordinary death (the last hostile actor was the trap owner) and the repeat was the subdual, so the capture shows both. (c) **Companion rest release**: a creature given the beast type variable and made a henchman of the player, rested through `BeastOnRested` and set busy Resting, then `CompanionControlService.ProcessCombatRound`: Rest removed and busy "Resting" to "Invalid", identical at both sides. Crafting styles again: Overclock 511, Safe Mode 512, Hot Forging 513, Cold Working 514, Strip Mining 519, Careful Hands 520 at both sides. The three earlier "not reached" limits above no longer apply.
