using SWLOR.Game.Server.Domain.Abilities;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>Impact tracking and the combat impacts content applies (the facade <c>Service.Ability</c> until it was removed; its other parts have properties of their own).</summary>
        public static IAbilityService Ability => FacadeAccessor.Resolve<IAbilityService>();

        /// <summary>The activation checks and the last denial, a part of the ability service.</summary>
        public static IAbilityActivationService AbilityActivation => FacadeAccessor.Resolve<IAbilityActivationService>();

        /// <summary>The steps every ability activation shares, a part of the ability service.</summary>
        public static IAbilityActivationStepsService AbilityActivationSteps => FacadeAccessor.Resolve<IAbilityActivationStepsService>();

        /// <summary>The interruption of a cast or channel, a part of the ability service.</summary>
        public static IAbilityInterruptionService AbilityInterruption => FacadeAccessor.Resolve<IAbilityInterruptionService>();

        /// <summary>Player auras and the Leadership combat point, a part of the ability service.</summary>
        public static IAbilityAuraService AbilityAura => FacadeAccessor.Resolve<IAbilityAuraService>();

        /// <summary>The commit of a cast: its activation action, channel, busy state and scheduled completion, a part of the ability service.</summary>
        public static IAbilityCastCommitService AbilityCastCommit => FacadeAccessor.Resolve<IAbilityCastCommitService>();

        /// <summary>The completion of a cast: the checks that cancel it, a part of the ability service.</summary>
        public static IAbilityCastCompletionService AbilityCastCompletion => FacadeAccessor.Resolve<IAbilityCastCompletionService>();

        /// <summary>The impact of a completed cast, run now or after its impact delay, a part of the ability service.</summary>
        public static IAbilityCastImpactService AbilityCastImpact => FacadeAccessor.Resolve<IAbilityCastImpactService>();

        /// <summary>The animation, sound, effects and telegraphs of a cast, a part of the ability service.</summary>
        public static IAbilityCastPresentationService AbilityCastPresentation => FacadeAccessor.Resolve<IAbilityCastPresentationService>();

        /// <summary>The start of a cast and the entry that runs it, a part of the ability service.</summary>
        public static IAbilityCastStartService AbilityCastStart => FacadeAccessor.Resolve<IAbilityCastStartService>();

        /// <summary>The catalog of ability definitions, a part of the ability service.</summary>
        public static IAbilityCatalogService AbilityCatalog => FacadeAccessor.Resolve<IAbilityCatalogService>();

        /// <summary>Elapsed recharge on ability icons (the facade <c>Service.AbilityCooldownVisual</c> until it was removed).</summary>
        public static IAbilityCooldownVisualService AbilityCooldownVisual => FacadeAccessor.Resolve<IAbilityCooldownVisualService>();

        /// <summary>How a hostile ability's damage reaches its target, applied or queued, a part of the ability service.</summary>
        public static IAbilityDamageDeliveryService AbilityDamageDelivery => FacadeAccessor.Resolve<IAbilityDamageDeliveryService>();

        /// <summary>The damage inputs of an ability hit and the unscaled damage formula, a part of the ability service.</summary>
        public static IAbilityDamageInputService AbilityDamageInput => FacadeAccessor.Resolve<IAbilityDamageInputService>();

        /// <summary>The player and NPC damage formulas of an ability hit, a part of the ability service.</summary>
        public static IAbilityDamageStageService AbilityDamageStage => FacadeAccessor.Resolve<IAbilityDamageStageService>();

        /// <summary>The Dark Force conversion and restoration of an ability impact, a part of the ability service.</summary>
        public static IAbilityDarkForceService AbilityDarkForce => FacadeAccessor.Resolve<IAbilityDarkForceService>();

        /// <summary>Temporary immunities after a control effect, a part of the ability service.</summary>
        public static IAbilityImmunityService AbilityImmunity => FacadeAccessor.Resolve<IAbilityImmunityService>();

        /// <summary>The combat log lines of an ability impact, a part of the ability service.</summary>
        public static IAbilityImpactMessageService AbilityImpactMessage => FacadeAccessor.Resolve<IAbilityImpactMessageService>();

        /// <summary>The status effects of an ability impact, a part of the ability service.</summary>
        public static IAbilityStatusApplicationService AbilityStatusApplication => FacadeAccessor.Resolve<IAbilityStatusApplicationService>();

        /// <summary>The per-target hit roll of a hostile ability, a part of the ability service.</summary>
        public static IAbilityHitRollService AbilityHitRoll => FacadeAccessor.Resolve<IAbilityHitRollService>();

        /// <summary>What a hostile ability's hit does to its target once its damage is known, a part of the ability service.</summary>
        public static IAbilityHostileImpactService AbilityHostileImpact => FacadeAccessor.Resolve<IAbilityHostileImpactService>();

        /// <summary>Begin, recurring, end and abort of each ability impact, a part of the ability service.</summary>
        public static IAbilityImpactLifecycleService AbilityImpactLifecycle => FacadeAccessor.Resolve<IAbilityImpactLifecycleService>();

        /// <summary>The impact of an ability and its sound, a part of the ability service.</summary>
        public static IAbilityImpactRunService AbilityImpactRun => FacadeAccessor.Resolve<IAbilityImpactRunService>();

        /// <summary>How an ability's success visual reaches its recipient, a part of the ability service.</summary>
        public static IAbilityImpactVisualService AbilityImpactVisual => FacadeAccessor.Resolve<IAbilityImpactVisualService>();

        /// <summary>The late damage stages of an ability hit and the unscaled damage formula, a part of the ability service.</summary>
        public static IAbilityIncomingDamageService AbilityIncomingDamage => FacadeAccessor.Resolve<IAbilityIncomingDamageService>();

        /// <summary>The recurring and batched impacts a cast captures, a part of the ability service.</summary>
        public static IAbilityRepeatedImpactService AbilityRepeatedImpact => FacadeAccessor.Resolve<IAbilityRepeatedImpactService>();

        /// <summary>The checks of an activation's target, a part of the ability service.</summary>
        public static IAbilityTargetCheckService AbilityTargetCheck => FacadeAccessor.Resolve<IAbilityTargetCheckService>();

        /// <summary>The targeting overrides that update the client's targeting data (the facade <c>Service.AbilityTargetingCache</c> until it was removed).</summary>
        public static IAbilityTargetingCacheService AbilityTargetingCache => FacadeAccessor.Resolve<IAbilityTargetingCacheService>();

        /// <summary>The checks of an ability's activation requirements (FP, stamina, item cost), a part of the ability service.</summary>
        public static IAbilityRequirementCheckService AbilityRequirementCheck => FacadeAccessor.Resolve<IAbilityRequirementCheckService>();

        /// <summary>The per-target resolution of a hostile ability impact, a part of the ability service.</summary>
        public static IAbilityTargetImpactService AbilityTargetImpact => FacadeAccessor.Resolve<IAbilityTargetImpactService>();

        /// <summary>The hit of a queued weapon ability: its <c>item_on_hit</c> handler and the shared hit entry, a part of the ability service.</summary>
        public static IAbilityQueuedWeaponHitService AbilityQueuedWeaponHit => FacadeAccessor.Resolve<IAbilityQueuedWeaponHitService>();

        /// <summary>Queues a weapon ability for the activator's next attack, a part of the ability service.</summary>
        public static IAbilityWeaponQueueService AbilityWeaponQueue => FacadeAccessor.Resolve<IAbilityWeaponQueueService>();

        /// <summary>The use step of a weapon ability: the activation action and the queue, a part of the ability service.</summary>
        public static IAbilityWeaponUseService AbilityWeaponUse => FacadeAccessor.Resolve<IAbilityWeaponUseService>();

        /// <summary>The use entry of an ability and the automatic-targeting cast of a quick cast alias, a part of the ability service.</summary>
        public static IAbilityUseService AbilityUse => FacadeAccessor.Resolve<IAbilityUseService>();

        /// <summary>The animation clips a DM or tester can preview (the static class <c>AnimationPreviewCatalog</c> until it was converted).</summary>
        public static IAnimationPreviewCatalogService AnimationPreviewCatalog => FacadeAccessor.Resolve<IAnimationPreviewCatalogService>();

        /// <summary>The Field Engineer pulse emitters that are active (the facade <c>Service.FieldEngineerPulseEmitters</c> until it was removed).</summary>
        public static IFieldEngineerPulseEmittersService FieldEngineerPulseEmitters => FacadeAccessor.Resolve<IFieldEngineerPulseEmittersService>();

        /// <summary>Cooldowns of the Force Control healing riders (the facade <c>Service.ForceControlCooldowns</c> until it was removed).</summary>
        public static IForceControlCooldownsService ForceControlCooldowns => FacadeAccessor.Resolve<IForceControlCooldownsService>();

        /// <summary>
        /// Mimicry techniques: the technique catalog and traits (the facade <c>Service.Mimicry</c> until it was
        /// removed). The namespace <c>Feature.AbilityDefinition.Mimicry</c> hides an imported property, so callers write
        /// <c>GameServices.Mimicry.X</c>. The slots, equipping and saved builds, and the witness and learning code, are the parts below.
        /// </summary>
        public static IMimicryService Mimicry => FacadeAccessor.Resolve<IMimicryService>();

        /// <summary>The technique loadout: slots, equipping and unequipping, the slot budget, saved builds and the learned and equipped reads, a part of Mimicry.</summary>
        public static IMimicryLoadoutService MimicryLoadout => FacadeAccessor.Resolve<IMimicryLoadoutService>();

        /// <summary>The witness and learning code: witnessing a creature's technique, analysis XP, the learn roll when it dies, and the learn-all tool, a part of Mimicry.</summary>
        public static IMimicryWitnessService MimicryWitness => FacadeAccessor.Resolve<IMimicryWitnessService>();

        /// <summary>Quick cast targeting preferences on native ability buttons (the facade <c>Service.QuickCast</c> until it was removed).</summary>
        public static IQuickCastService QuickCast => FacadeAccessor.Resolve<IQuickCastService>();

        /// <summary>Twin pistol weapon abilities (the facade <c>Service.TwinPistolAbility</c> until it was removed; moved from Combat).</summary>
        public static ITwinPistolAbilityService TwinPistolAbility => FacadeAccessor.Resolve<ITwinPistolAbilityService>();
    }
}
