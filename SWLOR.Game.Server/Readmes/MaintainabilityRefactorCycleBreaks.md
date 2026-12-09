# Maintainability Refactor: Cycle Breaks (P5-15c map)

The plan for the logic half of P5-15 in [MaintainabilityRefactorPhase5.md](MaintainabilityRefactorPhase5.md) ("Break the remaining domain cycles
and the construction cycles; guards: no two-way pair, the domain order, no deferred resolution"): the rows P5-15d1 to P5-15d4, which remove the
`Lazy<>` constructor parameters left in `DeferredResolution.txt`, the logic rows of `UpwardEdges.txt` and `DomainCycles.txt`, and the
`ConversationService` row of `LogicToContent.txt`. P5-15a and P5-15b (the [domain order](MaintainabilityRefactorDomainOrder.md), Appendix C and
section "P5-15b") are the precedent: ports owned by the lower domain, boot-registered listeners, no new upward edge. P5-15e (the content rows) and
P5-15f (the final guards) are summarised in "Guards". Status lives in [MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md) (row
P5-15). The format follows the [UsePerkFeat map](MaintainabilityRefactorUsePerkFeatSplit.md). This file goes away at cutover.

Measured on `feature/maintainability-refactor` at `aab2b54b2a` (2026-12-06, after the 2026-12-06 master sync of `52f110b62a`) with `wc -l`,
Grep, the Phase 5 baselines (`DeferredResolution.txt`, `UpwardEdges.txt`, `DomainCycles.txt`, `LogicToContent.txt`, `ServicesPerType.txt`,
`LargeTypes.txt`, `StaticLookups.txt`, `StaticState.txt`, `DebtReport.md`) and the root ones (`CrossDomainEdges.txt`, `EdgesIntoCoreAndPlatform.txt`),
the handler manifest and its snapshots, a name search of every project for callers and source readers, and a scan of the container's constructor
graph (`ServiceRegistrations`, `ContentRegistrations` and `NativeSinkRegistrations` with their aliases; plain parameters and `IEnumerable<T>`
resolved to their registrations, `Lazy<>` left out). With every part and edge of this map added, and the edges P5-9d2, P5-9d4 and P5-12m plan, the
scan finds no construction cycle and no `Lazy<>` parameter left; each row added alone finds no cycle and frees no other `Lazy<>`, except where
"Cycles" says so; with its step left out, each loop of "Cycles" appears. In-flight heads read: P5-12i1 `90bd1e181e`, P5-12s `a52d60ec2c`, the Item
map `origin/claude/mr-p5-9d`. No measurement needs a build. Service counts and site lines are at the base; each PR re-measures.

## Decisions

Settled under the refactor's standing rules (the owner delegated maintainability decisions). Change only on a finding in review.

- **D1. Each loop breaks at one edge, by a supply rule, and never by `Lazy`, `Func`, a late lookup or a new upward edge** (domain order section 4,
  supply rules). A query that needs a value splits (rule 2: Stealth, DM presence, names); a notification goes through a boot-registered list
  (rule 3: the restore riders, the resource recording, the list refresh); a value boot computes is pushed into the lower owner (rule 1: the area
  instance templates); a caller that already holds the value passes it (the quest table, the `statReader` argument of
  `IResourceRestoredListener` as precedent).
- **D2. Rule 3 takes the relay form.** The lower domain's port keeps its name and members. Its alias moves from the higher service to a new part
  of the lower domain that keeps a `[ReloadState(ReloadStateKind.Runtime)]` list, forwards each call to every listener in order, and throws when
  the list is empty (the P5-5d precedent). The higher service registers itself in a `[BootPhase(BootReload.Rerun)]` handler of `mod_cache_bef` or
  `mod_cache_aft`. The publishers keep their code: only the alias line changes.
- **D3. Every port belongs to the lower domain of its edge** ("Homes and ports"). The inventory's "UI-owned window port" for `ConversationService`
  is corrected to a Foundation-owned port with a content implementer: UI is above Foundation, so a UI port would keep the edge.
- **D4. A PR removes every `Lazy<>` its change frees.** `LazyDependencyCycleTests` fails on a `Lazy<>` that closes no loop, so the four lazies
  the restore relay frees (`StatusEffectCombatEventService`, `StatusEffectDurationService`, `MimicryService`, `ResistanceService`) go in one PR
  (P5-15d1a), and the inventory's d2 keeps only the ports.
- **D5. Rows split where the waits differ** (the inventory's d1 to d4, measured): d1 into d1a (restore relay), d1b (Stealth) and d1c (recorder);
  d2 into d2a (type move) and d2b (ports); d3 into d3a (DM), d3b (names), d3c (list), d3d (quest) and d3e (area); d4 into d4a (settings) and d4b
  (conversation). One PR per row.
- **D6. Members keep their names and their callers' text.** A moved body leaves a one-line forward where code outside the PR calls it; call sites,
  test seams and source needles change only where "Named rewrites" says. Source readers add the part files.
- **D7. New services follow the converted-service rules**: an interface, an instance class, a `GameServices` property, `ConvertedServices.json`
  and `DomainMap.json` entries, and registered `Domain.*` ports appended to the `notServices` list of `ConvertedServiceContainerTests`.
- **D8. Order D4** (inventory decision D4): P5-15c and d1 to d4 run before P5-14 as their waits merge; P5-15e and f stay after P5-14 C10.

## What the code is

### Baseline lines the d rows remove

| Baseline line (count) | Row |
|---|---|
| `DeferredResolution`: `MimicryService.cs -> Character (down)` 1, `ResistanceService.cs -> Character (down)` 1, `StatusEffectCombatEventService.cs -> Character (inside)` 1, `StatusEffectDurationService.cs -> Character (inside)` 1 | d1a |
| `DeferredResolution`: `StealthService.cs -> Character (down)` 4 | d1b |
| `DeferredResolution`: `CombatRecorderService.cs -> Character (down)` 1, `CombatRecorderService.cs -> Combat (inside)` 1 | d1c |
| `UpwardEdges`: `CombatAbilityCostEffectsService.cs: Combat -> Abilities` 1, `CombatAbilityOffenseEffectsService.cs` 1, `CombatResourcesService.cs` 1 | d2a |
| `UpwardEdges`: `RecastService.cs: Combat -> Abilities` 4, `ResistanceService.cs: Combat -> Abilities` 3; `DomainCycles`: `Abilities <-> Combat` 2 | d2b |
| `DeferredResolution`: `DMPresenceService.cs -> Administration (inside)` 1, `DMPresenceService.cs -> UI (down)` 1 | d3a |
| `DeferredResolution`: `PlayerDescriptorService.cs -> Character (inside)` 1, `PlayerNameService.cs -> Character (inside)` 2 | d3b |
| `DeferredResolution`: `PlayerListService.cs -> Character (down)` 2, `PlayerListService.cs -> World (down)` 1 | d3c |
| `DeferredResolution`: `QuestEncounterService.cs -> Quests (inside)` 1 | d3d |
| `DeferredResolution`: `AreaService.cs -> World (inside)` 1 | d3e |
| `UpwardEdges`: `ApplicationSettings.cs: Platform -> Character` 1; `DomainCycles`: `Character <-> Platform` 5 | d4a |
| `UpwardEdges`: `ConversationService.cs: Foundation -> UI` 6; `LogicToContent`: `ConversationService.cs -> Feature/GuiDefinition` 2; `DomainCycles`: `Foundation <-> UI` 4 | d4b |

Totals: 15 `DeferredResolution` lines (20 parameters), 7 `UpwardEdges` logic rows (17 members; the inventory's D4 said 15, its d2 and d4 rows say
10 and 7), 3 `DomainCycles` logic rows, 1 `LogicToContent` row. `DebtReport.md` confirms the three pairs: Combat -> Abilities has 10 members (all
in d2a and d2b), Platform -> Character 1, Foundation -> UI 6 (all in `ConversationService`; Grep finds no other `Domain.UI` or `GuiDefinition`
name in `Domain/Foundation`).

### Lines that stay with other items

`DeferredResolution`: `TwinPistolEquipmentService.cs -> Character` and both `ItemService.cs` lines (P5-9d2); `PlayerListService.cs -> Space (down)`
1 (P5-6d2; d3c removes it if P5-6d2 leaves it, "Cycles"). `UpwardEdges`: `EquipmentPredicates` (P5-12o), the two `ItemService` rows (the Item
map), `GuildTaskXpReward` and `QuestRewards` (P5-12i1), `StructureChangedAction` (P5-12p), and the 21 content rows (P5-15e). `DomainCycles`:
`Combat <-> Items` (P5-12o with P5-9d2), `Crafting <-> Items` (P5-9d2), `Economy <-> Quests` (P5-12i1), `Space <-> World` (P5-12p), the four content
pairs (P5-15e). `LogicToContent`: the `UsePerkFeat` lines (P5-16u6) and the `StatusEffectDefinition` lines (P5-16v3).

### Sites

Lines at `aab2b54b2a`. "Seam" is a `protected virtual` one-liner that reads the lazy.

- **d1a.** `StatusEffectCombatEventService.cs` (279 lines): field 25, constructor 29, seam 275. `StatusEffectDurationService.cs` (418): field 22,
  constructor 30, seam 414. `MimicryService.cs` (270): field 53, constructor 59, seam 268. `ResistanceService.cs` (327): field 35, constructor 38,
  seams 312, 314, 316. `ResourceRestoredEffectsService.cs` constructor 15. `ServiceRegistrations.cs` 341 (`IResourceRestoredListener` alias).
  `StatService.cs` (998 lines) is not edited: its calls at 994 and 996 keep `IResourceRestoredListener`.
- **d1b.** `StealthService.cs` (906): `HasGrantedStealth` 398, `IsConcealed` 564, `IsInvisible` 573, `IsHiddenByInvisibility` 584, private
  `HasEffect` 590, `IsStealthDetectionBlocked` 662, seams `GetStealthDetectionBlockedAdjustment` 827-828 and `MayHaveScriptType` 903-904; lazy fields
  57-59 and 61, constructor 63-77; `.Value` lines 822, 825, 828 (stat), 831, 834, 840, 843 (status effect), 837 (application), 876, 879, 882
  (espionage); internal callers 419 (`HasGrantedStealth`), 518 (`IsHiddenByInvisibility`), 617 (`IsStealthDetectionBlocked`); the private const
  `GrantedStealthVariable` 27 (used at 296, 340, 383, 400, 413). `ServiceRegistrations.cs` 345 (`IEspionageStealthQuery`), 347 (`IConcealmentQuery`).
  The holders keep their parameters: `MessagingService` and `EspionageInfiltrationService` reach the parts through the moved aliases, and the
  `IStealthService` holders (`AbilityCastPresentation` 140, `AbilityImpactRun` 66, `AbilityImpactVisual` 48, `LightsaberAudio` 48 and 128,
  `HoloCom` 46, `AIAttackResume` 78) are on no loop once the parts exist (measured; no holder swap). The `IPlayerFeedbackService` edge of
  `StatService` (48, 60; calls 342, 451) that the inventory lists closes only through `MessagingService -> StealthService`, which d1b cuts; it
  stays.
- **d1c.** `StatService.cs`: field 47 and constructor parameter 59 (`ICharacterRecording`); calls 334-335, 358-359, 443-444, 467-468 keep their
  text. `CombatRecorderService.cs` (900): fields 49 (`Lazy<IStatService>`), 50 (`Lazy<ICombatQueriesService>`), constructor 53 (8 services), seams
  881 (queries), 883, 885, 887, 889 (stat). `ICombatRecorderService.cs` 17. `ICharacterRecording` keeps its other holders (`CreatureStatService`,
  `StatusEffectDurationService`, `CombatDeflectionReactionService`) and its alias line 296.
- **d2a.** `AbilityRequirementFP.cs` and `AbilityRequirementStamina.cs` (`Domain/Abilities`, data types implementing Character's
  `IAbilityActivationRequirement`). 52 files name them (130 occurrences): 9 in `SWLOR.Game.Server` (`AbilityBuilder`, `AbilityRequirementCheckService`,
  the two files, the three Combat files, `PerkDetailText`, `TechniquesViewModel`, `TlkOverrides`), `SWLOR.CombatSim/Data/AbilityCatalog.cs` 122, 123,
  162, 163, 1 characterization file, 10 engine test files, 31 unit test files (`StaticHelperSource` among them). The Combat files (cost 128, offense 153,
  resources 541) and `AbilityCatalog.cs` already have `using SWLOR.Game.Server.Domain.Character`.
- **d2b.** `RecastService.cs`: field 26, constructor 28, calls 142, 196, 204, 209 (`_cooldownVisual.`). `ResistanceService.cs`: field 34,
  constructor 38, call 241 (`_mimicry.GetResistanceBonus(creature, type)`). `IAbilityCooldownVisualService.cs` (its declaration),
  `IMimicryService.cs` 17 (declaration; `GetResistanceBonus` is 29).
- **d3a.** `DMPresenceService.cs` (313): lazy fields 22-23, constructor 27 (3 services); `.Value` lines 144 (object search), 251, 254, 258, 259, 270,
  271, 274, 275, 305, 309 (GUI); `GetDM` 204, `GetControlledCreature` 209, `IsControlledByDM` 220, `ToggleWindow` 241, `GetShownOn` 280, private
  `GetWindowTargets` 290; the carried `_windowTargets` 38 and its writes 261, 277. `DMObjectSearchService.cs` field 27, constructor 29, call 45.
  `GuiService.cs` (973): the `GuiPanel.PlayerList` branch of `ReplaceNWNGuis` 640-646 (DM test 642, DM toggle 643), `GetShownOn` 689, 713.
  `IDMWindowPresence.cs` (`ToggleWindow` leaves it). `ServiceRegistrations.cs` 159.
- **d3b.** `DisguiseService.cs` (884, 9 services): `IdentityKeyPrefix` 24, `BuildIdentityKey` 87, `IsDisguiseIdentityKey` 92, `GetIdentityKey` 98,
  `GetDisplayDescriptor` 106-114, `ShouldScrambleAccountName` 116, `GetActiveDisguise` 127 and 140 (through 158); its own calls 359, 617.
  `PlayerDescriptorService.cs` (334, 5 services, constructor 34): `SetUnknownDisplayName` 100-121, `_playerName.SanitizeKnownName` 109, 134, 164,
  180, 319, the lazy seam 329-331. `PlayerNameService.cs` (447): lazy fields 36-37, constructor 39-46, call 83, seams 408, 414, 420, 426, 432, 438,
  444, `SanitizeKnownName` 200-224. `CharacterSocialChatCommand.cs` 228 (`/name` on oneself).
- **d3c.** `PlayerListService.cs` (505, 9 services): lazy fields 35, 37, 39, 44, constructor 46-55; `.Value` lines 74, 86, 133, 134 (disguise), 119
  (name override), 469, 478 (HoloCom), 468, 477 (Space). `ServiceRegistrations.cs` 526. Publishers through `IPlayerListRefresh`:
  `PlayerKnownNameService` 113, 174; `PlayerNameOverrideService` 258, 264; `HoloComService` 169, 317, 455, 570.
- **d3d.** `QuestEncounterService.cs`: field 47, constructor 49 (5 services), assignment 55, public `ProgressKillCredit` 170, its call 176, private
  `ProgressKillCredit` 242, the lazy read 262 (`_quest.Value.GetQuestById(questId)`; 265 at P5-12i1's head). `IQuestEncounterService.cs` 35.
  `QuestService.cs` 527 (the one caller).
- **d3e.** `AreaService.cs` (177): field 17, constructor 26, assignment 29, `RemoveInstancesFromCache` 72-83 (the read at 78).
  `PropertyCatalogService.cs`: `CacheData` 46, `GetAllInstanceAreaResrefs` 287.
- **d4a.** `ApplicationSettings.cs`: `using SWLOR.Game.Server.Domain.Character` 4; defaults read at 80, 82, 84, 86, 89. `OOCAllowance.cs` 12-15 (its four setting default
  constants) and `OOCDetectionLoader.cs` 13 (its default path constant). P5-12s does not edit `ApplicationSettings.cs` (its head and its map row's file list).
- **d4b.** `ConversationService.cs` (513): usings 7-9, field 32, constructor 39 (2 services), window opens 300-301 and 441-442, seams
  `FindOpenSession` 455-461, `DetachWindowForReload` 464-467, `TogglePlayerWindow` 473-476 (its signature names `GuiPayloadBase`),
  `ClosePlayerWindow` 481-484.

## Homes and ports

### Parts

| Part (domain) | Interface | Services | Members | Row |
|---|---|---:|---|---|
| `StatRestoreListenersService` (Character) | `IStatRestoreListenersService : IResourceRestoredListener` | 0 | `ApplyFPRestoredEffects`, `ApplyStaminaRestoredEffects` (forward to each listener), `RegisterResourceRestoredListener`; the list | d1a |
| `StealthConcealmentService` (Combat) | `IStealthConcealmentService : IConcealmentQuery` | 0 | `IsConcealed`, `IsInvisible`, `IsHiddenByInvisibility`, private `HasEffect`, seam `MayHaveScriptType` | d1b |
| `StealthEspionageQueryService` (Combat) | `IStealthEspionageQueryService : IEspionageStealthQuery` | 1 (`IStatService`) | `HasGrantedStealth`, `IsStealthDetectionBlocked`, seam `GetStealthDetectionBlockedAdjustment` | d1b |
| `StatResourceRecordingService` (Character) | `IStatResourceRecordingService` | 1 (`ICombatRecordingState`) | `IsRecording` (from the session state), `RecordResourceChange`, `RecordResourceReduction` (forward to each listener), `Register`; the list | d1c |
| `DMPresenceControlService` (Administration) | `IDMPresenceControlService : IDMWindowPresence` | 0 | `GetDM`, `GetControlledCreature`, `IsControlledByDM`, `GetShownOn`, `GetWindowTargets`, `SetWindowTarget`; `_windowTargets` | d3a |
| `DisguiseIdentityService` (Character) | `IDisguiseIdentityService` | 1 (`IDBService`) | `BuildIdentityKey`, `IsDisguiseIdentityKey`, `GetIdentityKey`, both `GetActiveDisguise`, `ShouldScrambleAccountName` | d3b |
| `PlayerDescriptorEditService` (Character) | `IPlayerDescriptorEditService` | 4 (`IDBService`, `IPlayerKnownNameService`, `IPlayerNameOverrideService`, `IDisguiseIdentityService`) | `SetUnknownDisplayName` | d3b |
| `PlayerNameRules` (Character, static, the `ConcealmentRules` form) | - | - | `SanitizeKnownName` | d3b |
| `PlayerNameListRefreshService` (Character) | `IPlayerNameListRefreshService : IPlayerListRefresh` | 0 | `QueueRefresh` (forwards to each listener), `RegisterPlayerListRefresh`; the list | d3c |
| `RoleplayXPSettingDefaults` (Platform, `Core`, static) | - | - | the five constants `ApplicationSettings` reads | d4a |

Names avoid the classifier traps: no Character type starts with `StatRecord` (`StatRecordService` exists) or `PlayerList` (Social's service). Each
part ties to the service it came from or serves (`StealthService`, `DMPresenceService`, `DisguiseService`, `PlayerNameService`, `StatService`).

### Ports and listeners

| Port | Owner (lower domain) | Implementer | Registration | Consumers | Row |
|---|---|---|---|---|---|
| `IResourceRestoredListener` (exists) | Character | `ResourceRestoredEffectsService` (Combat), through the relay | alias 341 to the relay; `ResourceRestoredEffectsService.RegisterResourceRestoredListener` (Rerun, `mod_cache_bef`) | `StatService` 994, 996 | d1a |
| `IConcealmentQuery` (exists) | Foundation | `StealthConcealmentService` | alias 347 to the part | `MessagingService` and the other holders | d1b |
| `IEspionageStealthQuery` (exists) | Character | `StealthEspionageQueryService` | alias 345 to the part | `EspionageInfiltrationService` | d1b |
| `IStatResourceRecordingService` (new) | Character (Stat) | `StatResourceRecordingService` | constructor registration of the part | `StatService` (the 8 calls) | d1c |
| `IStatResourceRecordingListener` (new; `RecordResourceChange`, `RecordResourceReduction`) | Character (Stat) | `CombatRecorderService` (`ICombatRecorderService` extends it) | `CombatRecorderService.RegisterResourceRecordingListener` (Rerun, `mod_cache_bef`); not in the container | the part | d1c |
| `IRecastDelayDisplay` (new; `ApplyRecastDelay`, `RefreshRecastDelay`, `ClearRecastDelay`, the signatures of `IAbilityCooldownVisualService`) | Combat | `AbilityCooldownVisualService` (Abilities; its interface extends the port) | appended alias to `IAbilityCooldownVisualService` | `RecastService` | d2b |
| `IMimicryResistanceQuery` (new; `int GetResistanceBonus(uint creature, ResistanceType resistance)`, `ResistanceType` is Foundation's) | Combat | `MimicryService` (Abilities; `IMimicryService` extends it) | appended alias to `IMimicryService` | `ResistanceService` | d2b |
| `IDMWindowPresence` (exists, loses `ToggleWindow`) | UI | `DMPresenceControlService` | alias 159 to the part | `GuiService` 642, 689, 713 | d3a |
| `IPlayerListRefresh` (exists) | Character | `PlayerListService` (Social), through the relay | alias 526 to the relay; `PlayerListService.RegisterPlayerListRefresh` (Rerun, `mod_cache_aft`) | the three publishers | d3c |
| `IConversationWindow` (new; `FindOpenSession(player)`, `Open(player, IConversationSession, tetherObject, uiTarget)`; the session parameter is the `IConversationSession` contract so the `ConversationMenuSession` that `ConversationMenuService.Start` passes still opens, `Close(player, uiTarget)`, `DetachForReload(player)`) | Foundation | `Feature/GuiDefinition/ConversationWindowOpener` (content; takes `IGuiService`, builds `ConversationPayload`, reads `ConversationViewModel`) | appended `ServiceRegistrations` line (the `IExamineItemWindowOpener` line 65 precedent) | `ConversationService` | d4b |

No new boot list for d1b, d2, d3a, d3b, d3d, d3e or d4: those are queries (rule 2), a push (rule 1) or a method argument.

## Dependencies

### Cycles

Each loop, the edge on each step (the parameter type), and how it breaks. "Frees" lists the lazies that become plain in the same PR (D4).

| Lazy (row) | Loop | Break |
|---|---|---|
| `StatusEffectCombatEventService`, `StatusEffectDurationService`, `MimicryService`, `ResistanceService` -> `IStatService` (d1a) | `StatService -[IResourceRestoredListener]-> ResourceRestoredEffectsService -[IStatusEffectApplicationService]-> StatusEffectApplicationService ->` the two status effect parts (`-[IStatusResistance]-> ResistanceService -[IMimicryService]-> MimicryService`) | the alias moves to the relay (0 services): `StatService` no longer reaches Combat at construction. Frees all four |
| `StealthService` -> `IStatService`, `IStatusEffectService`, `IStatusEffectApplicationService`, `IEspionageInfiltrationService` (d1b) | `StatService -[IPlayerFeedbackService]-> PlayerFeedbackService -> MessagingService -[IConcealmentQuery]-> StealthService`; `EspionageInfiltrationService -[IEspionageStealthQuery]-> StealthService` | the two aliases move to the parts; the concealment part takes nothing, the espionage part only `IStatService`. Frees all four |
| `CombatRecorderService` -> `IStatService` (d1c) | `StatService -[ICharacterRecording]-> CombatRecorderService` | `StatService` takes the Stat-owned recording part, which takes only the Platform session state; the recorder registers as its listener. Needs d1a (`StatService -> ResourceRestoredEffects -> ... -> StatusEffectDurationService -[ICharacterRecording]-> CombatRecorderService` closes otherwise) and P5-9d2 (`StatService -> SkillService -> TwinPistolEquipmentService -> ItemService -> CombatRecorderService` closes otherwise) |
| `CombatRecorderService` -> `ICombatQueriesService` (d1c) | `CombatQueriesService -[IStatService]-> StatService -[ICharacterRecording]-> CombatRecorderService`; `CombatQueriesService -> ItemService -[ICombatRecorderService]-> CombatRecorderService` | the Stat step goes with d1c; the Item step goes with P5-9d4 (`ItemUseService` and `ItemInventoryService` take the recorder, `ItemService` does not). Frees when both have merged: whichever of d1c and P5-9d4 merges second must carry it ("Order") |
| `DMPresenceService` -> `IDMObjectSearchService` (d3a) | `DMObjectSearchService -[IDMPresenceService]-> DMPresenceService` | `DMObjectSearchService` takes the control part (it calls only `GetControlledCreature`) |
| `DMPresenceService` -> `IGuiService` (d3a) | `GuiService -[IDMWindowPresence]-> DMPresenceService` | alias 159 to the control part; `ToggleWindow` leaves the port and the DM branch of `ReplaceNWNGuis` becomes a `DMPresenceService` handler ("Handlers") |
| `PlayerDescriptorService` -> `IDisguiseService` (d3b) | `DisguiseService -[IPlayerDescriptorService]-> PlayerDescriptorService` | the descriptor takes the identity part, not `DisguiseService` |
| `PlayerNameService` -> `IDisguiseService` (d3b) | `DisguiseService -[IPlayerNameService]-> PlayerNameService`; `DisguiseService -[IStatService]-> StatService -> StatusEffectService -[IPlayerNameService]->` | `PlayerNameService` takes the identity part (1 service: DB) |
| `PlayerNameService` -> `IPlayerDescriptorService` (d3b) | `PlayerDescriptorService -[IPlayerNameService]-> PlayerNameService` | the descriptor drops `IPlayerNameService` (the sanitizer is a static rule) and the two name services (`SetUnknownDisplayName` moves to the edit part) |
| `PlayerListService` -> `IDisguiseService` (d3c) | `DisguiseService -[IPlayerKnownNameService]-> PlayerKnownNameService -[IPlayerListRefresh]-> PlayerListService` | alias 526 to the relay (0 services) |
| `PlayerListService` -> `IPlayerNameOverrideService`, `IHoloComService` (d3c) | `PlayerNameOverrideService -[IPlayerListRefresh]->`, `HoloComService -[IPlayerListRefresh]-> PlayerListService` | the same relay |
| `PlayerListService` -> `ISpaceService` (P5-6d2's line) | `SpaceService -[IEnmityChangeService]-> EnmityChangeService -[IHologramQuery]-> HoloComService -[IPlayerListRefresh]-> PlayerListService` | the same relay; d3c frees it, so d3c makes it plain if P5-6d2 has not removed it |
| `QuestEncounterService` -> `IQuestService` (d3d) | `QuestService -[IQuestEncounterService]-> QuestEncounterService` | `QuestService` passes itself to `ProgressKillCredit` |
| `AreaService` -> `IPropertyService` (d3e) | `PropertyService -> PropertyCatalogService`, the loader, maintenance and spawn parts `-[IAreaService]-> AreaService` | `PropertyCatalogService.CacheData` pushes the instance template resrefs into `AreaService` |

The domain cycles: `Abilities <-> Combat` breaks when Combat names no Abilities type (d2a moves the two data types to Character; d2b points
`RecastService` and `ResistanceService` at Combat-owned ports). `Character <-> Platform` breaks when `ApplicationSettings` reads Platform constants
(d4a). `Foundation <-> UI` breaks when `ConversationService` reads a Foundation port (d4b).

### Limits

Services each touched type takes (`ServicesPerType` counts constructor services, `Lazy<>` included, and `GameServices` reads). None ends over 10.

| Type | Now | After | Row |
|---|---:|---:|---|
| `ResourceRestoredEffectsService` | 1 | 2 | d1a |
| `StatService` | 10 | 10 (a type swap) | d1c |
| `StealthService` | 6 | 8 | d1b |
| `CombatRecorderService` | 8 | 9 (10 if P5-12m adds one first) | d1c |
| `RecastService`, `ResistanceService` | 2, 4 | 2, 4 | d2b |
| `DMPresenceService`, `DMObjectSearchService`, `GuiService` | 3, 1, 4 | 4, 1, 4 | d3a |
| `DisguiseService` | 9 | 10 | d3b |
| `PlayerDescriptorService`, `PlayerNameService` | 5, 3 | 2, 3 | d3b |
| `PlayerListService` | 9 | 10 (9 if P5-6d2 removes `ISpaceService`) | d3c |
| `QuestEncounterService` | 5 | 4 | d3d |
| `AreaService`, `PropertyCatalogService` | 2, 1 | 1, 1 | d3e |
| `ConversationService` | 2 | 2 | d4b |

The new parts take 0 to 4 ("Parts"); `ConversationWindowOpener` takes 1. Lines: `StatService.cs` stays at 998 (it is 2 lines under the
`LargeTypes` limit, so d1c edits the type on the two existing lines and adds no line); `StealthService.cs`, `DisguiseService.cs` and `GuiService.cs`
shrink; `CombatRecorderService.cs` grows by its registration handler (about 6 lines, from 900).

## How a moved body reaches its code

- **Stealth concealment part:** NWScript calls, `ConcealmentRules.HasEffect` (static) and its own `MayHaveScriptType` seam; no service.
- **Stealth espionage part:** `HasGrantedStealth` reads the local int named by `StealthService.GrantedStealthVariable` (the const turns `internal`;
  `StealthService` keeps it for its five uses and the `ForceSensitiveEspionageTests` 400 needle); `IsStealthDetectionBlocked` reads its seam, which
  reads the part's `IStatService`.
- **DM control part:** NWScript and NWNX reads and the moved `_windowTargets`; `DMPresenceService` writes it through `SetWindowTarget` and reads it
  through a private `GetWindowTargets` forward, so its own call sites keep their text.
- **Disguise identity part:** the database through its `IDBService`; `IdentityKeyPrefix` stays on `DisguiseService` (read by
  `DisguiseServiceTests` 713 and the `PlayerNameRecognitionTests` 679 needle), so the part reads `DisguiseService.IdentityKeyPrefix`.
- **`GetDisplayDescriptor`** (to `PlayerDescriptorService`): the active disguise through the identity part, the descriptor from its own data;
  `DisguiseService` forwards (content reads it through `GameServices.Disguise`).
- **Descriptor edit part:** its four services; the log line and the name override refresh unchanged; `PlayerNameRules.SanitizeKnownName`.
- **`PlayerNameRules.SanitizeKnownName`:** `UtilPlugin.StripColors` and string work; `PlayerNameService.SanitizeKnownName` forwards to it.
- **Settings defaults:** constants; `OOCAllowance` and `OOCDetectionLoader` keep their constants as aliases of the Core ones.
- **Conversation opener:** `IGuiService` with `GuiWindowType.Conversation`, `new ConversationPayload(player, session)`, and the view model's
  `GetActiveSession()`: the four seam bodies of `ConversationService`, moved.

## Named rewrites

Every text change outside a plain move, a `Lazy<T>` -> `T` parameter change, a `_x.Value.` -> `_x.` receiver change, or a one-line forward:

- d1a: `ResourceRestoredEffectsService` gains the relay parameter and its registration handler.
- d1b: the moved members leave forwards on `StealthService` (`IStealthService` keeps extending both ports); `GrantedStealthVariable` private ->
  internal; the moved `HasGrantedStealth` reads `StealthService.GrantedStealthVariable`.
- d1c: `StatService` field 47 and parameter 59 change type (`ICharacterRecording` -> `IStatResourceRecordingService`), the name `_combatRecorder`
  stays (the `StatHarnessSource` 28 rewrite reads it); `ICombatRecorderService` also extends `IStatResourceRecordingListener`; the registration handler.
- d2a: namespace `Domain.Abilities` -> `Domain.Character` by the type move tool (`removeUnusedSourceUsings` is false: files keep their usings, a
  file that lacks `Domain.Character` gains it).
- d2b: field types only; the call texts at 142, 196, 204, 209 and 241 stay (`MimicryTests` 624 needle, `DMPossessedCombatTargetTests` 39 rewrite).
- d3a: `DMPresenceService` 261 and 277 `_windowTargets[(GetObjectUUID(dm), type)] = controlled;` -> `_control.SetWindowTarget(dm, type, controlled);`;
  `ToggleWindow` moves from `IDMWindowPresence` to `IDMPresenceService`; `GuiService` 641-645 becomes
  `if (!_dmPresence.IsControlledByDM(player)) TogglePlayerWindow(player, GuiWindowType.PlayerList);` and the DM half moves to
  `DMPresenceService.TogglePlayerListForDM` (reads the same GUI event, returns unless the panel is `GuiPanel.PlayerList` and the player is
  DM-controlled, then calls `ToggleWindow(player, GuiWindowType.PlayerList)`).
- d3b: `PlayerDescriptorService` 134, 164, 180, 319 `_playerName.SanitizeKnownName(` -> `PlayerNameRules.SanitizeKnownName(` (and 109 in the edit
  part); `PlayerNameService` 83 `_disguise.Value.BuildIdentityKey(` -> `_identity.BuildIdentityKey(`, seams 408, 420, 426, 432 -> `_identity.`, 414
  -> `_playerDescriptor.GetDisplayDescriptor(`; `CharacterSocialChatCommand` 228 `PlayerDescriptor.SetUnknownDisplayName(` ->
  `PlayerDescriptorEdit.SetUnknownDisplayName(` (a new `GameServices.PlayerDescriptorEdit`; its `StaticLookups` count stays 34).
- d3c: none beyond the relay registration handler.
- d3d: `ProgressKillCredit(uint encounterCreature, NPCGroupType npcGroupType, IReadOnlyCollection<string> possibleQuests, IQuestService quests)`
  (interface 35, 170, 176, 242), 262 `_quest.Value.GetQuestById(questId)` -> `quests.GetQuestById(questId)`; `QuestService` 527 passes `this`.
- d3e: `PropertyCatalogService.CacheData` ends with `_area.RecordInstanceTemplateResrefs(GetAllInstanceAreaResrefs());` (new
  `IAreaService.RecordInstanceTemplateResrefs`); `AreaService` 78 reads its own list.
- d4a: `ApplicationSettings` 80, 82, 84, 86, 89 read `RoleplayXPSettingDefaults.*`; the `Domain.Character` using goes.
- d4b: `TogglePlayerWindow(uint, GuiPayloadBase, uint, uint)` -> `OpenWindow(uint player, IConversationSession session, uint tetherObject, uint
  uiTarget)`; callers 300-301 and 441-442 pass the session instead of building the payload; the other seams forward to the port.

## Handlers and reload state

| Row | Handler | Bucket and class | `HandlerRenames.txt` | `ScriptHandlerOrder.txt` and `BootHandlerClassification.txt` | Reload state |
|---|---|---|---|---|---|
| d1a | `ResourceRestoredEffectsService.RegisterResourceRestoredListener` | `mod_cache_bef`, `Rerun` | joins line 316 (`Service.Stat.CacheData`) | after `CreatureStatService.RegisterStatEffectListener` (manifest 64, classification 65) | `StatRestoreListenersService._listeners` `Runtime` |
| d1c | `CombatRecorderService.RegisterResourceRecordingListener` | `mod_cache_bef`, `Rerun` | joins line 316 | after d1a's handler | `StatResourceRecordingService._listeners` `Runtime` |
| d3a | `DMPresenceService.TogglePlayerListForDM` | `mod_gui_event` (not a boot bucket) | joins line 210 (`Service.Gui.ReplaceNWNGuis`) | after `GuiService.ReplaceNWNGuis` (manifest 884) | `DMPresenceControlService._windowTargets` `Carried` with `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Administration.DMPresenceService")]`; a new `ReloadCarryHistory.txt` key (the old line 17 stays); `ReloadAdoption.txt` line 101 renamed |
| d3c | `PlayerListService.RegisterPlayerListRefresh` | `mod_cache_aft`, `Rerun` | joins line 203 (`Service.Gui.CacheData`) | after `GuiService.CacheData` (manifest 88, classification 89) | `PlayerNameListRefreshService._listeners` `Runtime` |
| d3e | none new | - | - | - | `AreaService` instance template list `Runtime`, filled by `PropertyService.CacheData` (manifest 51, `Rerun`) through the catalog, read by `RemoveInstancesFromCache` (104, `Rerun`); `AreaService.CacheData` (26) runs before both on boot and on reload |

Hot reload rules 7 to 9 (`HotReload.md`): every new list is instance state marked `Runtime` and filled by a rerun handler (rule 7, no static);
no host, contract or trampoline is touched (rule 8); the new constructors only store their arguments (rule 9). Carried state stays where it is
except `_windowTargets` (d3a); `StealthService._lastTimedExitGeneration` (`Carried`), `_timedExitCreatures`, `_aggroListeners` and
`_retargetListeners` (`Runtime`) stay on `StealthService`; `AreaService`'s two carried caches stay. No row adds a `mod_enter` or `mod_exit` handler.

## Tests

**Every PR** (build once with `-p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`, then `dotnet test <project> --no-build --filter`):

- **Unit filters** (`FullyQualifiedName~`), always: `LazyDependencyCycle`, `ConvertedService`, `InvertedInterfaceRegistration`,
  `ScriptHandlerOrder`, `BootHandlerClassification`, `HandlerRename`, `ReloadStateCarrier`, `ReloadAdoption`, `ReloadCarryHistory`,
  `ClockSeamSourceGuard`; `SWLOR.Architecture.Tests` with the baselines regenerated (`SWLOR_UPDATE_SNAPSHOTS=1`, every changed line explained);
  `SWLOR.Game.Server.CharacterizationTests` with no expectation changed. Per PR: d1a `StatusEffect`, `Resistance`, `StatusResistance`, `Mimicry`,
  `ResourceRestoredEffects`, `GeneratedWeaponPerkBehavior`, `StatServiceDefaultSeams`, `StatFacadeAllocation`, `CombatDamage`,
  `DMPossessedCombatTarget`; d1b `Stealth`, `EnmityRetargetNotice`, `StatusEffectKeyConsumer`, `ForceSensitiveEspionage`, `EspionageSystem`,
  `CombatSource`, `NativeHookDeferral`, `Messaging`, `EspionageInfiltration`; d1c `CombatRecorder`, `StatServiceDefaultSeams`, `StatFacadeAllocation`,
  `StatSource`, `CombatResources`, `PerformanceAudienceCost`; d2a the classes `Move-DomainOrderTypes.ps1 -Check` lists, `AbilitySource`,
  `SWLOR.CombatSim.Tests`; d2b `Recast`, `Resistance`, `Mimicry`, `PerksWindow`, `CrossSkillPerkInteractionSafety`, `DMPossessedCombatTarget`,
  `CombatDamage`, `AbilityCooldownVisual`; d3a `DM`, `ItemTrash`, `QuestEncounter`, `PlayerList`, `Weather`, `EmotesWindowLifecycle`,
  `Communication`, `GuiWindowCapability`, `GuiService`; d3b `PlayerName`, `PlayerDescriptor`, `Disguise`, `PlayerIdentityAudit`,
  `EspionageDisguisePerk`; d3c `PlayerList`, `HoloCom`, `PlayerNameOverride`, `PlayerKnownName`; d3d `QuestEncounter`, `QuestKillCredit`,
  `DeadPlayerXP`, `Quest`; d3e `AreaService`, `PassengerShuttleInterior`, `PropertyCatalog`, `ConversationWindowLifecycle`; d4a
  `ApplicationSettings`, `OOCAllowance`, `RoleplayXP`; d4b `ConversationService`, `Snippet`, `ConversationWindowLifecycle`, `ContentInjectionRules`.
  A filter that matches no test is reported in the PR, not dropped.
- **Test files that construct a changed type** (measured): d1a the six with `LazyFor<IStatService>` for the four services
  (`StatusEffectServiceDefaultSeamsTests`, `ResistanceServiceTests` 507, `StatusResistanceTests`, `TestMimicry`,
  `TestStatusEffectCombatEventService`, `TestStatusEffectDurationService`) and `ResourceRestoredEffectsServiceTests` 35; d1b `StealthServiceTests`
  928-929 (its `TestStealth` seam overrides 970 and 1013 move to doubles of the two parts passed to the base), `EnmityRetargetNoticeTests` 170-172,
  `StealthAggroListenerTests` 92-93, `StatusEffectKeyConsumerTests` 52 and 150-151, `ForceSensitiveEspionageTests` 246 and 297 (the readers add the
  part files for the 252 and 298 needles); d1c the `StatService` doubles (`TestStatService` 22/27, `AllocationStatService` 12/21,
  `StatFacadeAllocationTests` 258/267, `StatServiceDefaultSeamsTests` 173/179) take an `IStatResourceRecordingService`: a support adapter that
  forwards to the scripted recorder keeps the `StatBench` 160 transcripts in order; the recorder doubles (`CombatRecorderTranscriptTests` 71,
  `PlainRecorder` 23, `RecorderProbe` 24) drop both `LazyFor`s and take the part; d2b `RecastServiceTests` 57, 114 and `ResistanceServiceTests`
  535-537 build `ScriptedProxy.Create<IRecastDelayDisplay>` and `Create<IMimicryResistanceQuery>`; d3a 17 `DMPresenceService` constructions in 16
  files (one scripted replacement: the two `LazyFor`s become `For` and `new DMPresenceControlService()` is appended),
  `DMObjectSearchServiceTests` 41 (passes the part), `InvertedInterfaceRegistrationTests` 38; d3b `PlayerDescriptorServiceTests` 89, 98, 110,
  126, `DisguiseAuditTests` 138, `PlayerNameChatCommandTests` 56, 85, the engine tests `AfkNameEngineTests` 33, 34, 67, 144,
  `ChatPortraitTellEngineTests` 23, 34, 88, 89, 168, 178, `PlayerListNamePrivacyEngineTests` 52 (to the edit part), `BenchPlayerNameService`,
  `BlankIdentityPlayerNameService`, `DisguiseWorld`, `PlayerIdentityAuditTests` 48-49 (the two `InstanceMethod` paths), the readers of
  `PlayerNameRecognitionTests` 235 and 315 (add `PlayerDescriptorEditService.cs`) and 616 (adds `DisguiseIdentityService.cs` for the 680 needle),
  its 426 needle (`PlayerNameRules.SanitizeKnownName(`), `CharacterCompanionsSource.PlayerName` (adds `PlayerNameRules.cs` for the 253 needle);
  d3c `PlayerListServiceTests`, `InvertedInterfaceRegistrationTests` 35; d3d `QuestEncounterServiceTests` 694, 712, 728, 733, 744, 756,
  `QuestServices` 19, `QuestKillCreditTests` 61, the `DeadPlayerXPTests` 64 needle; d3e `AreaServiceTests`, `PassengerShuttleInteriorTests`,
  `PropertyCatalogServiceTests` and the three `IAreaService` stubs that gain `RecordInstanceTemplateResrefs` (`CoxxionBaseDoorsServiceTests` 88,
  `PropertyWorld` 565, `ShuttleBench` 422); d4b `ConversationServiceTests` 93 and its override 802, `SnippetServiceTests` 26.
  `InvertedInterfaceRegistrationTests` 33 and 40 follow d1b.
- **New tests.** d1a: the relay calls one listener once with the same creature and reader, two in order, throws on an empty list; the effects
  service registers once at boot. d1b: the concealment truth table and the espionage reads on the parts; the forwards reach them. d1c:
  `IsRecording` follows the session state; each record reaches the listener once with the same arguments; an empty list throws; the recorder
  registers at boot. d2b: the two aliases resolve to the Abilities instances. d3a: the control part's window targets; `TogglePlayerListForDM`
  toggles the DM list for a DM-controlled player and does nothing otherwise; `ReplaceNWNGuis` no longer toggles the player window for a DM. d3b: the
  identity part, the sanitizer table, the edit part. d3c: the relay forwards once and throws on an empty list; the list registers at boot. d3d: the
  kill credit reads the quest from the given service. d3e: the catalog records the resrefs and `RemoveInstancesFromCache` removes them. d4a: each
  parsed default equals the old constant, and the aliases equal the Core constants. d4b: the opener calls the GUI with the conversation window type
  and payload; the service calls the port.
- **CombatSim** on d1a, d2a and d2b: `team-fight`, `solo-boss`, `twin-pistol-barrage`, `twin-pistol-crossfire` (seed 1, 50 runs, Markdown and
  JSON) and the ability table, built at the base and at the head: byte-identical. The other rows touch no simulated code and skip it with that
  reason. **CraftSim:** no row touches crafting; every row skips it with that reason.
- **Engine tests, base against head** (both entries, `-Entry host` and `-Entry native`; per-test outcomes identical), plus `Composition` and
  `Characterization` on every PR:

| PR | Engine categories |
|---|---|
| d1a | `CombatHealing`, `StaminaRecovery`, `StatusEffect`, `MimicryLoadouts`, `MimicryTraitPotency`, `MimicryObservation` |
| d1b | `ForceEspionage`, `Espionage`, `GhostProtocolStealth`, `StealthAggro`, `StealthRetarget`, `StealthAreaAbility`, `AppliedEffects`, `Vibroknife` |
| d1c | `CombatRecorder`, `CombatHealing`, `StaminaRecovery` |
| d2a | `Ability`, `AbilityBehavior` |
| d2b | `CooldownFeedback`, `SpaceRecast`, `DroidCooldown`, `MimicryTraitPotency` |
| d3a | `DMToolbar`, `DMPossessedName`, `DMLimbo`, `DMPlayerExamine`, `PlayerList`, `HotReloadPlayers` |
| d3b | `PlayerName`, `PlayerListNamePrivacy`, `DMPossessedName`, `Espionage` |
| d3c | `PlayerList`, `PlayerListNamePrivacy`, `PlayerName` |
| d3d | `CapstoneProof` (and the characterization kill scenarios) |
| d3e | `PropertyInstancePlayers`, `PropertyDeletion`, `PropertyStorage` |
| d4a | `RoleplayXP` |
| d4b | no category opens a conversation; `HotReloadPlayers` |

- **Hot reload check** (`scripts/run-hot-reload-check.sh --reloads 2`, then `--engine-filter HotReloadPlayers --reloads 2`) on d1a, d1c and d3c (new
  `Rerun` registrations: after each reload the list holds exactly one listener and the scene below still works), d3a (the carried field changes
  class: a DM window opened on a possessed creature closes from the DM's avatar after the reload, read through `ReloadCarriedFrom`), d3e (the pushed
  list is rebuilt by the rerun before `RemoveInstancesFromCache`) and d4b (a conversation open across a reload detaches through the opener and comes
  back). d1b, d2a, d2b, d3b, d3d and d4a move no handler or reload state and skip it with that reason.
- **Client evidence**, one NWN client at the base and at the head, same module, haks, character and steps (the owner rule); a second client where
  a scene needs an observer. Message kinds and counts match; random numbers are compared by range.

| PR | Client scene |
|---|---|
| d1a | A Saberstaff Conduit character with Force Lens restores FP and STM (the Force Lens attack effects appear for 30 seconds); a status effect whose duration reads a stat; a resistance roll against an NPC in the combat log; a Mimicry trait stat read |
| d1b | Stealth entered and left; an NPC spotting a stealthed player (detection and the exit message); a hidden player's emote and ability sound not reaching an observer (second client); a granted stealth window; Cloud Mind blocking detection |
| d1c | A combat recording started, FP and STM spent and restored, the record showing the resource rows and the equipped weapon skill |
| d2a | Force Lightning I refused without enough FP and cast with it (FP spent); a stamina ability refused and used the same way |
| d2b | An ability on recast (hotbar cooldown visual, the recast message, the visual cleared and reduced); the character sheet resistances with a Mimicry resistance trait slotted |
| d3a | A DM client opens the player list from the GUI panel (the DM list), a player client the player list; a DM possessing a creature opens and closes a window shown on the creature; the DM object search in the creature's area |
| d3b | `/name` on oneself (the gray public description); a known name given to another player; a disguise worn (the observer sees its descriptor, the account name scrambled) |
| d3c | `/afk` on one client refreshes the other client's player list; a known name set and a HoloCom call do the same |
| d3d | A kill quest NPC killed (the journal count advances, the party member credited) |
| d3e | Entering a property instance (apartment), logging out inside and back in (the player returns where the base returns them); a shuttle flight |
| d4a | Boot with the default settings and an RP XP tick; no visible change (the defaults are equal by test) |
| d4b | An NPC conversation opened, a choice taken, closed, reopened; walking away ends it (the tether); a menu conversation on a placeable |

## Order

One pull request per row; one Sonnet agent builds and proves each (Opus reviews), in the P5-15a form (rewrites at measured sites, not moves).
Sites are the lines of "Sites".

| PR | Contents | Sites | Other files touched | Waits for |
|---|---|---:|---|---|
| P5-15c | This guide; the Phase 5 row and the README link it | 0 | `Readmes` | - |
| P5-15d1a | Restore relay (rule 3) and the four freed lazies | 16 | `ServiceRegistrations.cs` 341, `HandlerRenames.txt` 316, the 7 test files | c |
| P5-15d1b | The two Stealth parts (rule 2) and the four freed lazies | 30 | `ServiceRegistrations.cs` 345, 347, `InvertedInterfaceRegistrationTests.cs` 33, 40, the 5 test files | c |
| P5-15d1c | The recording part and listener (rule 3); both `CombatRecorderService` lazies | 11 | `StatService.cs` 47, 59, `ICombatRecorderService.cs`, `HandlerRenames.txt` 316, the 8 test files | d1a, P5-9d2, P5-9d4; never beside P5-12m (`CombatRecorderService.cs` 891) |
| P5-15d2a | The two requirement types to Character (`DomainOrderTypeMoves.json` 2 entries, `Move-DomainOrderTypes.ps1`) | 2 files | the files the tool's `-Check` lists (52 name the types; only those lacking the using change) | c; check `-Check`'s list against P5-16u6 (50 engine test files by script) and P5-16v1 |
| P5-15d2b | `IRecastDelayDisplay`, `IMimicryResistanceQuery` | 8 | `IAbilityCooldownVisualService.cs`, `IMimicryService.cs`, the 2 test files | d1a (`ResistanceService.cs` 38, `ResistanceServiceTests.cs`), d2a (so the pair row goes here) |
| P5-15d3a | DM control part (rule 2), the DM list handler | 28 | `GuiService.cs`, `IDMWindowPresence.cs`, `DMObjectSearchService.cs`, `ServiceRegistrations.cs` 159, `HandlerRenames.txt` 210, `ReloadAdoption.txt`, `ReloadCarryHistory.txt`, about 20 test files | c, P5-16v4 (reload snapshots); not beside P5-12p (`GuiService.cs`); check P5-12i1's diff for `QuestEncounterServiceTests.cs` 115 and `QuestServices.cs` 19 |
| P5-15d3b | Identity part, descriptor edit part, `PlayerNameRules` (rule 2) | 29 | `CharacterSocialChatCommand.cs`, about 15 test files | c, #3376 (`PlayerNameService.cs`) |
| P5-15d3c | List refresh relay (rule 3) and the freed lazies (Space too if still there) | 14 (18 with Space) | `ServiceRegistrations.cs` 526, `HandlerRenames.txt` 203, `PlayerListServiceTests.cs` | c, P5-6d2 (`PlayerListService.cs`); not beside d3a (`PlayerListServiceTests.cs`) |
| P5-15d3d | Quest service as a method argument | 9 | `QuestService.cs` 527, the 4 test files | c, P5-12i1, P5-12i2 (`QuestService.cs`, `QuestEncounterService.cs`); not beside d3a (`QuestServices.cs` 19, `QuestEncounterServiceTests.cs`) |
| P5-15d3e | Instance template push (rule 1) | 6 | `PropertyCatalogService.cs`, `IAreaService.cs`, 6 test files (the three `IAreaService` stubs gain the member) | c; not beside P5-12p (`PropertyCatalogService.cs`) |
| P5-15d4a | Settings defaults to `Core` | 11 | `OOCAllowance.cs`, `OOCDetectionLoader.cs` | c |
| P5-15d4b | `IConversationWindow` and its content opener | 11 | `Feature/GuiDefinition/ConversationWindowOpener.cs`, 2 test files | c |

Every PR edits the baselines it shrinks ("Baseline lines each PR changes") and appends to `ConvertedServices.json`, `DomainMap.json`,
`GameServices.<Domain>.cs`, `ServiceRegistrations.cs` and the `notServices` list as D7 says; d1a, d1c, d3a and d3c also edit the handler snapshots.

**Parallel lanes** (at most three agents; two never on the same files; every PR rebases and regenerates the baselines; the shared registration
files take appends only, and the alias lines and `HandlerRenames.txt` lines above are single-line edits that no two lanes share):

- **Now:** d1a, d1b, d2a, d4a, d4b, d3e (not beside P5-12p). They share no code file; d1a and d1b edit alias lines 341 and 345/347, three lines
  apart.
- **After d1a and d2a:** d2b. **After d1a, P5-9d2 and P5-9d4:** d1c (not beside P5-12m).
- **After their outside waits:** d3b (#3376); d3a (P5-16v4); then d3c (P5-6d2) and d3d (P5-12i1, P5-12i2), each after d3a.

With three agents: d1a, d1b, d4b; d2a, d4a, d3e; d2b, then d1c, d3b, d3a, d3c and d3d as their waits merge.

**Early starts by splitting sites.** The inventory held d1 for P5-9d2 and P5-12m, d2 for P5-12o, d3 for P5-6d2 and P5-12i2, and d4 for D4 and a
P5-12s check. Measured: d1a and d1b need nothing (each alone leaves no cycle and frees no other lazy); d2 needs d1a, not P5-12o (P5-12o's file
list and the Combat files share nothing); only d3c and d3d need P5-6d2 and P5-12i1/i2; d4 needs nothing (P5-12s does not edit
`ApplicationSettings.cs`). P5-12m is not on any loop of this map; it shares only `CombatRecorderService.cs` with d1c. d1c can start after P5-9d2
alone by splitting off the `ICombatQueriesService` site (field 50, constructor 53, seam 881 and the three recorder doubles): that site then rides
in P5-9d4, which frees it, and the Item map's P5-9d4 row gains it ("Open questions").

**D4 and P5-14.** With D4 the d rows run as above, before P5-14, and add `GameServices` properties for their parts (one lookup in place of one in
the tests they touch, so `StaticLookups` counts stay). If P5-14 runs first: the parts get no `GameServices` property and no `ConvertedServices`
property check (both go with `GameServices`); the content callers d3b rewrites (`CharacterSocialChatCommand` 228) and the `GameServices.Disguise`
readers of the forwards are injected already, so d3b edits their constructors instead; the conversation opener registers in
`ContentRegistrations.cs` in P5-14's form; the `StaticLookups` lines in the d-row test files are gone, so no counts to keep; and P5-14's waves edit
most of the test files above (the 16 DM presence files, the name and quest tests), so each d row waits for the waves on its files. The cycle
breaks themselves do not change.

### Baseline lines each PR changes

| PR | `DeferredResolution` | `UpwardEdges` | `DomainCycles` | `LogicToContent` | Edges (`CrossDomainEdges`, `EdgesIntoCoreAndPlatform`) |
|---|---|---|---|---|---|
| d1a | -4 lines (4 parameters) | - | - | - | `Domain/Combat -> Domain/Character` count changes |
| d1b | -1 (4) | - | - | - | `Domain/Combat -> Domain/Character` count changes |
| d1c | -2 (2) | - | - | - | `Domain/Combat -> Domain/Character` count changes |
| d2a | - | -3 rows (3 members) | - | - | `Domain/Combat -> Domain/Abilities` (12) falls; the naming units' edges move from Abilities to Character |
| d2b | - | -2 rows (7 members) | -1 (`Abilities <-> Combat`) | - | `Domain/Combat -> Domain/Abilities` falls; the PR checks whether its line goes (the debt report counts all 10 members in d2a and d2b; the edge file counts 12) |
| d3a | -2 (2) | - | - | - | none expected |
| d3b | -2 (3) | - | - | - | none expected |
| d3c | -2 (3); -1 more (`-> Space`) if P5-6d2 left it | - | - | - | none expected |
| d3d | -1 (1) | - | - | - | none |
| d3e | -1 (1) | - | - | - | none |
| d4a | - | -1 row (1) | -1 (`Character <-> Platform`) | - | `Platform/Root -> Domain/Character` 1 goes; `Domain/Character -> Platform/Core` count rises |
| d4b | - | -1 row (6) | -1 (`Foundation <-> UI`) | -1 row | `Domain/Foundation -> Domain/UI` 6 and `-> Feature/GuiDefinition` 3 go; `Feature/GuiDefinition -> Domain/Foundation` rises |

Each of the 15 `DeferredResolution` lines, 7 `UpwardEdges` rows, 3 `DomainCycles` rows and 1 `LogicToContent` row of "What the code is" is in
exactly one row. `ServicesPerType`, `LargeTypes`, `LongMethods` and `StaticState` gain or lose no line (no type ends over 10 services or 1,000 lines;
the new statics are constants, like `OOCAllowance`'s); `StaticLookups` counts stay (d3b swaps one property for another in
`CharacterSocialChatCommand` 34, `AfkNameEngineTests` 68, `ChatPortraitTellEngineTests` 25, `PlayerListNamePrivacyEngineTests` 7). `DebtReport.md`
is regenerated with the baselines.

## Guards

`Phase5DebtTests.The_debt_matches_its_baseline` already fails when a line is added or removed without regenerating, so each row's lines cannot
return once removed; there is no strict mode today. What each row's merge makes ready for the end state:

| After | Ready for P5-15f |
|---|---|
| d1a, d1b, d1c | the Stat, status effect, Mimicry, resistance, Stealth and recorder lazies gone (the recorder's with P5-9d2 and P5-9d4) |
| d2a, d2b | Combat names no Abilities type: `Abilities <-> Combat` gone |
| d3a to d3e | the DM, name, list, quest and area lazies gone (the list's Space lazy with P5-6d2) |
| d4a, d4b | Platform and Foundation point at no higher logic domain |
| all d rows, P5-6d2, P5-9d2, P5-9d4 | `DeferredResolution.txt` empty |

**P5-15f end state** (after every d row, P5-15e, P5-6d2, P5-9d2, P5-9d4, P5-12i1, P5-12o, P5-12p, P5-16u6 and P5-16v3): `DeferredResolution.txt`,
`DomainCycles.txt`, `UpwardEdges.txt` and `LogicToContent.txt` are empty and become hard rules (no `Lazy<>` or `Func<>` service parameter in a
constructor, replacing `LazyDependencyCycleTests`' needless-lazy check; no two-way pair; no upward edge, the domain order guard strict; no logic
naming content); and a boot-registration guard: every call that adds a listener to a relay list (`Register*` with `this`) sits in a
`[BootPhase(BootReload.Rerun)]` handler of a boot bucket, and every relay list is `[ReloadState(ReloadStateKind.Runtime)]` and throws when empty.

## Conflicts

- **Alias lines** in `ServiceRegistrations.cs` (159, 341, 345, 347, 526) change target: each belongs to one row; no two rows edit the same or an
  adjacent line.
- **`HandlerRenames.txt`** line 316 is edited by d1a and d1c (serial: d1c waits for d1a); 210 by d3a; 203 by d3c. `ScriptHandlerOrder.txt` and
  `BootHandlerClassification.txt` insertions sit beside different lines, except d1a and d1c (serial).
- **P5-16v4** owns `ReloadAdoption.txt` and `ReloadCarryHistory.txt` while it runs; d3a waits for it.
- **In-flight files** (none edited by this guide): P5-12i1 (`QuestService.cs`, `QuestEncounterService.cs`) holds d3d; #3376 (`PlayerNameService.cs`)
  holds d3b; P5-12p (`GuiService.cs`, `PropertyCatalogService.cs`) keeps d3a and d3e apart from it; P5-16u6 and P5-16v1 are checked against d2a's
  `-Check` list; the files P5-12e names, P5-12s and P5-16v2 share no file with any row.
- **Readme lines:** this guide adds a line to `README.md` and the P5-15 row of `MaintainabilityRefactorPhase5.md`; the Item map branch
  (`origin/claude/mr-p5-9d`), the Space map branch (`origin/claude/mr-p5-6a`) and P5-12s edit the same files, so whichever lands second resolves a
  one-line conflict.

## Master porting

No `origin/master` commit after the 2026-12-06 sync (`52f110b62a`; 5 commits at measurement) touches the master files these rows move code out of.
A later master change to a moved body lands in its part: `Service/Stealth.cs` concealment and espionage reads in the two Stealth parts, the DM
window targets in the DM control part, the disguise identity keys in the identity part, `SetUnknownDisplayName` in the edit part, the known name
sanitizer in `PlayerNameRules`, the OOC defaults in `RoleplayXPSettingDefaults` (master keeps them on `OOCAllowance`; the alias constants take the
value), and the conversation window calls in `ConversationWindowOpener`. `Sync-MaintainabilityBranch.ps1` reports the conflict; the port follows
the table above.

## Settled questions

- **The holder swaps for Stealth are not needed.** With the two parts behind the moved aliases, the seven `IStealthService` holders close no loop.
- **The `IPlayerFeedbackService` edge stays.** Its only path back to `StatService` runs through `MessagingService -> StealthService`, which d1b cuts.
- **P5-12m is not a cycle wait.** It shares one file with d1c; the recorder's loops close through P5-9d2 and P5-9d4, not through the status effect
  step.
- **d2 does not wait for P5-12o** ("Early starts").
- **The conversation port is Foundation's**, implemented by content (D3).

## Open questions for the owner

Each has a recommendation; the coordinator may settle them under the standing rules.

- **D4, P5-15 before P5-14.** Recommendation: yes for c and the d rows (logic only: 20 `Lazy<>` parameters, 17 upward members, 3 logic pairs), e
  and f after C10. What changes otherwise is in "D4 and P5-14".
- **d1c's split.** Recommendation: one PR after P5-9d4 (both recorder lines together, no rider for the Item map). Split it (Character line after
  P5-9d2, the `ICombatQueriesService` site as a rider in P5-9d4) only if P5-9d4 is far behind.
- **d3d: method argument or a quest store.** Recommendation: the method argument (the `statReader` precedent; 3 production files, same semantics).
  The alternative, a `QuestRegistryService` store both read (rule 1), moves the 12 `_quests` sites of `QuestService.cs` that P5-12i1 and i2 rewrite.
- **d3a: handler split or a relay for the DM list toggle.** Recommendation: the handler split (the GUI event is already an event; the two halves are
  exclusive, so their order does not matter; no new list).
- **d2b port names.** Recommendation: `IRecastDelayDisplay` (ties to `RecastService`, its consumer) and `IMimicryResistanceQuery` (no Combat
  service starts with `Mimicry`, so it ties to none, like `IConcealmentQuery`).
- **The `PlayerListService -> Space` line.** Recommendation: P5-6d2 keeps it; d3c makes the lazy plain only if P5-6d2 merged without removing it
  (`LazyDependencyCycleTests` requires it once the relay exists).
- **`DisguiseService` and `PlayerListService` end at 10 services.** Recommendation: accept (the limit is over 10). The alternatives add a service
  elsewhere or move unrelated members.
- **Status rows.** Status has no P5-15c or d rows, and its P5-15 row waits for P5-2 and P5-14. Recommendation: the coordinator adds P5-15c, d1a to
  d4b, e and f with the waits of "Order" when this guide merges (this guide does not edit Status).

## Risks

- **`StatService.cs` is 2 lines under `LargeTypes`' 1,000.** d1c must swap the type on lines 47 and 59 only; the PR checks `wc -l`.
- **A relay with an empty list throws.** Every registration runs in `mod_cache_bef` or `mod_cache_aft`, before any player can restore a resource,
  start a recording or change a name; the new tests and the hot reload checks prove the list is filled after boot and after each reload.
- **Hidden callers of moved members** (content through `GameServices`, test seams). The forwards keep every public member on its old interface;
  each PR re-runs the name search for the members it moves.
- **Source needles** beyond those listed. Each PR runs every filter above and the full source reader classes it touches; a needle that moves is
  rewritten receiver-free and shown to match at the base.
- **Counts move with in-flight work.** Site lines are at `aab2b54b2a`; d3d's lazy read is at 265 after P5-12i1. Each PR re-measures its sites and
  re-runs the constructor-graph scan with its edges before it starts.

## As built

### P5-15d2a

- **The move.** Two `DomainOrderTypeMoves.json` entries (`AbilityRequirementFP`, `AbilityRequirementStamina`, `Domain.Abilities` ->
  `Domain.Character`), placed after `IAbilityActivationRequirement` (same from and to; the in-flight quest rows append at the end), and one run of
  `Move-DomainOrderTypes.ps1`: the two files moved to `Domain/Character` (17 lines -> 15 each: the namespace line changes and the file's own
  `using SWLOR.Game.Server.Domain.Character;` and its blank line go, since the type now lives there), and the tool's text rewrite moved the two
  paths in `StaticHelperSource.cs` 88 and 90 and `ClockSeamFiles.txt` 110 and 112. Nothing else was hand-edited. `-Check` exits 0 afterwards.
- **Sites, re-measured at the base.** 52 code files name the types (the 9 server files, `AbilityCatalog.cs`, 1 characterization file, 10 engine
  test files, 31 unit test files), as measured. Every one of them except `StaticHelperSource.cs` (which names them only in path strings) already
  had `using SWLOR.Game.Server.Domain.Character`, so the tool added no using line (it reported 0 added, 2 removed, 0 qualified names, 4 text
  rewrites): the map expected using lines in the files lacking it and found none, so no P5-16u6 or P5-16v1 file changes.
- **Baselines.** `UpwardEdges.txt` loses the three rows of "Baseline lines the d rows remove" (34 -> 31 rows, 60 -> 57 members) and
  `DebtReport.md` follows (Combat -> Abilities 10 -> 7 members, members both ways 1,272 -> 1,269). `CrossDomainEdges.txt` changed only member
  counts (`Domain/Combat -> Domain/Abilities` 12 -> 7, `Domain/Combat -> Domain/Character` 1,315 -> 1,317, `Domain/Abilities ->
  Domain/Character` 420 -> 418, `Feature.TlkOverrides -> Domain/Abilities` 2 -> 1, `Feature/GuiDefinition -> Domain/Abilities` 45 -> 42) and was
  left as it was; the Combat -> Abilities edge stays for d2b (`RecastService`, `ResistanceService`). No other debt line appears; no service count,
  handler, registration or reload state changes; no `Lazy<>` is involved.
- **Departures.** (1) The two entries sit beside `IAbilityActivationRequirement`, not at the end of the list. (2) The moved files lose their own
  `Domain.Character` using (the tool's namespace rewrite; the map's "files keep their usings" holds for every other file). (3) The domain order
  guide's sentence that the requirement classes stay in Abilities gains a note that these two moved.
- **Checks.** Roslyn token comparison, base against head: 6 of 6 members identical (2 classes, 2 constructors, 2 properties); outside the
  types only the namespace and the dropped using differ, and `StaticHelperSource.BuildHomes` differs in the 2 path strings only. CombatSim
  team-fight, solo-boss, twin-pistol-barrage and twin-pistol-crossfire (seed 1, 50 runs, Markdown and JSON) are byte-identical. Unit filters
  (the 10 standard filters plus `ClockSeam`, `AbilitySource` and the row test classes): 1,883 tests, 1,863 passed; the 20 failures fail the same
  way at the base (the worktree has no `SWLOR_Haks` checkout: missing `feat.2da`/`iprp_droidperk.2da`, and repository-root lookups that walk
  out to the main checkout). CharacterizationTests 148 of 148 (no expectation changed), CombatSim.Tests 904 of 904, Architecture.Tests 300 of
  300 after the regeneration; the 7 mechanical scripts exit 0 in `-Check` mode. No reload check: the move changes no service or handler.
- **Engine tests** (`Ability|AbilityBehavior|Composition|Characterization`, 153 tests in 33 categories), base against head: host entry 152 of
  153 on both sides, native entry 152 of 153 on both sides, no per-test outcome difference and no characterization snapshot output. The one
  failure on all four runs is `SpawnReachability` (the `Ability` substring picks it up): `pw_sc_emfbackr`'s adept spawn point sits farther
  from the entrance than its specialist point, a module data finding unrelated to this move. No rerun was needed.
- **Client** (live stack, real hotbar clicks, the test character in `veles_sewers` with natural regeneration held off), base against head: Force
  Lightning I at 0 FP is refused with "Not enough FP. (Required: 4)", and at 43 FP it casts (43 -> 39); Deflector Shield I at 0 stamina is
  refused with "Not enough stamina. (Required: 3)", and at 25 it is used (25 -> 22, the shield's temporary hit points land). The same
  messages and costs on both sides; the requirement objects report `Domain.Abilities` at the base and `Domain.Character` at the head.
## Progress

P5-15c: this map. P5-15d1a: the restore relay and the four lazies it frees (2026-12-07, "P5-15d1a as built" below). P5-15d4a: the roleplay
XP setting defaults move to `Core` (2026-12-08, "P5-15d4a" under "As built"). P5-15d3b: the disguise identity part, the descriptor edit part
and `PlayerNameRules`, freeing the three Character lazies (2026-12-08, "P5-15d3b" under "As built"). P5-15d3e: the instance template push
(2026-12-08, "As built" below). P5-15d2b: the two Combat ports, recast display and trait resistance read (2026-12-08, "P5-15d2b" below).
P5-15d3a: the DM control part and the DM list handler (2026-12-08, "P5-15d3a as built" below). P5-15d3d: the quest service as a method
argument of the encounter kill credit (2026-12-08, "P5-15d3d as built" below). P5-15d3c: the player list refresh relay and the three freed
lazies (2026-12-09, "P5-15d3c as built" below). Next: P5-15d1c.

### P5-15d1a as built (2026-12-07)

Branch `claude/mr-p5-15d1a`, base `12e452d0ce` (the P5-15d base after the master sync). Commits: the relay, its registration and the four lazies;
the handler snapshots and baselines; this record. 28 files, 294 lines added and 51 removed before this record.

- **Parts.**
  - `StatRestoreListenersService : IStatRestoreListenersService` (`Domain/Character`, 44 lines, 0 services; the interface is 17 lines and adds
    `RegisterResourceRestoredListener` to `IResourceRestoredListener`): a `[ReloadState(ReloadStateKind.Runtime)]` list; `ApplyFPRestoredEffects`
    and `ApplyStaminaRestoredEffects` forward to each listener in registration order and throw `InvalidOperationException` when none is
    registered. `ServiceRegistrations.cs` 188 registers it and the `IResourceRestoredListener` alias (342) resolves to it. New
    `GameServices.StatRestoreListeners`, a `ConvertedServices.json` entry and a Character service in `DomainMap.json`.
  - `ResourceRestoredEffectsService` 48 -> 63 lines, 1 -> 2 services (`IStatusEffectApplicationService`, `IStatRestoreListenersService`), with the
    handler `RegisterResourceRestoredListener` (`[BootPhase(BootReload.Rerun)]`, `mod_cache_bef`, ordered after
    `CreatureStatService.RegisterStatEffectListener`). Its riders and the publishers (`StatService` 994, 996) are unchanged.
- **Lazies freed** (`Lazy<IStatService>` -> `IStatService`, `.Value` dropped; 14 lines, file sizes unchanged): `StatusEffectCombatEventService`
  25, 29, 275 (279 lines, 2 services); `StatusEffectDurationService` 22, 30, 414 (418, 6); `MimicryService` 53, 59, 268 (270, 4);
  `ResistanceService` 35, 38, 312, 314, 316 (327, 4).
- **Departures from the map.**
  - The relay ignores a listener it already holds, so a second run of the handler on the same instance cannot double the riders (a reload builds
    a new relay with an empty list). A test covers it.
  - The alias is on `ServiceRegistrations.cs` 342 at this base (341 in the map).
  - `StatServiceDefaultSeamsTests`, not in the map's test files, runs the boot handler in `OneTimeSetUp`: its restore seams go through a real
    container whose relay is empty until the handler runs. `ConvertedServiceContainerTests` only rewords the comment of its `notServices` list.
  - The map expected `Domain/Combat -> Domain/Character` count changes. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member
    counts only and are put back; no edge is added or removed.
  - The hot reload check digests rerun-handler owner fields, not `Runtime` reload state, so a temporary engine test (category `HotReloadPlayers`,
    constructor-injected, no script handler) checked the relay in each generation. It ran at the head and is not committed.
- **Tests.** Old names are kept. New: `StatRestoreListenersServiceTests` (5: one listener once with the same creature and reader for FP and
  Stamina, two in order, a repeated registration kept once, an empty list throws, `Runtime` reload state) and 3 in
  `ResourceRestoredEffectsServiceTests` (the boot handler registers once; it is a `mod_cache_bef` `Rerun` handler; a restore throws before it
  runs). `LazyFor<IStatService>` -> `For<IStatService>` in `StatusEffectServiceDefaultSeamsTests`, `ResistanceServiceTests`, `StatusResistanceTests`,
  `TestMimicry`, `TestStatusEffectCombatEventService` and `TestStatusEffectDurationService`.
- **Snapshots and baselines.** `ScriptHandlerOrder.txt` gains the handler; `HandlerRenames.txt` 316 lists it; `BootHandlerClassification.txt`:
  `mod_cache_bef` 59 -> 60 handlers, `Rerun` 99 -> 100. `DeferredResolution.txt` loses its four d1a lines (19 -> 15 lines, 24 -> 20 parameters);
  `DebtReport.md` is regenerated (members both ways 1,272 -> 1,273 and Character -> Platform 136 -> 137: the relay names Core's `ReloadState`).
- **Proof.**
  - *Unit tests* (`--no-build`, 2 workers): one filter over the general and d1a filters above plus every class that restores FP or Stamina
    through a container (70 names): 4,430 tests, 4,404 passed, 25 failed, 1 skipped. The same 25 fail at the base: 18 read the empty
    `SWLOR_Haks` submodule, and 7 walk up from the worktree to the main checkout and read its source or fail to find a root. The one that reads
    `ResistanceService.cs` (`MimicryTraitBonuses_AreWiredIntoTheStatAndResistancePipelines`) was checked by hand: its needles hold in the worktree.
    `CombatTranscript` matched no test. `SWLOR.Game.Server.CharacterizationTests`: 148 of 148, no expectation changed.
    `SWLOR.Architecture.Tests`: 300 of 300 after the baselines were regenerated.
  - *Mechanical checks*: `Apply-ClockSeam`, `Apply-ContentInjection`, `Apply-EngineSeam`, `Apply-FacadeRemoval`, `Move-DomainOrderTypes`,
    `Move-ServiceTypes` and `Move-SupportNamespaces` with `-Check`: nothing to change. `Move-SupportNamespaces` also warns that a text edit for
    `tools/ExportPlayerMessageAudit.ps1` (a file this change does not touch) finds neither text.
  - *Token comparison* (Roslyn, base against head, the 4 lazy files, the effects service, the relay and its interfaces): 169 members identical,
    15 different, 8 new. The differences are the named rewrites: 4 fields and 4 constructors (`Lazy<IStatService>` -> `IStatService`), 6 seams
    (`.Value` dropped) and the effects service's constructor (the relay parameter). Composition: `RegisterAbilitiesToCharacter` gains the relay,
    the `IResourceRestoredListener` alias target changes, and `GameServices` gains its property.
  - *CombatSim* (`team-fight`, `solo-boss`, `twin-pistol-barrage`, `twin-pistol-crossfire`; seed 1, 50 runs, Markdown and JSON, and the
    `abilities` table) at the base and the head: all nine files byte-identical.
  - *Engine tests*, filter `CombatHealing|StaminaRecovery|StatusEffect|MimicryLoadouts|MimicryTraitPotency|MimicryObservation|Composition|Characterization`,
    base and head: host entry 110 of 110 at both, native entry 110 of 110 at both, no outcome differs.
  - *Hot reload* at the head: `--reloads 2` applied 2 reloads (252 cache and 87 adopted and world digests matched each time, 100 handlers
    rerun). `--engine-filter HotReloadPlayers --reloads 2` applied 2 reloads (254 and 87 digests matched) and all 18 tests passed in all three
    generations; the temporary test found one listener, this build's effects service, in each generation, and a restore applied both Force Lens
    effects.
  - *Client evidence*, base and head Release builds of the same module and haks, one client each in turn, the same test character, a
    temporary driver outside the repository (it reads a command file each second and changes the character through the real services). The same
    steps at both: (A) Saberstaff 15 and Force Lens 1 on a Force Sensitive character (both stats read 8% and 30 s), FP and Stamina drained, the
    player rests with R: FP and Stamina refill, and Force Lens: Attack and Force Lens: Force Attack appear above the portrait at about 30 s,
    refreshed on each restore, and expire about 30 s after the last one. (B) A Mimicry trait (Chitin Guard) at 50% trait potency: Fire and
    Poison read 15 (85% taken) in the driver and on the Resistances tab of the character sheet; Ice 0. (C) Break Morale I from the hot bar on a
    bandit with Trauma 40, with the caster's debuff duration +50%: the combat log shows "Trauma Resistance reduced Flash duration from 45s to
    27s." and the Flash effect wears off 28 s later. Base reports no relay; the head reports the pools' listener is the relay, holding one
    listener (this build's effects service). The driver and chat lines match except timestamps, object IDs, the character's position, the
    bandit's distance and the "readies" line: the base click landed on the floor beside the bandit ("readies Break Morale I."), the head click
    on the bandit ("readies Break Morale I on Bandit."); both gave the bandit the same Flash.
### P5-15d1b

- **Parts.** `StealthConcealmentService` (Combat, 0 services, 52 lines) answers `IStealthConcealmentService : IConcealmentQuery` with
  `IsConcealed`, `IsInvisible`, `IsHiddenByInvisibility`, the private `HasEffect` and the seam `MayHaveScriptType`.
  `StealthEspionageQueryService` (Combat, 1 service: `IStatService`, 37 lines) answers `IStealthEspionageQueryService : IEspionageStealthQuery`
  with `HasGrantedStealth`, `IsStealthDetectionBlocked` and the seam `GetStealthDetectionBlockedAdjustment`. Each has a `GameServices`
  property, a `ConvertedServices.json` and `DomainMap.json` entry and its own tests (`StealthConcealmentServiceTests` 19,
  `StealthEspionageQueryServiceTests` 9).
- **`StealthService.cs`** 906 -> 897 lines, 6 -> 8 services: the four lazies (`IStatService`, `IStatusEffectService`,
  `IStatusEffectApplicationService`, `IEspionageInfiltrationService`) are plain, the two parts are new parameters, the five moved public
  members are one-line forwards (doc comments kept), and `GrantedStealthVariable` is internal so the espionage part reads the same local.
  `ServiceRegistrations.cs` 344-347: the parts are registered and the two aliases resolve them; `RegisterCombat` stays at 150 lines.
- **Baselines.** `DeferredResolution.txt` (and `DebtReport.md`) loses `StealthService.cs -> Character (down) | 4` (24 -> 20 deferred
  parameters); no debt line is added. `PlayerMessageAudit.json` moves four `StealthService.cs` line numbers. `CrossDomainEdges.txt`
  (`Domain/Combat -> Domain/Character` 1315 -> 1321) and `EdgesIntoCoreAndPlatform.txt` (`Domain/Combat -> Domain/Foundation` 911 -> 914)
  differ only in member counts, which the guard does not compare, and were left as they were.
- **Moved code.** 96 members compared base against head: 84 token-identical, 12 different, each a named rewrite (the five forwards, the
  constructor, the four plain fields, `HasGrantedStealth`'s `StealthService.` qualifier and `GrantedStealthVariable` private -> internal).
- **Departures.** (1) The unit and integration test containers' `UnconcealedMessagingService` (`SWLOR.Game.Server.Tests/Support/FacadeContainer.cs`,
  `SWLOR.Game.Server.IntegrationTests/Support/UnconcealedMessagingService.cs`) took `IStealthService`, a holder "Sites" does not list: with the
  lazies plain it closed `StealthService -> IStatService -> PlayerFeedbackService -> IMessagingService -> StealthService` in those containers
  (158 test failures). It now takes `IConcealmentQuery`, the type of the `MessagingService` constructor it calls. (2) The two "The same instance,
  seen through ..." comment lines above the old aliases give way to the parts' registrations, so `RegisterCombat` keeps its 150 lines.
  (3) The doc comments of `ConcealmentRules`, `IConcealmentQuery` and `IEspionageStealthQuery` name the parts that now answer them.
  (4) Client scene: no code gates chat by concealment, so a hidden player's chat emote reaches a nearby observer at base and head alike; the
  scene shows the nearby lines `MessagingService` gates (the interruption line) instead.
- **Engine.** 68/68 on both entries at base and head with identical outcomes; no hot reload check (the row moves no handler or reload state).
- **Client** (base and head, two clients, same steps, identical results). Stealth entered and left; a hostile looter spots a stealthed player
  (Stealth 0) within 4 s and forces the exit with its message; a hidden player's Shared Presence grants the observer a 30 s window ("... Shared
  Presence hides you for up to 30 seconds.", stealth on and off); a hidden interruption line reaches only the caster, a visible one also the
  observer; a hidden Cloud Mind plays no sound and no effect for the observer (sound match 0.11-0.15 against 0.79-0.82 for visible casts in
  the observer's recorded audio; peak pixel change at the looter 20-25 against 179-188); a clouded looter does not spot a player at Stealth 0
  beside it, then detects at once when the cloud ends (with the Espionage infiltration XP).

### P5-15d4a

Branch `claude/mr-p5-15d4a`, base `5412ad5447`. Commits: the move, the baselines, this record. 9 files, 146 lines added and 29 removed before
this record.

- **Part.** `RoleplayXPSettingDefaults` (`Core`, static, 17 lines, 0 services) holds the five fallbacks `ApplicationSettings` reads for the
  roleplay XP settings: `DefaultDailyAllowance`, `DefaultDMPresentAllowance`, `DefaultEventAreaAllowance`, `DefaultPenaltyPercentPerMessage`
  and `DefaultFilePath`. It has the form of `PlayerFileFieldNames`: a constants class, not a service, so no interface, registration,
  `GameServices` property or `ConvertedServices.json` and `DomainMap.json` entry. The `StaticState` guard passes it (`const` fields and one
  `static readonly int?`).
- **Sites (11).** `ApplicationSettings.cs` 167 -> 166 lines: the `Domain.Character` using goes and the five reads (79, 81, 83, 85, 88) name
  `RoleplayXPSettingDefaults`. `OOCAllowance.cs` 84 -> 86: its four setting constants alias the Core ones (`using SWLOR.Game.Server.Core`
  added). `OOCDetectionLoader.cs` 62 -> 63: `DefaultFilePath` aliases the Core one (the same using). No lazy is involved.
- **Baselines.** `UpwardEdges.txt` loses `ApplicationSettings.cs: Platform -> Character | 1`, `DomainCycles.txt` loses
  `Character <-> Platform | 5` and `CrossDomainEdges.txt` loses its `Platform -> Character` block (`Platform/Root -> Domain/Character | 1`).
  `DebtReport.md` is regenerated: domain cycles 10 pairs and 37 edges -> 9 and 32, upward edges 32 rows and 56 members -> 31 and 55, members
  both ways 1,255 -> 1,121, and Platform is in no pair. The other `CrossDomainEdges.txt` lines and `EdgesIntoCoreAndPlatform.txt` changed in
  member counts only, which the guard does not compare, and were put back.
- **Moved code.** Roslyn, base against head, the three files and the new class: 43 members token-identical (38 unchanged members, and the
  five constants at their old homes against their Core declarations), 6 different, 5 new (the Core constants). The differences are the named
  rewrites: the `ApplicationSettings` constructor's five receivers and the five alias initializers. Usings: `Domain.Character` leaves
  `ApplicationSettings`; `Core` joins `OOCAllowance` and `OOCDetectionLoader`.
- **Departures.** (1) `OOCAllowance`'s class doc comment now says its fallbacks are the Core class's, which its constants alias. (2) The unit
  filter `OOCAllowance` matches no test; `RoleplayXPOOCPenaltyTests` (under `RoleplayXP`) and the new tests cover the defaults. (3) The
  `Domain/Character -> Platform/Core` count rise the map expected is put back with the other member counts.
- **Tests.** Old names are kept. New: `RoleplayXPSettingDefaultsTests` (`SWLOR.Game.Server.Tests/Core`, 7): with nothing set each setting
  parses to its Core default and to the Character constant it read before; a blank, whitespace or unreadable value parses to the Core default;
  the Character constants alias the Core defaults; each default is a value the settings keep as given. Unit tests (`--no-build`, 2 workers),
  one filter over the general filters and d4a's (20 names): 1,594 of 1,594 passed (`ApplicationSettings` 29, `RoleplayXP` 157,
  `RoleplayXPSettingDefaults` 7, `OOCAllowance` 0). `SWLOR.Game.Server.CharacterizationTests` 148 of 148, no expectation changed.
  `SWLOR.Architecture.Tests` 300 of 300 after the baselines were regenerated. The seven mechanical scripts with `-Check` change nothing.
- **Engine.** Filter `RoleplayXP|Composition|Characterization`, base and head: host entry 45 of 45 at both, native entry 45 of 45 at both, no
  outcome differs and no characterization snapshot was written. No hot reload check (the row moves no handler or reload state).
- **Client** (base and head Release builds of the same module and haks, one client each in turn, the same character, the test environment,
  the settings left at their defaults). The boot line names the default detection file path at both. The character says in-character Talk
  lines to 53 RP points and sets `RP_SYSTEM_TICKS` to 299 on itself with `/setlocalint`; the next heartbeat shows "You gained 1575 roleplay
  XP." at both, and Redis moves RP points 53 -> 0 and unallocated XP 0 -> 1575 at both, with no out-of-character count. At the base the first
  command line lost its slash to the shell and went out as a Talk line (one RP point), so the head said 53 lines to match.
### P5-15d3b

- **Parts.** `DisguiseIdentityService` (Character, 1 service: `IDBService`, 81 lines) answers `IDisguiseIdentityService` with
  `BuildIdentityKey`, `IsDisguiseIdentityKey`, `GetIdentityKey`, `ShouldScrambleAccountName` and both `GetActiveDisguise`.
  `PlayerDescriptorEditService` (Character, 4 services: `IDBService`, `IPlayerKnownNameService`, `IPlayerNameOverrideService`,
  `IDisguiseIdentityService`, 61 lines) answers `IPlayerDescriptorEditService` with `SetUnknownDisplayName` and its two seams
  (`WriteStructuredLog`, `GetDisguiseIdentityKey`). `PlayerNameRules` (static, 40 lines) holds `SanitizeKnownName`. Each part has a
  `GameServices` property (`DisguiseIdentity`, `PlayerDescriptorEdit`), a `ConvertedServices.json` and `DomainMap.json` entry and its own
  tests (`DisguiseIdentityServiceTests` 11, `PlayerNameRulesTests` 10, three new `PlayerDescriptorServiceTests`).
- **Holders.** `DisguiseService.cs` 884 -> 851 lines, 9 -> 10 services (the identity part); its seven moved members are one-line forwards
  (`GetDisplayDescriptor` to the descriptor service). `PlayerDescriptorService.cs` 334 -> 315 lines, 5 -> 2 services (`IDBService`, the identity
  part); it gains `GetDisplayDescriptor` and loses `SetUnknownDisplayName`. `PlayerNameService.cs` 447 -> 425 lines, 3 -> 3 services (the
  database, the identity part, the descriptor service plain); `SanitizeKnownName` forwards to the rule. `CharacterSocialChatCommand` 228 calls
  the edit part. `ServiceRegistrations.cs` 170 and 180 register the parts; `RegisterAbilitiesToCharacter` is 120 lines.
- **Baselines.** `DeferredResolution.txt` loses `PlayerDescriptorService.cs -> Character (inside) | 1` and
  `PlayerNameService.cs -> Character (inside) | 2` (16 -> 13 deferred parameters); `DebtReport.md` follows and counts one more Character
  member reaching Platform (the edit part's own `WriteStructuredLog` seam: `Character <-> Platform` 133 -> 134, members both ways
  1,255 -> 1,256). No debt line is added. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed only in member counts (most from
  earlier merges) and were left as they were. `PlayerMessageAudit.json` is unchanged (no moved body sends a player message).
- **Moved code.** 144 members compared base against head (the moved members and every member of the four files that stay): 115
  token-identical, 29 different, each a named rewrite: `DisguiseService.IdentityKeyPrefix` in the part's two key members; the display
  descriptor through `_identity.GetActiveDisguise` and its own `GetUnknownDisplayName`; `PlayerNameRules.SanitizeKnownName` in the five
  descriptor sites; `static` on the rule; the seams and `GetAuditIdentity` reading `_identity` or `_playerDescriptor`; the forwards, fields and
  constructors; the chat command's receiver.
- **Departures.** (1) `PlayerDescriptorService.GetDisguiseIdentityKey` (the lazy seam 329-331) reads `_identity.GetIdentityKey`, the same
  member the edit part's copy reads; the map names no text for it. (2) Test files the map does not list: `PlayerTellTranscriptTests` scripts
  the two parts' leaves, and its `PlayerTell.txt` transcript relabels 45 lines (27 `Disguise.GetIdentityKey` -> `DisguiseIdentity.GetIdentityKey`,
  18 `Disguise.GetDisplayDescriptor` -> `PlayerDescriptor.GetDisplayDescriptor`; arguments, results and order unchanged);
  `DisguiseServiceTests` passes the identity part to its two `BenchDisguises`; the `PlayerIdentityAuditTests` harness renames its descriptor
  shim to `PlayerDescriptorEdit` (the chat command's call) and gains a `PlayerNameRules` shim. (3) `PlayerDescriptorServiceTests` scripts
  `UtilPlugin.StripColors`, since the descriptor now calls the static rule.
- **Engine.** 65/65 on both entries at base and head with identical outcomes; no hot reload check (the row moves no handler or reload state).
- **Client** (base and head, two clients, same steps, identical results). `/name A tall scarred pilot` aimed at oneself: the player sees
  "Agan Tarn [A tall scarred pilot]", and the observer sees the gray "A tall scarred pilot" over the player, on the player's chat lines
  and in the native Player List. `/name Cale` aimed at the observer: the player sees "Cale [Quiet Humanoid]" over the observer and on the
  observer's chat lines, while the observer still sees its own name. With the player's own account setting off, a disguise ("A hooded
  spacer", Hide Account Name on) was activated through `/disguises`, Activate and Yes: the observer sees "A hooded spacer" over the player,
  on the player's chat lines and in the Player List, and the player's leave message shows a random account name. The driver's name and
  scramble readbacks and the PublicDescriptors, PrivateNames and PlayerName logs match line for line once times and IDs are masked.
### P5-15d3e

- **Push.** `IAreaService.RecordInstanceTemplateResrefs(IEnumerable<string>)` (51 -> 58 lines) records the instance template area resrefs;
  each call replaces the last list. `PropertyCatalogService.CacheData` (426 -> 428 lines, 1 service) ends with
  `_area.RecordInstanceTemplateResrefs(GetAllInstanceAreaResrefs());`. No new part, port, registration or handler.
- **`AreaService.cs`** 177 -> 186 lines, 2 -> 1 services (`IDBService`). The sites measured at the base `12e452d0ce` match the map: the
  `Lazy<IPropertyService>` field 17, constructor parameter 26 and assignment 29 go, and `RemoveInstancesFromCache` reads its own list at 81
  (was `_property.Value.GetAllInstanceAreaResrefs()` at 78). The list is a `[ReloadState(ReloadStateKind.Runtime)]` field, so the cache digest
  skips it; `AreasByResref` and `PlayersByArea` stay `Carried`. No handler snapshot changes.
- **Reload order.** `ReloadBootstrap.Plan` reruns `AreaService.CacheData` (manifest 26), `PropertyService.CacheData` (51, which calls the
  catalog) and `RemoveInstancesFromCache` (`mod_load`, 104) in that order on boot and on a reload;
  `The_area_cache_and_the_template_record_run_before_the_module_load_removes_the_templates_on_boot_and_on_a_reload` checks both plans.
- **Tests.** `AreaServiceTests` drops its facade container and gains 4 tests (the recorded templates are dropped and other areas kept; only
  the shuttle template is dropped when nothing is recorded; a second record replaces the first and keeps no reference to the caller's list;
  the plan order above). `PropertyCatalogServiceTests` gains 2 (the cache handler records the list once; a real `AreaService` drops the
  templates the catalog records). `PassengerShuttleInteriorTests` builds `AreaService` with the database alone. The three stubs gain the
  member: `PropertyWorld` records each call, `CoxxionBaseDoorsServiceTests` and `ShuttleBench` throw `NotSupportedException`.
- **Baselines.** `DeferredResolution.txt` loses `AreaService.cs -> World (inside) | 1` (19 -> 18 lines and 24 -> 23 parameters at the base; 14 -> 13 and 16 -> 15
  after merging the feature branch at `5412ad5447`); `DebtReport.md`
  follows. `EdgesIntoCoreAndPlatform.txt` (`Domain/World -> Platform/Core` 122 -> 123, the `ReloadState` attribute) changed only a member
  count and was left as it was. No other debt line appears. `PlayerMessageAudit.json` moves `AreaService`'s `EnterArea` message from line 138 to 147.
- **Evidence.** Engine tests (`PropertyInstancePlayers`, `PropertyDeletion`, `PropertyStorage`, `Composition`, `Characterization`) are 49 of 49 on
  both entries at the base and the head, with the same per-test outcomes. The hot reload check passes at the head with 2 reloads, and with
  `--engine-filter HotReloadPlayers` (17 of 17 per generation). `AreaService.AreasByResref` keeps 450 entries and one hash across the boot and
  both reloads; the rerun `CacheData` adds every world area again, so the templates leave only because the catalog's record ran first. In the
  client, base and head match: the saved location stays outside the apartment while the player is inside, a relog returns the player inside
  the apartment, and a shuttle flight keeps the origin starport saved until it lands.
- **Departures.** None.
### P5-15d4b

- **Port and opener.** `IConversationWindow` (Foundation, 24 lines) has `FindOpenSession(player)`, `Open(player, session, tetherObject,
  uiTarget)`, `Close(player, uiTarget)` and `DetachForReload(player)`. `ConversationWindowOpener` (`Feature/GuiDefinition`, 45 lines, 1 service:
  `IGuiService`) builds the `ConversationPayload`, toggles, closes and detaches the conversation window, and reads the open
  `ConversationViewModel`'s session. One `ServiceRegistrations` line follows the `IExamineItemWindowOpener` line (65);
  `ConvertedServiceContainerTests` lists the port with the other ports content answers. `ConversationWindowOpenerTests` has 9 tests.
- **`ConversationService.cs`** 513 -> 506 lines, 2 -> 2 services (`IGuiService` -> `IConversationWindow`, `IDisplayNameLookup`). The sites are the
  measured ones above: usings 7-9 go, the field and constructor take the port, the window opens at 300-301 and 441-442 call `OpenWindow(player,
  session, tetherObject, uiTarget)` instead of building the payload, and the four seams stay protected virtual and forward to the port. The row
  had no `Lazy<>` parameter.
- **Tests.** `ConversationServiceTests` 93 and `SnippetServiceTests` 26 forward `IConversationWindow`; the override at 802 overrides `OpenWindow`
  and records the same payload it recorded before. The two default-seam tests keep their names and reach the GUI service through the opener;
  `The_window_seams_default_to_the_window_port` is new.
- **Baselines** (counts after the merge with P5-16v3). `UpwardEdges.txt` loses `ConversationService.cs: Foundation -> UI | 6` (32 -> 31 rows,
  56 -> 50 members), `LogicToContent.txt` loses `ConversationService.cs -> Feature/GuiDefinition | 2`, its last line (1 -> 0), and
  `DomainCycles.txt` loses `Foundation <-> UI | 4` (10 -> 9). `CrossDomainEdges.txt` loses `Domain/Foundation -> Domain/UI | 6` and
  `Domain/Foundation -> Feature/GuiDefinition | 3`; `DebtReport.md` follows, and `PlayerMessageAudit.json` moves the `NotifyStartFailure` line
  (372 -> 368). `EdgesIntoCoreAndPlatform.txt` (`Feature/GuiDefinition -> Domain/Foundation` rises by 3) changed only a member count and was
  left as it was. No other debt line appears.
- **Moved code.** 41 comparisons base against head: 30 token-identical, 11 different, each a named rewrite (the constructor, the two window
  opens, the four seams and the four bodies in the opener, which read `Gui.` for `_gui.`).
- **Departures.** (1) The opener holds the GUI service as the property `Gui` (the shape `ContentMemberShapes` requires of content), so its bodies
  read `Gui.` where the service read `_gui.`; the service's field is `_window`. (2) The port has no `GameServices` property and no
  `ConvertedServices.json` or `DomainMap.json` entry, like `IExamineItemWindowOpener`. (3) The hot reload check opens no conversation, so a
  live client scene shows the conversation carried across a reload (below).
- **Engine.** 74 tests (the map's categories plus `Composition` and `Characterization`) on both entries at base and head: 57 passed and 17
  skipped (`HotReloadPlayers`, which needs hot reload) on each, with identical outcomes. The hot reload check at head passes with `--reloads 2`
  (252 cache and 87 world digests match per generation) and with `--engine-filter HotReloadPlayers` (17 of 17, 254 and 87 digests).
- **Client** (base and head, one client, same steps, identical results). Quartermaster Tobin Raye's conversation opens, a choice is taken, "Not
  right now" closes it and a click reopens it. With the conversation open, `SWLOR.CLI --reload` replaces the running build (hot reload on): the
  window comes back after the reload and a choice works in the new generation. Walking away and pressing a choice closes the window with "You
  have moved too far away from the Quartermaster Tobin Raye." The Medical Registration Terminal opens its menu conversation, which closes from
  its close button.

### P5-15d3a as built (2026-12-08)

Branch `claude/mr-p5-15d3a`, base `59cdd90204` (after P5-16v4). Commits: the control part, the DM list handler and the tests; the
baselines; this record. 47 files, 506 lines added and 129 removed before this record.

- **Parts.**
  - `DMPresenceControlService : IDMPresenceControlService : IDMWindowPresence` (`Domain/Administration`, 66 lines, 0 services; the interface
    is 44 lines): `GetDM`, `GetControlledCreature`, `IsControlledByDM`, `GetShownOn` and `GetWindowTargets` (private -> public) move
    token-identical, `SetWindowTarget` is new, and `_windowTargets` is `Carried` with
    `[ReloadCarriedFrom("SWLOR.Game.Server.Domain.Administration.DMPresenceService")]`. `ServiceRegistrations.cs` 164 registers it and the
    `IDMWindowPresence` alias (165) resolves to it. New `GameServices.DMPresenceControl`, a `ConvertedServices.json` entry and an
    Administration service in `DomainMap.json`.
  - `DMPresenceService` 313 -> 299 lines, 3 -> 4 services (`IDMObjectSearchService`, `IGuiService`, `ISpaceModeQuery`,
    `IDMPresenceControlService`): the five moved members are one-line forwards, the two writes call `SetWindowTarget`, and the handler
    `TogglePlayerListForDM` (`mod_gui_event`, no `BootPhase`) toggles the DM list when a DM controls the player who opens the native player
    list panel, and does nothing otherwise. `IDMPresenceService` gains `ToggleWindow` (131 lines); `IDMWindowPresence` loses it (29 lines).
  - `GuiService` 973 -> 972 lines, 4 services: the `GuiPanel.PlayerList` branch of `ReplaceNWNGuis` toggles the player window only when no
    DM controls the player. `DMObjectSearchService` takes `IDMPresenceControlService` (93 lines, 1 service).
- **Lazies freed.** `Lazy<IDMObjectSearchService>` and `Lazy<IGuiService>` in `DMPresenceService` (11 `.Value` lines); the
  `DMPresenceService -> IDMObjectSearchService` and `-> IGuiService` cycles are gone.
- **Departures from the map.**
  - The alias was on `ServiceRegistrations.cs` 164 at this base (159 in the map); the part's registration takes 164 and the alias is 165.
  - `GetWindowTargets` is public on the part (`IDMPresenceControlService` declares it with `SetWindowTarget`).
  - `CrossDomainEdges.txt` gains two edges where the map expected none: `Feature.Jukebox -> Domain/Administration` and
    `Feature/ItemDefinition -> Domain/Administration` (`MusicPlayerItemDefinition`), the two content callers of `DMPresence.ToggleWindow`,
    which now names `IDMPresenceService`, not `IDMWindowPresence`. Both point down from content into logic. Member-count-only changes
    there and in `EdgesIntoCoreAndPlatform.txt` are put back.
  - Tests the map does not name: the seven harnesses that compile the moved members from source now read them from
    `DMPresenceControlService.cs` (`AppearanceEditorSettingsTests`, `AppearanceEditorPossessionFeedbackTests`, `DMChatRoutingTests`,
    `DMPossessionBroadcastTests`, `DMPossessionPlayerLoopTests`, `DMSettingsWindowTests`, `HoloComCallTargetTests`); the
    `DMToolbarPossessionTests` stand-in also compiles `SetWindowTarget` and answers the part through it, with a plain `_gui` field; and
    `SplitBootHandlerTests` lists `Service.Gui.ReplaceNWNGuis` as a split whose parts are not boot handlers.
  - The old `GuiServiceTests` test of the DM branch keeps its name and now asserts that the window service only asks who is acting.
  - The comment above `GetAreaJumpLocations` and a comment in the `ReplaceNWNGuis` branch name the part and the handler.
- **Tests.** Old names are kept. New: `DMPresenceControlServiceTests` (9: no services and the window presence port, targets before and
  after a window opens elsewhere, per DM and per window, the last target kept and the avatar never listed twice, `GetShownOn` for a DM and
  for a player, a possessing DM in both possession types, a player, the carried field and its former owner), 6 in `DMPresenceServiceTests`
  (9 cases: the targets go to the part; the handler for a possessing DM in both possession types, a DM on the avatar, a player, other panels
  and events, and its `mod_gui_event` registration) and 1 in `GuiServiceTests` (the panel opens the list for a player and not for a
  controlling DM). Every test construction of `DMPresenceService` takes the part.
- **Snapshots and baselines.** `HandlerRenames.txt` 210 splits `Service.Gui.ReplaceNWNGuis` into `GuiService.ReplaceNWNGuis` and
  `DMPresenceService.TogglePlayerListForDM`; `ScriptHandlerOrder.txt` 889 runs the handler after `GuiService.ReplaceNWNGuis`;
  `ReloadAdoption.txt` 101 names the part's field; `ReloadCarryHistory.txt` gains the part's key (the old key stays, now line 18).
  `PlayerMessageAudit.json` moves two `DMPresenceService.cs` line numbers and one `GuiService.cs` line number. `DeferredResolution.txt` loses
  its two d3a lines (14 -> 12 lines, 16 -> 14 parameters); `DebtReport.md` is regenerated (members both ways 1,249 -> 1,248). No debt line is
  added.
- **Proof.**
  - *Unit tests* (`--no-build`, 2 workers): one filter over the d3a test files and guards (36 `FullyQualifiedName~` terms, each matching a
    test): 3,366 tests, 3,360 passed, 6 failed. 5 read the empty `SWLOR_Haks` submodule (they fail at the base too); 1,
    `SplitBootHandlerTests`, was fixed (the split above) and passes, 4 of 4. `SWLOR.Game.Server.CharacterizationTests`: 148 of 148, no
    expectation changed. `SWLOR.Architecture.Tests`: 300 of 300 after the baselines were regenerated.
  - *Mechanical checks*: the seven scripts with `-Check`: nothing to change (`Move-SupportNamespaces` repeats its warning about
    `tools/ExportPlayerMessageAudit.ps1`, a file this change does not touch).
  - *Token comparison* (Roslyn, base against head, the changed source files): 149 members identical, 16 different, 10 new, 2 removed. The
    differences are the named rewrites: the two plain fields and `.Value` dropped (`CloseWindow`, `ShowWindow`, `ToggleWindow`,
    `GetAreaJumpLocations`), the five forwards, the two `SetWindowTarget` writes, `GetWindowTargets` private -> public, the carried field's
    `ReloadCarriedFrom`, `DMObjectSearchService`'s field type, the `ReplaceNWNGuis` branch and the registration. The moved members of the
    part and `ToggleWindow` on `IDMPresenceService` are token-identical.
  - *Engine tests*, filter `DMToolbar|DMPossessedName|DMLimbo|DMPlayerExamine|PlayerList|HotReloadPlayers|Composition|Characterization`,
    base and head: 85 tests on each entry at each side, 68 passed and 17 skipped (the `HotReloadPlayers` tests outside the reload check), no
    outcome differs.
  - *Hot reload* at the head: `--reloads 2` applied 2 reloads (252 cache and 87 adopted and world digests matched each time, 103 handlers
    rerun) and passed. `--engine-filter HotReloadPlayers --reloads 2` applied 2 reloads (254 cache and 87 adopted and world digests
    matched each time) and a temporary engine test (constructor-injected, no
    script handler, not committed) passed in all three generations: one `TogglePlayerListForDM` handler bound to this build's
    `DMPresenceService`, the DM's window target on a second player kept across each reload, the list still open there, and `ToggleWindow`
    from the DM's avatar closed it there and opened it on the avatar. One test fails in every generation:
    `HotReloadStatusEffectKeysEngineTests` expects 71 status effect keys and finds 74. It fails at the base too: P5-16v3 took
    `StatusEffectKey` from 71 keys to 74, the base has the same 74 and the same assertion, and neither file is in this change.
  - *Client evidence*, base and head Release builds of the same module and haks, one stack at a time, two clients (the DM and a player on
    one key), a temporary driver outside the repository (it spawns the creature to possess, renames the DM's stored key for the second
    client, and logs each native panel event and where the list is open; every window, the possession and the search are client inputs).
    The same steps at both: (S1) the DM presses P: the player list opens on the avatar with the DM row and the DM buttons, and P closes it;
    (S2) the player presses P: the player list opens for the player (without the DM row) and P closes it; (S3) the DM takes control of a
    civilian through the radial menu and presses P: the list opens on the civilian (two online, the DM buttons shown) and P closes it;
    (S4) still possessing, the DM toolbar's Chooser opens on the civilian, and Creatures with Current area lists the civilian's area
    (10 matches, the two civilians among them) while the avatar is in no area. Each press toggled the list once. The driver logs match line
    for line except timestamps, object IDs and the moment the civilian was spawned.
- **Merged with the feature branch** at `01d468c6a2` (after P5-15d2a, P5-15d4b, P5-15d3e, P5-6c1, P5-15d3b and P5-15d4a). Conflicts were
  only in `DeferredResolution.txt`, `DebtReport.md` and this map, and both sides are kept. After the merge `ServiceRegistrations.cs` registers
  the part at 166 and the alias at 167, and `DeferredResolution.txt` goes from 11 to 9 lines (12 -> 10 parameters) against the feature
  branch. The regenerated edge baselines changed only in member counts, which are put back; the two content -> Administration edges stay.
  The boot and handler snapshots match what the merged tree registers. On the merged tree: `SWLOR.Architecture.Tests` 300 of 300,
  `SWLOR.Game.Server.CharacterizationTests` 148 of 148, the seven `-Check` scripts change nothing (`Move-SupportNamespaces` adds a warning
  about a `ClockSeamSourceGuardTests.cs` text edit from the feature branch), and a narrower unit filter (35 `FullyQualifiedName~` terms over
  the d3a test files and guards, 34 of them matching tests) passes all 2,002 tests. The first run passed 1,847 and then its test host sat
  idle until the 10-minute hang timeout stopped it; the other 155 passed in a run of their 15 classes (205 of 205, 2 minutes).

### P5-15d3d as built (2026-12-08)

Branch `claude/mr-p5-15d3d`, base `c3c4fce1b8` (P5-15d3a's head). Commits: the method argument and its tests; the baselines and the player
message audit; this record. 12 files, 74 lines added and 36 removed before this record.

- **Change.** `QuestEncounterService` 561 -> 560 lines, 5 -> 4 services: the `Lazy<IQuestService>` field (53), its constructor parameter (55)
  and assignment (61) are gone; the public `ProgressKillCredit` (176) takes `IQuestService quests` and passes it to the private
  `ProgressKillCredit` (252), whose read (268) is `quests.GetQuestById(questId)`. `IQuestEncounterService` (67 lines) declares the new
  parameter (35). `QuestService` (934 lines, 8 services, unchanged) passes `this` at 561, its one caller. `DependencyInjection.md` 225 names
  the method argument where it named the lazy.
- **Lazy removed.** `Lazy<IQuestService>` in `QuestEncounterService`; the `QuestEncounterService -> IQuestService` cycle is gone. No boot
  list, handler or reload state changes, so there is no reload check.
- **Departures from the map.**
  - Sites at this base: field 53, constructor 55, assignment 61, public method 176, its call 182, private method 252, lazy read 268,
    `IQuestEncounterService.cs` 35, `QuestService.cs` 561 (the map has 47, 49, 55, 170, 176, 242, 262 and 527, measured before P5-12i1/i2).
  - `QuestKillCreditTests` compiles the handler body into a static stand-in, which has no `this`: it rewrites the argument to the stand-in's
    `Registry` object, and its `ProgressKillCredit` stand-in takes the extra parameter.
  - Unit tests that resolved the quest service through the lazy now pass the installed registry (`_facades.Get<IQuestService>()`) to
    `ProgressKillCredit`; `QuestServices.CreateEncounters` drops `LazyFor<IQuestService>()`.
- **Tests.** Old names are kept. New: `QuestEncounterServiceTests.ProgressKillCredit_reads_each_quest_from_the_registry_it_is_given` (the
  quest is read from the given registry, once per quest id) and
  `QuestServiceTests.ProgressKillTargetObjectives_gives_the_encounter_kill_credit_this_registry` (the handler passes the creature, its group
  and itself). `DeadPlayerXPTests` reads the new call text.
- **Snapshots and baselines.** `DeferredResolution.txt` loses `QuestEncounterService.cs -> Quests (inside) | 1` (12 -> 11 lines, 14 -> 13
  parameters); `DebtReport.md` is regenerated (inside one domain 6 -> 5, 8 -> 7 files). `PlayerMessageAudit.json` moves eight
  `QuestEncounterService.cs` line numbers. `CrossDomainEdges.txt` and `EdgesIntoCoreAndPlatform.txt` changed in member counts only (no edge
  added or removed) and are put back. No debt line is added.
- **Proof.**
  - *Unit tests* (`--no-build`, 2 workers, `NUnit.AssemblySelectLimit=100000`): one filter over the d3d test files and the guards (20
    `FullyQualifiedName~` terms, each matching a test): 2,211 tests, 2,210 passed, 1 failed
    (`CapstoneQuestDefinitionTests.GeneratedSignatureAbilityFeatRows_UseAbilityNames` reads the empty `SWLOR_Haks` submodule; the base has the
    same empty folder and the same test file). Without the limit the adapter ran the whole assembly once the filter matched more than its
    default 2,000 tests, and `ReactionRecipeTests.EveryRecipeCanBeFinishedAtItsLevelFromEveryStartingPosition(VenomCoating1)` (outside the
    filter) kept one worker spinning in NUnit's work item completion (28 CPU minutes when that run was stopped).
    `SWLOR.Game.Server.CharacterizationTests`: 148 of 148, no expectation changed. `SWLOR.Architecture.Tests`: 300 of 300 after the baselines were regenerated.
  - *Mechanical checks*: the seven scripts with `-Check`: nothing to change (`Move-SupportNamespaces` repeats its warnings about
    `tools/ExportPlayerMessageAudit.ps1` and `ClockSeamSourceGuardTests.cs`, files this change does not touch).
  - *Token comparison* (Roslyn, base against head, the three source files): 125 members identical, 5 different, 1 removed. The differences
    are the named rewrites: the constructor (the lazy parameter and assignment), both `ProgressKillCredit` methods (the parameter, the
    forwarded argument, `_quest.Value` -> `quests`), the interface method (the parameter) and `ProgressKillTargetObjectives` (`, this`); the
    removed member is the `_quest` field.
  - *Engine tests*, filter `CapstoneProof|Composition|Characterization` (the kill scenarios are in `Characterization`), base and head: host
    entry 48 of 48 at both; native entry 48 of 48 at the base and 47 of 48 at the head, where the `CapstoneProof` beast step ("The master's
    own hit does not prove primal_overrun") failed under load and passed alone on both sides. No outcome differs. No CombatSim or CraftSim:
    the change touches no combat or crafting formula.
  - *Client evidence*, base and head Release builds of the same module and haks, one stack at a time, two clients on one key (Agan Tarn and
    Cale Tarn, a second character with its own UUID), a temporary driver outside the repository (it completes the prerequisite quest and
    accepts "Glass in the Blood" for both, forms the engine party, moves both beside the encounter call, clears the area's other creatures,
    leaves the butcher at 1 HP and renames the first client's stored key). The same steps at both: Agan clicks the hidden encounter call in
    the Viscara Sewers Depths ("The encounter has begun."), the Blood Frenzy Butcher spawns and attacks, Agan clicks it and kills it. Both
    clients then show "[Glass in the Blood] Blood Frenzy Butcher remaining: 0 {COMPLETE}", "Objective for quest 'Glass in the Blood'
    complete!" and the Adrenal Glass key item, and both journals move from state 1 ("Defeat the Blood Frenzy Butcher ...") to state 2 ("The
    Blood Frenzy Butcher is dead and the adrenal glass is yours. Return to Sera Vonn."); the head also captured both state 1 journals.
    Cale, about 5 m away and never attacking, was on the butcher's enmity table at both sides as well as in Agan's party. The quest chat lines
    and the driver's encounter, weak and death lines match except timestamps and object IDs.
- **Merged with P5-15d3a** at `348dfa42c7` (its merge of the feature branch at `01d468c6a2`). Conflicts were only in `DebtReport.md` and
  this map, and both sides are kept. `DeferredResolution.txt` goes from 9 to 8 lines (10 -> 9 parameters) against P5-15d3a, and
  `PlayerMessageAudit.json` regenerates to the merged result. The regenerated edge baselines changed only in member counts, which are put
  back. On the merged tree: `SWLOR.Architecture.Tests` 300 of 300, `SWLOR.Game.Server.CharacterizationTests` 148 of 148, the seven `-Check`
  scripts change nothing, and the same 20-term unit filter runs 2,224 tests, 2,223 passed and the same `SWLOR_Haks` test failed.
### P5-15d2b

- **The ports.** `IRecastDelayDisplay` (`Domain/Combat`, 21 lines) holds `ApplyRecastDelay`, `RefreshRecastDelay` and `ClearRecastDelay`,
  moved with their doc comments from `IAbilityCooldownVisualService` (39 -> 31 lines), which now extends it. `IMimicryResistanceQuery`
  (`Domain/Combat`, 17 lines) holds `GetResistanceBonus`, moved from `IMimicryService` (81 -> 76 lines), which now extends it. The
  implementations do not change. `RecastService` (257 lines, 2 services) and `ResistanceService` (327 lines, 4 services) change only the
  field and constructor parameter types (`RecastService.cs` 26, 28; `ResistanceService.cs` 34, 38); the calls at 142, 196, 204, 209 and 241
  keep their text. Both files keep their `Domain.Abilities` using, as in d2a; the scanners do not read usings. Other holders of the Abilities
  interfaces (`SpaceService`, `StatusResistanceTests`, `TwinPistolPerkTests`, the engine tests) still compile through the base interfaces and
  are unchanged.
- **Registrations.** `ServiceRegistrations.cs` 121 and 151 (622 -> 626 lines after the merge, each alias with a one-line comment) resolve
  `IRecastDelayDisplay` to the `IAbilityCooldownVisualService` singleton and `IMimicryResistanceQuery` to the `IMimicryService` singleton.
  The ports get no `GameServices`, `ConvertedServices.json` or `DomainMap.json` entry. `ConvertedServiceContainerTests` adds both to
  `notServices`, and `InvertedInterfaceRegistrationTests` gains the two pairs, so the container shows each alias resolves to the Abilities
  instance. The constructor graph keeps its edges: each alias resolves the instance the service held before.
- **Baselines.** `UpwardEdges.txt` loses `RecastService.cs: Combat -> Abilities | 4` and `ResistanceService.cs: Combat -> Abilities | 3`.
  `DomainCycles.txt` loses `Abilities <-> Combat | 2`. `CrossDomainEdges.txt` loses `Domain/Combat -> Domain/Abilities | 12` and its
  heading. `DebtReport.md` is regenerated; after the merge with P5-15d3b, d3e, d4a and d4b: domain cycles 8 -> 7 (28 -> 26 edges,
  members both ways 980 -> 576), upward entries 27 -> 25 (46 -> 39 members). The regeneration's other `CrossDomainEdges.txt` and
  `EdgesIntoCoreAndPlatform.txt` changes were member counts only and were put back. No debt line appears.
- **Departures.** None in the code. The client scene uses Rampart: 60 s recast, self, no target, in the deployed haks.
- **Checks.**
  - *Unit tests* (`--no-build`, 2 workers): `Recast`, `Resistance`, `Mimicry`, `PerksWindow`, `CrossSkillPerkInteractionSafety`,
    `DMPossessedCombatTarget`, `CombatDamage`, `AbilityCooldownVisual`, `LazyDependencyCycle`, `InvertedInterfaceRegistration`,
    `ConvertedService`, `FacadeRemovalData`, `HandlerRename`, `BootHandler`, `ScriptHandler`, `Reload`, `StaticHelperSource`,
    `PlayerMessageAudit`, `ClockSeam`, `TwinPistolPerk` and `SpaceTranscript`. Every filter matched tests. Results: 2,227 tests, 2,215
    passed, 11 failed, 1 skipped. The base build gives the same 12 outcomes: 8 read the empty `SWLOR_Haks` submodule, and 3 walk up to the
    repository root. One of those is `MimicryTraitBonuses_AreWiredIntoTheStatAndResistancePipelines`; its needles were checked by hand and
    hold in the worktree. Every old test name is kept; the two new tests drive each Abilities service through its port.
  - *Other test projects:* `SWLOR.Game.Server.CharacterizationTests` 148 of 148 with no expectation changed; `SWLOR.Architecture.Tests` 300
    of 300 after the regeneration.
  - *Mechanical checks:* the 7 scripts exit 0 in `-Check` mode.
  - *Token comparison* (Roslyn, base against head; 2 services, 2 interfaces with their ports, the 2 implementations, `ServiceRegistrations`
    and the 6 test files): 374 members identical, 10 different, 2 removed, 6 new. The 4 moved interface members are identical in their new
    owners. Each difference is a named rewrite:
    - the 2 fields and the 2 constructors' parameter types (counted as removed and new, since the key holds the parameter types);
    - the 2 interface headers (the base interface);
    - the 2 aliases in `RegisterAbilitiesToCharacter`;
    - 3 test doubles built from the ports;
    - the `Pairs` list and the `notServices` list.
    The other new members are the 2 port types and the 2 tests.
  - *CombatSim:* `team-fight`, `solo-boss`, `twin-pistol-barrage` and `twin-pistol-crossfire` (seed 1, 50 runs, Markdown and JSON), and the
    `abilities` table, are byte-identical at base and head. Only the echoed output path in the console differs.
  - *Engine tests:* `CooldownFeedback|SpaceRecast|DroidCooldown|MimicryTraitPotency|Composition|Characterization` (56 tests). Host entry
    56 of 56 and native entry 56 of 56, at base and head. No per-test outcome differs, and no characterization snapshot output appears.
    No reload check: d2b moves no handler or reload state.
  - *Client* (live stack, native entry, one client, the test character in `ooc_area`; base and head Release builds of the same module; a
    temporary driver outside the repository):
    - The driver reports the fields' declared types: the Abilities interfaces at the base, the Combat ports at the head. At both, each field
      holds the container's Abilities instance.
    - (A) Rampart on F1, used with real key presses:
      - The icon greys out (stage 0) and the recharge ring grows.
      - A second press during recast shows "This ability can be used in N seconds."
      - Reducing the recast by 15 s with 18 to 21 s left (`IRecastService.ReduceRecastDelay`) jumps the ring to stage 5.
      - After it expires, the icon returns and F1 works again.
      - Reducing by 999 s mid-recast clears the ring at once, and F1 works again.
    - (B) Chitin Guard slotted at 50% trait potency: Fire and Poison read 15 (85% taken) and Ice 0, in the driver and on the Resistances tab
      of the character sheet.
    - The same icons, messages and values at both sides. Times, the countdown second and the ring stage at a press differ with the timing
      of each press under load. At the head, one extra reduction landed with 10 s left and cleared the ring, and the next use repeated the
      15 s reduction.

### P5-15d3c as built (2026-12-09)

Rule 3, the same form as P5-15d1a's `StatRestoreListenersService`: a relay owned by Character that Social's list registers with.

- **New** `PlayerNameListRefreshService` (Character, `IPlayerNameListRefreshService : IPlayerListRefresh`, 0 services). `QueueRefresh` forwards
  to each registered listener in order and throws on an empty list; `RegisterPlayerListRefresh` adds one and ignores a repeat. The list is
  `[ReloadState(Runtime)]`. The `IPlayerListRefresh` alias in `ServiceRegistrations.cs` (line 592 here, 526 in the map's older numbering) now
  resolves to the relay.
- **`PlayerListService`** (Social, now 10 services, the limit is over 10) registers itself through the boot handler `RegisterPlayerListRefresh`
  (`mod_cache_aft`, `Rerun`, right after `GuiService.CacheData`). `Lazy<IDisguiseService>`, `Lazy<IHoloComService>` and
  `Lazy<IPlayerNameOverrideService>` are plain constructor parameters; deferred resolution goes from 8 to 6 lines, 9 to 6 parameters.
- **Departures from the map.** The "Space too if still there" part did not apply: P5-6d2 already replaced `Lazy<ISpaceService>` with
  `ISpaceModeQuery`. `SplitBootHandlerTests` lists `Service.Gui.CacheData` as a split master handler because of the handler added beside it.
  The regenerated edge baselines changed only in member counts and are put back. `PlayerListServiceTests.cs` overlaps the P5-9d2 branch
  on different lines (that branch's line 908 and `HoloComCallTargetTests.cs`).
- **Tests.** New `PlayerNameListRefreshServiceTests` (5) and two registration tests in `PlayerListServiceTests`; every old test name is kept.
  A filter over the boot, split boot, relay, inverted registration, lazy cycle, player list, script handler and rename tests passes 540 of 540;
  `SWLOR.Architecture.Tests` 300 of 300 after regenerating the baselines; `SWLOR.Game.Server.CharacterizationTests` 148 of 148 unchanged; the
  seven `-Check` scripts change nothing. Three tests that read the empty `SWLOR_Haks` folder of a worktree fail the same way at the base.
- **Engine** (filter `PlayerList|PlayerName|Composition|Characterization`, 65 tests): the host and native entries each pass 65 of 65 at the
  base and at the head, with identical per-test outcomes. **Hot reload** (`run-hot-reload-check.sh --reloads 2`): both reloads Applied and every
  digest matches; with `--engine-filter HotReloadPlayers` the same holds and 17 of 18 pass, the failure being the status effect key test
  (71 expected, 74 found) that is not related to this change. A temporary engine test, not committed, showed after every reload that the relay
  holds exactly one listener, this build's list, and that a refresh request reaches it.
- **Client** (two clients, base against head, the second client opens the list with P): `/afk` typed on one client turns the other's row to
  "Unassigned [AFK]"; a known name set shows "Agan_Tar... [AFK]"; a HoloCom call enables Answer and Decline. Base and head look the same.
  The head relay reported one listener, the list. The hot reload was checked by the engine run above, not on the live stack.
- **Review fix.** The register handler reruns on a hot reload, so the boot cache digest reads `PlayerListService`'s fields: the queued
  refresh flag and the exiting player set are transient event state and are now `[ReloadState(Runtime)]` (Codex, #3741).
