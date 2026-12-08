# SWLOR.Game.Server Guides

One line per guide. Rule guides are required reading before working in their area; the root `AGENTS.md` points to each one under Guides.

## Rules and procedures

- [CodingStandards.md](CodingStandards.md): code conventions, Module JSON editing, StatType design, TLK and 2DA data.
- [ContentStandards.md](ContentStandards.md): balance standards, item generation, loot, phenotypes, ship-access locations.
- [SkillPerkStandards.md](SkillPerkStandards.md): skill/perk progression, cross-skill gameplay, shared mechanics, balance evidence, and player descriptions.
- [Migrations.md](Migrations.md): one migration per release, one pass per data set, server before player, saved-data item sweeps.
- [PullRequests.md](PullRequests.md): branches, the Codex review loop, review threads, public text.
- [AgentEnvironment.md](AgentEnvironment.md): worktrees and the `SWLOR_Haks` submodule, git network fixes, shared-machine and disk hygiene, builds, local deploy, cloud sessions.
- [InEngineVisualVerification.md](InEngineVisualVerification.md): required NWN client evidence for every change, offline and on a live server.
- [EngineTesting.md](EngineTesting.md): `[EngineTest]` in-engine tests, including persistence and migration coverage.
- [AbilityTargeting.md](AbilityTargeting.md): active ability targeting, native feat/spell rows, quick-cast variants.
- [IconStandards.md](IconStandards.md): gameplay icon color, uniqueness, rank badges, generation, audits.
- [KeyItemIconStandards.md](KeyItemIconStandards.md): key item (`iki_`) icon format and placement.
- [VisualEffectSelection.md](VisualEffectSelection.md) and [VisualEffectReference.csv](VisualEffectReference.csv): choosing VFX by gameplay moment.
- [Conversations.md](Conversations.md): authored dialogue graphs in `ConversationData/`.
- [PlayerIdentity.md](PlayerIdentity.md): showing player names through the `PlayerName` service.
- [PlayerFeedback.md](PlayerFeedback.md): which player messages stay enabled in Production.
- [ItemAppearanceRules.md](ItemAppearanceRules.md): choosing item models; reserved helmet model 223.
- [GarmentModelRules.md](GarmentModelRules.md): wearable part/robe baselines, fit and motion preservation, generator ownership, regression guards and native acceptance.
- [EconomyRestrictedItems.md](EconomyRestrictedItems.md): keeping NPC-only and unobtainable items out of player economy surfaces.
- [NpcHitPoints.md](NpcHitPoints.md): creature HP, stat skins, and the 16-bit HP limit.
- [NuiLayoutRules.md](NuiLayoutRules.md) and [GuiWindowAuthoring.md](GuiWindowAuthoring.md): NUI layout rules and building a window end to end.
- [DesignBibleWorkbookRules.md](DesignBibleWorkbookRules.md): editing Design Bible workbooks safely.
- [QuestContentValidation.md](QuestContentValidation.md): the quest audit and what it enforces.

## Architecture reference

- [ProjectStructure.md](ProjectStructure.md): solution layout and build setup.
- [CoreSystems.md](CoreSystems.md): NWScript/NWNX wrappers, async, GUI framework.
- [Services.md](Services.md): the static game services.
- [DependencyInjection.md](DependencyInjection.md): the service container, the `GameServices` accessor, and how to convert a service (the recipe, with the pilot as the example).
- [Entities.md](Entities.md): Redis-persisted entities and queries.
- [Features.md](Features.md) and [Builders.md](Builders.md): content definitions and their builders.
- [AbilityDefinitions.md](AbilityDefinitions.md): ability definitions in practice.
- [DualWieldCombat.md](DualWieldCombat.md): dual-wield and double-weapon attack timing.
- [Weather.md](Weather.md): the weather service.
- [Deployment.md](Deployment.md): Docker, environments, the .NET entry, monitoring.
- [HotReload.md](HotReload.md): replacing the game build of a running development or test server, what a reload keeps and loses, and the rules for code that must survive it.

## Content pipelines

- [BlasterModelImport.md](BlasterModelImport.md) and [RifleModelImport.md](RifleModelImport.md): weapon model import and fitting.
- [WeaponHandFit.md](WeaponHandFit.md): how a held pistol or rifle is seated in each body's hand; deriving and reviewing a move without the client.
- [TintMapRendering.md](TintMapRendering.md): tint material rendering.
- [MimicryBalance.md](MimicryBalance.md): the Mimicry technique balance model.

## Plans, audits, and data

- [MaintainabilityRefactorPlan.md](MaintainabilityRefactorPlan.md) , [MaintainabilityRefactorStatus.md](MaintainabilityRefactorStatus.md), [MaintainabilityRefactorSpecs.md](MaintainabilityRefactorSpecs.md), [MaintainabilityRefactorFacadeRemoval.md](MaintainabilityRefactorFacadeRemoval.md) and [MaintainabilityRefactorAgentBrief.md](MaintainabilityRefactorAgentBrief.md): the testability, dependency-injection and hot-reload refactor on `feature/maintainability-refactor`, and its progress and handoff. The Phase 5 part maps are [MaintainabilityRefactorAbilitySplit.md](MaintainabilityRefactorAbilitySplit.md), [MaintainabilityRefactorStatSplit.md](MaintainabilityRefactorStatSplit.md), [MaintainabilityRefactorStatusEffectSplit.md](MaintainabilityRefactorStatusEffectSplit.md), [MaintainabilityRefactorCreaturesSplit.md](MaintainabilityRefactorCreaturesSplit.md) and [MaintainabilityRefactorWeaponAbilitySplit.md](MaintainabilityRefactorWeaponAbilitySplit.md) (P5-16f).
- [CraftingRevampPlan.md](CraftingRevampPlan.md), [PlayerRecognitionAndDisguisesPlan.md](PlayerRecognitionAndDisguisesPlan.md), [BeastMutationExpansionPlan.md](BeastMutationExpansionPlan.md), [VelesTradeConcourse.md](VelesTradeConcourse.md): feature plans.
- [MaintainabilityRefactorAppearanceEditorSplit.md](MaintainabilityRefactorAppearanceEditorSplit.md): part map for splitting `AppearanceEditorViewModel` (P5-16e), next to the other refactor part maps (`MaintainabilityRefactorCombatSplit.md`, `MaintainabilityRefactorAbilitySplit.md`, `MaintainabilityRefactorStatSplit.md`, `MaintainabilityRefactorCreaturesSplit.md`).
- [MaintainabilityRefactorViewModelSplit.md](MaintainabilityRefactorViewModelSplit.md): part map for the remaining view models over the limits (`PerksViewModel`, `CharacterSheetViewModel`, `PlayerGuideViewModel`, `IncubatorViewModel`, `DisguiseViewModel`, `DroidAssemblyViewModel`) and `EquipmentStats` (P5-16h), with the proof plan and PR order.
- [MaintainabilityRefactorCombatServicesSplit.md](MaintainabilityRefactorCombatServicesSplit.md): part map for the Combat services over the limits (`CombatHitEffectsService`, `CombatDamageTakenService`, `CombatAbilityImpactService`, `CombatRecorderService`, `CombatDamageModifiersService`, `CombatAbilityActivationService`, `CombatAbilityBonusService`, `CombatAbilityHitService`, `CombatService`, `EnmityService`, `DeathService`) and `CombatRecordSerializer.Write` (P5-7), with the cycles, the proof plan and the PR order; built (P5-7a to P5-7l).
- [MaintainabilityRefactorCharacterCompanionsSplit.md](MaintainabilityRefactorCharacterCompanionsSplit.md): part map for the Character, Abilities and Companions services over the limits (`PerkService`, `SkillService`, `PlayerNameService`, `MimicryService`, `BeastMasteryService`, `DroidService`) (P5-10), with the dependencies, the callers, the reload checks, the proof plan and the PR order; built (P5-10a to P5-10i3).
- [MaintainabilityRefactorLogicToContent.md](MaintainabilityRefactorLogicToContent.md): map for removing the logic-to-content references the splits leave (`LogicToContent.txt`, P5-2): every line with its fix and owner, the status effect keys and factory, the type and member moves, the Native lines after P5-16b, the proof plan and the PR order.
- [MaintainabilityRefactorNativeHooks.md](MaintainabilityRefactorNativeHooks.md): part map for moving the hook logic out of `Native/` and `NativeSinks/` (P5-16b): every hook file and sink with its home (the Combat parts, the `Native` hook classes, the hooks of other domains), the sinks built by the container, the named rewrites, the proof plan, the PR order and the "sink does no work" guard. P5-16b is complete (P5-16b14 is the last row); the guide's "as built" sections record each PR.
- [MaintainabilityRefactorStaticHelpers.md](MaintainabilityRefactorStaticHelpers.md): map for taking the static helpers and `new`-built logic types of `Domain/`, `Core/` and `Native/` off the static lookup (P5-12): every helper, rule object, collaborator and saved-character file object with its shape and home, the pure redirects, the cycles and the overflow parts, the `Native/` singletons, the proof plan, the PR order and the master porting table. The `Native/` singletons are built (P5-12r and P5-12s, which deleted `NativeHookAccess`); the guide's "as built" sections record each PR.
- [MaintainabilityRefactorStaticHelpers.md](MaintainabilityRefactorStaticHelpers.md): map for taking the static helpers and `new`-built logic types of `Domain/`, `Core/` and `Native/` off the static lookup (P5-12): every helper, rule object, collaborator and saved-character file object with its shape and home, the pure redirects, the cycles and the overflow parts, the `Native/` singletons, the proof plan, the PR order and the master porting table.
- [MaintainabilityRefactorUsePerkFeatSplit.md](MaintainabilityRefactorUsePerkFeatSplit.md): part map for splitting `Feature/UsePerkFeat.cs` (P5-16u): every member with its home (the activation state in the Combat ability state store, the Combat queued weapon ability parts, the Abilities activation, cast, queue and interruption parts, the Creatures attack resume), what stays in content, the ports, the cycles and the callers at the limit, the named rewrites, the proof plan, the PR order and the master porting table. P5-16u is complete (P5-16u6 is the last row); the guide's "as built" sections record each PR.
- [MaintainabilityRefactorUsePerkFeatSplit.md](MaintainabilityRefactorUsePerkFeatSplit.md): part map for splitting `Feature/UsePerkFeat.cs` (P5-16u): every member with its home (the activation state in the Combat ability state store, the Combat queued weapon ability parts, the Abilities activation, cast, queue and interruption parts, the Creatures attack resume), what stays in content, the ports, the cycles and the callers at the limit, the named rewrites, the proof plan, the PR order and the master porting table.
- [MaintainabilityRefactorItemSplit.md](MaintainabilityRefactorItemSplit.md): part map for splitting `Domain/Items/ItemService.cs` (P5-9d): every member with its home (what stays on `ItemService`, the Items display, requirement, equip, use and inventory parts, the Character weapon skill service), the ports, the cycles and how they break without `Lazy<>`, the callers at the limit, the handler moves, the named rewrites, the proof plan, the PR order, the master porting table and the space revamp port table.
- [MaintainabilityRefactorCycleBreaks.md](MaintainabilityRefactorCycleBreaks.md): map for breaking the remaining logic domain cycles and construction cycles (P5-15c, rows P5-15d1 to d4): every `Lazy<>` and upward edge with its loop, the port or listener the lower domain owns, the boot registrations, the named rewrites, the proof plan, the PR order with its waits, and the P5-15f guards.
- [MaintainabilityRefactorSpaceSplit.md](MaintainabilityRefactorSpaceSplit.md): part map for splitting `SpaceService` (P5-6): every member with its home (the stay-part and thirteen space parts), the handler and reload state moves, the cycles and how each breaks, the named rewrites, the proof plan, the PR order, the master porting table and the space revamp port table.
- [WeatherAreaAudit.md](WeatherAreaAudit.md): per-area weather audit.
- [GameplayIconManifest.csv](GameplayIconManifest.csv), [CombatUpgradeBiblePerkManifest.csv](CombatUpgradeBiblePerkManifest.csv), [PlayerMessageAudit.json](PlayerMessageAudit.json): data read by tools and tests.

When adding a guide, add one line here and, for a rule guide, one line under Guides in `AGENTS.md`.
