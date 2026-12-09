using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The DM battle grids of the areas (the facade <c>Service.BattleGrid</c> until it was removed).</summary>
        public static IBattleGridService BattleGrid => FacadeAccessor.Resolve<IBattleGridService>();

        /// <summary>The explicit throw play that keeps the pistol animation remap suspended, for callers that cannot name <c>PistolAnimationRemap</c>.</summary>
        public static IPistolAnimationService PistolAnimation => FacadeAccessor.Resolve<IPistolAnimationService>();

        /// <summary>The former static <c>PistolAnimationRemap</c>, folded into <see cref="IPistolAnimationService"/> (a temporary alias: content calls it statically; it goes when content takes the service through its constructors).</summary>
        public static IPistolAnimationService PistolAnimationRemap => FacadeAccessor.Resolve<IPistolAnimationService>();

        /// <summary>The ability impacts in progress and the last completed summary of each activator (<c>IAbilityImpactState</c>).</summary>
        public static IAbilityImpactState AbilityImpactState => FacadeAccessor.Resolve<IAbilityImpactState>();

        /// <summary>Who is in whose party, as the domains below Social read it (<c>IPartyRoster</c>, implemented by the party roster).</summary>
        public static IPartyRoster PartyRoster => FacadeAccessor.Resolve<IPartyRoster>();

        /// <summary>What is left of combat once its parts are split out: the damage roll and the stat-driven tracker refresh (the facade <c>Service.Combat</c> until it was removed). Combat has one property per part below, because its members live on the parts; no call goes through another service first.</summary>
        public static ICombatService Combat => FacadeAccessor.Resolve<ICombatService>();

        /// <summary>The ability activation part of combat, a part of combat.</summary>
        public static ICombatAbilityActivationService CombatAbilityActivation => FacadeAccessor.Resolve<ICombatAbilityActivationService>();

        /// <summary>The ability and attack bonuses of combat, a part of combat.</summary>
        public static ICombatAbilityBonusService CombatAbilityBonus => FacadeAccessor.Resolve<ICombatAbilityBonusService>();

        /// <summary>The cost riders of an ability activation (recast reduction, next skill bonuses, HP spend, Force FP cost), a part of combat.</summary>
        public static ICombatAbilityCostEffectsService CombatAbilityCostEffects => FacadeAccessor.Resolve<ICombatAbilityCostEffectsService>();

        /// <summary>The defense riders of an ability activation (evasion, deflection, ally defense), a part of combat.</summary>
        public static ICombatAbilityDefenseEffectsService CombatAbilityDefenseEffects => FacadeAccessor.Resolve<ICombatAbilityDefenseEffectsService>();

        /// <summary>The queued ability bonuses of combat (opening auto-attack, queued weapon ability and idle activation bonuses), a part of combat.</summary>
        public static ICombatQueuedAbilityBonusService CombatQueuedAbilityBonus => FacadeAccessor.Resolve<ICombatQueuedAbilityBonusService>();

        /// <summary>The queued weapon ability of a creature: its queries, its attack roll reservation, its clearing and the feedback it hides, a part of combat.</summary>
        public static ICombatQueuedWeaponAbilityService CombatQueuedWeaponAbility => FacadeAccessor.Resolve<ICombatQueuedWeaponAbilityService>();

        /// <summary>Removes a creature's queued weapon ability and tells it and nearby players, a part of combat.</summary>
        public static ICombatWeaponAbilityDequeueService CombatWeaponAbilityDequeue => FacadeAccessor.Resolve<ICombatWeaponAbilityDequeueService>();

        /// <summary>The ability hit roll of combat, a part of combat.</summary>
        public static ICombatAbilityHitService CombatAbilityHit => FacadeAccessor.Resolve<ICombatAbilityHitService>();

        /// <summary>The ability critical rate and hit adjustments of combat, a part of combat.</summary>
        public static ICombatAbilityHitAdjustmentService CombatAbilityHitAdjustment => FacadeAccessor.Resolve<ICombatAbilityHitAdjustmentService>();

        /// <summary>The ability impact part of combat, a part of combat.</summary>
        public static ICombatAbilityImpactService CombatAbilityImpact => FacadeAccessor.Resolve<ICombatAbilityImpactService>();

        /// <summary>The damage bonuses an ability hit reads before its damage, a part of combat.</summary>
        public static ICombatAbilityDamageBonusService CombatAbilityDamageBonus => FacadeAccessor.Resolve<ICombatAbilityDamageBonusService>();

        /// <summary>What an ability hit sets off at hit time, and the effects of a finished impact, a part of combat.</summary>
        public static ICombatAbilityHitRidersService CombatAbilityHitRiders => FacadeAccessor.Resolve<ICombatAbilityHitRidersService>();

        /// <summary>The area abilities and the damage riders of an ability hit, a part of combat.</summary>
        public static ICombatAbilityAreaImpactService CombatAbilityAreaImpact => FacadeAccessor.Resolve<ICombatAbilityAreaImpactService>();

        /// <summary>The weapon family riders of a successful ability hit, a part of combat.</summary>
        public static ICombatAbilityWeaponRidersService CombatAbilityWeaponRiders => FacadeAccessor.Resolve<ICombatAbilityWeaponRidersService>();

        /// <summary>The status-applied riders, the target status effects and the hostile debuff party buff of an ability hit, a part of combat.</summary>
        public static ICombatAbilityStatusAppliedService CombatAbilityStatusApplied => FacadeAccessor.Resolve<ICombatAbilityStatusAppliedService>();

        /// <summary>How Force affinity and combat readiness scale an ability's magnitude, a part of combat.</summary>
        public static ICombatAbilityMagnitudeService CombatAbilityMagnitude => FacadeAccessor.Resolve<ICombatAbilityMagnitudeService>();

        /// <summary>The offense riders of an ability activation (movement speed, area rewards, Force Attack, sequence, resource restore), a part of combat.</summary>
        public static ICombatAbilityOffenseEffectsService CombatAbilityOffenseEffects => FacadeAccessor.Resolve<ICombatAbilityOffenseEffectsService>();

        /// <summary>The weapon family riders of an ability activation (Heavy Vibroblade, Beast, Vibroknife, Pistol, Lightsaber), a part of combat.</summary>
        public static ICombatAbilityWeaponActivationService CombatAbilityWeaponActivation => FacadeAccessor.Resolve<ICombatAbilityWeaponActivationService>();

        /// <summary>The Heavy Vibroblade riders of an ability activation, a part of combat.</summary>
        public static ICombatHeavyVibrobladeActivationService CombatHeavyVibrobladeActivation => FacadeAccessor.Resolve<ICombatHeavyVibrobladeActivationService>();

        /// <summary>The combat activity records, a part of combat.</summary>
        public static ICombatActivityService CombatActivity => FacadeAccessor.Resolve<ICombatActivityService>();

        /// <summary>The attack action, a part of combat. Nothing outside the attack action reaches it; the property is the part list's convention until the hook parts take their dependencies through constructors.</summary>
        public static ICombatAttackActionService CombatAttackAction => FacadeAccessor.Resolve<ICombatAttackActionService>();

        /// <summary>The movement of the attack action, a part of combat. Nothing outside the attack action reaches it; the property is the part list's convention until the hook parts take their dependencies through constructors.</summary>
        public static ICombatAttackMovementService CombatAttackMovement => FacadeAccessor.Resolve<ICombatAttackMovementService>();

        /// <summary>The ready attack of the attack action, a part of combat. See <see cref="CombatAttackAction"/>.</summary>
        public static ICombatAttackReadyService CombatAttackReady => FacadeAccessor.Resolve<ICombatAttackReadyService>();

        /// <summary>The combat round of the attack action, a part of combat. See <see cref="CombatAttackMovement"/>.</summary>
        public static ICombatAttackRoundService CombatAttackRound => FacadeAccessor.Resolve<ICombatAttackRoundService>();

        /// <summary>The swing of the attack action, a part of combat. See <see cref="CombatAttackMovement"/>.</summary>
        public static ICombatAttackSwingService CombatAttackSwing => FacadeAccessor.Resolve<ICombatAttackSwingService>();

        /// <summary>The attack timing of combat, a part of combat.</summary>
        public static ICombatAttackTimingService CombatAttackTiming => FacadeAccessor.Resolve<ICombatAttackTimingService>();

        /// <summary>The damage type catalog, a part of combat.</summary>
        public static ICombatDamageCatalogService CombatDamageCatalog => FacadeAccessor.Resolve<ICombatDamageCatalogService>();

        /// <summary>The damage roll modifiers, a part of combat.</summary>
        public static ICombatDamageModifiersService CombatDamageModifiers => FacadeAccessor.Resolve<ICombatDamageModifiersService>();

        /// <summary>Critical rate and positional rate modifiers, a part of combat.</summary>
        public static ICombatRateModifiersService CombatRateModifiers => FacadeAccessor.Resolve<ICombatRateModifiersService>();

        /// <summary>Repeated-target and same-target pressure state, a part of combat.</summary>
        public static ICombatRepeatedTargetService CombatRepeatedTarget => FacadeAccessor.Resolve<ICombatRepeatedTargetService>();

        /// <summary>
        /// What a deflection sets off (part 6 of the stat split; until then <c>Stat.ApplyDeflectionEffectsNative</c>).
        /// </summary>
        public static ICombatDeflectionReactionService CombatDeflectionReaction => FacadeAccessor.Resolve<ICombatDeflectionReactionService>();

        /// <summary>The damage taken part of combat, a part of combat.</summary>
        public static ICombatDamageTakenService CombatDamageTaken => FacadeAccessor.Resolve<ICombatDamageTakenService>();

        /// <summary>The damage taken handler, low HP, avoided attack and deflection effects, a part of combat.</summary>
        public static ICombatDamageTakenEffectsService CombatDamageTakenEffects => FacadeAccessor.Resolve<ICombatDamageTakenEffectsService>();

        /// <summary>The melee damage taken effects and poison, a part of combat.</summary>
        public static ICombatMeleeDamageTakenEffectsService CombatMeleeDamageTakenEffects => FacadeAccessor.Resolve<ICombatMeleeDamageTakenEffectsService>();

        /// <summary>The deflection record and its nearby ally guard, a part of combat.</summary>
        public static ICombatDeflectionAllyGuardService CombatDeflectionAllyGuard => FacadeAccessor.Resolve<ICombatDeflectionAllyGuardService>();

        /// <summary>Damage reflection, the physical-to-Force conversion and Deflecting Return, a part of combat.</summary>
        public static ICombatDamageReflectionService CombatDamageReflection => FacadeAccessor.Resolve<ICombatDamageReflectionService>();

        /// <summary>A guarded hit: the reduction, the stamina recovery, the retaliation and the guard enmity, a part of combat.</summary>
        public static ICombatGuardedHitService CombatGuardedHit => FacadeAccessor.Resolve<ICombatGuardedHitService>();

        /// <summary>The effects a guarded hit grants the guard, a part of combat.</summary>
        public static ICombatGuardedHitEffectsService CombatGuardedHitEffects => FacadeAccessor.Resolve<ICombatGuardedHitEffectsService>();

        /// <summary>The damage a guard returns on a guarded hit, a part of combat.</summary>
        public static ICombatGuardRetaliationService CombatGuardRetaliation => FacadeAccessor.Resolve<ICombatGuardRetaliationService>();

        /// <summary>Who pressures, guards and wards whom: Embattled, the Guarded links and the recent hits on a protected ally, a part of combat.</summary>
        public static ICombatGuardTrackingService CombatGuardTracking => FacadeAccessor.Resolve<ICombatGuardTrackingService>();

        /// <summary>The random damage roll, a part of combat.</summary>
        public static ICombatDamageRollService CombatDamageRoll => FacadeAccessor.Resolve<ICombatDamageRollService>();

        /// <summary>Who was guarded or deflected recently, a part of combat.</summary>
        public static ICombatDefenseMemoryService CombatDefenseMemory => FacadeAccessor.Resolve<ICombatDefenseMemoryService>();

        /// <summary>The combat log lines, a part of combat.</summary>
        public static ICombatFeedbackService CombatFeedback => FacadeAccessor.Resolve<ICombatFeedbackService>();

        /// <summary>The steps a landed direct hit grants the attacker, a part of combat.</summary>
        public static ICombatDealtEffectsService CombatDealtEffects => FacadeAccessor.Resolve<ICombatDealtEffectsService>();

        /// <summary>Damage a trigger deals (a reflection, a proc, a splash or a retaliation), a part of combat.</summary>
        public static ICombatTriggeredDamageService CombatTriggeredDamage => FacadeAccessor.Resolve<ICombatTriggeredDamageService>();

        /// <summary>What an auto-attack adds (damage modifiers, restores, hamstring, status stacks), a part of combat.</summary>
        public static ICombatAutoAttackEffectsService CombatAutoAttackEffects => FacadeAccessor.Resolve<ICombatAutoAttackEffectsService>();

        /// <summary>The native weapon attack roll the engine's roll function is replaced with, a part of combat. The attack roll sink and the paired ranged shot call it.</summary>
        public static ICombatAttackRollService CombatAttackRoll => FacadeAccessor.Resolve<ICombatAttackRollService>();

        /// <summary>The roll of a native weapon attack against a creature, a part of combat.</summary>
        public static ICombatCreatureAttackRollService CombatCreatureAttackRoll => FacadeAccessor.Resolve<ICombatCreatureAttackRollService>();

        /// <summary>The attacker's accuracy and accuracy modifiers of the native attack roll, a part of combat.</summary>
        public static ICombatAttackAccuracyService CombatAttackAccuracy => FacadeAccessor.Resolve<ICombatAttackAccuracyService>();

        /// <summary>The defender's evasion, hit chance adjustments and deflection of the native attack roll, a part of combat.</summary>
        public static ICombatAttackDefenseService CombatAttackDefense => FacadeAccessor.Resolve<ICombatAttackDefenseService>();

        /// <summary>The critical roll of a landed native weapon attack, a part of combat.</summary>
        public static ICombatAttackCriticalService CombatAttackCritical => FacadeAccessor.Resolve<ICombatAttackCriticalService>();

        /// <summary>The critical rate modifier and skill rank of a native weapon attack, a part of combat.</summary>
        public static ICombatAttackCriticalRateService CombatAttackCriticalRate => FacadeAccessor.Resolve<ICombatAttackCriticalRateService>();

        /// <summary>What the result of a native weapon attack settles, a part of combat.</summary>
        public static ICombatAttackSettlementService CombatAttackSettlement => FacadeAccessor.Resolve<ICombatAttackSettlementService>();

        /// <summary>The combat log of a native weapon attack, a part of combat.</summary>
        public static ICombatAttackFeedbackService CombatAttackFeedback => FacadeAccessor.Resolve<ICombatAttackFeedbackService>();

        /// <summary>The Force conversion stance of a native weapon swing: the decision, the upkeep and the conversion of the damage, a part of combat.</summary>
        public static ICombatForceConversionStanceService CombatForceConversionStance => FacadeAccessor.Resolve<ICombatForceConversionStanceService>();

        /// <summary>The damage of a native weapon swing against its target, a part of combat.</summary>
        public static ICombatWeaponDamageTargetService CombatWeaponDamageTarget => FacadeAccessor.Resolve<ICombatWeaponDamageTargetService>();

        /// <summary>The native weapon damage roll the engine's damage roll function is replaced with, a part of combat. The damage roll sink and the paired ranged shot call it.</summary>
        public static ICombatWeaponDamageRollService CombatWeaponDamageRoll => FacadeAccessor.Resolve<ICombatWeaponDamageRollService>();

        /// <summary>The weapon's side of the native damage roll: its damage profile, scaling ability, delta cap, combat mode and Might bonuses, and the damage of one attack before the formula, a part of combat.</summary>
        public static ICombatWeaponDamageStatsService CombatWeaponDamageStats => FacadeAccessor.Resolve<ICombatWeaponDamageStatsService>();

        /// <summary>The damage a native weapon roll deals to a creature, a part of combat.</summary>
        public static ICombatCreatureWeaponDamageService CombatCreatureWeaponDamage => FacadeAccessor.Resolve<ICombatCreatureWeaponDamageService>();

        /// <summary>A native weapon hit landing on a creature: the defender's defense, the engine's immunity, resistance and reduction, Guard and the damage taken, a part of combat.</summary>
        public static ICombatWeaponDamageMitigationService CombatWeaponDamageMitigation => FacadeAccessor.Resolve<ICombatWeaponDamageMitigationService>();

        /// <summary>What a landed native weapon roll triggers: the ordinary-hit traits, the combat point, the on-hit effects and the damage-dealt event, a part of combat.</summary>
        public static ICombatWeaponHitEffectsService CombatWeaponHitEffects => FacadeAccessor.Resolve<ICombatWeaponHitEffectsService>();

        /// <summary>What a critical hit sets off, and the riders of a non-critical ability, a part of combat.</summary>
        public static ICombatCriticalHitEffectsService CombatCriticalHitEffects => FacadeAccessor.Resolve<ICombatCriticalHitEffectsService>();

        /// <summary>What a kill sets off (spreads, restores, ally defense, cruel momentum), a part of combat.</summary>
        public static ICombatDefeatedEnemyEffectsService CombatDefeatedEnemyEffects => FacadeAccessor.Resolve<ICombatDefeatedEnemyEffectsService>();

        /// <summary>The hit effects of combat, a part of combat.</summary>
        public static ICombatHitEffectsService CombatHitEffects => FacadeAccessor.Resolve<ICombatHitEffectsService>();

        /// <summary>The shape of an ability impact and the hostile creatures inside it, a part of combat.</summary>
        public static ICombatImpactGeometryService CombatImpactGeometry => FacadeAccessor.Resolve<ICombatImpactGeometryService>();

        /// <summary>The dual-wield and paired ranged swing cycles of the attack action, a part of combat. Content and engine tests call it statically; it goes when they take it through their constructors.</summary>
        public static ICombatOffHandCycleService CombatOffHandCycle => FacadeAccessor.Resolve<ICombatOffHandCycleService>();

        /// <summary>The paired ranged swing cycle of the attack action, a part of combat. Content and engine tests call it statically; it goes when they take it through their constructors.</summary>
        public static ICombatPairedRangedCycleService CombatPairedRangedCycle => FacadeAccessor.Resolve<ICombatPairedRangedCycleService>();

        /// <summary>The weapon shot values captured when a weapon action starts, a part of combat.</summary>
        public static ICombatShotProfileService CombatShotProfile => FacadeAccessor.Resolve<ICombatShotProfileService>();

        /// <summary>The companion pistol's shot of a paired ranged swing, a part of combat. The engine tests call it by reflection; it goes with the other hook part properties when they take it through their constructors.</summary>
        public static ICombatPairedRangedShotService CombatPairedRangedShot => FacadeAccessor.Resolve<ICombatPairedRangedShotService>();

        /// <summary>The muzzle anchors and bolts of Twin Pistols, a part of combat. Content calls it statically; it goes with the other hook part properties when content takes it through its constructors.</summary>
        public static ICombatPairedRangedPresentationService CombatPairedRangedPresentation => FacadeAccessor.Resolve<ICombatPairedRangedPresentationService>();

        /// <summary>The playbacks of timed melee swings and the update hooks that show them, a part of combat. The engine tests call it; it goes with the other hook part properties when they take it through their constructors.</summary>
        public static ICombatSwingAnimationService CombatSwingAnimation => FacadeAccessor.Resolve<ICombatSwingAnimationService>();

        /// <summary>The weapon a native attack roll strikes with and each attacker's current roll, a part of combat. Content and the engine tests call it statically; it goes with the other hook part properties when they take it through their constructors.</summary>
        public static ICombatAttackWeaponService CombatAttackWeapon => FacadeAccessor.Resolve<ICombatAttackWeaponService>();

        /// <summary>The combat points players earn against NPCs (the facade <c>Service.CombatPoint</c> until it was removed).</summary>
        public static ICombatPointService CombatPoint => FacadeAccessor.Resolve<ICombatPointService>();

        /// <summary>The combat queries, a part of combat.</summary>
        public static ICombatQueriesService CombatQueries => FacadeAccessor.Resolve<ICombatQueriesService>();

        /// <summary>
        /// The Attack, Accuracy, Defense and Evasion ratings and the deflection and Guard chances (part 5 of the stat split;
        /// until then <c>Stat.GetAttack</c>, <c>GetDefense</c>, <c>GetAccuracy</c>, <c>GetEvasion</c> and the chance reads).
        /// </summary>
        public static ICombatRatingService CombatRating => FacadeAccessor.Resolve<ICombatRatingService>();

        /// <summary>
        /// The DM-toggled combat recorder (the facade <c>Service.CombatRecorder</c> until it was removed). The hooks read
        /// <c>CombatRecorder.IsRecording</c> first, through this property, which reads the same per-service slot the facade read.
        /// </summary>
        public static ICombatRecorderService CombatRecorder => FacadeAccessor.Resolve<ICombatRecorderService>();

        /// <summary>The ability records of the combat recorder: casts, refusals, interruptions, impacts, costs and toggle notes, a part of the recorder.</summary>
        public static ICombatRecordAbilityService CombatRecordAbility => FacadeAccessor.Resolve<ICombatRecordAbilityService>();

        /// <summary>The damage records of the combat recorder: damage, healing, temporary hit points, deaths, respawns, resurrections and subdual, a part of the recorder.</summary>
        public static ICombatRecordDamageService CombatRecordDamage => FacadeAccessor.Resolve<ICombatRecordDamageService>();

        /// <summary>The state and event queue of a combat recording, which the native damage and heal hooks open and close their scopes on.</summary>
        public static ICombatRecordSession CombatRecordSession => FacadeAccessor.Resolve<ICombatRecordSession>();

        /// <summary>The resource bookkeeping of combat, a part of combat.</summary>
        public static ICombatResourcesService CombatResources => FacadeAccessor.Resolve<ICombatResourcesService>();

        /// <summary>The Suppression stacks, a part of combat.</summary>
        public static ICombatSuppressionService CombatSuppression => FacadeAccessor.Resolve<ICombatSuppressionService>();

        /// <summary>Player dying, death and respawn (the facade <c>Service.Death</c> until it was removed).</summary>
        public static IDeathService Death => FacadeAccessor.Resolve<IDeathService>();

        /// <summary>The moment a player starts dying, a part of death.</summary>
        public static IDeathDyingService DeathDying => FacadeAccessor.Resolve<IDeathDyingService>();

        /// <summary>The respawn point, the respawn location, the death penalties and the death audit lines, a part of death.</summary>
        public static IDeathRespawnService DeathRespawn => FacadeAccessor.Resolve<IDeathRespawnService>();

        /// <summary>The enmity tables and the rules that feed them (the facade <c>Service.Enmity</c> until it was removed).</summary>
        public static IEnmityService Enmity => FacadeAccessor.Resolve<IEnmityService>();

        /// <summary>The changes to enmity (damage, healing, taunts, reductions, proximity) and the events that cause them, a part of the enmity code.</summary>
        public static IEnmityChangeService EnmityChange => FacadeAccessor.Resolve<IEnmityChangeService>();

        /// <summary>Choosing and commanding the attack target by enmity, a part of the enmity code.</summary>
        public static IEnmityAttackService EnmityAttack => FacadeAccessor.Resolve<IEnmityAttackService>();

        /// <summary>The sound and hum of a held lightsaber (the static class <c>LightsaberAudio</c> until it was converted).</summary>
        public static ILightsaberAudioService LightsaberAudio => FacadeAccessor.Resolve<ILightsaberAudioService>();

        /// <summary>Melee technique lines, setups and ordinary-attack power (the facade <c>Service.MeleeTechnique</c> until it was removed).</summary>
        public static IMeleeTechniqueService MeleeTechnique => FacadeAccessor.Resolve<IMeleeTechniqueService>();

        /// <summary>Stat-driven rewards for ordinary hostile weapon hits (the facade <c>Service.OrdinaryAttackTraits</c> until it was removed).</summary>
        public static IOrdinaryAttackTraitsService OrdinaryAttackTraits => FacadeAccessor.Resolve<IOrdinaryAttackTraitsService>();

        /// <summary>Paired ranged weapon traits (the facade <c>Service.PairedRangedTraits</c> until it was removed).</summary>
        public static IPairedRangedTraitsService PairedRangedTraits => FacadeAccessor.Resolve<IPairedRangedTraitsService>();

        /// <summary>Weapon poison coatings (the facade <c>Service.Poisons</c> until it was removed).</summary>
        public static IPoisonsService Poisons => FacadeAccessor.Resolve<IPoisonsService>();

        /// <summary>Power Glove pair equipment (the facade <c>Service.PowerGloveEquipment</c> until it was removed).</summary>
        public static IPowerGloveEquipmentService PowerGloveEquipment => FacadeAccessor.Resolve<IPowerGloveEquipmentService>();

        /// <summary>Player-vs-player combat (the facade <c>Service.PvpCombat</c> until it was removed).</summary>
        public static IPvpCombatService PvpCombat => FacadeAccessor.Resolve<IPvpCombatService>();

        /// <summary>The swing animation a readied weapon ability changes (the facade <c>Service.QueuedAttackAnimation</c> until it was removed).</summary>
        public static IQueuedAttackAnimationService QueuedAttackAnimation => FacadeAccessor.Resolve<IQueuedAttackAnimationService>();

        /// <summary>Recast groups and cooldown deadlines (the facade <c>Service.Recast</c> until it was removed).</summary>
        public static IRecastService Recast => FacadeAccessor.Resolve<IRecastService>();

        /// <summary>Resistances and vulnerabilities (the facade <c>Service.Resistance</c> until it was removed).</summary>
        public static IResistanceService Resistance => FacadeAccessor.Resolve<IResistanceService>();

        /// <summary>
        /// The riders restoring FP or Stamina grants (part 8 of the stat split; until then
        /// <c>CombatResources.ApplyFPRestoredEffects</c> and <c>ApplyStaminaRestoredEffects</c>, which took no stat reader).
        /// </summary>
        public static IResourceRestoredEffectsService ResourceRestoredEffects => FacadeAccessor.Resolve<IResourceRestoredEffectsService>();

        /// <summary>When players and beasts died and when a player was last revived mid-fight (the facade <c>Service.ReviveHistory</c> until it was removed).</summary>
        public static IReviveHistoryService ReviveHistory => FacadeAccessor.Resolve<IReviveHistoryService>();

        /// <summary>The rules shared by Resuscitation and Revive Beast (the static class <c>ReviveRules</c> until it was converted).</summary>
        public static IReviveRulesService ReviveRules => FacadeAccessor.Resolve<IReviveRulesService>();

        /// <summary>How heals, shields and direct ability effects scale (the static class <c>AbilityEffectScaling</c> until it was converted).</summary>
        public static IAbilityEffectScalingService AbilityEffectScaling => FacadeAccessor.Resolve<IAbilityEffectScalingService>();

        /// <summary>The party searches of the ability target queries (the static class <c>AbilityTargeting</c> until it was converted).</summary>
        public static IAbilityTargetingService AbilityTargeting => FacadeAccessor.Resolve<IAbilityTargetingService>();

        /// <summary>How far and how long a Leadership command reaches (the static class <c>LeadershipCommandScaling</c> until it was converted).</summary>
        public static ILeadershipCommandScalingService LeadershipCommandScaling => FacadeAccessor.Resolve<ILeadershipCommandScalingService>();

        /// <summary>Stealth entry, detection and granted stealth (the facade <c>Service.Stealth</c> until it was removed).</summary>
        public static IStealthService Stealth => FacadeAccessor.Resolve<IStealthService>();

        /// <summary>Whether a creature is in stealth or invisible and whether invisibility hides it, a part of stealth.</summary>
        public static IStealthConcealmentService StealthConcealment => FacadeAccessor.Resolve<IStealthConcealmentService>();

        /// <summary>The granted stealth window and blocked detection reads Espionage makes, a part of stealth.</summary>
        public static IStealthEspionageQueryService StealthEspionageQuery => FacadeAccessor.Resolve<IStealthEspionageQueryService>();

        /// <summary>Player targeting mode (the facade <c>Service.Targeting</c> until it was removed).</summary>
        public static ITargetingService Targeting => FacadeAccessor.Resolve<ITargetingService>();

        /// <summary>Ground telegraphs (the facade <c>Service.Telegraph</c> until it was removed).</summary>
        public static ITelegraphService Telegraph => FacadeAccessor.Resolve<ITelegraphService>();

        /// <summary>Twin pistol pair equipment (the facade <c>Service.TwinPistolEquipment</c> until it was removed).</summary>
        public static ITwinPistolEquipmentService TwinPistolEquipment => FacadeAccessor.Resolve<ITwinPistolEquipmentService>();

        /// <summary>Twin pistol mastery tracking (the facade <c>Service.TwinPistolMastery</c> until it was removed).</summary>
        public static ITwinPistolMasteryService TwinPistolMastery => FacadeAccessor.Resolve<ITwinPistolMasteryService>();

        /// <summary>Which weapons may attack in each attack phase (the facade <c>Service.WeaponAttackEligibility</c> until it was removed).</summary>
        public static IWeaponAttackEligibilityService WeaponAttackEligibility => FacadeAccessor.Resolve<IWeaponAttackEligibilityService>();

        /// <summary>The attack delay each weapon category carries (the facade <c>Service.WeaponDelay</c> until it was removed).</summary>
        public static IWeaponDelayService WeaponDelay => FacadeAccessor.Resolve<IWeaponDelayService>();

        /// <summary>Which weapons a creature wields (the static <c>EquipmentPredicates</c> until it was converted).</summary>
        public static IEquipmentPredicatesService EquipmentPredicates => FacadeAccessor.Resolve<IEquipmentPredicatesService>();

        /// <summary>A weapon's effective and ability DMG and damage type (the static <c>WeaponDamage</c> until it was converted).</summary>
        public static IWeaponDamageService WeaponDamage => FacadeAccessor.Resolve<IWeaponDamageService>();

        /// <summary>The skill whose timing drives a swing and its limited timing budgets (the static <c>WeaponAttackTiming</c> until it was converted).</summary>
        public static IWeaponAttackTimingService WeaponAttackTiming => FacadeAccessor.Resolve<IWeaponAttackTimingService>();

        /// <summary>The refusal a creature's current hands earn (the static <c>TwinPistolEquipmentErrors</c> until it was converted).</summary>
        public static ITwinPistolEquipmentErrorsService TwinPistolEquipmentErrors => FacadeAccessor.Resolve<ITwinPistolEquipmentErrorsService>();
    }
}
