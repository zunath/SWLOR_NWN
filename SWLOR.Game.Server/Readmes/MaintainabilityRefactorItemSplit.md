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
| 1341-1442 | `BuildItemPropertyString`, `BuildItemPropertyList` (2), `BuildSingleItemPropertyString` (private) | - | `DMObjectDetailsService`, `ItemTrashService`, `CraftService`, `ExamineItemPayload`, `ResearchViewModel`; `T` 3 | `ItemDisplayService` | d1 |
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
| P5-9d4 | `ItemInventoryService`; close-out (this guide's Progress, the README line, stale comments naming `ItemService` for moved members) | 195 | 11 logic and 21 content holders, `ItemUseService.cs`, about 12 test files, 13 engine test files | d3; P5-12e and P5-12i1 (`BeastEventService.cs`, `NwnCraftSessionWorld.cs`, `QuestService.cs`); not beside P5-12i2, P5-12k (`DroidInventoryService.cs`) or a P5-6 PR that edits `ShipManagementViewModel.cs` |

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
| `Service/Item.cs`: icons, `IsEconomyRestricted` (2), `IsEconomyRestrictedName`, property text, `IsLegacyItem` | `ItemDisplayService` | d1 |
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

None yet. Each PR adds an "as built" section here.
