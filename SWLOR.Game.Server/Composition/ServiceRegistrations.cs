using Microsoft.Extensions.DependencyInjection;
using SWLOR.Game.Contracts;
using SWLOR.Game.NativeHooks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Composition
{
    /// <summary>
    /// Every service the container knows, one line each, grouped by domain (the domain map). Converting a service
    /// adds its line here and its entry to <c>SWLOR.Architecture.Tests/ConvertedServices.json</c>.
    /// Every game service is a singleton: its state lives for the life of the process.
    /// </summary>
    internal static class ServiceRegistrations
    {
        internal static void Register(IServiceCollection services)
        {
            RegisterProcessAndCore(services);
            RegisterAbilitiesToCharacter(services);
            RegisterCombat(services);
            RegisterCombatDeath(services);
            RegisterCombatWeapons(services);
            RegisterCombatTracking(services);
            RegisterCompanionsToItems(services);
            RegisterQuestsToWorld(services);
        }

        private static void RegisterProcessAndCore(IServiceCollection services)
        {
            // Lazy<IXService> for a constructor parameter that would otherwise make a cycle (LazyDependencyCycleTests).
            services.AddSingleton(typeof(Lazy<>), typeof(ContainerLazy<>));

            // Server process: the process-wide event subscriptions and the teardown that lets go of them
            services.AddSingleton<IProcessEventSource, AppDomainProcessEventSource>();
            services.AddSingleton<IProcessEventSubscriptions, ProcessEventSubscriptions>();
            services.AddSingleton<IServerStaticState, ServerStaticState>();
            services.AddSingleton<IServerTeardown, ServerTeardown>();
            // The native hooks the hook files enable at their boot moments: the process's own on the native entry; the host
            // registers the one it installs the hooks through.
            services.AddSingleton<IHookControl, NativeHookTable>();
            // The native hook sinks and the set the boot binds to the hooks (BindNativeSinks), built with the container.
            NativeSinkRegistrations.Register(services);
            // Content: the factory of made content, and the content singletons (written by tools/Refactor/SWLOR.ContentInjection).
            services.AddSingleton<IContentFactory, ContentFactory>();
            ContentRegistrations.Register(services);
            // The weapon appearance definitions the appearance editor reads, built once with the container.
            services.AddSingleton<SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance.IWeaponAppearanceCatalog, SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance.WeaponAppearanceCatalog>();
            // The capstone proofs the Quests proof service registers when it is built.
            services.AddSingleton<SWLOR.Game.Server.Domain.Quests.ICapstoneProofCatalog, SWLOR.Game.Server.Feature.QuestDefinition.CapstoneProofCatalog>();
            // The saved-character stat rules and cache warm-up, which Foundation's saved-character data service calls.
            services.AddSingleton<SWLOR.Game.Server.Domain.Foundation.ISavedEquipmentStatEffects, SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration.SavedEquipmentStatEffects>();
            services.AddSingleton<SWLOR.Game.Server.Domain.Foundation.ISavedCharacterCacheWarmup, SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration.SavedCharacterGameRules>();
            services.AddSingleton<SWLOR.Game.Server.Domain.UI.IExamineItemWindowOpener, SWLOR.Game.Server.Feature.GuiDefinition.ExamineItemWindowOpener>();
            // The conversation window the conversation service opens and closes.
            services.AddSingleton<SWLOR.Game.Server.Domain.Foundation.IConversationWindow, SWLOR.Game.Server.Feature.GuiDefinition.ConversationWindowOpener>();
            // The power glove, horn and weapon hand fits the Character services seat after an equip, a colour refresh or a performance.
            services.AddSingleton<SWLOR.Game.Server.Domain.Character.IAppearanceFits, SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance.AppearanceFits>();
            // The species head scale range the helmet renderer reads.
            services.AddSingleton<SWLOR.Game.Server.Domain.Companions.IRacialHeadScaleLimits, SWLOR.Game.Server.Feature.AppearanceDefinition.Species.RacialHeadScaleLimits>();

            // Core
            // The Redis connection DBService takes; a host that keeps it across hot reloads registers its own.
            services.AddSingleton<IRedisConnectionSource, RedisConnectionSource>();
            services.AddSingleton<IDBService, DBService>();
            services.AddSingleton<IAnimationPlayerService, AnimationPlayerService>();
            services.AddSingleton<IAuthorizationService, AuthorizationService>();
            services.AddSingleton<IBackgroundJobService, BackgroundJobService>();
            // The display part of Items, seen through the item reads the cache in Foundation makes.
            services.AddSingleton<IItemCacheInfo>(provider => provider.GetRequiredService<IItemDisplayService>());
            services.AddSingleton<ICacheService, CacheService>();
            services.AddSingleton<IConversationMenuService, ConversationMenuService>();
            services.AddSingleton<IConversationService, ConversationService>();
            services.AddSingleton<IMessagingService, MessagingService>();
            services.AddSingleton<IMigrationService, MigrationService>();
            services.AddSingleton<ISavedCharacterDataService, SavedCharacterDataService>();
            services.AddSingleton<INamedAnimationService, NamedAnimationService>();
            services.AddSingleton<IObjectVisibilityService, ObjectVisibilityService>();
            services.AddSingleton<IPlayerFeedbackService, PlayerFeedbackService>();
            services.AddSingleton<ISnippetService, SnippetService>();
            services.AddSingleton<ITileMagicService, TileMagicService>();
            services.AddSingleton<IWalkmeshService, WalkmeshService>();
        }

        private static void RegisterAbilitiesToCharacter(IServiceCollection services)
        {
            // Abilities
            services.AddSingleton<IAbilityService, AbilityService>();
            services.AddSingleton<IAbilityActivationService, AbilityActivationService>();
            services.AddSingleton<IAbilityActivationStepsService, AbilityActivationStepsService>();
            services.AddSingleton<IAbilityInterruptionService, AbilityInterruptionService>();
            // The same instance, seen through the port Combat owns for interrupting a cast.
            services.AddSingleton<IAbilityActivationInterruption>(provider => provider.GetRequiredService<IAbilityInterruptionService>());
            services.AddSingleton<IAbilityAuraService, AbilityAuraService>();
            // The same instance, seen through the interface Combat owns for a creature revived in place.
            services.AddSingleton<ICreatureRevivedListener>(provider => provider.GetRequiredService<IAbilityAuraService>());
            // The same instance, seen through the port Combat owns for a weapon hit's Leadership combat point.
            services.AddSingleton<ILeadershipWeaponHitRecording>(provider => provider.GetRequiredService<IAbilityAuraService>());
            services.AddSingleton<IAbilityCastCommitService, AbilityCastCommitService>();
            services.AddSingleton<IAbilityCastCompletionService, AbilityCastCompletionService>();
            services.AddSingleton<IAbilityCastImpactService, AbilityCastImpactService>();
            services.AddSingleton<IAbilityCastPresentationService, AbilityCastPresentationService>();
            services.AddSingleton<IAbilityCastStartService, AbilityCastStartService>();
            services.AddSingleton<IAbilityCatalogService, AbilityCatalogService>();
            // The same instance, seen through the interface Character owns for the domains below Abilities.
            services.AddSingleton<IAbilityCatalog>(provider => provider.GetRequiredService<IAbilityCatalogService>());
            services.AddSingleton<IAbilityCooldownVisualService, AbilityCooldownVisualService>();
            // The same instance, seen through the recast delay display Combat owns.
            services.AddSingleton<IRecastDelayDisplay>(provider => provider.GetRequiredService<IAbilityCooldownVisualService>());
            services.AddSingleton<IAbilityDamageDeliveryService, AbilityDamageDeliveryService>();
            services.AddSingleton<IAbilityDamageInputService, AbilityDamageInputService>();
            services.AddSingleton<IAbilityDamageStageService, AbilityDamageStageService>();
            services.AddSingleton<IAbilityDarkForceService, AbilityDarkForceService>();
            services.AddSingleton<IAbilityHitRollService, AbilityHitRollService>();
            services.AddSingleton<IAbilityHostileImpactService, AbilityHostileImpactService>();
            services.AddSingleton<IAbilityImmunityService, AbilityImmunityService>();
            services.AddSingleton<IAbilityImpactLifecycleService, AbilityImpactLifecycleService>();
            services.AddSingleton<IAbilityImpactMessageService, AbilityImpactMessageService>();
            services.AddSingleton<IAbilityImpactRunService, AbilityImpactRunService>();
            services.AddSingleton<IAbilityImpactVisualService, AbilityImpactVisualService>();
            services.AddSingleton<IAbilityIncomingDamageService, AbilityIncomingDamageService>();
            services.AddSingleton<IAbilityQueuedWeaponHitService, AbilityQueuedWeaponHitService>();
            // The same instance, seen through the port Combat owns for resolving a queued weapon ability's hit.
            services.AddSingleton<IQueuedWeaponAbilityHitListener>(provider => provider.GetRequiredService<IAbilityQueuedWeaponHitService>());
            services.AddSingleton<IAbilityRepeatedImpactService, AbilityRepeatedImpactService>();
            services.AddSingleton<IAbilityRequirementCheckService, AbilityRequirementCheckService>();
            services.AddSingleton<IAbilityStatusApplicationService, AbilityStatusApplicationService>();
            services.AddSingleton<IAbilityTargetCheckService, AbilityTargetCheckService>();
            services.AddSingleton<IAbilityTargetImpactService, AbilityTargetImpactService>();
            services.AddSingleton<IAbilityTargetingCacheService, AbilityTargetingCacheService>();
            services.AddSingleton<IAbilityUseService, AbilityUseService>();
            services.AddSingleton<IAbilityWeaponQueueService, AbilityWeaponQueueService>();
            services.AddSingleton<IAbilityWeaponUseService, AbilityWeaponUseService>();
            services.AddSingleton<IAnimationPreviewCatalogService, AnimationPreviewCatalogService>();
            services.AddSingleton<IFieldEngineerPulseEmittersService, FieldEngineerPulseEmittersService>();
            services.AddSingleton<IForceControlCooldownsService, ForceControlCooldownsService>();
            services.AddSingleton<IMimicryService, MimicryService>();
            // The same instance, seen through the trait resistance read Combat owns.
            services.AddSingleton<IMimicryResistanceQuery>(provider => provider.GetRequiredService<IMimicryService>());
            services.AddSingleton<IMimicryLoadoutService, MimicryLoadoutService>();
            services.AddSingleton<IMimicryWitnessService, MimicryWitnessService>();
            services.AddSingleton<IQuickCastService, QuickCastService>();
            services.AddSingleton<ITwinPistolAbilityService, TwinPistolAbilityService>();

            // Administration
            services.AddSingleton<IDMActionsService, DMActionsService>();
            services.AddSingleton<IDMBlueprintCatalogService, DMBlueprintCatalogService>();
            services.AddSingleton<IDMCreatorFavoriteService, DMCreatorFavoriteService>();
            services.AddSingleton<IDMCreatureManagerFavoriteService, DMCreatureManagerFavoriteService>();
            services.AddSingleton<IDMObjectDetailsService, DMObjectDetailsService>();
            services.AddSingleton<IDMObjectSearchService, DMObjectSearchService>();
            services.AddSingleton<IDMPlayerDirectoryService, DMPlayerDirectoryService>();
            services.AddSingleton<IHostedEventsService, HostedEventsService>();
            services.AddSingleton<IDMPreferenceService, DMPreferenceService>();
            services.AddSingleton<IDMPresenceService, DMPresenceService>();
            // The same instance, seen through the DM avatar read the disguise and the item trash own.
            services.AddSingleton<IDMActorResolver>(provider => provider.GetRequiredService<IDMPresenceService>());
            services.AddSingleton<IDMPresenceControlService, DMPresenceControlService>();
            services.AddSingleton<IDMWindowPresence>(provider => provider.GetRequiredService<IDMPresenceControlService>());

            // Character
            services.AddSingleton<IAchievementService, AchievementService>();
            services.AddSingleton<IActivityService, ActivityService>();
            services.AddSingleton<IAppearanceRenderStateService, AppearanceRenderStateService>();
            services.AddSingleton<IRobeModelRendererService, RobeModelRendererService>();
            services.AddSingleton<IDisguiseService, DisguiseService>();
            services.AddSingleton<IDisguiseIdentityService, DisguiseIdentityService>();
            services.AddSingleton<IEspionageInfiltrationService, EspionageInfiltrationService>();
            services.AddSingleton<ILanguageService, LanguageService>();
            services.AddSingleton<IMimicryTraitStatsService, MimicryTraitStatsService>();
            services.AddSingleton<IPerkService, PerkService>();
            services.AddSingleton<IPerkStatBonusService, PerkStatBonusService>();
            services.AddSingleton<IPerkForceAffinityService, PerkForceAffinityService>();
            services.AddSingleton<IPerkGrantedFeatService, PerkGrantedFeatService>();
            services.AddSingleton<IPerkRefundService, PerkRefundService>();
            services.AddSingleton<IPlayerDescriptorService, PlayerDescriptorService>();
            services.AddSingleton<IPlayerDescriptorEditService, PlayerDescriptorEditService>();
            services.AddSingleton<IPlayerIntroductionService, PlayerIntroductionService>();
            services.AddSingleton<IPlayerNameService, PlayerNameService>();
            services.AddSingleton<IDisplayNameLookup>(provider => provider.GetRequiredService<IPlayerNameService>());
            services.AddSingleton<IPlayerKnownNameService, PlayerKnownNameService>();
            services.AddSingleton<IPlayerNameOverrideService, PlayerNameOverrideService>();
            services.AddSingleton<IPlayerTemporaryEffectsService, PlayerTemporaryEffectsService>();
            services.AddSingleton<IRaceService, RaceService>();
            services.AddSingleton<IRoleplayXPDetectionService, RoleplayXPDetectionService>();
            services.AddSingleton<ISkillService, SkillService>();
            services.AddSingleton<ISkillRankService, SkillRankService>();
            services.AddSingleton<ISkillWeaponService, SkillWeaponService>();
            services.AddSingleton<ISkillXPService, SkillXPService>();
            services.AddSingleton<ICreatureStatService, CreatureStatService>();
            services.AddSingleton<IStatService, StatService>();
            services.AddSingleton<IStatRecordService, StatRecordService>();
            services.AddSingleton<IStatRestoreListenersService, StatRestoreListenersService>();
            // The content ports of the status effect keys and the typed creators: no constructor parameters, so no construction cycle.
            services.AddSingleton<IStatusEffectKeyTable, SWLOR.Game.Server.Feature.StatusEffectDefinition.StatusEffectKeyTable>();
            services.AddSingleton<IStatusEffectFactory, SWLOR.Game.Server.Feature.StatusEffectDefinition.StatusEffectFactory>();
            services.AddSingleton<IStatusEffectCatalogService, StatusEffectCatalogService>();
            services.AddSingleton<IStatusEffectService, StatusEffectService>();
            // Part 7 of the status effect split: login, logout, restart and reload; it registers as the holder of logged-out effects.
            services.AddSingleton<IStatusEffectSessionService, StatusEffectSessionService>();
            // Part 3 of the status effect split: applying a status effect.
            services.AddSingleton<IStatusEffectApplicationService, StatusEffectApplicationService>();
            // Part 4 of the status effect split: the timing, refresh, restart and extension of a status effect.
            services.AddSingleton<IStatusEffectDurationService, StatusEffectDurationService>();
            // Part 6 of the status effect split: the damage and attack notices and the native attack swing.
            services.AddSingleton<IStatusEffectCombatEventService, StatusEffectCombatEventService>();
            // Part 5 of the status effect split: the native effect, the three effect scripts and the ticks.
            services.AddSingleton<IStatusEffectNativeService, StatusEffectNativeService>();
            services.AddSingleton<ITemporaryStatModifierService, TemporaryStatModifierService>();
            // It registers itself with the status effects as their temporary hit point limit check.
            services.AddSingleton<ITemporaryHitPointEffectsService, TemporaryHitPointEffectsService>();
            // The combat record damage service, seen through the notices the temporary hit point rules send.
            services.AddSingleton<ITemporaryHitPointRecording>(provider => provider.GetRequiredService<ICombatRecordDamageService>());
            services.AddSingleton<ITintMapStateService, TintMapStateService>();
        }

        private static void RegisterCombat(IServiceCollection services)
        {
            // Combat
            // The ability impacts in progress, which the ability lifecycle writes and Combat reads; the store takes no service.
            services.AddSingleton<IAbilityImpactState, AbilityImpactStore>();
            // The same instance, seen through the interface Character owns for the active impact.
            services.AddSingleton<IActiveAbilityImpact>(provider => provider.GetRequiredService<IAbilityImpactState>());
            services.AddSingleton<IBattleGridService, BattleGridService>();
            services.AddSingleton<IPistolAnimationService, PistolAnimationService>();
            // The same instance, seen through the explicit throw play the native animation previews of Foundation ask for.
            services.AddSingleton<IExplicitThrowAnimation>(provider => provider.GetRequiredService<IPistolAnimationService>());
            services.AddSingleton<ICombatAbilityActivationService, CombatAbilityActivationService>();
            services.AddSingleton<ICombatAbilityBonusService, CombatAbilityBonusService>();
            services.AddSingleton<ICombatQueuedAbilityBonusService, CombatQueuedAbilityBonusService>();
            services.AddSingleton<ICombatQueuedWeaponAbilityService, CombatQueuedWeaponAbilityService>();
            // The same instance, seen through the port Combat owns for clearing a queued weapon ability.
            services.AddSingleton<IQueuedWeaponAbilityClearing>(provider => provider.GetRequiredService<ICombatQueuedWeaponAbilityService>());
            services.AddSingleton<ICombatWeaponAbilityDequeueService, CombatWeaponAbilityDequeueService>();
            services.AddSingleton<ICombatAbilityCostEffectsService, CombatAbilityCostEffectsService>();
            services.AddSingleton<ICombatAbilityDefenseEffectsService, CombatAbilityDefenseEffectsService>();
            services.AddSingleton<ICombatAbilityHitService, CombatAbilityHitService>();
            services.AddSingleton<ICombatAbilityHitAdjustmentService, CombatAbilityHitAdjustmentService>();
            services.AddSingleton<ICombatAbilityImpactService, CombatAbilityImpactService>();
            services.AddSingleton<ICombatAbilityDamageBonusService, CombatAbilityDamageBonusService>();
            services.AddSingleton<ICombatAbilityHitRidersService, CombatAbilityHitRidersService>();
            services.AddSingleton<ICombatAbilityAreaImpactService, CombatAbilityAreaImpactService>();
            services.AddSingleton<ICombatAbilityWeaponRidersService, CombatAbilityWeaponRidersService>();
            services.AddSingleton<ICombatAbilityStatusAppliedService, CombatAbilityStatusAppliedService>();
            services.AddSingleton<ICombatAbilityMagnitudeService, CombatAbilityMagnitudeService>();
            services.AddSingleton<ICombatAbilityOffenseEffectsService, CombatAbilityOffenseEffectsService>();
            services.AddSingleton<ICombatAbilityWeaponActivationService, CombatAbilityWeaponActivationService>();
            services.AddSingleton<ICombatActivityService, CombatActivityService>();
            services.AddSingleton<ICombatAttackTimingService, CombatAttackTimingService>();
            services.AddSingleton<ICombatDamageCatalogService, CombatDamageCatalogService>();
            services.AddSingleton<ICombatDamageModifiersService, CombatDamageModifiersService>();
            services.AddSingleton<ICombatRateModifiersService, CombatRateModifiersService>();
            services.AddSingleton<ICombatRepeatedTargetService, CombatRepeatedTargetService>();
            services.AddSingleton<ICombatDeflectionReactionService, CombatDeflectionReactionService>();
            services.AddSingleton<ICombatDamageTakenService, CombatDamageTakenService>();
            services.AddSingleton<ICombatDamageTakenEffectsService, CombatDamageTakenEffectsService>();
            services.AddSingleton<ICombatDamageReflectionService, CombatDamageReflectionService>();
            services.AddSingleton<ICombatGuardedHitService, CombatGuardedHitService>();
            services.AddSingleton<ICombatGuardedHitEffectsService, CombatGuardedHitEffectsService>();
            services.AddSingleton<ICombatGuardRetaliationService, CombatGuardRetaliationService>();
            services.AddSingleton<ICombatDamageRollService, CombatDamageRollService>();
            services.AddSingleton<ICombatDefenseMemoryService, CombatDefenseMemoryService>();
            services.AddSingleton<ICombatFeedbackService, CombatFeedbackService>();
            services.AddSingleton<ICombatDealtEffectsService, CombatDealtEffectsService>();
            services.AddSingleton<ICombatTriggeredDamageService, CombatTriggeredDamageService>();
            services.AddSingleton<ICombatAutoAttackEffectsService, CombatAutoAttackEffectsService>();
            services.AddSingleton<ICombatAttackRollService, CombatAttackRollService>();
            services.AddSingleton<ICombatCreatureAttackRollService, CombatCreatureAttackRollService>();
            services.AddSingleton<ICombatAttackAccuracyService, CombatAttackAccuracyService>();
            services.AddSingleton<ICombatAttackDefenseService, CombatAttackDefenseService>();
            services.AddSingleton<ICombatAttackCriticalService, CombatAttackCriticalService>();
            services.AddSingleton<ICombatAttackCriticalRateService, CombatAttackCriticalRateService>();
            services.AddSingleton<ICombatAttackSettlementService, CombatAttackSettlementService>();
            services.AddSingleton<ICombatAttackFeedbackService, CombatAttackFeedbackService>();
            services.AddSingleton<ICombatForceConversionStanceService, CombatForceConversionStanceService>();
            services.AddSingleton<ICombatWeaponDamageTargetService, CombatWeaponDamageTargetService>();
            services.AddSingleton<ICombatWeaponDamageRollService, CombatWeaponDamageRollService>();
            services.AddSingleton<ICombatWeaponDamageStatsService, CombatWeaponDamageStatsService>();
            services.AddSingleton<ICombatCreatureWeaponDamageService, CombatCreatureWeaponDamageService>();
            services.AddSingleton<ICombatWeaponDamageMitigationService, CombatWeaponDamageMitigationService>();
            services.AddSingleton<ICombatWeaponHitEffectsService, CombatWeaponHitEffectsService>();
            services.AddSingleton<ICombatCriticalHitEffectsService, CombatCriticalHitEffectsService>();
            services.AddSingleton<ICombatDefeatedEnemyEffectsService, CombatDefeatedEnemyEffectsService>();
            services.AddSingleton<ICombatHitEffectsService, CombatHitEffectsService>();
            services.AddSingleton<ICombatImpactGeometryService, CombatImpactGeometryService>();
            services.AddSingleton<ICombatAttackActionService, CombatAttackActionService>();
            services.AddSingleton<ICombatAttackMovementService, CombatAttackMovementService>();
            services.AddSingleton<ICombatAttackReadyService, CombatAttackReadyService>();
            services.AddSingleton<ICombatAttackRoundService, CombatAttackRoundService>();
            services.AddSingleton<ICombatAttackSwingService, CombatAttackSwingService>();
            services.AddSingleton<ICombatOffHandCycleService, CombatOffHandCycleService>();
            services.AddSingleton<ICombatPairedRangedShotService, CombatPairedRangedShotService>();
            services.AddSingleton<ICombatPairedRangedPresentationService, CombatPairedRangedPresentationService>();
            services.AddSingleton<ICombatSwingAnimationService, CombatSwingAnimationService>();
            services.AddSingleton<ICombatAttackWeaponService, CombatAttackWeaponService>();
            services.AddSingleton<ICombatPointService, CombatPointService>();
            services.AddSingleton<ICombatQueriesService, CombatQueriesService>();
            services.AddSingleton<ICombatRatingService, CombatRatingService>();
            services.AddSingleton<ICombatRecordAbilityService, CombatRecordAbilityService>();
            services.AddSingleton<ICombatRecordSession, CombatRecordSessionCore>();
            services.AddSingleton<ICombatRecorderService, CombatRecorderService>();
            services.AddSingleton<ICombatRecordDamageService, CombatRecordDamageService>();
            services.AddSingleton<ICombatRecordDamageEffectHooksService, CombatRecordDamageEffectHooksService>();
            // The same instance, seen through the interfaces the lower domains and the platform own.
            services.AddSingleton<ICombatRecording>(provider => provider.GetRequiredService<ICombatRecorderService>());
            services.AddSingleton<ICharacterRecording>(provider => provider.GetRequiredService<ICombatRecorderService>());
            services.AddSingleton<ICombatRecordingState>(provider => provider.GetRequiredService<ICombatRecordSession>());
            services.AddSingleton<IShutdownStep>(provider => provider.GetRequiredService<ICombatRecorderService>());
            services.AddSingleton<ICombatResourcesService, CombatResourcesService>();
            services.AddSingleton<ICombatService, CombatService>();
            // The services that keep state by creature, seen through the cleanup's interface. The registration order is the order of
            // the cleanup inside a phase: the critical hit part before the hit effects part, the hit riders before the area part,
            // the rate part before the repeated target part, as the forgets ran before they were parts.
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatResourcesService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatActivityService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatDefenseMemoryService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatSuppressionService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatAbilityOffenseEffectsService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatCriticalHitEffectsService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatHitEffectsService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatAbilityHitRidersService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatAbilityAreaImpactService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatAttackTimingService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatRateModifiersService>());
            services.AddSingleton<ICombatCreatureStateOwner>(provider => provider.GetRequiredService<ICombatRepeatedTargetService>());
            services.AddSingleton<ICombatSuppressionService, CombatSuppressionService>();
            services.AddSingleton<IDeathRespawnService, DeathRespawnService>();
            services.AddSingleton<IDeathService, DeathService>();
            services.AddSingleton<IEnmityService, EnmityService>();
            services.AddSingleton<IEnmityChangeService, EnmityChangeService>();
            services.AddSingleton<IEnmityAttackService, EnmityAttackService>();
            // The same instance, seen through the enmity reads Espionage owns.
            services.AddSingleton<IEspionageEnmityQuery>(provider => provider.GetRequiredService<IEnmityService>());
            services.AddSingleton<IMeleeTechniqueService, MeleeTechniqueService>();
            services.AddSingleton<IOrdinaryAttackTraitsService, OrdinaryAttackTraitsService>();
            services.AddSingleton<IPairedRangedTraitsService, PairedRangedTraitsService>();
            services.AddSingleton<IPoisonsService, PoisonsService>();
            services.AddSingleton<IPowerGloveEquipmentService, PowerGloveEquipmentService>();
            services.AddSingleton<IPvpCombatService, PvpCombatService>();
            services.AddSingleton<IQueuedAttackAnimationService, QueuedAttackAnimationService>();
            services.AddSingleton<IRecastService, RecastService>();
            // The same instance, seen through the recast delays the player introduction owns.
            services.AddSingleton<IRecastDelays>(provider => provider.GetRequiredService<IRecastService>());
            services.AddSingleton<IResistanceService, ResistanceService>();
            // The same instance, seen through the resistance reads the status effects own.
            services.AddSingleton<IStatusResistance>(provider => provider.GetRequiredService<IResistanceService>());
            // The same instance, seen through the resistance type reads the equipment totals in Character own.
            services.AddSingleton<IResistanceTypes>(provider => provider.GetRequiredService<IResistanceService>());
            services.AddSingleton<IResourceRestoredEffectsService, ResourceRestoredEffectsService>();
            // The listener the pools in Character own is Character's relay; this service registers with it at boot.
            services.AddSingleton<IResourceRestoredListener>(provider => provider.GetRequiredService<IStatRestoreListenersService>());
            services.AddSingleton<IReviveHistoryService, ReviveHistoryService>();
            services.AddSingleton<IStealthService, StealthService>();
            services.AddSingleton<IStealthEspionageQueryService, StealthEspionageQueryService>();
            services.AddSingleton<IEspionageStealthQuery>(provider => provider.GetRequiredService<IStealthEspionageQueryService>());
            services.AddSingleton<IStealthConcealmentService, StealthConcealmentService>();
            services.AddSingleton<IConcealmentQuery>(provider => provider.GetRequiredService<IStealthConcealmentService>());
            services.AddSingleton<ILightsaberAudioService, LightsaberAudioService>();
            services.AddSingleton<ITargetingService, TargetingService>();
            services.AddSingleton<ITelegraphService, TelegraphService>();
            services.AddSingleton<ITwinPistolEquipmentService, TwinPistolEquipmentService>();
            services.AddSingleton<ITwinPistolPairQuery>(provider => provider.GetRequiredService<ITwinPistolEquipmentService>());
            services.AddSingleton<ITwinPistolMasteryService, TwinPistolMasteryService>();
            services.AddSingleton<IWeaponAttackEligibilityService, WeaponAttackEligibilityService>();
            services.AddSingleton<IWeaponDelayService, WeaponDelayService>();
        }

        // The death service's own part and the revive rules it raises on a death; a method of their own because RegisterCombat is at the method length limit.
        private static void RegisterCombatDeath(IServiceCollection services)
        {
            services.AddSingleton<IDeathDyingService, DeathDyingService>();
            services.AddSingleton<IReviveRulesService, ReviveRulesService>();
            // The same instance, seen through the listener the death service raises when a player dies.
            services.AddSingleton<IPlayerDeathListener>(provider => provider.GetRequiredService<IReviveRulesService>());
        }

        // The weapon helpers that became services (the equipment predicates, weapon damage and attack timing, the Twin Pistol
        // equipment refusal and the pair rules Items reads), the shot capture and paired ranged cycle parts of combat, and the two
        // ports whose every registration a caller takes; a method of its own because RegisterCombat is at the method length limit.
        private static void RegisterCombatWeapons(IServiceCollection services)
        {
            services.AddSingleton<IEquipmentPredicatesService, EquipmentPredicatesService>();
            services.AddSingleton<IWeaponDamageService, WeaponDamageService>();
            services.AddSingleton<IWeaponAttackTimingService, WeaponAttackTimingService>();
            services.AddSingleton<ITwinPistolEquipmentErrorsService, TwinPistolEquipmentErrorsService>();
            // The same instance, seen through the Twin Pistol pair rules the Items equip part reads.
            services.AddSingleton<ITwinPistolPairRules>(provider => provider.GetRequiredService<ITwinPistolEquipmentService>());
            services.AddSingleton<ICombatShotProfileService, CombatShotProfileService>();
            services.AddSingleton<ICombatPairedRangedCycleService, CombatPairedRangedCycleService>();
            // The two attack cycles a channel ends, in the order it ends them: the paired ranged cycle, then the off-hand cycle.
            services.AddSingleton<IAttackCycleCancellation>(provider => provider.GetRequiredService<ICombatPairedRangedCycleService>());
            services.AddSingleton<IAttackCycleCancellation>(provider => provider.GetRequiredService<ICombatOffHandCycleService>());
            // The two trait trackers the attack action tells of the target, in the order it tells them: paired ranged, then ordinary.
            services.AddSingleton<IAttackTargetTraits>(provider => provider.GetRequiredService<IPairedRangedTraitsService>());
            services.AddSingleton<IAttackTargetTraits>(provider => provider.GetRequiredService<IOrdinaryAttackTraitsService>());
        }

        // Combat, continued: RegisterCombat holds 150 lines, the long-method limit.
        private static void RegisterCombatTracking(IServiceCollection services)
        {
            services.AddSingleton<ICombatGuardTrackingService, CombatGuardTrackingService>();
            // The same instance, seen through the notice the attack settlement and the damage taken parts send when a hostile creature pressures a defender.
            services.AddSingleton<IEmbattledPressureListener>(provider => provider.GetRequiredService<ICombatGuardTrackingService>());
            services.AddSingleton<IAbilityEffectScalingService, AbilityEffectScalingService>();
            // The melee damage taken effects, cut from the damage taken effects part, and the Heavy Vibroblade riders, cut from the
            // weapon activation part, so neither takes more than 10 services.
            services.AddSingleton<ICombatMeleeDamageTakenEffectsService, CombatMeleeDamageTakenEffectsService>();
            services.AddSingleton<ICombatHeavyVibrobladeActivationService, CombatHeavyVibrobladeActivationService>();
            services.AddSingleton<IAbilityTargetingService, AbilityTargetingService>();
            services.AddSingleton<ILeadershipCommandScalingService, LeadershipCommandScalingService>();
            // The deflection record and its nearby ally guard, cut from the damage taken effects part so it takes no more than 10 services.
            services.AddSingleton<ICombatDeflectionAllyGuardService, CombatDeflectionAllyGuardService>();
        }

        private static void RegisterCompanionsToItems(IServiceCollection services)
        {
            // Companions
            // The companion questions Character, Items, Creatures and Combat ask; the lookup takes no service.
            services.AddSingleton<CompanionLookup>();
            services.AddSingleton<ICompanionLookup>(provider => provider.GetRequiredService<CompanionLookup>());
            // The same instance, which the droid instruction rules register with at boot (they read the perks that take the lookup).
            services.AddSingleton<IDroidInstructionsRegistry>(provider => provider.GetRequiredService<CompanionLookup>());
            // The helmet renderer, which holds the base head scale of a helmet render; the same instance, seen through the head scale Character's login effects ask for.
            services.AddSingleton<IHelmetModelRendererService, HelmetModelRendererService>();
            services.AddSingleton<IHeadScaleAppearance>(provider => provider.GetRequiredService<IHelmetModelRendererService>());
            services.AddSingleton<IBeastMasteryService, BeastMasteryService>();
            services.AddSingleton<IBeastResistanceCalculatorService, BeastResistanceCalculatorService>();
            services.AddSingleton<IBeastStableCapacityService, BeastStableCapacityService>();
            services.AddSingleton<IBeastSpawnService, BeastSpawnService>();
            services.AddSingleton<IBeastEventService, BeastEventService>();
            services.AddSingleton<IBeastIncubationService, BeastIncubationService>();
            services.AddSingleton<IBeastEggHelpService, BeastEggHelpService>();
            // The same instance, seen through the corpse reads the loot owns.
            services.AddSingleton<IBeastCorpseInfo>(provider => provider.GetRequiredService<IBeastMasteryService>());
            services.AddSingleton<IDroidInstructionsService, DroidInstructionsService>();
            services.AddSingleton<IDroidService, DroidService>();
            services.AddSingleton<IDroidEventService, DroidEventService>();
            services.AddSingleton<IDroidDespawnService, DroidDespawnService>();
            services.AddSingleton<IDroidSpawnService, DroidSpawnService>();
            services.AddSingleton<IDroidRestoreService, DroidRestoreService>();
            services.AddSingleton<IDroidInventoryService, DroidInventoryService>();
            services.AddSingleton<IDroidEquipmentDiagnosticsService, DroidEquipmentDiagnosticsService>();
            services.AddSingleton<IIncubationFieldNoteService, IncubationFieldNoteService>();
            // The same instance, seen through the field note read the key item icons own.
            services.AddSingleton<IKeyItemFieldNoteLookup>(provider => provider.GetRequiredService<IIncubationFieldNoteService>());
            services.AddSingleton<ITintMapDroidOverrideService, TintMapDroidOverrideService>();
            services.AddSingleton<ITintMapMaterialRegistryService, TintMapMaterialRegistryService>();
            services.AddSingleton<ITintMapColorResolverService, TintMapColorResolverService>();
            services.AddSingleton<IRobeAppearanceService, RobeAppearanceService>();
            services.AddSingleton<INeckAppearanceService, NeckAppearanceService>();
            services.AddSingleton<IArmorPartAppearanceService, ArmorPartAppearanceService>();
            services.AddSingleton<INeckModelRendererService, NeckModelRendererService>();
            services.AddSingleton<IShoulderModelRendererService, ShoulderModelRendererService>();
            services.AddSingleton<IPartSkinModelRendererService, PartSkinModelRendererService>();
            services.AddSingleton<ITintMapProjectionRenderService, TintMapProjectionRenderService>();
            services.AddSingleton<ITintMapModelResolverService, TintMapModelResolverService>();
            services.AddSingleton<IProgFxCoatService, ProgFxCoatService>();
            services.AddSingleton<ITintMapApplyService, TintMapApplyService>();
            services.AddSingleton<IItemAppearanceRefreshService, ItemAppearanceRefreshService>();
            // The worn item's look the Items, Combat, wardrobe and renderer services ask for: the relay the refresh service registers
            // with from OnModuleCacheBefore (the refresh service takes the tint map services these classes feed, so none of them can take it).
            services.AddSingleton<IEquippedItemAppearanceRelay, EquippedItemAppearanceRelay>();
            services.AddSingleton<IEquippedItemAppearance>(provider => provider.GetRequiredService<IEquippedItemAppearanceRelay>());
            services.AddSingleton<ITintMapItemColorService, TintMapItemColorService>();
            services.AddSingleton<ITintMapCarryService, TintMapCarryService>();
            services.AddSingleton<ITintMapCatalogService, TintMapCatalogService>();
            services.AddSingleton<ITintMapCreatureColorService, TintMapCreatureColorService>();
            services.AddSingleton<ITintMapService, TintMapService>();

            // Crafting
            services.AddSingleton<ICraftService, CraftService>();
            services.AddSingleton<ICircuitStylesService, CircuitStylesService>();
            services.AddSingleton<ICraftEnhancementReaderService, CraftEnhancementReaderService>();
            services.AddSingleton<ICraftMinigameXpService, CraftMinigameXpService>();
            services.AddSingleton<ICraftRankMilestonesService, CraftRankMilestonesService>();
            services.AddSingleton<IForgeStylesService, ForgeStylesService>();
            services.AddSingleton<IGatheringStylesService, GatheringStylesService>();
            services.AddSingleton<ICraftEnhancementPropertyService, CraftEnhancementPropertyService>();
            services.AddSingleton<ICraftDeviceService, CraftDeviceService>();
            services.AddSingleton<ICraftMinigameRoutingService, CraftMinigameRoutingService>();
            services.AddSingleton<ICraftWindowQuery>(provider => provider.GetRequiredService<ICraftMinigameRoutingService>());
            services.AddSingleton<ICraftQuickCraftService, CraftQuickCraftService>();
            services.AddSingleton<ICraftResearchExperimentService, CraftResearchExperimentService>();
            services.AddSingleton<ICraftSessionsService, CraftSessionsService>();
            services.AddSingleton<ICraftStyleEffectsService, CraftStyleEffectsService>();
            // The same instance, seen through the style restore the ghost restore after a revive in Character owns.
            services.AddSingleton<ICraftStyleRestore>(provider => provider.GetRequiredService<ICraftStyleEffectsService>());
            services.AddSingleton<IProspectingService, ProspectingService>();
            services.AddSingleton<IProspectingSessionsService, ProspectingSessionsService>();
            services.AddSingleton<IScavengeService, ScavengeService>();
            services.AddSingleton<IScavengeSessionsService, ScavengeSessionsService>();
            services.AddSingleton<ISlicingService, SlicingService>();
            services.AddSingleton<ISlicingSessionService, SlicingSessionService>();

            // Creatures
            services.AddSingleton<IAIService, AIService>();
            services.AddSingleton<IAICreatureEventService, AICreatureEventService>();
            services.AddSingleton<IAIAggroService, AIAggroService>();
            services.AddSingleton<IAIScoreService, AIScoreService>();
            services.AddSingleton<IAITargetService, AITargetService>();
            services.AddSingleton<IAIDecisionService, AIDecisionService>();
            services.AddSingleton<IAIActionService, AIActionService>();
            services.AddSingleton<IAIAttackResumeService, AIAttackResumeService>();
            services.AddSingleton<IAIProfileDescription>(provider => provider.GetRequiredService<IAIService>());
            services.AddSingleton<ICombatLeash>(provider => provider.GetRequiredService<IAIService>());
            services.AddSingleton<ICompanionControlStoreService, CompanionControlStoreService>();
            services.AddSingleton<ICompanionPositioningService, CompanionPositioningService>();
            services.AddSingleton<ICompanionTargetAuthorityService, CompanionTargetAuthorityService>();
            services.AddSingleton<ICompanionTargetQuery>(provider => provider.GetRequiredService<ICompanionTargetAuthorityService>());
            services.AddSingleton<ICompanionControlService, CompanionControlService>();
            services.AddSingleton<INPCGroupService, NPCGroupService>();
            services.AddSingleton<ISpawnRegistryService, SpawnRegistryService>();
            services.AddSingleton<ISpawnObjectService, SpawnObjectService>();
            services.AddSingleton<IDMSpawnPreparation>(provider => provider.GetRequiredService<ISpawnObjectService>());
            services.AddSingleton<ISpawnService, SpawnService>();

            // Economy
            services.AddSingleton<IBankService, BankService>();
            services.AddSingleton<IBankWaypointService, BankWaypointService>();
            services.AddSingleton<ICasinoSlotService, CasinoSlotService>();
            services.AddSingleton<ICurrencyService, CurrencyService>();
            // The same instance, seen through the balance read the lightsaber workbench owns.
            services.AddSingleton<ICurrencyBalance>(provider => provider.GetRequiredService<ICurrencyService>());
            services.AddSingleton<IGuildService, GuildService>();
            services.AddSingleton<IGuildTaskXpService, GuildTaskXpService>();
            services.AddSingleton<IPlayerMarketService, PlayerMarketService>();
            services.AddSingleton<IMarketCategoryService, MarketCategoryService>();
            services.AddSingleton<IStoreStockService, StoreStockService>();

            // Gameplay
            services.AddSingleton<IServerRestartService, ServerRestartService>();
            services.AddSingleton<IServerTaskService, ServerTaskService>();

            // Items
            services.AddSingleton<IEquipmentUnequipService, EquipmentUnequipService>();
            services.AddSingleton<IItemService, ItemService>();
            services.AddSingleton<IItemDisplayService, ItemDisplayService>();
            services.AddSingleton<IItemEquipService, ItemEquipService>();
            services.AddSingleton<IItemRequirementService, ItemRequirementService>();
            // The same instance, seen through the weapon type read the equipment totals in Character own.
            services.AddSingleton<IAttackWeaponTypes>(provider => provider.GetRequiredService<IItemService>());
            services.AddSingleton<IItemTrashService, ItemTrashService>();
            services.AddSingleton<IKeyItemService, KeyItemService>();
            services.AddSingleton<IKeyItemIconService, KeyItemIconService>();
            services.AddSingleton<ILightsaberWorkbenchService, LightsaberWorkbenchService>();
            services.AddSingleton<ILootService, LootService>();
            services.AddSingleton<IOverflowStorageService, OverflowStorageService>();
            services.AddSingleton<IWardrobeService, WardrobeService>();
        }

        private static void RegisterQuestsToWorld(IServiceCollection services)
        {
            // Quests
            services.AddSingleton<ICapstoneProofService, CapstoneProofService>();
            // The same instance, seen through the interface Abilities owns for what a hostile ability does to a target.
            services.AddSingleton<IAbilityImpactObserver>(provider => provider.GetRequiredService<ICapstoneProofService>());
            // The same instance, seen through the interface Combat owns for the record of a beast's hit.
            services.AddSingleton<IBeastDamageRecording>(provider => provider.GetRequiredService<ICapstoneProofService>());
            services.AddSingleton<IFactionService, FactionService>();
            services.AddSingleton<IQuestService, QuestService>();
            // The same instance, seen through the quest advance the twin pistol trials own.
            services.AddSingleton<IQuestAdvancer>(provider => provider.GetRequiredService<IQuestService>());
            services.AddSingleton<IQuestContractBoardService, QuestContractBoardService>();
            services.AddSingleton<IQuestEncounterService, QuestEncounterService>();
            services.AddSingleton<IQuestLifecycleService, QuestLifecycleService>();
            services.AddSingleton<IQuestObjectiveService, QuestObjectiveService>();
            services.AddSingleton<IQuestPrerequisiteService, QuestPrerequisiteService>();
            services.AddSingleton<IQuestRewardService, QuestRewardService>();

            // Space
            services.AddSingleton<IPlayerShipAccessService, PlayerShipAccessService>();
            services.AddSingleton<ISpaceService, SpaceService>();
            services.AddSingleton<ISpaceCombatStatService, SpaceCombatStatService>();
            services.AddSingleton<ISpaceLandingPointService, SpaceLandingPointService>();
            services.AddSingleton<ISpaceDamageService, SpaceDamageService>();
            services.AddSingleton<ISpaceModuleActivationService, SpaceModuleActivationService>();
            services.AddSingleton<ISpaceNpcAIService, SpaceNpcAIService>();
            services.AddSingleton<ISpaceLaunchService, SpaceLaunchService>();
            services.AddSingleton<ISpaceDeathService, SpaceDeathService>();
            services.AddSingleton<ISpaceEntryService, SpaceEntryService>();
            services.AddSingleton<ISpaceExitService, SpaceExitService>();
            services.AddSingleton<ISpacePilotAppearanceService, SpacePilotAppearanceService>();
            // The space mode read Abilities owns for its activation checks.
            services.AddSingleton<ISpaceModeQuery, SpaceModeQuery>();

            // Social
            services.AddSingleton<IChatCommandService, ChatCommandService>();
            services.AddSingleton<ICommunicationService, CommunicationService>();
            services.AddSingleton<ICommunicationAudienceService, CommunicationAudienceService>();
            services.AddSingleton<ICommunicationMessageSplitService, CommunicationMessageSplitService>();
            services.AddSingleton<IExtraHotbarsService, ExtraHotbarsService>();
            services.AddSingleton<IExtraHotbarsEditService, ExtraHotbarsEditService>();
            services.AddSingleton<IExtraHotbarsEquipService, ExtraHotbarsEquipService>();
            services.AddSingleton<IExtraHotbarsStatusService, ExtraHotbarsStatusService>();
            services.AddSingleton<IExtraHotbarsWindowService, ExtraHotbarsWindowService>();
            services.AddSingleton<IChatPortraitTellsService, ChatPortraitTellsService>();
            // The same instance, seen through the refusal of a stale portrait tell that Character owns.
            services.AddSingleton<IPortraitTellGuard>(provider => provider.GetRequiredService<IChatPortraitTellsService>());
            services.AddSingleton<IPartyService, PartyService>();
            services.AddSingleton<IPartyRosterService, PartyRosterService>();
            // The same instance, seen through the interface Combat owns for the domains below Social.
            services.AddSingleton<IPartyRoster>(provider => provider.GetRequiredService<IPartyRosterService>());
            services.AddSingleton<IPerformanceService, PerformanceService>();
            services.AddSingleton<IPerformanceAudienceService, PerformanceAudienceService>();
            services.AddSingleton<IPerformanceVenueService, PerformanceVenueService>();
            services.AddSingleton<IPerformanceWindowsService, PerformanceWindowsService>();
            services.AddSingleton<IPerformanceSongService, PerformanceSongService>();
            services.AddSingleton<IPerformanceSnapshotService, PerformanceSnapshotService>();
            services.AddSingleton<IPerformanceInspiredService, PerformanceInspiredService>();
            services.AddSingleton<IPerformanceRiderService, PerformanceRiderService>();
            services.AddSingleton<IPerformanceRegistryService, PerformanceRegistryService>();
            services.AddSingleton<IPerformanceHotbarService, PerformanceHotbarService>();
            services.AddSingleton<IPerformanceEligibilityService, PerformanceEligibilityService>();
            services.AddSingleton<IPerformanceAnimationService, PerformanceAnimationService>();
            services.AddSingleton<IPerformanceWatchingService, PerformanceWatchingService>();
            services.AddSingleton<IPerformanceFlourishService, PerformanceFlourishService>();
            services.AddSingleton<IPerformanceWatchingWindowService, PerformanceWatchingWindowService>();
            services.AddSingleton<IStandingOvationService, StandingOvationService>();
            services.AddSingleton<IPlayerListService, PlayerListService>();
            // The same instance, seen through the refresh request the holocom owns.
            services.AddSingleton<IPlayerListRefresh>(provider => provider.GetRequiredService<IPlayerListService>());
            services.AddSingleton<IFeatHotBar>(provider => provider.GetRequiredService<IQuickCastService>());
            services.AddSingleton<IStatDrivenTrackerRefresh>(provider => provider.GetRequiredService<ICombatService>());

            // UI
            services.AddSingleton<IGuiService, GuiService>();
            services.AddSingleton<IAchievementNotification, AchievementNotificationWindow>();
            // The same instance, seen through the interface Foundation owns for the domains below the UI.
            services.AddSingleton<IGuiRefreshPublisher>(provider => provider.GetRequiredService<IGuiService>());

            // World
            services.AddSingleton<IAreaService, AreaService>();
            // The same instance, seen through the area reads death and the DM tools own.
            services.AddSingleton<IAreaLookup>(provider => provider.GetRequiredService<IAreaService>());
            services.AddSingleton<ICoxxionBaseDoorsService, CoxxionBaseDoorsService>();
            services.AddSingleton<IFishingService, FishingService>();
            services.AddSingleton<IFishingFightsService, FishingFightsService>();
            services.AddSingleton<IHoloComService, HoloComService>();
            // The same instance, seen through the one hologram read the enmity code owns.
            services.AddSingleton<IHologramQuery>(provider => provider.GetRequiredService<IHoloComService>());
            services.AddSingleton<IMusicService, MusicService>();
            // The same instance, seen through the song category read the key item icons own.
            services.AddSingleton<IKeyItemSongLookup>(provider => provider.GetRequiredService<IMusicService>());
            // The same instance, seen through the interface Abilities owns for what a hostile ability does to a target.
            services.AddSingleton<IAbilityImpactObserver>(provider => provider.GetRequiredService<IMusicService>());
            services.AddSingleton<INotesService, NotesService>();
            services.AddSingleton<IPlanetService, PlanetService>();
            services.AddSingleton<IPropertyCatalogService, PropertyCatalogService>();
            services.AddSingleton<IPropertyCityGovernanceService, PropertyCityGovernanceService>();
            // The same instance, seen through the city upgrade read the death penalty owns.
            services.AddSingleton<ICityUpgradeLookup>(provider => provider.GetRequiredService<IPropertyCityGovernanceService>());
            services.AddSingleton<IPropertyLoaderService, PropertyLoaderService>();
            services.AddSingleton<IPropertyLoadRegistryService, PropertyLoadRegistryService>();
            services.AddSingleton<IPropertySpawnService, PropertySpawnService>();
            services.AddSingleton<IPropertyLoadReloadService, PropertyLoadReloadService>();
            services.AddSingleton<IPropertyMaintenanceService, PropertyMaintenanceService>();
            services.AddSingleton<IPropertyAccessService, PropertyAccessService>();
            services.AddSingleton<IPropertyStructurePlacementService, PropertyStructurePlacementService>();
            services.AddSingleton<IPropertyTerminalService, PropertyTerminalService>();
            services.AddSingleton<IPropertyService, PropertyService>();
            // The same instance, seen through the property id lookup the craft device terminals own.
            services.AddSingleton<IPropertyIdLookup>(provider => provider.GetRequiredService<IPropertyService>());
            services.AddSingleton<IShuttleArrivalService, ShuttleArrivalService>();
            services.AddSingleton<IShuttleBoardingService, ShuttleBoardingService>();
            services.AddSingleton<IShuttleClockService, ShuttleClockService>();
            services.AddSingleton<IShuttleFlightService, ShuttleFlightService>();
            services.AddSingleton<IShuttlePassengerService, ShuttlePassengerService>();
            services.AddSingleton<IShuttleService, ShuttleService>();
            services.AddSingleton<IShuttleStateService, ShuttleStateService>();
            services.AddSingleton<IShuttleTicketService, ShuttleTicketService>();
            services.AddSingleton<ITaxiService, TaxiService>();
            services.AddSingleton<ITrapsService, TrapsService>();
            services.AddSingleton<IWeatherService, WeatherService>();
        }
    }
}
