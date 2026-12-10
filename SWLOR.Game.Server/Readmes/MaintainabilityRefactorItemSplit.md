# Maintainability Refactor: Item Split (P5-9d part map)

The plan for splitting `Domain/Items/ItemService.cs`, the last service of P5-9 in
[MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) ("Items and World", "`ItemService` after the other splits (owner decision 5)"),
and for removing its two deferred parameters (`Lazy<ISkillService>`, `Lazy<ITwinPistolEquipmentService>`) without `Lazy<>`, `Func<>` or a late
lookup. It also takes out the `Lazy<ISkillService>` of `TwinPistolEquipmentService` that the same loop holds, which is the "separate weapon-skill
part" option the [Character and Companions map](MaintainabilityRefactorCharacterCompanionsSplit.md) recorded in its D9. Status lives in
[MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row P5-9). The format follows the
[UsePerkFeat map](MaintainabilityRefactorUsePerkFeatSplit.md). This file goes away at cutover.

Measured on `feature/maintainability-refactor` at `aab2b54b2a` (2026-12-06, after the 2026-12-06 master sync) with `wc -l`, a scan of member spans
(doc comments and attributes included), the Phase 5 baselines (`LargeTypes.txt`, `LongMethods.txt`, `ServicesPerType.txt`, `StaticLookups.txt`,
`UpwardEdges.txt`, `DomainCycles.txt`, `DeferredResolution.txt`), the handler manifest and its snapshots, a name search of every project for
callers, and a scan of the container's constructor graph (`ServiceRegistrations`, `ContentRegistrations` and `NativeSinkRegistrations` with their
aliases; plain parameters and `IEnumerable<T>` resolved to their registrations, `Lazy<>` left out) with every planned edge of this map added, in the
state after each PR: it finds no construction cycle, and it finds the loops of "Cycles" when their steps are left out. Master facts come from
`origin/master` at `9c35d6a6ed`, space revamp facts from `origin/feature/space-revamp` at `5895a5f9f2`. Nothing was built for the measurements.
Part sizes and service counts are projections (about 10%); each PR re-measures. Service counts follow `ServicesPerType.txt` (constructor services
plus distinct `GameServices` lookups; `IEnumerable<T>` and values not counted).

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. Homes follow what the code does and what it reaches.** `ItemService` keeps the base item data every domain reads (the 21 groups, the
  type tests, the weapon ability mappings, `GetDMG`, the item flags and the constants); the rest goes to five Items parts by job: item use
  (`ItemUseService`), use requirements (`ItemRequirementService`), equip rules (`ItemEquipService`), inventory and stack operations
  (`ItemInventoryService`), and icons, economy flags and property text (`ItemDisplayService`). Each is a part of `Item` named
  `Item<Job>Service` behind `IItem<Job>Service`, at or under 10 services and well under 1,000 lines ("Homes").
- **D2. The requirement check takes no twin-pistol service (supply rule 2).** `GetCreatureItemUseError` is what `TwinPistolEquipmentService`
  needs from Items, and it needed `ResolveRequirementSkill` back from Combat. `ResolveRequirementSkill` moves to the requirement part (a pure
  function of its arguments; named rewrite of its `IsPair` call, "Named rewrites"), so the requirement part needs only `Perk` and `Skill`, and
  `TwinPistolEquipmentService` takes the requirement part instead of `IItemService`.
- **D3. The weapon skill read leaves `SkillService` (supply rule 2).** `GetWeaponSkill` needs `ITwinPistolPairQuery.IsActivePair`, which needs
  the requirement check, which needs skill ranks: `SkillService -> TwinPistolEquipmentService -> ItemRequirementService -> SkillService`. It
  moves to a new Character service `SkillWeaponService` (about 50 lines, 2 services: `Skill`, `ITwinPistolPairQuery`) above `SkillService`;
  `SkillService` drops `ITwinPistolPairQuery`. This is P5-10 D9's recorded option. It has its own `ConvertedServices.json` entry and
  `DomainMap.json` name, as `SkillRank` and `SkillXP` do.
- **D4. Items reaches Combat and Crafting only through Items-owned ports (supply rule 1).** The equip part reaches the pair rules through
  `ITwinPistolPairRules` (Items; `ITwinPistolEquipmentService` extends it) and the craft window through `ICraftWindowQuery` (Items;
  `ICraftMinigameRoutingService` extends it). The use part reaches recast through the existing Character port `IRecastDelays`; the inventory part
  reaches `IsActivePair` through the existing Character port `ITwinPistolPairQuery`. Both new ports are registered as aliases (the
  `ITwinPistolPairQuery` form). This ends `ItemService.cs`'s two `UpwardEdges.txt` lines and the `Crafting <-> Items` domain cycle.
- **D5. The item cache port points at the display part.** `IItemDisplayService` extends Foundation's `IItemCacheInfo` (its three members are display
  members), the registration becomes an alias, and the `ItemCacheInfo` adapter (24 lines) and its test are deleted.
- **D6. `CanCreatureUseItem` goes to the inventory part.** It needs `IsActivePair`, so it cannot sit with the requirement check (D2), and its one
  production caller, `ShipManagementViewModel` (10 services), also calls `TryAcquireItem`; with both on the inventory part the view model swaps
  `Item` for `ItemInventory` and stays at 10.
- **D7. No construction cycle, no deferred resolution.** No `Lazy<>`, `Func<>`, `IServiceProvider` or late lookup is added; the three existing
  ones on these loops go in P5-9d2 (`DeferredResolution.txt` 3 lines). No boot-time registration is needed: every loop breaks by a move or a port.
- **D8. Moved code stays verbatim except the named rewrites:** receivers, `private` raised to `public` where another part calls a member, the
  two `UseItem` cuts (a local function and a closure body become methods that take what they captured as parameters of the same names, so the body
  tokens do not change), `ResolveRequirementSkill`'s one expression, and the new boot handler. Every moved body is compared token by token.
- **D9. Handlers move with their code and keep their events.** `UseItem` (`item_use_bef`), `EnsureAcquiredItemActivation` (`mod_acquire`),
  `EnsureInventoryItemActivations` (`mod_enter`, `[PlayerSession(LoginOnly)]`) and the `[ReloadHook(Quiesce)]` move to the use part in P5-9d3; each
  manifest line is renamed in place and lines 217-219 of `tools/Refactor/HandlerRenames.txt` are retargeted. `CacheData` splits: the item
  definitions and the 2DA cache load in a new use-part handler `CacheItemDefinitions` (`[BootPhase(BootReload.Rerun)]`, `mod_cache_bef`) that
  stands at line 40 of `ScriptHandlerOrder.txt`, just before `ItemService.CacheData` (now line 41, the two mappings only), so the boot runs and logs
  in master's order; line 216 of `HandlerRenames.txt` becomes the split form
  `SWLOR.Game.Server.Service.Item.CacheData SWLOR.Game.Server.Domain.Items.ItemUseService.CacheItemDefinitions SWLOR.Game.Server.Domain.Items.ItemService.CacheData`.
- **D10. State and reload.** No part holds carried state: `_items`, `_2daCache`, the two mapping dictionaries and the groups are caches (rule 3,
  unmarked), refilled by the two `Rerun` handlers in each generation. `TwinPistolEquipmentService._pairs` stays `[ReloadState(Carried)]` in its
  unchanged class, so `ReloadCarryHistory.txt` and `ReloadAdoption.txt` do not change and no `[ReloadCarriedFrom]` is needed. The quiesce hook
  moves with the delayed item use it ends (rule 11). No static state is added (rule 7); no constructor calls the engine (rule 9).
- **D11. Call text and the sync.** Each new part gets a `GameServices` property of its name (`GameServices.Items.cs`; `SkillWeapon` in
  `GameServices.Character.cs`); content, engine tests and test fixtures write `<Property>.<Member>` with the old member name.
  `tools/Refactor/RemovedFacades.json` gains `members` lists: on `Item`, every moved public member under its part; on `Skill`,
  `{ "owner": "SkillWeapon", "names": [ "GetWeaponSkill" ] }`; on `TwinPistolEquipment`, `{ "owner": "ItemRequirement", "names": [
  "ResolveRequirementSkill" ] }`. The `Item` constants stay owned by `ItemService`.
- **D12. Order (owner decision 5).** The `ItemService` split comes after every other split. Of the other splits only P5-16u6 (the last
  `UsePerkFeat` PR) is open, so every PR here waits for it; P5-6 (`SpaceService`) is under the same decision and runs in any order with these PRs
  when no file is shared ("Conflicts"). Every PR edits `ItemService.cs` and `IItemService.cs`, so the four run one after another.

## What the code is

`Domain/Items/ItemService.cs`: 1,605 lines, one `public class ItemService : IItemService` in `SWLOR.Game.Server.Domain.Items` (domain Items),
93 members (scan): 9 service fields, the constructor, 6 constants, 7 other fields, 70 methods and properties. Constructor: 9 services
(`ICompanionLookup`, `IDBService`, `IActivityService`, `ICombatRecording`, `ICraftMinigameRoutingService`, `IPerkService`, `IRecastService`,
`Lazy<ISkillService>`, `Lazy<ITwinPistolEquipmentService>`). `IItemService` (348 lines) extends Character's `IAttackWeaponTypes` (P5-12g); the
container aliases `IAttackWeaponTypes` to it and builds the `ItemCacheInfo` adapter for `IItemCacheInfo`. Handlers: `CacheData` (`mod_cache_bef`,
line 40 of `ScriptHandlerOrder.txt`, `Rerun`), `UseItem` (`item_use_bef`, 693), `EnsureAcquiredItemActivation` (`mod_acquire`, 716),
`EnsureInventoryItemActivations` (`mod_enter`, 771, `[PlayerSession(LoginOnly)]`); `QuiesceForReload` is a `[ReloadHook(Quiesce)]`. No static
state, no `[ReloadState]` field.

### Members

Lines are the span with doc comments and attributes. "Uses" names the services a member reads directly. Callers: production (logic and
content), unit tests (`T`), engine tests (`E`); counts are call sites. PR is the PR that moves it.

| Lines | Member | Uses | Callers outside the file | Home | PR |
|---|---|---|---|---|---|
| 32-40 | the 9 service fields | - | - | each part takes its own (Homes) | d2-d4 |
| 42-66 | constructor | - | `T` 4 doubles (`TestItemService`, `ProbingItemService`, `ReloadItemService`, `MappingOnlyItemService`) | stays (the two group initializers) | - |
| 68-80 | `PlayerProducedItemVariable`, `InventoryFullMessage`, `InventoryFullShortMessage`, `ItemsHeldMessage` (const) | - | `NwnCraftSessionWorld`, `NwnQuickCraftWorld`, 13 content files; `T` 1; `E` 7 | stays | - |
| 82-83 | `_items`, `_2daCache` (caches) | - | - | `ItemUseService` | d3 |
| 84-150 | the two mapping dictionaries, `_meleeStatMappedBaseItems`, `_rangedStatMappedBaseItems`, `_attackWeaponBaseItems` | - | - | stays | - |
| 152-162 | `CacheData` (handler) | - | `T` `ItemServiceTests` 3, `PowerGloveEquipmentTests` | stays (the mappings); the `Load2DACache()` call goes to `ItemUseService.CacheItemDefinitions` | d3 |
| 163-201 | `Load2DACache` | - | - | `ItemUseService` | d3 |
| 203-213 | `GetItemListDefinitionTypes` (protected virtual) | - | `T` overrides (2 doubles) | `ItemUseService` | d3 |
| 215-243 | `LoadItemToDamageStatMapping`, `LoadItemToAccuracyStatMapping` | - | - | stays | - |
| 245-269 | `GetWeaponDamageAbilityType`, `GetWeaponAccuracyAbilityType` | - | `CombatQueriesService`; `T` 13 | stays | - |
| 271-278 | `EnsureAcquiredItemActivation` (handler) | - | `T` 5 | `ItemUseService` | d3 |
| 280-299 | `QuiesceForReload` (reload hook), `StopTimingBarForReload` (protected virtual) | Activity | `T` `ReloadHooksTests`, `ItemServiceReloadTests` | `ItemUseService` | d3 |
| 301-312 | `EnsureInventoryItemActivations` (handler) | - | `T` 3 | `ItemUseService` | d3 |
| 314-344 | `EnsureItemAndContentsActivations`, `EnsureItemActivation` (private) | - | `E` `ItemInternals` (reflection) | `ItemUseService` | d3 |
| 346-537 | `UseItem` (handler; 192 lines, `LongMethods.txt` 189) | Activity, Recast, CombatRecording; `CanCreatureUseItem` | `T` 22 | `ItemUseService`, cut in three ("How `UseItem` splits") | d3 |
| 539-547 | `CanCreatureUseItem` | TwinPistolEquipment (`IsActivePair`); `GetCreatureItemUseError` | `ShipManagementViewModel`; `T` 3 | `ItemInventoryService` | d4 |
| 549-601 | `GetCreatureItemUseError` | TwinPistolEquipment (`ResolveRequirementSkill`); the 4 seams | `PowerGloveEquipmentService` 2, `TwinPistolEquipmentService` 3, `ExtraHotbarsEquipService`, `TwinPistolEquipmentValidation` 2; `T` 9; `E` 1 | `ItemRequirementService` | d2 |
| 603-625 | `GetPerkLevel`, `GetPerkName`, `GetCreatureSkillRank`, `GetSkillName` (protected virtual seams) | Perk, Skill | `T` overrides | `ItemRequirementService` | d2 |
| 627-688 | `CanEquip` | CompanionLookup, CraftMinigameRouting, TwinPistolEquipment (6 pair members); `GetCreatureItemUseError`, `CanEquipForceSensitiveWeapon`, `GetRacialEquipError`, `ForceSensitiveWeaponBaseItemTypes` | `TwinPistolEquipmentErrors`, `EquipmentRestrictions`; `T` 23; `E` 4 (`DroidCombatWeapon`, `DroidInventory` 2, `MigrationDroid`) | `ItemEquipService` | d2 |
| 690-720 | `GetRacialEquipError` | `DroidBaseItemTypes` | `ExtraHotbarsEquipService`; `T` 4 | `ItemEquipService` | d2 |
| 722-740 | `CanEquipForceSensitiveWeapon` | CompanionLookup, DB | `ExtraHotbarsEquipService`; `T` 10 | `ItemEquipService` | d2 |
| 742-762 | `ReturnItem` | - | `BeastEventService`, `DroidInventoryService` 2, `LootService`, `QuestService` 5, `ScavengePoint`; `T` 3; `E` 1 | `ItemInventoryService` | d4 |
| 764-783 | `GetInventoryItemCount` | - | `T` 3; `E` 7 | `ItemInventoryService` | d4 |
| 785-801 | `FitsInInventory` (public virtual unsafe) | - | `BankService`, `QuestContractBoardService`, `ResearchViewModel`; `T` override; `E` `FullInventoryFixture` 2 | `ItemInventoryService` | d4 |
| 803-815 | `TryAcquireItem` | - | `NwnCraftSessionWorld` 2, 10 content files (27 sites); `T` 4 | `ItemInventoryService` | d4 |
| 817-890 | `WeaponBaseItemTypes`, `ArmorBaseItemTypes`, `ShieldBaseItemTypes` | - | `CombatRatingService`, `EquipmentPredicates`, `ExtraHotbarsEquipService`, 4 content files; `T` 21; `E` 1 | stays | - |
| 892-912 | `IsBaseItemType` (2), `IsAttackWeaponType` (from `IAttackWeaponTypes`), `IsDoubleWeaponType` | - | `EquipmentStatTotals` (port), `EquipmentPredicates`, `CombatRatingService`, 6 content files; `T` 17; `E` 1 | stays | - |
| 914-1123 | the 18 weapon groups (`Vibroblade` to `Droid`) | - | `WeaponDelayService`, `PlayerMarketService`, `EquipmentPredicates`, `CombatQueriesService`, `CombatAttackAccuracyService`, `CombatWeaponDamageStatsService`, `PistolAnimationRemap`, `ExtraHotbarsEquipService`, 3 content files; `T` 70; `E` 1 | stays | - |
| 1125-1200 | `GenericItemIconResref` (const), `IconResourceExists`, `GetIconResref`, `GetIconLayers`, `HasInventoryIcon` | - | `GetIconResref`: `DMObjectDetailsService` 2, `BankService`, `ItemCacheInfo`, `QuestContractBoardService`, `QuestContractFactory`, 10 content files (17 sites); `GetIconLayers`: `ExtraHotbarViewModel`; `T` 19; `E` 3 | `ItemDisplayService` | d1 |
| 1202-1207 | `NoEconomyVariable` (const) | - | `PowerGloveEquipmentService`, `TwinPistolEquipmentService`, 2 content files; `T` 8 | stays | - |
| 1209-1250 | `IsEconomyRestricted` (2), `IsEconomyRestrictedName` | - (`EconomyRestriction`, static) | `DMObjectDetailsService`, `ItemCacheInfo`, 2 content migrations; `T` 31; `E` 5 | `ItemDisplayService` | d1 |
| 1252-1339 | `ResolveIconResref` (private) | - | - | `ItemDisplayService` | d1 |
| 1341-1442 | `BuildItemPropertyString`, `BuildItemPropertyList` (2), `BuildSingleItemPropertyString` (private) | - | `DMObjectDetailsService`, `ItemTrashService`, `CraftService`, `ExamineItemPayload`, `ResearchViewModel`; `T` 3 | `ItemDisplayService` | d1 planned; stayed on `ItemService` (P5-9d1 as built, departure 1); moves once d4 settles `CraftService`'s count |
| 1444-1489 | `CanBePersistentlyStored` | - | `BankService`, `DroidAssemblyActionService` 5, `IncubatorItemService` 2, `PropertyItemStorageViewModel`; `T` 7 | `ItemInventoryService` | d4 |
| 1491-1513 | `GetDMG` | - | `DMObjectDetailsService`, `WeaponDamage`, `CharacterSheetDamageEstimate`, `ExamineItemPayload`; `T` 3; `E` 9 | stays | - |
| 1515-1551 | `ReduceItemStack` | CombatRecording | `AbilityRequirementCheckService`, `SlicingSessionService` 2, `QuestService` 2, 7 content files (10 sites); `T` 4 | `ItemInventoryService` | d4 |
| 1553-1559 | `IsPlayerProducedItem` | - | `QuestObjectives`; `T` 2 | stays | - |
| 1561-1569 | `IsLegacyItem` | - | `BankService`, `ItemCacheInfo`, `QuestContractBoardService`, `MarketListingViewModel`; `T` 4 | `ItemDisplayService` | d1 |
| 1571-1602 | `GetItemSlot` | - | `DroidEquipmentDiagnosticsService` 3, `DroidService`, `EquipmentRestrictions` 2, `EquipmentStats`, `ExtraHotbarSlotPickerViewModel`; `T` 2; `E` 12 | `ItemInventoryService` | d4 |

Member lines by home (spans above, separators and file header excluded): stays 459 (42 members), use part 313 (11), display part 308 (14),
inventory part 195 (8), equip part 112 (3), requirement part 73 (5), fields and constructor 34 (10); 1,494 in all.

Outside the file: `Domain/Character/SkillService.cs` (673) lines 593-606 `GetWeaponSkill` (14; uses `ITwinPistolPairQuery`; callers below) and
`Domain/Combat/TwinPistolEquipmentService.cs` (393) lines 348-352 `ResolveRequirementSkill` (5; callers `ItemService.GetCreatureItemUseError`,
`T` `TwinPistolEquipmentServiceTests` 2, `TwinPistolEquipmentTests` 1) move in P5-9d2.

`GetWeaponSkill` callers (23 files besides `SkillService` and `ISkillService`): the Combat parts `CombatAttackCriticalRateService`, `CombatAttackReadyService`, `CombatAttackRollService`,
`CombatOffHandCycleService`, `CombatPointService` 2, `CombatQueriesService` 2, `CombatRatingService` 6 (its seam), `CombatWeaponDamageRollService`;
content `CharacterSheetAccuracyRows`, `CharacterSheetDamageEstimate`, `CharacterSheetTableTabs`, `CharacterSheetWeaponRatings` 2; `T`
`SkillServiceTests` 8, `StatServiceDefaultSeamsTests` 2, `CombatPointServiceTests`, the seam overrides in `AllocationCombatRatingService` and
`TestCombatRatingService`, source readers `CharacterSheetCombatUpgradeTests` 2 and `CombatDamageTests` 1; `E` `BareHandedAttackSkillEngineTests` 4,
`TwinPistolEquipmentEngineTests` 2, `WeaponAttackScenarios`, `WeaponProcScenarios`.

### Callers and baseline lines

| Kind | Files | Members called |
|---|---:|---|
| Logic holders of `IItemService` | 30 | 10 keep only staying members (the groups, mappings, `GetDMG`, `IsPlayerProducedItem`); 20 change (Limits; `ItemCacheInfo` is deleted) |
| Content holders | 37 | 8 keep only staying members; 29 change (Limits) |
| Unit tests | about 40 | `ItemServiceTests` (1,477 lines; every member), `ItemServiceReloadTests`, `ItemCacheInfoTests`, the weapon and economy suites; source readers `CraftMinigameRoutingTests` (the craft window check in `ItemService.cs`), `ItemStackReductionTests` (`ReduceItemStack` in `ItemService.cs`), `CharacterCompanionsSource` (the `Skill` file list) |
| Engine tests | about 30 | 54 references to members and constants; `ItemInternals` reflects on `IItemService` for `EnsureItemAndContentsActivations` |

Baseline lines the split owns: `LargeTypes.txt` 13 (`Domain.Items.ItemService | 1605`), `LongMethods.txt` 12 (`ItemService.UseItem | 189`),
`DeferredResolution.txt` 25-27 (`TwinPistolEquipmentService.cs -> Character (down) | 1`, `ItemService.cs -> Character (down) | 1`,
`ItemService.cs -> Combat (up) | 1`), `UpwardEdges.txt` 25-26 (`ItemService.cs: Items -> Combat | 6`, `Items -> Crafting | 3`), `DomainCycles.txt`
20 (`Crafting <-> Items | 2`) and its share of line 19 (`Combat <-> Items`, whose other source `EquipmentPredicates.cs`, line 24 of
`UpwardEdges.txt`, P5-12o moves), `StaticLookups.txt` 342 (`ItemServiceTests.cs | 6`). `ServicesPerType.txt` has no line for these types.
`PlayerMessageAudit.json` holds 9 rows keyed by `ItemService.cs` (all in `UseItem`).

## Homes

### Parts

Items parts are in `Domain/Items/`, each a `public class` behind its interface in the same folder, listed in `ConvertedServices.json` as a part
(extra) of `Item`: `{ "name": "Item", "domain": "Items", "extras": [ { "part": "ItemDisplay" }, { "part": "ItemEquip" }, { "part": "ItemInventory" },
{ "part": "ItemRequirement" }, { "part": "ItemUse" } ] }`. No new name starts with `ItemTrash`, so `UnitClassifier` counts each as a part of
`Item`. `SkillWeaponService` is in `Domain/Character/` with its own entry `{ "name": "SkillWeapon", "domain": "Character" }` and a
`DomainMap.json` name beside `SkillRank`, `SkillXP` (D3).

| Part (PR) | From | Public members (interface) | Lines | Services |
|---|---|---|---:|---|
| `ItemService` (stays) | the staying members | `IItemService : IAttackWeaponTypes`: `CacheData` (the mappings), `GetWeaponDamageAbilityType`, `GetWeaponAccuracyAbilityType`, the 21 groups, `IsBaseItemType` (2), `IsAttackWeaponType`, `IsDoubleWeaponType`, `GetDMG`, `IsPlayerProducedItem`; the 5 constants on the class | 1,605 -> about 530 | 9 -> 9 (d1) -> 5 (d2) -> 3 (d3) -> 0 (d4) |
| `ItemDisplayService` (d1) | icons, economy flags, property text, `IsLegacyItem` | `IItemDisplayService : IItemCacheInfo`: `GetIconResref`, `GetIconLayers`, `HasInventoryIcon`, `IsEconomyRestricted` (2), `IsEconomyRestrictedName`, `BuildItemPropertyString`, `BuildItemPropertyList` (2), `IsLegacyItem` | 345 | 0 |
| `ItemRequirementService` (d2) | `GetCreatureItemUseError` and its 4 seams; `ResolveRequirementSkill` from `TwinPistolEquipmentService` | `IItemRequirementService`: `GetCreatureItemUseError`, `ResolveRequirementSkill` | 120 | 2: Perk, Skill |
| `ItemEquipService` (d2) | `CanEquip`, `GetRacialEquipError`, `CanEquipForceSensitiveWeapon` | `IItemEquipService`: the three | 160 | 6: CompanionLookup, DB, `ICraftWindowQuery`, `ITwinPistolPairRules`, ItemRequirement, Item |
| `ItemUseService` (d3) | `_items`, `_2daCache`, `Load2DACache`, `GetItemListDefinitionTypes`, the activation handlers and helpers, `UseItem` (with `CheckPosition` and `CompleteItemUse`), the quiesce hook and its seam; new `CacheItemDefinitions` | `IItemUseService`: `CacheItemDefinitions`, `EnsureAcquiredItemActivation`, `EnsureInventoryItemActivations`, `UseItem`; `QuiesceForReload` on the class | 390 | 4: Activity, `IRecastDelays`, CombatRecording, Item (d3) -> ItemInventory (d4) |
| `ItemInventoryService` (d4) | `ReturnItem`, `GetInventoryItemCount`, `FitsInInventory`, `TryAcquireItem`, `CanBePersistentlyStored`, `ReduceItemStack`, `GetItemSlot`, `CanCreatureUseItem` | `IItemInventoryService`: the eight | 240 | 3: CombatRecording, `ITwinPistolPairQuery`, ItemRequirement |
| `SkillWeaponService` (d2, Character) | `GetWeaponSkill` from `SkillService` | `ISkillWeaponService`: `GetWeaponSkill` | 50 | 2: Skill, `ITwinPistolPairQuery` |

Every part is under 400 lines and 6 services; the largest is the use part (about 390). `SkillService` goes 673 -> about 655 and 4 -> 3
services; `TwinPistolEquipmentService` 393 -> about 387, 4 services (`IItemService` -> `IItemRequirementService`, `Lazy<ISkillService>` ->
`ISkillService`). Each part's interface carries the doc comments of its members from `IItemService.cs` unchanged.

### Ports and other new types

- **`Domain/Items/ITwinPistolPairRules.cs`** (d2): `(uint MainHand, uint OffHand) GetProspectiveHands(uint creature, uint item, InventorySlot slot);`,
  `string GetPairCompatibilityError(BaseItem? mainHandType, BaseItem? offHandType);`, `bool IsLinkedPair(uint creature, uint main, uint off);`,
  `string GetCompanionPropertyError(uint item);`, `bool IsPairItem(uint item);`, `bool IsPair(BaseItem? mainHandType, BaseItem? offHandType);`.
  The declarations move from `ITwinPistolEquipmentService`, which extends it (`ITwinPistolEquipmentService : ITwinPistolPairQuery,
  ITwinPistolPairRules`; the `IsPairItem(BaseItem, bool)` overload stays on it); `ServiceRegistrations` aliases it
  (`services.AddSingleton<ITwinPistolPairRules>(provider => provider.GetRequiredService<ITwinPistolEquipmentService>());`).
- **`Domain/Items/ICraftWindowQuery.cs`** (d2): `bool IsAnyCraftWindowOpen(uint player);`, moved from `ICraftMinigameRoutingService`, which
  extends it; aliased the same way.
- **Existing ports reused:** `IRecastDelays` (Character; `IsOnRecastDelay`, `ApplyRecastDelay`), `ITwinPistolPairQuery` (Character;
  `IsActivePair`), `IItemCacheInfo` (Foundation; alias now to `IItemDisplayService`, D5), `IAttackWeaponTypes` (Character; stays on
  `IItemService`, so P5-12g's `EquipmentStatTotals` keeps working with no edit).
- **Registrations:** `services.AddSingleton<IItem<Job>Service, Item<Job>Service>();` for each part beside `IItemService`;
  `services.AddSingleton<ISkillWeaponService, SkillWeaponService>();` beside `ISkillService`; line 78's
  `services.AddSingleton<IItemCacheInfo, ItemCacheInfo>();` becomes `services.AddSingleton<IItemCacheInfo>(provider =>
  provider.GetRequiredService<IItemDisplayService>());`. `ConvertedServiceContainerTests`' port list gains `ITwinPistolPairRules`,
  `ICraftWindowQuery`; `InvertedInterfaceRegistrationTests` gains the two alias pairs and its `IItemCacheInfo` case expects
  `ItemDisplayService`.

### How `UseItem` splits

`UseItem` (lines 346-537) keeps its declaration, its event reads and checks (373-486). Two pieces become private methods of the use part:

- **`CheckPosition`**: the local function at 353-371, verbatim, as `private void CheckPosition(uint actionUser, string actionId, Vector3
  originalPosition)`; its recursive `DelayCommand(0.1f, () => CheckPosition(...))` and the call at 485 bind to the method.
- **`CompleteItemUse`**: the body of the `DelayCommand` closure (489-534), verbatim, as `private void CompleteItemUse(uint user, uint item, uint
  target, Location targetLocation, int propertyIndex, ItemDetail itemDetail, string actionId, Vector3 userPosition, string validationMessage)`; the
  call becomes `DelayCommand(delay + 0.1f, () => CompleteItemUse(user, item, target, targetLocation, propertyIndex, itemDetail, actionId,
  userPosition, validationMessage));`. The closure reassigned the captured `validationMessage` (503); as a parameter of the same name the
  assignment keeps its tokens, and nothing reads the outer variable after the closure is built, so behaviour is the same.

`UseItem` drops to about 125 lines with its doc (under 150), `CompleteItemUse` about 53, `CheckPosition` about 22. The closure still allocates
once per use and runs at the same moment.

## Dependencies

Checked against the order (bottom to top: Platform, Foundation, Character, UI, Gameplay, Items, Administration, Combat, Abilities, Creatures,
Crafting, World, Companions, Quests, Space, Economy, Social; content above all logic).

| New or moved | Domain | Uses (highest) | Callers (lowest) |
|---|---|---|---|
| `SkillWeaponService` | Character | Character (`Skill`, `ITwinPistolPairQuery`) | Combat parts, content |
| `ItemRequirementService` | Items | Character (`Perk`, `Skill`) | the Items parts, Combat (`TwinPistolEquipmentService`, `PowerGloveEquipmentService`), Social, content |
| `ItemEquipService`, `ITwinPistolPairRules`, `ICraftWindowQuery` | Items | Items, Character (`ICompanionLookup`), Foundation (`IDBService`) | Combat (`TwinPistolEquipmentErrors`), Social, content; the ports are implemented in Combat and Crafting |
| `ItemUseService` | Items | Items, Character (`IActivityService`, `IRecastDelays`), Foundation (`ICombatRecording`) | none (handlers, reload hook) |
| `ItemInventoryService` | Items | Items, Character (`ITwinPistolPairQuery`), Foundation | Abilities, Companions, Crafting, Quests, Economy, content |
| `ItemDisplayService` | Items | Items (`EconomyRestriction`) | Foundation through `IItemCacheInfo` (alias), Administration, Crafting, Quests, Economy, content |

**Upward edges.** None added; `ItemService.cs`'s two lines go in d2 (`IRecastService` becomes `IRecastDelays`, the twin-pistol members go
through `ITwinPistolPairQuery` and `ITwinPistolPairRules`, the craft window through `ICraftWindowQuery`). **Domain cycles.** `Crafting <-> Items`
goes in d2 (Items no longer names Crafting); `Combat <-> Items` stays until P5-12o moves `EquipmentPredicates`. Each PR regenerates
`CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` and states the result.

**Part graph (no cycle).** Bottom to top: `SkillService`; `ItemRequirementService`; `TwinPistolEquipmentService`; `SkillWeaponService`;
`ItemService`, `ItemDisplayService`; `ItemInventoryService`, `ItemEquipService`; `ItemUseService`.

### Cycles

The constructor graph at `aab2b54b2a` with its three deferred parameters read as plain edges shows two loops (one strongly connected set:
`ItemService`, `SkillService`, `TwinPistolEquipmentService`); each has a step, and the graph after every PR, with no deferred parameter, has none.

| Loop | Where | Step | PR |
|---|---|---|---|
| Item use requirements and the pair | `ItemService -> ITwinPistolEquipmentService` (pair rules in `CanEquip`, `IsActivePair` in `CanCreatureUseItem`, `ResolveRequirementSkill` in `GetCreatureItemUseError`) and `TwinPistolEquipmentService -> IItemService` (`GetCreatureItemUseError` in `EnsurePair`, `IsActivePair`) | rule 2 (D2): the requirement check and `ResolveRequirementSkill` move to `ItemRequirementService`, which takes no twin-pistol service; `TwinPistolEquipmentService` takes it instead of `IItemService`; the equip part reaches the pair rules through Items-owned `ITwinPistolPairRules` (D4) and the inventory part reaches `IsActivePair` through `ITwinPistolPairQuery` | d2 |
| Weapon skill and requirements | `SkillService -> ITwinPistolPairQuery` (`TwinPistolEquipmentService`) `-> IItemService -> ISkillService` (rank seams), and `TwinPistolEquipmentService -> ISkillService` (`GetSkillTypeByBaseItem`) | rule 2 (D3): `GetWeaponSkill` moves to `SkillWeaponService` above `SkillService`, which drops `ITwinPistolPairQuery`; with it `TwinPistolEquipmentService`'s and `ItemService`'s `Lazy<ISkillService>` become needless and go | d2 |

Both steps land in one PR: moving only `GetWeaponSkill` would leave `ItemService`'s `Lazy<ISkillService>` needless (`LazyDependencyCycleTests`
reports a lazy whose target never reaches its holder) while `Lazy<ITwinPistolEquipmentService>` is still needed, so that PR would edit
`ItemService.cs` for a two-line change; joined, the PR moves 204 lines. Also checked, no cycle: every holder at its new edges (Limits),
`ItemUseService -> IItemService` in d3, `ExtraHotbarsEquipService` to the equip and requirement parts, `CraftService` to the display part.

### Limits

Holders whose services change, before and after (unchanged swaps listed once):

| Holder | Now | After | How | PR |
|---|---:|---:|---|---|
| `DMObjectDetailsService` | 6 | 7 | takes the display part; keeps `Item` (`GetDMG`) | d1 |
| `BankService` | 2 | 3 | takes the display part (d1); `Item` -> `ItemInventory` (d4) | d1, d4 |
| `QuestContractBoardService` | 6 | 7 | the same | d1, d4 |
| `CraftService` | 10 | 10 | `Item` -> `ItemDisplay` | d1 |
| `ItemTrashService`, `QuestContractFactory`, `DroidAssemblyStatsService` | 4, 3, 2 | same | `Item` -> `ItemDisplay` | d1 |
| `ExamineItemPayload` | 1 | 2 | takes the display part; keeps `Item` (`GetDMG`) | d1 |
| `IncubatorItemService` | 2 | 3 | takes the display part (d1); `Item` -> `ItemInventory` (d4) | d1, d4 |
| `ExtraHotbarSlotPickerViewModel`, `LightsaberWorkbenchViewModel`, `MarketListingViewModel`, `PropertyItemStorageViewModel` | 7, 6, 6, 6 | 8, 7, 7, 7 | `ItemDisplay` lookup (d1); `Item` -> `ItemInventory` (d4) | d1, d4 |
| `ResearchViewModel` | 9 | 10 | the same | d1, d4 |
| `ExtraHotbarViewModel`, `ForgeViewModel`, `StoredItemConverters`, the 2 force weapon migrations | 9, 10, 2, 1, 1 | same | `Item` -> `ItemDisplay` | d1 |
| `ItemCacheInfo` | 1 | - | deleted (D5) | d1 |
| `SkillService` | 4 | 3 | loses `ITwinPistolPairQuery` | d2 |
| `TwinPistolEquipmentService` | 4 | 4 | `IItemService` -> `IItemRequirementService`, `Lazy<ISkillService>` -> `ISkillService` | d2 |
| `PowerGloveEquipmentService`, `TwinPistolEquipmentErrors` | 4, 2 | same | `Item` -> `ItemRequirement`, `ItemEquip` | d2 |
| `ExtraHotbarsEquipService` | 4 | 6 | takes the equip and requirement parts; keeps `Item` (groups) | d2 |
| `EquipmentRestrictions` (content) | 5 | 7 | `ItemEquip` (d2), `ItemInventory` (d4); keeps `Item` (groups) | d2, d4 |
| `TwinPistolEquipmentValidation` (content) | 3 | 4 | `ItemRequirement`; keeps `Item` (`PistolBaseItemTypes`) | d2 |
| `CombatAttackCriticalRateService`, `CombatAttackRollService`, `CombatOffHandCycleService`, `CombatWeaponDamageRollService` | 5, 10, 10, 9 | same | `Skill` -> `SkillWeapon` (only `GetWeaponSkill`) | d2 |
| `CombatAttackReadyService`, `CombatPointService`, `CombatQueriesService`, `CombatRatingService` | 9, 8, 8, 7 | 10, 9, 9, 8 | take `ISkillWeaponService`; keep `ISkillService` | d2 |
| `CharacterSheetAccuracyRows`, `CharacterSheetWeaponRatings` (content) | 9, 7 | same | `Skill` -> `SkillWeapon` | d2 |
| `CharacterSheetDamageEstimate`, `CharacterSheetTableTabs` (content) | 8, 9 | 9, 10 | take `SkillWeapon`; keep `Skill` | d2 |
| `AbilityRequirementCheckService`, `SlicingSessionService`, `ScavengePoint`, `ShipManagementViewModel` | 10, 9, 10, 10 | same | `Item` -> `ItemInventory` | d4 |
| the other 18 inventory holders (`BeastEventService`, `DroidService`, `DroidInventoryService`, `DroidEquipmentDiagnosticsService`, `LootService`, `QuestService`, `NwnCraftSessionWorld`, `EquipmentStats`, `RewardAbilityDefinition`, `DroidAssemblyActionService`, `DroidAIViewModel`, `ManageStructuresViewModel`, `MarketBuyViewModel`, `RefineryViewModel`, `ConsumableItemDefinition`, `FishingRodItemDefinition`, `RecipeItemDefinition`, `TrapKitItemDefinition`) | 2-8 | same | `Item` -> `ItemInventory` | d4 |
| `VenomCoatingItemDefinition` (content) | 2 | 3 | `ItemInventory`; keeps `Item` (`WeaponBaseItemTypes`) | d4 |

No `ServicesPerType.txt` or `LargeTypes.txt` line is added. Holders at 10 after this map: `CraftService`, `ForgeViewModel`, `ResearchViewModel`,
`AbilityRequirementCheckService`, `ScavengePoint`, `ShipManagementViewModel`, `CombatAttackRollService`, `CombatOffHandCycleService`,
`CombatAttackReadyService`, `CharacterSheetTableTabs`. Later growth that stays inside the limit: P5-12o adds one service to `CombatQueriesService`
(9 -> 10) and `CharacterSheetDamageEstimate` (9 -> 10); the space revamp port adds one to the use part (4 -> 5, "Space revamp port").

## How a moved body reaches its code

- **Thread and timing.** Every body runs on the engine thread at the same moment as before: the handlers keep their events, `CacheItemDefinitions`
  runs just before the mappings in the same `mod_cache_bef` pass (the boot log keeps master's order), and the item use's delayed completion runs in
  the same `DelayCommand`, now calling `CompleteItemUse` with the values it captured.
- **Services.** Each part takes its services through its constructor (`DependencyInjection.md`); no moved body uses `GameServices`. Field names
  keep the old ones where the type narrows to a port (`_recast` as `IRecastDelays`, `_twinPistolEquipment` as `ITwinPistolPairQuery` or
  `ITwinPistolPairRules`, `_craftMinigameRouting` as `ICraftWindowQuery`), so those call sites do not change. Calls to a member on another part go
  through a field named after its property (`_item`, `_itemRequirement`, `_itemInventory`, `_skill`). The display part reads `NoEconomyVariable`
  bare through `using static SWLOR.Game.Server.Domain.Items.ItemService;` (the constant stays on `ItemService` for the sync).
- **Hot paths.** `GetWeaponSkill` runs on every attack roll: the callers call one interface member on a different field, and the method's one
  `IsActivePair` call is unchanged; no allocation is added (`GameServicesAllocationTests` and CombatSim show it). The requirement and equip checks
  run per equip and per item use, as before.
- **Hot reload.** Every part is built by each generation's container and dies with it. The two `Rerun` handlers refill the caches; the quiesce hook
  on the use part interrupts an item use waiting on its delay; the login activation repair stays `LoginOnly`. The twin-pistol pair state is carried
  by the unchanged `TwinPistolEquipmentService`.

## Named rewrites

Every difference the token comparison may report, by PR. Anything else is a defect.

- **Everywhere:** the receiver of a call to a moved member becomes the new part's field (logic) or property (`Item.X` -> `ItemDisplay.X`,
  `ItemRequirement.X`, `ItemEquip.X`, `ItemUse.X`, `ItemInventory.X`; `Skill.GetWeaponSkill` -> `SkillWeapon.GetWeaponSkill`; content, engine tests,
  fixtures); a call within one part loses its receiver; a call from a part to a member left on `ItemService` gains `_item.`. Constructor and field
  lines change as Limits says. Moved files carry the usings their bodies need and no `using static SWLOR.Game.Server.Composition.GameServices;`.
- **d1:** the display members move verbatim (`ResolveIconResref` and `BuildSingleItemPropertyString` stay private); `IItemDisplayService` extends
  `IItemCacheInfo`; `ItemCacheInfo.cs` and `ItemCacheInfoTests.cs` are deleted; the `IItemCacheInfo` doc comment names `IItemDisplayService`.
- **d2:** `GetWeaponSkill` moves verbatim with `GetAttackSkillTypeByBaseItem(weaponType)` -> `_skill.GetAttackSkillTypeByBaseItem(weaponType)`; its
  `_twinPistolEquipment.IsActivePair` keeps its text (field typed `ITwinPistolPairQuery`). `CombatRatingService`'s `GetWeaponSkill` seam body and
  the content properties: `Skill.GetWeaponSkill(` -> `SkillWeapon.GetWeaponSkill(` (a content class that used `Skill` only for it renames its
  `ISkillService Skill` property to `ISkillWeaponService SkillWeapon`). `GetCreatureItemUseError` and the seams move verbatim with
  `_twinPistolEquipment.Value.ResolveRequirementSkill(` -> `ResolveRequirementSkill(` and `_skill.Value.` -> `_skill.`.
  `ResolveRequirementSkill` moves with one rewrite: `IsPair(itemType, BaseItem.CompanionPistol)` -> `itemType is BaseItem.Pistol or BaseItem.Sling`
  (`IsPair` stays on the twin-pistol service; with `BaseItem.CompanionPistol` as the off hand its second test is always true; a new test proves
  the two equal for every `BaseItem`, requirement and pairing). The equip members move verbatim with `_twinPistolEquipment.Value.` ->
  `_twinPistolEquipment.`, `GetCreatureItemUseError(` -> `_itemRequirement.GetCreatureItemUseError(`, `ForceSensitiveWeaponBaseItemTypes` and
  `DroidBaseItemTypes` -> `_item.` of each. On `ItemService`: `CanCreatureUseItem`'s `_twinPistolEquipment.Value.` -> `_twinPistolEquipment.` and
  `GetCreatureItemUseError(` -> `_itemRequirement.GetCreatureItemUseError(`; `UseItem`'s `_recast` keeps its text. `TwinPistolEquipmentService`:
  `_item.GetCreatureItemUseError(` -> `_itemRequirement.GetCreatureItemUseError(` (3 sites), `_skill.Value.` -> `_skill.`; the six pair
  declarations move to `ITwinPistolPairRules`, `IsAnyCraftWindowOpen`'s to `ICraftWindowQuery`.
- **d3:** the use members move verbatim; `CacheItemDefinitions` is new (`[BootPhase(BootReload.Rerun)]`, `[NWNEventHandler(ScriptName.OnModuleCacheBefore)]`,
  body `Load2DACache();`) and `CacheData` loses its `Load2DACache();` line; the two `UseItem` cuts ("How `UseItem` splits"); `UseItem`'s
  `CanCreatureUseItem(` -> `_item.CanCreatureUseItem(`. `ItemInternals` resolves `IItemUseService`. `MappingOnlyItemService` is deleted (the
  definitions no longer load in `ItemService.CacheData`); its two users build a plain `ItemService`.
- **d4:** the inventory members move verbatim; `CanCreatureUseItem`'s `GetCreatureItemUseError(` keeps `_itemRequirement.`; `ItemUseService`'s
  `_item.CanCreatureUseItem(` -> `_itemInventory.CanCreatureUseItem(`.

## Tests

**Every PR:** one build (`-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`), then the filters `ConvertedServiceContainerTests`,
`LazyDependencyCycleTests`, `InvertedInterfaceRegistrationTests`, `GameServicesAllocationTests`, `ScriptHandlerOrderTests`,
`ScriptHandlerManifestOrderTests`, `BootHandlerClassificationTests`, `PlayerSessionClassificationTests`, `HandlerRenameNamespaceMoveTests`,
`ReloadHooksTests`, `ReloadStateCarrierTests`, `ReloadAdoptionTests`, `ReloadCarryHistoryTests`, `ReloadDigestTests`, `PlayerMessageAuditTests`,
`SWLOR.Architecture.Tests` (baselines regenerated, diff reviewed), the Roslyn token comparison of every moved body against its base, the
engine characterization snapshots unchanged, `check_coverage.py` for `Domain/Items`, `Domain/Character` and `Domain/Combat` (fake-engine tests added
for any moved member the moved tests do not reach), the hot reload check script, and the engine categories below on base and head, both entries.
The tests of moved members move with them into `<Part>Tests.cs`; the shared `TestItemService` double splits into one double per part, each
overriding the seams its part owns (`FitsInInventory`, the four requirement seams, `GetItemListDefinitionTypes`).

| PR | Unit filters (beyond every PR) | New tests | Engine categories | CombatSim / CraftSim |
|---|---|---|---|---|
| d1 | `ItemDisplayServiceTests`, `ItemServiceTests`, `CacheServiceTests`, `EconomyRestrictedItemTests`, `ItemAppearanceCatalogTests`, `SpearAppearanceTests`, `CombatAttackDelayTests`, `SavedDataItemSweepTests`, `BankServiceTests`, `QuestContractBoardServiceTests` | the display part implements `IItemCacheInfo` and the container resolves the alias to it; the moved icon, economy and property text cases | `ItemInspection`, `SavedDataItemSweep`, `HeadgearSlotMigration`, `PlayerInitialization`, `PowerGloveFit`, `PowerGlovePair`, `BankListing`, `Research`, `Market`, `PropertyStorage`, `LightsaberWorkbench`, `Characterization` | CraftSim byte-identical |
| d2 | `SkillWeaponServiceTests`, `SkillServiceTests`, `StatServiceDefaultSeamsTests`, `CombatPointServiceTests`, `CombatAttackRollServiceTests`, `CombatWeaponDamagePartsTests`, `CharacterSheetCombatUpgradeTests`, `CombatDamageTests`, `TwinPistolEquipmentServiceTests`, `TwinPistolEquipmentTests`, `PowerGloveEquipmentTests`, `ItemRequirementServiceTests`, `ItemEquipServiceTests`, `ItemServiceTests`, `ExtraHotbarsTests`, `EquipmentRestrictionsTests`, `CraftMinigameRoutingTests`, `WeaponDelayServiceTests`, `ItemServiceReloadTests`, the `Perk` tests over `PerkBench` | the `GetWeaponSkill` cases under their new part; `ResolveRequirementSkill` equal to the old expression for every `BaseItem`, requirement and pairing; the two port aliases; `CharacterCompanionsSource.Skill` lists the new files | `TwinPistolEquipment`, `TwinPistolCrossSkill`, `BareHandedAttackSkill`, `SingleWeapon`, `DualWield`, `MeleeTechnique`, `PowerGlovePair`, `PowerGloveFit`, `DroidCombat`, `DroidInventory`, `Droid`, `ExtraHotbars`, `LightsaberWorkbench`, `Characterization` | CombatSim byte-identical |
| d3 | `ItemUseServiceTests`, `ItemUseServiceReloadTests` (renamed), `ItemServiceTests`, `WeaponDelayServiceTests`, `PowerGloveEquipmentTests` | the call order of `UseItem` (event reads, refusals, `CheckPosition`, the delayed completion) as a transcript equal at base and head; `CacheItemDefinitions` fills the definitions and `CacheData` only the mappings; the two handlers in manifest order | `ItemActivation`, `Characterization` | - |
| d4 | `ItemInventoryServiceTests`, `ItemStackReductionTests` (path to `ItemInventoryService.cs`), `ItemServiceTests`, `ItemUseServiceTests`, `BeastEventServiceTests`, `BankServiceTests`, `QuestContractBoardServiceTests`, `QuestServiceTests`, `LootServiceTests` | `CanCreatureUseItem` reads a paired main-hand pistol's requirement as Twin Pistols through the port | `DroidInventory`, `ItemClaimSpace`, `CraftDelivery`, `QuestCollectors`, `QuestCollectorStacks`, `LightsaberWorkbench`, `PlayerInitialization`, `HeadgearSlotMigration`, `PlayerItemMigration`, `EquipmentRecordReconciliation`, `MaxHitPointReconciliation`, `MeleeTechnique`, `NpcGearHitPoints`, `PowerGlovePair`, `TwinPistolEquipment`, `ShipManagement`, `PropertyStorage`, `BankListing`, `Incubation`, `Characterization` | CraftSim byte-identical |

**Client evidence** (`InEngineVisualVerification.md`, live stack, real clicks; no waiver). Each PR shows every changed path in the client, before
and after:

| PR | Scene |
|---|---|
| d1 | Examine a weapon and a modded armor (property text and icon); an extra hotbar holding a lightsaber (layered icon) and a scroll; the bank, market listing and quest contract board icons, with a legacy item and an economy-restricted item filtered; the research window's property list; the item trash window; DM object details of an item. |
| d2 | The character sheet's weapon rows and attack skill for a vibroblade, bare hands and paired Twin Pistols, then attacks with each. Equip refusals: an unmet perk, skill and stat requirement (each message), a lightsaber by a non-Force character ("Only Force Sensitive characters may equip that item."), Droid-only gear on a human and plain armor on a Droid, equipping while a crafting window is open ("Items cannot be equipped while crafting."), a companion pistol by hand, an off-hand item beside Twin Pistols, a legacy pistol paired with a companion pistol; Twin Pistols and a Power Glove pair equipped; an extra hotbar weapon equip. |
| d3 | A scripted item used with its timing bar and effect; the recast message on a second use; moving during the bar ("You move and interrupt your action."); using while busy; a target and a location too far away; a charged item used to its last charge; a requirement refusal; a bag's item repaired on acquire and an inventory repaired on login; a dev hot reload during an item use (bar stops, busy clears, the next use works). |
| d4 | Withdrawing from storage and a crafting station with a full inventory (refusal, item kept); bank deposit refusals (container, credits); a stack consumed by a consumable and a recipe; a quest turn-in that takes and returns items; a scavenge return; a droid's inventory equip and slot read; the ship management module use check. |

**Reload scenarios:** d2 with paired Twin Pistols equipped (the pair stays, the sheet still shows Twin Pistols); d3 as in its client row; d1 and d4
the standard reload check (no state moves).

## Order

One pull request per row; one agent builds and proves each. "Moved" counts member lines moved out of their file (new code not counted).

| PR | Contents | Moved | Other files touched | Waits for |
|---|---|--:|---|---|
| P5-9d0 | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - |
| P5-9d1 | `ItemDisplayService` (D5) | 308 | `IItemCacheInfo.cs`, `ItemCacheInfo.cs` (deleted), 6 logic and 13 content holders, `ItemServiceTests.cs`, `ItemCacheInfoTests.cs` (deleted), `InvertedInterfaceRegistrationTests.cs`, about 5 engine test files | d0; P5-16u6 (D12); not beside P5-12i2 (`QuestContractBoardService.cs`, `QuestContractFactory.cs`) |
| P5-9d2 | `SkillWeaponService`, `ItemRequirementService`, `ItemEquipService`, the two ports, `IRecastDelays` on `ItemService`; the three deferred parameters go | 204 | `SkillService.cs`, `ISkillService.cs`, `TwinPistolEquipmentService.cs`, `ITwinPistolEquipmentService.cs`, `ICraftMinigameRoutingService.cs`, 8 Combat parts, `PowerGloveEquipmentService.cs`, `TwinPistolEquipmentErrors.cs`, `ExtraHotbarsEquipService.cs`, 6 content files, about 20 test files, 8 engine test files | d1; not beside P5-12o (`CombatQueriesService.cs`, `CombatOffHandCycleService.cs`, `TwinPistolEquipmentErrors.cs`, `CharacterSheetDamageEstimate.cs`) |
| P5-9d3 | `ItemUseService`, `CacheItemDefinitions`, the handler and hook moves | 313 | `ScriptHandlerOrder.txt`, `HandlerRenames.txt`, the two classification snapshots, `PlayerMessageAudit.json`, `ReloadHooksTests.cs`, `ItemInternals.cs`, `MappingOnlyItemService.cs` (deleted) and its 2 users, `ItemServiceTests.cs`, `ItemServiceReloadTests.cs` | d2 |
| P5-9d4 | `ItemInventoryService`; close-out (this guide's Progress, the README line, stale comments naming `ItemService` for moved members) | 195 | 11 logic and 21 content holders, `ItemUseService.cs`, about 12 test files, 13 engine test files | d3; P5-12e and P5-12i1 (`BeastEventService.cs`, `NwnCraftSessionWorld.cs`, `QuestService.cs`); not beside P5-12i2, P5-12k (`DroidInventoryService.cs`) or a P5-6 PR that edits `ShipManagementViewModel.cs`. **Note (from P5-9d1):** the property text stayed on `ItemService` in d1; settle `CraftService`'s count before it moves. `CraftService` (10 services) reads `BuildItemPropertyList` and passes its `IItemService` to `NwnCraftSessionWorld`, whose two `TryAcquireItem` calls move to `ItemInventoryService` in d4, so the text on the display part and `TryAcquireItem` on the inventory part would give it 11 unless the world's item reads stop passing through it |

1,020 moved lines in four PRs (204 to 313 each). **Lanes:** none inside this map (every PR edits `ItemService.cs` and `IItemService.cs`); beside
other items, a PR runs when no in-flight item owns a file it edits. The shared registration files (`ServiceRegistrations.cs`,
`GameServices.*.cs`, `ConvertedServices.json`, `DomainMap.json`, `RemovedFacades.json`, `HandlerRenames.txt`, the allow-list of
`ConvertedServiceContainerTests`) take appends only, as in the P5-12 lanes. d1 and d2 may swap if a wait blocks one of them; d2 stays before d3.

### Baseline lines each PR changes

| File | d1 | d2 | d3 | d4 |
|---|---|---|---|---|
| `LargeTypes.txt` | `ItemService` 1605 -> about 1285 | -> about 1080 | line goes (about 760) | - |
| `LongMethods.txt` | - | - | `ItemService.UseItem` goes | - |
| `DeferredResolution.txt` | - | lines 25-27 go | - | - |
| `UpwardEdges.txt` | - | lines 25-26 go | - | - |
| `DomainCycles.txt` | - | `Crafting <-> Items` goes; `Combat <-> Items` stays (P5-12o) | - | - |
| `ServicesPerType.txt` | none added | none added | none added | none added |
| `StaticLookups.txt` | content and engine counts unchanged (receivers renamed); new test files listed if they read a property | the same | `ItemServiceTests.cs`: the `Activity` read moves to `ItemUseServiceTests.cs` | the same |
| `CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt` | regenerated | regenerated | regenerated | regenerated |
| Handler snapshots | - | - | `ScriptHandlerOrder.txt` line 40 `ItemUseService.CacheItemDefinitions` (new), 41 `ItemService.CacheData`, 694/717/772 renamed to `ItemUseService`; `HandlerRenames.txt` 216 split form, 217-219 retargeted; `BootHandlerClassification.txt` gains `Rerun ItemUseService.CacheItemDefinitions`; `PlayerSessionClassification.txt` line 35 renamed | - |
| `PlayerMessageAudit.json` | - | - | the 9 rows move to `ItemUseService.cs` with new lines; members `UseItem` (7), `CheckPosition` (old line 365), `CompleteItemUse` (old line 506) | - |
| `ReloadCarryHistory.txt`, `ReloadAdoption.txt` | unchanged | unchanged | unchanged | unchanged |

## Conflicts

- **P5-16u6** (`UsePerkFeat` close-out; 50 engine test files by script): every PR waits for it (D12). d4 also shares `MeleeTechniqueEngineTests.cs`.
- **P5-12o** (`EquipmentPredicates` to Combat, the off-hand cycle split, `TwinPistolEquipmentErrors`): shares four files with d2; either order,
  the second rebases. P5-12o's own `Combat <-> Items` step is independent of this map.
- **P5-12e, P5-12i1** (in flight): own `BeastEventService.cs`, `NwnCraftSessionWorld.cs`, `QuestService.cs`; d4 waits. **P5-12i2** (after i1):
  owns `QuestService.cs`, `QuestContractBoardService.cs` and converts `QuestContractFactory`; d1 and d4 do not run beside it. **P5-12k** (after
  P5-6): owns `DroidInventoryService.cs`; d4 does not run beside it.
- **P5-6** (`SpaceService` split, also under decision 5): no Item PR edits a Space file; d4 edits two receivers in `ShipManagementViewModel.cs`, so it
  does not run beside a P5-6 PR that edits that file.
- **P5-16 (other lines).** `ShipManagementViewModel` (P5-16, after the space revamp) and `EquipmentStats` (already 233 lines) are touched only
  through receivers.
- **P5-14** (content built by the container): later; it reads the call text this map leaves. **P5-15** (deferred resolution): this map removes
  three of its `DeferredResolution.txt` lines.
- **Droid files.** d1 edits `DroidAssemblyStatsService` (content), d2 three droid engine test files (`CanEquip` receivers), d4 `DroidService.cs`,
  `DroidInventoryService.cs`, `DroidEquipmentDiagnosticsService.cs`, `DroidAssemblyActionService`, `DroidAIViewModel` and `DroidInventoryEngineTests`
  (receivers only). The droid split (P5-10i1 to P5-10i3, #3608, #3612, #3616) is merged, so no PR here shares a file with it.
- **Master sync.** Master has not edited `Service/Item.cs`, `Service/Skill.cs` or `Service/TwinPistolEquipment.cs` since the sync base
  `52f110b62a` (checked at `9c35d6a6ed`); after each PR, master edits to moved members are ported by hand (Master porting).

## Master porting

After a PR merges, the sync no longer merges master's edits to the moved members; each is ported by hand into its new home with a Port log row.
Master's callers keep merging: `RemovedFacades.json` (D11) rewrites `Item.X`, `Skill.GetWeaponSkill` and `TwinPistolEquipment.ResolveRequirementSkill`
to the new owners.

| Master file and member | Home | From PR |
|---|---|---|
| `Service/Item.cs`: icons, `IsEconomyRestricted` (2), `IsEconomyRestrictedName`, `IsLegacyItem` | `ItemDisplayService` | d1 |
| `Service/Item.cs`: property text (`BuildItemPropertyString`, `BuildItemPropertyList` (2), `BuildSingleItemPropertyString`) | `ItemInventoryService` (stayed on `ItemService` in d1; moved in d4 to keep `CraftService` at 10 services) | d4 |
| `Service/Item.cs`: `GetCreatureItemUseError` and the skill and perk reads in it | `ItemRequirementService` | d2 |
| `Service/Item.cs`: `CanEquip`, `GetRacialEquipError`, `CanEquipForceSensitiveWeapon` | `ItemEquipService` | d2 |
| `Service/Skill.cs`: `GetWeaponSkill` | `SkillWeaponService` | d2 |
| `Service/TwinPistolEquipment.cs`: `ResolveRequirementSkill` | `ItemRequirementService` | d2 |
| `Service/Item.cs`: `CacheData`'s item definition and 2DA loads, `UseItem`, the activation handlers | `ItemUseService` | d3 |
| `Service/Item.cs`: `CanCreatureUseItem`, `ReturnItem`, `GetInventoryItemCount`, `FitsInInventory`, `TryAcquireItem`, `CanBePersistentlyStored`, `ReduceItemStack`, `GetItemSlot` | `ItemInventoryService` | d4 |
| `Service/Item.cs`: constants, groups, mappings, type tests, `GetDMG`, `IsPlayerProducedItem` | `ItemService` (unchanged) | - |

## Space revamp port

Owner decision 5: the split goes ahead without `feature/space-revamp`, and this table records where each of its edits goes. `git diff
origin/master...origin/feature/space-revamp --stat -- SWLOR.Game.Server/Service/Item*` touches only `Service/Item.cs` (+121, -21):

| Space revamp edit (master `Service/Item.cs` line) | Members | Home | Port notes |
|---|---|---|---|
| `BaseItem.ShockProd` in the melee stat list (73), `WeaponBaseItemTypes` (750), `StaffBaseItemTypes` (923), `OneHandedMeleeItemTypes` (996); `BaseItem.BlasterMount` in the ranged stat list (84), `WeaponBaseItemTypes` (761), `RifleBaseItemTypes` (953) | `_meleeStatMappedBaseItems`, `_rangedStatMappedBaseItems` and the groups | `ItemService` | data lines only |
| Crew station refusal at the top of `UseItem` (291; `Space.IsAtCrewStation`, message "You cannot use items while at a crew station.") | `UseItem` | `ItemUseService` | the use part takes a new Items-owned port `ICrewStationQuery` (`bool IsAtCrewStation(uint player)`), implemented by the Space part that owns crew assignments and aliased (4 -> 5 services); one new `PlayerMessageAudit.json` row |
| `GetCreatureItemUseError`'s skill branch calls `GetSkillRequirementError` (493); new `GetSkillRequirementError`, `GetRequiredSkills`, `FindUnmetSkillRequirement`, `GetSkillRequirementsError` (518, +65) | requirement reads | `ItemRequirementService` (instance members on `IItemRequirementService`; `Skill.` -> `_skill.` or the existing seams) | callers on the space branch: `SpaceService` (2), `ShipManagementViewModel` (4), `StoredObjectData.SpaceItems` (doc), tests `ShipSkillGatingTests`, `SavedSpaceItemSweepEngineTests`; about 120 -> 185 lines |
| `GetRacialEquipError` rewritten over a new data overload `GetRacialEquipError(RacialType, bool, BaseItem, IReadOnlyCollection<RacialType>)`; `FishingRodBaseItem` (588-608) | equip rules | `ItemEquipService` (both overloads); `FishingRodBaseItem` on `ItemService` with the other constants (`RemovedFacades.json` `Item` constants row) | `AstromechSpeciesTests` calls the data overload; about 160 -> 180 lines |

No space revamp edit lands in the display or inventory parts. The port adds no `Lazy<>` and no upward edge (`ICrewStationQuery` is owned by Items).

## Settled questions

1. **Why not keep `GetWeaponSkill` on `SkillService`:** every other step leaves a `SkillService -> ... -> SkillService` loop; P5-10 D9 recorded
   this move as the option for the PR that breaks the `Lazy<>` (D3).
2. **Why `CanCreatureUseItem` is an inventory member:** D6.
3. **`ItemCacheInfo`:** deleted for an alias (D5); it existed because P5-15a did not touch `ItemService.cs` under decision 5.
4. **Boot order:** `CacheItemDefinitions` runs before `CacheData`, so the boot keeps master's order and log lines (D9).
5. **`SkillWeaponService`'s registration form:** its own entry, as `SkillRank` and `SkillXP` (D3).
6. **The weapon skill move and the requirement split in one PR:** "Cycles".

## Open questions

1. **`_2daCache` is written and never read** (only its own boot log line reads its count). Recommendation: move
   it unchanged in d3 (this map changes no behaviour) and list it for a later follow-up that deletes it with its "Loaded N base items." boot line.
2. **Space port: the skill requirement helpers and `ShipManagementViewModel`.** On the space branch the view model calls `GetRequiredSkills` and
   `GetSkillRequirementsError` beside `CanCreatureUseItem` and `TryAcquireItem`, so with the helpers on the requirement part it would hold
   `ItemRequirement` and `ItemInventory`, one more than today. Recommendation: put the helpers on the requirement part (they are requirement reads,
   and `GetCreatureItemUseError` calls one); if the view model passes 10 at the port, its P5-16 split (planned after the space revamp) takes the
   extra service.
3. **Space port: the crew station check.** Recommendation: the Items-owned port `ICrewStationQuery` of the table, implemented by the Space part that
   owns crew assignments.
4. **Space port: `FishingRodBaseItem`.** Recommendation: on `ItemService` with the other base item facts and constants, read bare by the equip part
   through `using static`.
5. **Reading of decision 5.** Recommendation: every PR waits for P5-16u6 (decision 5 as written). If the coordinator reads the decision as ordering
   only the Space, Item and Droid splits, d1 to d3 share no file with P5-16u6 and could start before it merges; d4 cannot (shared engine file).

## Risks

- **Twin Pistols requirement drift.** The `ResolveRequirementSkill` rewrite and the port routing are the only logic changes on the pair path; the
  equivalence test, `TwinPistolEquipment` and `TwinPistolCrossSkill` engine runs and the d2 client scene cover them.
- **`UseItem` capture.** `CompleteItemUse` takes the captured values as parameters; the call-order transcript and the 22 `UseItem` tests (including
  the re-validation at the end of the delay) must pass unchanged at base and head.
- **Holders at 10.** Ten holders sit at 10 after this map (Limits); each change is a swap or reviewed in its PR. Fallback for a holder that would
  pass 10 in a later item: the listener form (`IEnumerable<T>`, not counted) for a notice, or an overflow part.
- **Test doubles.** The `ItemServiceTests` double splits by part; a seam override left on the wrong double fails to compile, which the build shows.
- **Space port growth.** The requirement part grows to about 185 lines and the equip part to about 180, both well inside the limits.

## Progress

P5-9d0: this guide (2026-12-07, #3706). P5-9d1: the display part (the icons, the economy flags and `IsLegacyItem`), the `IItemCacheInfo` alias and the deleted adapter (2026-12-08, "P5-9d1 as built" below; the property text stayed on `ItemService`, departure 1). P5-9d2: `SkillWeaponService`, `ItemRequirementService`, `ItemEquipService`, the `ITwinPistolPairRules` and `ICraftWindowQuery` ports and `IRecastDelays` on `ItemService`; the three `Lazy<>` parameters are gone (2026-12-09, "P5-9d2 as built" below). P5-9d3: `ItemUseService` (the item use part), the `CacheItemDefinitions` rerun handler and the handler and hook moves (2026-12-09, "P5-9d3 as built" below).

### P5-9d1 as built (2026-12-08)

The display part and the cache alias. Base `244eb841cc`; head the branch tip. `ItemService.cs` goes from 1,605 to 1,386 lines (219 out) and `IItemService.cs` from 348 to 290; one Items part and its interface are new; `ItemCacheInfo.cs` (24 lines) and `ItemCacheInfoTests.cs` are deleted; no handler moved and no state is carried.

- **Code.** `Domain/Items/ItemDisplayService.cs` (234 lines, no services) holds `GenericItemIconResref` (private const), `IconResourceExists`, `GetIconResref`, `GetIconLayers`, `HasInventoryIcon`, `IsEconomyRestricted` (both overloads), `IsEconomyRestrictedName`, `ResolveIconResref` (private) and `IsLegacyItem`, token-identical to their base bodies. `IItemDisplayService` (45 lines) extends `IItemCacheInfo` (`GetIconResref`, `IsEconomyRestricted(uint)`, `IsLegacyItem`) with `GetIconLayers`, `HasInventoryIcon`, `IsEconomyRestricted(BaseItem, string, bool, bool)` and `IsEconomyRestrictedName`. `IItemCacheInfo` resolves to the part (`services.AddSingleton<IItemCacheInfo>(provider => provider.GetRequiredService<IItemDisplayService>())`), so `CacheService` reads the part; its `IItemCacheInfo` and `ICacheService` doc comments name it. Logic holders: `DMObjectDetailsService` 6 to 7 services (`ReadObjectRow`, `DescribeObject` and `DescribeItem` read the part; `DescribeItem` keeps `_item.BuildItemPropertyString`), `BankService` 2 to 3 (`DepositItem`, `RemoveLegacyItemProperties`), `QuestContractBoardService` 6 to 7 (`AddRewardItem`), `QuestContractFactory` 3 to 3 (its `IItemService` becomes `IItemDisplayService`; `HandleCollectedItem`). Content holders read `GameServices.ItemDisplay` (new): `ExtraHotbarSlotPickerViewModel`, `ExtraHotbarViewModel`, `ForgeViewModel`, `LightsaberWorkbenchViewModel`, `MarketListingViewModel`, `PropertyItemStorageViewModel` and the four migration files (`ForceWeaponEnhancementMigration`, `StoredItemConverters`, `StoredObjectMigrations.ForceWeaponEnhancements`, the `ItemSweep` doc comment); the injected content takes the part by constructor: `ExamineItemPayload` (both constructors), `IncubatorItemService` (3 to 4), `DroidAssemblyStatsService` (its `Item` property becomes `ItemDisplay`). Registered in `ServiceRegistrations` (`IItemDisplayService` and the alias in place of `ItemCacheInfo`), `GameServices.ItemDisplay`, `ConvertedServices.json` (the `ItemDisplay` part of `Item`), `RemovedFacades.json` (the `Item` entry gains a `members` list naming the six public moved names, owner `ItemDisplay`) and `FacadeRemovalDataTests` (`[TestCase("Item")]`). `EconomyRestrictedItems.md`, the `BlueprintTemplateFactory` comment and the `EconomyRestriction` summary name `ItemDisplay.IsEconomyRestricted`. `PlayerMessageAudit.json` regenerated with `tools/ExportPlayerMessageAudit.ps1`. `HandlerRenames.txt`, `ScriptHandlerOrder.txt`, `BootHandlerClassification.txt`, `ReloadAdoption.txt`, `DomainMap.json`, `StaticHelperSource` and `ClockSeamFiles.txt` need no change (no handler moved, the part is an `extra`, no moved body reads the clock). No `Lazy<>`, `Func<>` or late lookup; no new upward edge or domain cycle; no type over 10 services or 1,000 lines.
- **Departures from the map.** (1) The property text (`BuildItemPropertyString`, both `BuildItemPropertyList` overloads, `BuildSingleItemPropertyString`, about 100 lines) stays on `ItemService` (the coordinator's decision): `NwnCraftSessionWorld` takes `CraftService`'s `IItemService` and calls `TryAcquireItem` through it, so `CraftService` (10 services) reading `BuildItemPropertyList` from the display part would need both `IItemService` and `IItemDisplayService`, 11 services. No forwarding member is left on `ItemService`. The baseline line the map gave d1 that changes less: `LargeTypes.txt` `ItemService` goes to 1,386, not about 1,285; no other d1 line is affected. The Members row and the d4 row of Order note it, and the Master porting table gives the text its own row. Because the text stays, `CraftService`, `ItemTrashService` and `ResearchViewModel` are unchanged (the Limits rows for them do not move in d1), the research window's property list and the item trash window are not d1 client scenes, and the Order row's "Moved 308" is 219 lines of `ItemService.cs` (with 58 of `IItemService.cs`). (2) `PlayerMessageAudit.json`: the map gives d1 "-", but `ItemService.cs`'s message rows moved up with the lines that left the file, so the export rewrote 14 line numbers (no row added or removed). (3) Tests: `TheItemTagFlagsAreReadFromTheItem` read `IsLegacyItem` and `IsPlayerProducedItem`; the `IsLegacyItem` half moves to `ItemDisplayServiceTests` under the same name and the other half stays in `ItemServiceTests`, so the name is kept in both. The deleted adapter's test `Each_read_is_the_item_services_answer_for_that_item` moves to `ItemDisplayServiceTests` and reads the part.
- **Roslyn token comparison** (base `244eb841cc` against head; bodies, constructors whole, modifiers, receivers and `_fields` ignored; the tool and spec in `evidence/tokcmp-tool` and `evidence/tokencmp_spec.txt`, the result in `evidence/tokencmp_result.txt`, all local; the tool and spec were rebuilt from the session transcript after the cleanup loss below, and the regenerated result gives the same counts): 754 identical, 11 different, 22 only at the base and 12 only at the head, 0 missing. Identical: the ten moved members (with the const) against their bodies on `ItemService`, every member that stays on `ItemService` (the property text included), and every other member of the 23 changed production files compared whole (the registrations, `GameServices.Items`, the logic and content holders and the migrations). Different, each a named rewrite: `RegisterCompanionsToItems` (the `IItemDisplayService` registration added), `RegisterProcessAndCore` (`ItemCacheInfo` replaced by the alias), the constructors of `DMObjectDetailsService`, `BankService`, `QuestContractBoardService`, `QuestContractFactory`, `IncubatorItemService`, `DroidAssemblyStatsService` and both of `ExamineItemPayload` (the part's parameter and its assignment; the board hands `_itemDisplay` instead of `_item` to its `QuestContractFactory`, whose field becomes `_itemDisplay`), and `DroidAssemblyStatsService.Item` (renamed `ItemDisplay`, typed `IItemDisplayService`). Only at the base: the nine moved members as members of `ItemService`, the four members of the deleted adapter, the eight old constructor signatures and `DroidAssemblyStatsService.Item`; only at the head: `GameServices.ItemDisplay`, the eight new constructor signatures and the `ItemDisplay` properties of `DroidAssemblyStatsService`, `IncubatorItemService` and `ExamineItemPayload`. The receiver renames in the bodies (`Item.` or `_item.` to `ItemDisplay.` or `_itemDisplay.`) are receivers, which the comparison drops.
- **Baselines.** `LargeTypes.txt`: `ItemService` 1605 to 1386. `DebtReport.md` regenerated (large types 6,456 to 6,237 lines). `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` took member-count-only changes, reverted. `ServicesPerType.txt`, `StaticLookups.txt`, `UpwardEdges.txt`, `DomainCycles.txt` and `DeferredResolution.txt` unchanged. `SWLOR.Architecture.Tests` 300 of 300 with `SWLOR_UPDATE_SNAPSHOTS=1` and again after the reverts. The feature branch was merged in at `c99e5f789c` to clear a conflict in `LargeTypes.txt` and `DebtReport.md` (`SpaceService` had shrunk on the base): the large types total now reads 6,080 to 5,861 lines; the edge files again took member-count-only changes, reverted; `SWLOR.Architecture.Tests` 300 of 300 after the merge, and one run of the union of the unit filters below gave 2,170 passed and the same `LoadHint` failure.
- **Tests.** New: `ItemDisplayServiceTests` (19 cases: 13 test methods moved from `ItemServiceTests` with their 16 cases, the adapter's read test, and `The_container_answers_the_item_cache_interface_with_the_display_part`, which resolves `IItemCacheInfo` and `IItemDisplayService` from the container and finds the same instance). Every old test name is kept. Re-pointed: `ItemServiceTests`, `InvertedInterfaceRegistrationTests`, `DMObjectDetailsServiceTests`, `BankServiceTests`, `QuestContractBoardServiceTests`, `ItemAppearanceCatalogTests`, `LinkedBankStorageTests`, `SavedDataItemSweepTests`, `SpearAppearanceTests`, `CombatAttackDelayTests`, `EconomyRestrictedItemTests`, `QuestContractEscrowTests`, `QuestContractFactoryTests`, `QuestContractRepostTests`, and seven engine test files (`HeadgearStorageMigration`, `PlayerInitialization`, `PowerGloveFit`, `PowerGlovePair`, `QuestContractEscrow`, `QuestContractQuantity`, `SavedDataItemSweep`). Filters run (one `-m:2` build, `--no-build`, 2 workers; none is empty): `ItemDisplayServiceTests` 19, `ItemServiceTests` 103, `CacheServiceTests` 33, `EconomyRestrictedItemTests` 4, `ItemAppearanceCatalogTests` 2, `SpearAppearanceTests` 1, `CombatAttackDelayTests` 70, `SavedDataItemSweepTests` 202, `BankServiceTests` 31, `QuestContractBoardServiceTests` 99, `ConvertedServiceContainerTests` 1,075, `LazyDependencyCycleTests` 4, `InvertedInterfaceRegistrationTests` 25, `GameServicesAllocationTests` 8, `ScriptHandlerOrderTests` 5, `ScriptHandlerManifestOrderTests` 9, `BootHandlerClassificationTests` 3, `PlayerSessionClassificationTests` 4, `HandlerRenameNamespaceMoveTests` 7, `ReloadHooksTests` 5, `ReloadStateCarrierTests` 50, `ReloadAdoptionTests` 4, `ReloadCarryHistoryTests` 3, `ReloadDigestTests` 10, `PlayerMessageAuditTests` 54, `LazyDependencyCycle` 4, `InvertedInterfaceRegistration` 25, `ConvertedService` 1,075, `FacadeRemovalData` 8, `HandlerRename` 366, `BootHandler` 17, `ScriptHandler` 41, `Reload` 146, `StaticHelperSource` 47, `PlayerMessageAudit` 54, `ClockSeam` 16, and the other changed test classes `DMObjectDetailsServiceTests` 59, `LinkedBankStorageTests` 17, `QuestContractEscrowTests` 7, `QuestContractRepostTests` 4, `QuestContractFactoryTests` 9. All pass except `LinkedBankStorageTests.LoadHint_DescribesLinkedBankStorage`, which reads `SWLOR_Haks/sw_2da/loadhints.2da` and the TLK JSON, absent from this worktree's empty haks folder; with the two files copied in for the run it passes (17 of 17) and the copies were removed. `SWLOR.Game.Server.CharacterizationTests` 148 of 148, no expectation changed. `SWLOR.Game.Server.IntegrationTests` 146 passed and 1 skipped (`PendingMigrations_RunOnTheDumpAndANewBootChangesNothing`, which needs a private dump). The whole unit suite and the coverage floors are left to the gate. The seven mechanical scripts of `MechanicalScripts.txt` in `-Check` mode: all exit 0 with nothing to change (`Move-SupportNamespaces` prints its standing `textEdit` warning for `ExportPlayerMessageAudit.ps1`). A repository-wide search for the moved names finds no caller left on `ItemService`; `CacheService`'s `_item` is its `IItemCacheInfo`, now the part.
- **CraftSim** (`progression --runs 100 --seed 1`, Markdown and JSON, and the gear report; Debug builds at the base and the head): the JSON and the gear report are byte-identical; the Markdown differs only in its echoed command line (the output path). The first outputs were lost in cleanup; a rerun at both sides after the loss gives the same result (`evidence/craftsim/`, local). No CraftSim-cited file changed, so `SWLOR.CraftSim.Tests` was not run.
- **Engine tests** (the map's d1 categories plus `Composition` and `Characterization` as one filter: 91 tests per run; the module packed once from the base tree, one scratch home, Release builds): host entry base 90 passed and 1 skipped, head the same; native entry base 90 passed and 1 skipped, head the same. The skip is "Saved characters without records remain unchanged at every native level" (it needs private saved files) on all four runs; every test has the same outcome on both sides of both entries (compared by name at the time). The run reports and logs were lost in cleanup; these results are as recorded at the time of the runs, which were not repeated. No characterization snapshot changed and no script handler was added.
- **Hot reload check** (head, `scripts/run-hot-reload-check.sh` from a scratch copy with the repository root set, its own Compose project, a 2,400 s digest wait, the same scratch home): `--reloads 2`: both applied (pauses 75.0 s and 71.4 s), cache digests 253 of 253 and adopted state and world 87 of 87 matched in each generation, the server still running, "Hot reload check passed". The log was lost in cleanup; these results are as recorded at the time of the run, which was not repeated. d1 moves no handler or carried state, so the `HotReloadPlayers` run was not needed.
- **Client evidence.** Every changed method of the production diff against a scene; the map's client row first. Two of its scenes belong to the property text and are not d1 scenes (departure 1); the module has no Scroll base item, so the usable item on the extra hotbar is Fresh Bread.

  | Changed method | Scene |
  |---|---|
  | `ItemDisplayService.GetIconResref`, `ResolveIconResref`, `IconResourceExists` through `ExamineItemPayload` (both constructors build through the content factory) | s01: examine the Republic Blaster and the Tribal Protection armor from the inventory: the icon beside the (unchanged) property text |
  | `ExtraHotbarSlotPickerViewModel.LoadEntries` and `LoadEquipmentEntries`; `ExtraHotbarViewModel.RefreshSlot` and `GetEquipIconLayers` (`GetIconLayers`, `HasInventoryIcon`); `CacheService` through the alias (`GetItemIconByResref`) | s02: extra hotbar 1 (driver: shown with slots), slot 1 picker, Items: Fresh Bread, Lightsaber, Survival Knife with icons; slot 1 Fresh Bread; slot 2 picker, Equipment: the lightsaber assigned; the bar shows the bread and the layered lightsaber; the driver destroys the bread and the slot keeps the cached icon with count 0 |
  | `BankService.DepositItem` (icon), `RemoveLegacyItemProperties` (`IsLegacyItem`) | s03: a bank terminal; deposit the Republic Blaster and a legacy Basic Pistol (driver tag `LEGACY_ITEM`, 4 properties) by clicks; the rows show icons (`bankitems`: `iwbwxl`, `iwbwsh`); withdraw the pistol: 0 properties |
  | `MarketListingViewModel.AddItem` (icon, `IsLegacyItem`) | s04: a market terminal, Sell: the armor listed with its icon (`market`: `iit_chest`); the legacy pistol refused ("Legacy items cannot be sold on the market.") |
  | `CacheService.IsItemSearchableByResref` through the alias (`IsLegacyItem`, `IsEconomyRestricted`), `QuestContractBoardService.AddRewardItem` (icon, `IsLegacyItem`), `QuestContractFactory.HandleCollectedItem` (icon) | s05: the contract editor's item search: "Turqoise" finds nothing (the `[NPC] Turqoise Breastplate` is restricted; driver `cache`: searchable False), "Breastplate" lists three with icons and no NPC item; a reward item added with its icon, the legacy pistol refused ("Legacy items cannot be used as a contract reward."); a driver-registered contract accepted, the Med Kit II disc dragged into the collector and turned in: quest complete, the delivery row carries `iit_smlmisc_224` |
  | `DroidAssemblyStatsService.AddPart` | s06: a droid assembly terminal, New Droid, the CPU slot, the Assault CPU: its icon and the stats |
  | `IncubatorItemService.OnClickDNA`, `OnClickEnzyme`, `RestoreHeldItems` | s07: an incubator; DNA and a blue hydrolase by clicks (icons); the driver fills the inventory with 1x1 rings, the window closes ("Your inventory is full. Items that did not fit stay at the station ..."), the reopen restores both icons; rings dropped, the close returns both |
  | `LightsaberWorkbenchViewModel.ToggleEnhancementSlot`, `OnClickSubmissionToken` | s08: a lightsaber workbench (driver: Force Sensitive); enhancement slot 1 with a token first (refused, "Item must be a weapon enhancement."), then Weapon Enhancement - Accuracy I; the submission token slot: both icons |
  | `ForgeViewModel.RefreshSlots` | s09: a smithery bench, Battlemaster Armor, Craft Item, the Plasma Forge; the enhancement slot with a wrong item (refused) and then Armor Enhancement - Accuracy I (driver: `NO_ECONOMY`): its icon and name |
  | `PropertyItemStorageViewModel.OnStoreItem` | s10: the driver opens a storage property's window; the category selected, Store Item, the Refined Veldite stack: the row with its icon (`propitems`: `iit_midmisc_107`) |
  | `DMObjectDetailsService.ReadObjectRow`, `DescribeObject`, `DescribeItem` (`IsEconomyRestricted`) | s11: a DM client; the driver lays a `NO_ECONOMY` Republic Blaster and the Tribal Protection on the ground; Chooser, Items, Current Area: both rows with icons; each selected: its portrait icon and details, the blaster's with "NPC-only: kept out of player markets and searches", the armor's without |
  | `GameServices.ItemDisplay`, the registration and the alias | every scene; the driver's `side` line |
  | The four migration files (`IsEconomyRestricted`, `GetIconResref`) | No client scene: they run only over saved data older than the current migration; the engine categories `SavedDataItemSweep`, `HeadgearSlotMigration`, `PlayerInitialization`, `PowerGloveFit` and `PowerGlovePair` and `SavedDataItemSweepTests` cover them |

  **Client evidence (2026-12-08).** One stack per side, base `244eb841cc` then head (this branch's code), never both up at once, in one Docker slot; a player stack then a DM stack per side. Same module packed once, same deployed haks and TLK, a copy of Agan Tarn and the DM avatar, the same steps in the same order. A driver outside the repository (compiled in through `CustomAfterMicrosoftCommonTargets`, on only with an environment variable; it names no display-part member, so one source builds at both sides) only set up and read back state: items (legacy, `NO_ECONOMY`, DNA), placeables in front of the player, the extra hotbar, ranks, Force Sensitive, a storage property, a contract, ground items for the DM, and read-backs of the cache, bank, market, draft, deliveries and storage records. Every window action, slot pick and item pick was a real client click (xdotool inside the client container); the storage window alone was opened by the driver. The server ran the host entry with `SWLOR_ENVIRONMENT=test`; the driver's `side` line reads `GameServices.ItemDisplay=False IItemCacheInfo answered by ItemCacheInfo` at the base and `GameServices.ItemDisplay=True IItemCacheInfo answered by ItemDisplayService` at the head. Captures (local): `C:/Temp/mr-p59d1/evidence/{base,head}/<side>-<scene>.png` or `.jpg`, as listed under "Evidence after cleanup" below; the driver and scene scripts in `evidence/driver/` and `evidence/scenes/`.

  | Scene | Files | Base and head |
  |---|---|---|
  | s01 examine | `s01-examine-weapon`, `-armor` | the Republic Blaster's rifle icon and the armor's icon, with the same property text |
  | s02 extra hotbar | `s02-picker-items`, `-picker-equipment`, `-hotbar-bread-lightsaber`, `-hotbar-bread-gone` | the same entries and icons; `xbarstate` `0:item fresh_bread`, `1:equip lightsaber/-`; after the bread is destroyed the slot shows the cached bread icon with 0 |
  | s03 bank | `s03-bank-deposited`, `-bank-legacy-withdrawn` | `iwbwxl` and `iwbwsh`; the withdrawn legacy pistol has 0 properties (4 before) |
  | s04 market | `s04-market-listed-legacy-refused` | the armor listed with `iit_chest`, the legacy refusal line |
  | s05 contract board | `s05-search-npc-hidden`, `-search-breastplate`, `-reward-added-legacy-refused`, `-turnin-collector` | "No items found" for Turqoise; Arkanian Dragon and Chaos breastplate blueprints and the Chaos Breastplate; the reward Med Kit I with `iit_smlmisc_224` and the legacy refusal; the turn-in completes the quest and the delivery reads `iit_smlmisc_224` |
  | s06 droid assembly | `s06-droid-cpu` | the CPU icon; Tier 1, Level 5, HP 70 and the rest of the stats the same |
  | s07 incubator | `s07-incubator-dna-enzyme`, `-reopened-held` | Viper DNA and Blue hydrolase icons; 344 rings fill the inventory, the close keeps both items, the reopen shows both icons and the purities (Attack 50%, Accuracy 30%) |
  | s08 lightsaber workbench | `s08-lightsaber-enhancement-token` | the refusal, then both icons |
  | s09 forge | `s09-forge-slot-enhancement` | the refusal, then "Slot 1: Armor Enhancement - Accuracy I." with its icon and "54% more Shape" |
  | s10 property storage | `s10-property-stored` | "Item stored successfully.", the row's icon, `iit_midmisc_107` |
  | s11 DM chooser | `s11-dm-item-rows`, `-dm-noeco-details`, `-dm-armor-details` | "2 matches.": Republic Blaster (Rifle) and Tribal Protection (Armor), each row with its icon; the blaster's details: its icon, "Rifle", "Weight 5.0 lbs", "Value 35 credits", "NPC-only: kept out of player markets and searches", then its property text; the armor's: its icon, "Armor", "Weight 1.0 lbs", "Value 1 credits" and its properties, with no NPC-only line |

  Differences between the two sides (compared at the time, before the logs were lost): none in the captures, the chat sequence (compared with timestamps removed: only the random loading hints, the account name and the reboot notice's timing differ) or the driver read-outs (compared with times and object ids removed). The base run also holds first attempts the head run skipped: a contract name with a colon the driver could not parse, a first incubator close that returned both items (the reopen showed empty slots: `RestoreHeldItems` with nothing held) and a lightsaber bench placed before the jump ended; the ring fill took two batches of 300 at the base and one of 600 at the head (344 rings fit both times).

  **Evidence after cleanup (2026-12-08).** A cleanup step deleted most of the local evidence folder after the runs above. Lost: the engine test reports and logs, the hot reload log, and the original client logs (the player and DM driver read-outs and client chat, both sides); the results above are as recorded at the time. Rebuilt from the session transcript: the token comparison tool and spec, the driver and the scene scripts; the token comparison result and the CraftSim outputs were regenerated with the same results. The captures now in `evidence/{base,head}/` (local):

  - Transcript copies, PNG (one checked against its capture-time SHA-256: the same bytes): base `s00-entered`, `s00-ooc`, `s05-search-breastplate`, `s05-search-npc-hidden`, `s07-incubator-dna-enzyme`, `s07-reopened-held`, `s11-dm-armor-details`, `s11-dm-item-rows`, `s11-dm-noeco-details`; head the same from `s05-search-breastplate` on.
  - Transcript re-encodes, `.jpg` (the image viewer's JPEG, not the original PNG): base `s01-examine-armor`, `s01-examine-weapon`, `s02-hotbar-bread-gone`, `s02-hotbar-bread-lightsaber`, `s02-picker-equipment`, `s02-picker-items`, `s03-bank-deposited`, `s04-market-listed-legacy-refused`, `s05-reward-added-legacy-refused`, `s05-turnin-collector`, `s06-droid-cpu`, `s08-lightsaber-enhancement-token`, `s09-forge-slot-enhancement`, `s10-property-stored`; head the same without `s02-hotbar-bread-lightsaber` and `s05-turnin-collector`.
  - Fresh captures, PNG (one more base player stack, then one head player stack, each replaying the same steps from the start up to its scene): `base-s03-bank-legacy-withdrawn`, `head-s02-hotbar-bread-lightsaber`, `head-s03-bank-legacy-withdrawn`, `head-s05-turnin-collector`. They show what the lost originals showed: the withdrawn legacy pistol with 0 properties (4 before) and the bank holding only the Republic Blaster at both sides; the bread in slot 1 and the layered lightsaber in slot 2; the disc delivered, 100 credits claimed and the contract complete. The `side` lines read as above. These two stacks' player driver read-outs and client chat are in `<side>/logs/`.

### P5-9d2 as built (2026-12-09)

The requirement, equip and weapon skill parts and the two ports. Base `607eaabd7a`; head the branch tip (the coordinator's batch 8 reconciliations, then this item's alias move and baseline commit). `ItemService.cs` goes from 1,386 to 1,179 lines (207 out) and `IItemService.cs` from 290 to 271; `SkillService.cs` 673 to 655, `ISkillService.cs` 201 to 198, `TwinPistolEquipmentService.cs` 393 to 387, `ITwinPistolEquipmentService.cs` 83 to 69, `ICraftMinigameRoutingService.cs` 31 to 29. Three parts with their interfaces and two ports are new; no handler moved and no state is carried.

- **Code.** `Domain/Items/ItemRequirementService.cs` (108 lines; Perk, Skill) holds `GetCreatureItemUseError`, its four `protected virtual` seams (`GetPerkLevel`, `GetPerkName`, `GetCreatureSkillRank`, `GetSkillName`) and `ResolveRequirementSkill` from `TwinPistolEquipmentService`; `IItemRequirementService` (19 lines) names the two public members. `Domain/Items/ItemEquipService.cs` (155 lines; CompanionLookup, DB, `ICraftWindowQuery`, `ITwinPistolPairRules`, ItemRequirement, Item) holds `CanEquip`, `GetRacialEquipError` and `CanEquipForceSensitiveWeapon`; `IItemEquipService` (26 lines). `Domain/Character/SkillWeaponService.cs` (39 lines; Skill, `ITwinPistolPairQuery`) holds `GetWeaponSkill`; `ISkillWeaponService` (14 lines). The Items-owned ports: `ITwinPistolPairRules` (24 lines; the six pair declarations from `ITwinPistolEquipmentService`, which now extends it) and `ICraftWindowQuery` (12 lines; `IsAnyCraftWindowOpen` from `ICraftMinigameRoutingService`, which now extends it), each resolved to its service by an alias. `ItemService` takes `IRecastDelays` in place of `IRecastService` and loses `Lazy<ISkillService>`, `Lazy<ITwinPistolEquipmentService>`, CompanionLookup, DB, Perk and `ICraftMinigameRoutingService` (9 to 5 services: Activity, CombatRecording, `IRecastDelays`, `ITwinPistolPairQuery`, ItemRequirement); `TwinPistolEquipmentService` takes ItemRequirement and a plain `ISkillService` (no `Lazy<>` left); `SkillService` loses `ITwinPistolPairQuery` (4 to 3). The bodies follow the d2 rules of "How the members move" (the token comparison below). Logic holders: `CombatAttackCriticalRateService`, `CombatAttackRollService`, `CombatOffHandCycleService`, `CombatWeaponDamageRollService` (Skill -> SkillWeapon), `CombatAttackReadyService`, `CombatPointService`, `CombatQueriesService`, `CombatRatingService` (SkillWeapon added), `PowerGloveEquipmentService` (Item -> ItemRequirement), `TwinPistolEquipmentErrorsService` (Item -> ItemEquip), `ExtraHotbarsEquipService` (4 to 6: ItemEquip and ItemRequirement added, Item kept for the groups). Content holders: `EquipmentRestrictions` (`ItemEquip`), `TwinPistolEquipmentValidation` (`ItemRequirement`), `CharacterSheetAccuracyRows` and `CharacterSheetWeaponRatings` (`Skill` -> `SkillWeapon`), `CharacterSheetDamageEstimate` and `CharacterSheetTableTabs` (`SkillWeapon` added). Registered in `ServiceRegistrations` (`SkillWeaponService` in `RegisterAbilitiesToCharacter`; `ItemEquipService`, `ItemRequirementService` and the `ICraftWindowQuery` alias in `RegisterCompanionsToItems`; the `ITwinPistolPairRules` alias in `RegisterCombatWeapons`, departure 1), `GameServices.SkillWeapon`, `.ItemEquip` and `.ItemRequirement`, `ConvertedServices.json` (the `ItemEquip` and `ItemRequirement` parts of `Item`; a `SkillWeapon` entry), `DomainMap.json` (`SkillWeapon` in Character) and `RemovedFacades.json` (`Item` members under `ItemEquip` and `ItemRequirement`, `Skill.GetWeaponSkill` under `SkillWeapon`, `TwinPistolEquipment.ResolveRequirementSkill` under `ItemRequirement`). `DependencyInjection.md` names `ItemRequirementService`'s seams, and the Character companions map's D10 records that this split took its weapon-skill option. No `Lazy<>`, `Func<>` or late lookup is added; no new upward edge or domain cycle; no type over 10 services or 1,000 lines.
- **Departures from the map.** (1) The `ITwinPistolPairRules` alias sits in `RegisterCombatWeapons`, beside the Twin Pistol refusal registrations: in `RegisterCombat` it took that method to 151 lines, a new `LongMethods.txt` line. (2) `DomainCycles.txt` also loses `Combat <-> Items`: the map keeps it until P5-12o moves `EquipmentPredicates`, and that move is already on this base, so `ItemService.cs`'s Items -> Combat lines were the last of the cycle. (3) Limits: the map's service counts for four holders were taken before the batch 8 merges changed their constructors. At this base `CombatOffHandCycleService` takes 8 (map 10) and stays 8, `CombatWeaponDamageRollService` 10 (map 9) and stays 10, `CombatQueriesService` goes from 9 to 10 (map 8 to 9) and `CharacterSheetDamageEstimate` from 9 to 10 (map 8 to 9); none passes 10 and `ServicesPerType.txt` is unchanged. (4) The droid's equip (plain armor on a Droid) is a driver order, not a client click: the client gives no route to a droid's inventory (the portrait radial, its first page and More Actions, has no Inventory entry; two attempts), so the driver hands the droid the armor and orders the equip, which runs the engine's equip validation and the same `EquipmentRestrictions` handler; the refusal is read in the client chat. (5) The item recast scene is the map's d3 row; it is here because d2 changes `ItemService`'s recast dependency.
- **Base merge defects** (reported to the coordinator, fixed on the integration branch and taken in): `RemovedFacades.json` listed `Combat` twice; `ConvertedServiceContainerTests` expected 71 Combat parts (73 after P5-12m and P5-12o); `ConvertedServices.json` had four Combat extras out of ordinal order; the Phase 5 baselines were stale at the base (`StaticLookups.txt`, the `EquipmentPredicates.cs` upward line, `SpaceService` in `LargeTypes.txt`). P5-12m's test fix was merged in (`3883d92e91`).
- **Roslyn token comparison** (base `607eaabd7a` against head; bodies, constructors whole, modifiers, receivers and `_fields` ignored; tool and spec in `evidence/tokcmp-tool` and `evidence/tokencmp_spec.txt`, result in `evidence/tokencmp_result.txt`, all local): 469 identical, 10 different, 30 only at the base, 25 only at the head, 0 missing. Identical: every member that stays on the changed types, the moved `GetPerkLevel`, `GetPerkName`, `GetRacialEquipError`, `CanEquipForceSensitiveWeapon` and `GetWeaponSkill` against their base bodies, and every other member of the changed production files. Different, each a named rewrite: `RegisterAbilitiesToCharacter`, `RegisterCompanionsToItems` and `RegisterCombatWeapons` (the added registrations and aliases); `GetCreatureItemUseError`, `GetCreatureSkillRank`, `GetSkillName`, `ItemService.CanCreatureUseItem` and `TwinPistolEquipmentService.GetSkillTypeByBaseItem` (`Value .` of the `Lazy<>` gone); `CanEquip` (eight `Value .` gone; `_itemRequirement.` and `_item.` are receivers); `ResolveRequirementSkill` (`IsPair(itemType, BaseItem.CompanionPistol)` -> `itemType is BaseItem.Pistol or BaseItem.Sling`). Only at the base: the eight moved `ItemService` members, `SkillService.GetWeaponSkill`, `TwinPistolEquipmentService.ResolveRequirementSkill`, 18 old constructor signatures and the two content `Skill` properties; only at the head: the three `GameServices` properties, 18 new constructor signatures and four content `SkillWeapon` properties.
- **Baselines** (this item's lines only; the rest of the drift is the base's): `DeferredResolution.txt` loses 3 lines (the `Lazy<ISkillService>` of `ItemService` and `TwinPistolEquipmentService`, `ItemService`'s up `Lazy<ITwinPistolEquipmentService>`), `UpwardEdges.txt` 2 (`ItemService.cs`: Items -> Combat 6, Items -> Crafting 3), `DomainCycles.txt` 2 (`Combat <-> Items`, `Crafting <-> Items`); `LargeTypes.txt`: `ItemService` 1386 to 1179; `CrossDomainEdges.txt` drops `Domain/Items -> Domain/Combat` and `Domain/Items -> Domain/Crafting` (its member counts and `EdgesIntoCoreAndPlatform.txt`'s took member-count-only changes, reverted). `DebtReport.md` regenerated: large types 5,308 to 5,101 lines, deferred resolution 9 to 6 parameters, domain cycles 7 to 5 pairs (26 to 22 edges), upward references 24 to 22 lines (38 to 29 members). `ServicesPerType.txt`, `StaticLookups.txt` (regenerated byte-identical at base and head), `LongMethods.txt` and `StaticState.txt` unchanged. `SWLOR.Architecture.Tests` 300 of 300 at the head.
- **Tests.** New: `ItemEquipServiceTests` (22), `ItemRequirementServiceTests` (6, among them `ResolveRequirementSkill_IsTheTwinPistolRulesPairTestForEveryItemRequirementAndPairing`, the map's equivalence test, and a container test), `SkillWeaponServiceTests` (6, the `GetWeaponSkill` cases moved from `SkillServiceTests` and a container test), the `TestItemRequirementService` double (the seams move with their overrides). Re-pointed: `ItemServiceTests` (78 after the moves), `SkillServiceTests`, `SkillTestBase`, `StatServiceDefaultSeamsTests`, the Combat part tests, `PowerGloveEquipmentServiceTests`, `TwinPistolEquipmentServiceTests`, `ExtraHotbarsServiceTests`, `CharacterSheetCombatUpgradeTests`, `CraftMinigameRoutingTests`, `TwinPistolEquipmentTests`, `WeaponDelayServiceTests`, `AppearanceFitsTests`, `ItemServiceReloadTests`, the support doubles and benches (`CharacterCompanionsSource.Skill` lists the new files), `InvertedInterfaceRegistrationTests` (the two port aliases), `ConvertedServiceContainerTests` (the two ports on the allow-list), `FacadeRemovalDataTests` (`[TestCase("Skill")]`, `[TestCase("TwinPistolEquipment")]`), two characterization scenarios and six engine test files (`BareHandedAttackSkill`, `DroidCombatWeapon`, `DroidInventory`, `MigrationDroid`, `PowerGlovePair`, `TwinPistolEquipment`; receivers only). Filters run (one `-m:2` build, `--no-build`, 2 workers; none empty): the map's d2 list, the every-PR guard filters and every other changed test class, 71 filters, 2,897 tests: all pass except six that read `SWLOR_Haks/sw_2da` files absent from this worktree's empty haks folder (`CombatDamageTests` 4, `PowerGloveEquipmentTests` 1, `PlayerNameRecognitionTests` 1). Among them `ItemEquipServiceTests` 22, `ItemRequirementServiceTests` 6, `SkillWeaponServiceTests` 6, `ItemServiceTests` 78, `SkillServiceTests` 23, `TwinPistolEquipmentServiceTests` 25, `TwinPistolEquipmentTests` 66, `EquipmentRestrictionsTests` 61, `ExtraHotbarsServiceTests` 49, `ConvertedService` 1,153, `HandlerRename` 392, `Reload` 148, `InvertedInterfaceRegistration` 29, `FacadeRemovalData` 10, `PlayerMessageAudit` 54. `SWLOR.Game.Server.IntegrationTests` 146 passed and 1 skipped (`PendingMigrations_RunOnTheDumpAndANewBootChangesNothing`, a private dump). A rerun at the branch tip of `ConvertedServiceContainerTests`, `LazyDependencyCycle`, `InvertedInterfaceRegistration`, `GameServicesAllocation`, `FacadeRemovalData`, `ItemEquipServiceTests`, `ItemRequirementServiceTests`, `SkillWeaponServiceTests`, `ItemServiceTests`, `TwinPistolEquipmentServiceTests` and `ExtraHotbarsServiceTests` as one filter: 1,390 of 1,390. The seven mechanical scripts of `MechanicalScripts.txt` in `-Check` mode exit 0. The whole unit suite and the coverage floors are left to the gate.
- **CombatSim** (every scenario of `SWLOR.CombatSim/Scenarios`, `--runs 50 --seed 1`, Markdown and JSON, and the abilities CSV; Release builds at both sides): the 25 files are byte-identical (`evidence/combatsim/`, local).
- **Engine tests** (the map's d2 categories plus `Characterization` and `Composition` as one filter: 199 tests per run; one module pack, one scratch home, Release builds, one Docker slot): host entry base and head, then native entry base and head: 196 passed, 0 failed and 3 skipped on all four runs, with the same outcome for every test by name. The skips are the same on all four: two `HotReloadPlayers` tests (`A droid summoned before a hot reload ...`, `The droid instruction rules register ...`; hot reload is off in these runs) and one `ViewModelTranscript` test (`Droid assembly window publishes ...`; it runs only when the filter names `ViewModelTranscript`). No characterization snapshot changed and no script handler was added. Logs and JSON reports in `evidence/engine/` (local).
- **Hot reload check** (head, `scripts/run-hot-reload-check.sh --reloads 2` from a scratch copy): both applied (pauses 78.6 s and 79.6 s), cache digests 252 of 252 and adopted state and world 87 of 87 in each generation, "Hot reload check passed" (`evidence/engine/hot-reload-head.log`, local). d2 moves no handler or carried state, so the `HotReloadPlayers` run was not needed; the client reload scene (s18) keeps a player with paired Twin Pistols online across two reloads.
- **Client evidence.** Every changed method against a scene; the map's d2 client row first.

  | Changed method | Scene |
  |---|---|
  | `SkillWeaponService.GetWeaponSkill` through the four character sheet content parts and `CombatRatingService`, `CombatQueriesService` | s01, s03, s05: the sheet's weapon rows (Attributes tab) and the accuracy rows (Stats tab) for a vibroblade, bare hands and paired Twin Pistols |
  | `GetWeaponSkill` through `CombatAttackReadyService`, `CombatAttackRollService`, `CombatAttackCriticalRateService`, `CombatWeaponDamageRollService`, `CombatOffHandCycleService` (the pair's off-hand swings), `CombatPointService` (kill XP) | s02, s04, s06: an Outlaw (driver spawn) attacked by a click with each until it dies; the hit chance and the skill the kill XP goes to |
  | `ItemRequirementService.GetCreatureItemUseError` and its seams | s10: three vibroblades with an unmet perk, skill and stat requirement (driver-made), each dragged to the hand |
  | `ResolveRequirementSkill`, `TwinPistolEquipmentService` (`EnsurePair` over the requirement part), `TwinPistolEquipmentValidation` | s05 (the pair equipped, the companion made), s09 |
  | `ItemEquipService.CanEquip` with the `ITwinPistolPairRules` port, `TwinPistolEquipmentErrorsService`, `EquipmentRestrictions` | s07: a shield dragged beside equipped Twin Pistols (refused silently, a swap), then the shield first and the Twin Pistols refused; s08: the companion pistol dragged to the off hand; s09: the legacy Dual Pistol dragged to the main hand beside the companion |
  | `CanEquipForceSensitiveWeapon` | s11: the lightsaber dragged to the hand |
  | `GetRacialEquipError` | s12: the DABE-001 belt dragged to the belt slot; s13: plain armor ordered onto a Droid (departure 4) |
  | `CanEquip` with the `ICraftWindowQuery` port | s14: an Engineering terminal (driver-placed) clicked, Recipes, Show Only Craftable, DHRG-001, Craft Item: the Circuit Assembly window open; a vibroblade dragged to the hand |
  | `PowerGloveEquipmentService` (requirement part) | s15: the Basic Power Glove dragged to the hand: the companion glove made in the off hand |
  | `ExtraHotbarsEquipService` (equip and requirement parts) | s16: extra hotbar 1 (driver: shown), slot 1 picker, Equipment: the Basic Vibroblade LS then the Battlemaster Shield, Assign; the slot clicked: both equipped |
  | `ItemService` (`IRecastDelays`, `CanCreatureUseItem`) | s17: slot 2 picker, Items: the Faultline Capacitor; the slot clicked (used and consumed), a second capacitor (driver), the slot clicked again: the recast message |
  | `GameServices.SkillWeapon`, `.ItemEquip`, `.ItemRequirement`, the registrations and the two aliases | every scene; the driver's `side` line |

  **Client evidence (2026-12-09).** One player stack per side, base `607eaabd7a` then head, never both up, in one Docker slot; the same module, deployed haks and TLK, a copy of Agan Tarn (Human, not Force Sensitive; driver ranks Vibroblade 6, Unarmed 3, Twin Pistol 9, Pistol 2, Engineering 1) in `veles_sewers` at `SEWERS_GATE`, the same items and the same steps in the same order. A driver outside the repository (compiled in through `CustomAfterMicrosoftCommonTargets`, on only with an environment variable; one source at both sides) only set up and read back state: ranks, items (the three requirement vibroblades), spawns, the terminal, the droid and its equip order, the extra hotbar, and read-backs of position, equipment, ranks and the bar. Every equip, window action and attack was a real client click or drag (xdotool in the client container). The `side` line reads `GameServices.ItemEquip=False GameServices.ItemRequirement=False GameServices.SkillWeapon=False` at the base and `True` for all three at the head. Captures (local): `C:/Temp/mr-p59d2/evidence/{base,head}/<side>-<scene>.png`; driver read-outs and client chat in `<side>/logs/`.

  | Scene | Files | Base and head |
  |---|---|---|
  | s01 vibroblade | `s01-inventory`, `-vibroblade-sheet`, `-vibroblade-accuracy-rows` | Main Hand 6 DM, Attack 30, Main-hand Acc. 39, Evasion 29; the sheet tables pixel-identical |
  | s02 vibroblade attack | `s02-vibroblade-attack` | 76% to hit; "You earned Vibroblade skill experience. (525)" |
  | s03 bare hands | `s03-barehands-sheet`, `-accuracy-rows` | Main Hand -, Atk Delay 1.75s, Attack 8, Main-hand Acc. 8; pixel-identical |
  | s04 bare-hands attack | `s04-barehands-attack` | 60% to hit; Unarmed experience 788 |
  | s05 Twin Pistols | `s05-twinpistols-equipped`, `-sheet`, `-accuracy-rows` | the pair and its off-hand companion; Main Hand 5 DM, Off Hand 5 DM, Atk Delay 4.83s, Attack 45, both accuracies 47; pixel-identical |
  | s06 Twin Pistols attack | `s06-twinpistols-attack` | 70% to hit; Twin Pistol experience 131 |
  | s07 off hand and pair | `s07-offhand-beside-twinpistols`, `-twinpistols-refused-beside-offhand` | the shield swap refused silently; "Twin Pistols require both hands. Unequip your off-hand item first." |
  | s08 companion by hand | `s08-companion-pistol-by-hand` | "The off-hand pistol is created automatically by equipping a Twin Pistols item." |
  | s09 legacy pistol | `s09-legacy-pistol-with-companion` | "Legacy pistols cannot be paired with a companion pistol." |
  | s10 requirements | `s10-requirement-perk`, `-skill`, `-stat` | "This item requires 'Crushing Mastery' level 1 to use.", "... Vibroblade rank 30 ...", "... Might 99 ..." |
  | s11 lightsaber | `s11-lightsaber-non-force` | "Only Force Sensitive characters may equip that item." |
  | s12, s13 racial | `s12-droid-belt-on-human`, `s13-plain-armor-on-droid` | "This item may only be equipped by Droids."; "Droids may not equip that item." (the droid's chest stays empty) |
  | s14 crafting | `s14-crafting-window-refusal`, `-refusal-chat` | "Items cannot be equipped while crafting." with the Circuit Assembly window open |
  | s15 Power Glove | `s15-powerglove-pair-equipped` | Basic Power Glove and "Basic Power Glove (Other Hand)" |
  | s16 extra hotbar | `s16-xbar-assigned`, `-xbar-equip` | `xbarstate` `0:equip b_longsword/bm_shield`; both equipped |
  | s17 recast | `s17-recast-first-use`, `-second-use` | "The faultline capacitor overcharges your reserves."; "This item can be used in N minutes, M seconds." (3:38 at the base, 4:24 at the head: the second use came 82 s and 36 s after the first, of a 5 minute recast) |
  | s18 reload (head) | `s18-reload-before-sheet`, `-reload1-sheet`, `-reload2-sheet` | Twin Pistols paired, then two hot reloads with `SWLOR.CLI --reload` (both `Applied`, pauses 91.3 s and 97.8 s; the client stayed connected): after each the driver reads the pair and its companion in the hands and the reopened sheet shows the same Twin Pistols values as before (5 DM, 5 DM, 4.83s, Attack 45, both accuracies 47, Evasion 35) |

  Differences between the two sides: none in the compared values (sheet tables, hit chances, experience, refusal lines, driver read-outs). The steps differ where the base needed attempts the head skipped: the first base stack was stopped by the daily 10:00 UTC restart after s01 and a second base stack replayed every step from the start (both runs' logs kept); at the base two terminal placements in front of the player gave no Recipes window, and the third, behind the player, opened it on the first click, which the head used directly; at the head a click meant to step aside landed on the sewer ladder and moved the player to `veles_exterior`, and a driver jump returned to `SEWERS_GATE` before s07. Live reload: the CLI needs the server's `dotnet/` and `reload/` under one `--server-home`, and the live stack mounts its `dotnet/` over the home's, so a scratch folder with two junctions to the run's folders served as the home.

### P5-9d3 as built (2026-12-09)

The item use part. Base `2fb679bee0` (the P5-9d2 record); the branch then took `origin/claude/mr-p5-9d2` when it moved (16 commits, the feature merge and the P5-6d1 and P5-6d2 space parts), so the head is that merge. `ItemService.cs` goes from 1,179 to 851 lines and `IItemService.cs` from 271 to 257; `ItemUseService.cs` is 379 lines and `IItemUseService.cs` 29. `ItemService` now holds 3 services (`ICombatRecording`, `ITwinPistolPairQuery`, `IItemRequirementService`); `ItemUseService` holds 4 (Activity, `IRecastDelays`, `ICombatRecording`, `IItemService`).

- **Code.** `ItemUseService` (part `ItemUse`) holds `UseItem`, `EnsureAcquiredItemActivation`, `EnsureInventoryItemActivations`, the private activation repair (`EnsureItemAndContentsActivations`, `EnsureItemActivation`), `QuiesceForReload` (a reload hook on the class only, not on the interface) with its `protected virtual StopTimingBarForReload`, `Load2DACache` with the `_items` and `_2daCache` state, and the `protected virtual GetItemListDefinitionTypes` seam. `CacheItemDefinitions` is a new `Rerun` handler on `mod_cache_bef` (body `Load2DACache();`) that stands just before `ItemService.CacheData`, which now loads only the two ability mappings; `Service.Item.CacheData` is a split master handler. `UseItem` is cut as the map says: the local `CheckPosition` function is a private method and the `DelayCommand` closure body is `CompleteItemUse`; `CanCreatureUseItem(` became `_item.CanCreatureUseItem(`. `MappingOnlyItemService` is deleted, `ItemInternals` resolves `IItemUseService`, `ItemServiceReloadTests` is `ItemUseServiceReloadTests`.
- **Departures from the map.** None in the code. Two notes: `LargeTypes.txt` loses the `ItemService` line (1,179 lines) and `LongMethods.txt` the `ItemService.UseItem` line (189 lines), as the map says; `StaticLookups.txt` moves the `using static GameServices` uses with the tests (`ItemServiceTests.cs` 6 to 5, the new `ItemUseServiceTests.cs` 4).
- **Roslyn token comparison** (base `2fb679bee0` against the head; bodies, constructors whole, modifiers, receivers and `_fields` ignored; tool and spec in `evidence/tokcmp-tool` and `evidence/tokencmp_spec.txt`, result `evidence/tokencmp_result.txt`, all local): `Load2DACache` (237 tokens), `GetItemListDefinitionTypes`, `EnsureAcquiredItemActivation`, `QuiesceForReload`, `StopTimingBarForReload`, `EnsureInventoryItemActivations`, `EnsureItemAndContentsActivations`, `EnsureItemActivation`, `_items` and `_2daCache` identical; the local `CheckPosition` function (92 tokens) and the `DelayCommand` closure (232 tokens) are identical to `CheckPosition` and `CompleteItemUse`; `UseItem` differs only by the cut pieces, the `CompleteItemUse(...)` call and `_item.`. Every other member of the three changed files is identical except the one-line registration, the `ItemUse` property (head only), `ItemService` constructor and `CacheData` (its `Load2DACache();` is the `CacheItemDefinitions` body). The tool's generic loop also lists the two cut pieces as missing (they are found by the dedicated LOCAL and CLOSURE lines): 75 identical, 5 different, 2 missing (those), 10 only at the base, 2 only at the head.
- **Call transcript.** `ItemUseServiceTests.UseItem_MakesTheSameCallsInTheSameOrderAsBeforeTheSplit` pins the 139-line transcript of every engine and service call of six `UseItem` scenarios (item use, position check, delayed completion, recast refusal, busy, target too far); it was recorded at the base and is identical at the head.
- **Tests.** New: `ItemUseServiceTests` (31, the activation, `UseItem` and cache tests moved from `ItemServiceTests` with their names, plus the transcript test, `CacheItemDefinitions_FillsTheDefinitionsAndTheBaseItemTable`, `CacheData_FillsOnlyTheMappingsAndLeavesTheDefinitionsToTheUsePart` and the manifest test that the use part owns its four handlers). `ItemServiceTests` 53, `ItemUseServiceReloadTests` 1. Ran after the merge: `ItemUseService` 31, `ItemServiceTests` 53, `WeaponDelayServiceTests` 25, `InvertedInterfaceRegistration` 29, `LazyDependencyCycle` 4, `ConvertedService` 1,180, `ScriptHandler` 41, `BootHandler` 18, `PlayerSessionClassification` 4, `HandlerRename` 401, `Reload` 151, `StaticHelperSource` 47, `PlayerMessageAudit` 54, `ClockSeam` 16, `SplitBootHandlerTests` 4, `FacadeRemovalData` 10, all passing, and `PowerGloveEquipmentTests` 39 of 40: `CompanionNativeDataHasNoDamageArmorValueWeightOrProperties` reads `SWLOR_Haks/sw_2da/baseitems.2da`, which this worktree does not have (the submodule is empty). `SWLOR.Architecture.Tests` 300 of 300 with the snapshots regenerated; the edge baselines (`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`) changed by member counts only and were reverted. The seven mechanical scripts pass in `-Check` mode with nothing to change.
- **Engine tests** (`ItemActivation|Characterization|Composition`: 47 tests per run, one scratch home with the deployed haks and module, Release builds, one Docker slot): host and native entry, base and head: 47 passed, 0 failed, 0 skipped on all four runs with the same outcome for every test by name (`evidence/engine/`, local).
- **Hot reload check** (head, before the merge, `scripts/run-hot-reload-check.sh --reloads 2`): both applied (pauses 95.6 s and 117.5 s), cache digests 252 of 252 and adopted state and world 87 of 87 in each generation, "Hot reload check passed". `--engine-filter HotReloadPlayers --reloads 2`: each generation ran 16 of 17 tests; the one failure is `An applied status effect is found by key and by type, and the catalog holds this build's key table and factory, across hot reloads` (71 keys against 74), which reads the status effect catalog and no item code; it was not run at the base, so it is not shown to predate this item.
- **Client evidence** (2026-12-09). One player stack per side, base then head, never both up, in one Docker slot; the same module and deployed haks, a copy of Agan Tarn at the `SEWERS_GATE` of `veles_sewers`, real clicks (a double click on the inventory icon, a click on the target, a click on the ground) through `tools/NwnLiveClient.py` and the driver below. A driver outside the repository (compiled in through `CustomAfterMicrosoftCommonTargets`, on only with an environment variable, naming no member of the use part, so one source compiles at both sides) defines three item definitions (a slow self item, a targeted item and a location item), a 240 second self item, and sets up state and reads it back; the item uses are all client clicks. The head scene set was captured with an earlier build of the same driver (without the 240 second item), the head reload scene with the final one; the driver's `side` line shows `GameServices.ItemUse` False at the base and True at the head.

  | Scene | Files (`evidence/base`, `evidence/head`) | Base and head |
  |---|---|---|
  | s01 scripted item | `s01-timing-bar`, `s01-effect` | the timing bar, then "P59D3: the slow item took effect." |
  | s02 busy | `s02-busy` | "You are busy." |
  | s03 target too far | `s03-cursor`, `s03-target-too-far` | "Your target is too far away." |
  | s04 location too far | `s04-location-too-far` | "That location is too far away." |
  | s05 requirement | `s05-requirement` | "You do not meet the requirements to use this item." |
  | s06 recast | `s06-recast` | "The faultline capacitor overcharges your reserves."; then "This item can be used in 4 minutes, 50 seconds (4:51 at the base)." |
  | s07 last charge | `s07-cursor`, `s07-last-charge` | the effect on the civilian, then "Lost Item: Faultline Capacitor" |
  | s08 move | `s08-move-interrupt` | "You move and interrupt your action." |
  | bag acquire | `b1-acquire-bag`, `bag-acquire.txt` | an item with its cast spell stripped, handed over inside a bag: it holds `CastSpell:335` on arrival |
  | login repair | `login-before.txt`, `login-after.txt` | a bagged item stripped (`props=none`), a kick and a new login: `CastSpell:329` is back |
  | reload during a use | `r1-long-bar`, `r2-after-reload`, `r3-next-use-effect`, `reload-cli.txt` | the 240 second bar, a hot reload (`Applied`, pauses 68.4 s at the base and 67.4 s at the head), then busy 0/0, no bar, and the next use takes effect |

  No difference between the two sides in the chat lines, the refusal texts or the driver read-outs. The cleanup report of each side's last stack is `cleanup.json` in its folder.
